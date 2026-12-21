using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal static class ImportMenu
    {
        internal const string Menu = "Tools/ZoidsVSIII2Unity/";
        private const string Folder = "Assets/ZoidsVSIII";

        [MenuItem(Menu + "Import File...", false, 10)]
        private static void Pick()
        {
            string file = EditorUtility.OpenFilePanelWithFilters("Choose a model, parameter, pilot script or mission", "",
                new[] { "VS III data", "dat,prm,sc,mg", "All files", "*" });
            if (!string.IsNullOrEmpty(file)) Import(file);
        }

        [MenuItem("Assets/ZoidsVSIII2Unity/Import Selected", true)]
        private static bool ValidSelection() => Extension(AssetDatabase.GetAssetPath(Selection.activeObject)) != null;

        [MenuItem("Assets/ZoidsVSIII2Unity/Import Selected", false, 40)]
        private static void Selected() => Import(AssetDatabase.GetAssetPath(Selection.activeObject));

        private static string Extension(string path)
        {
            switch (Path.GetExtension(path ?? "").ToLowerInvariant())
            {
                case ".dat": return ".dat";
                case ".prm": return ".prm";
                case ".sc": return ".zvssc";
                case ".mg": return ".zvsmg";
                default: return null;
            }
        }

        private static string Sibling(string file, string stem)
        {
            string directory = Path.GetDirectoryName(file);
            return Directory.EnumerateFiles(directory).FirstOrDefault(p =>
                string.Equals(Path.GetFileName(p), stem + ".dat", StringComparison.OrdinalIgnoreCase));
        }

        private static void Import(string file)
        {
            try
            {
                string ext = Extension(file);
                if (ext == null) throw new InvalidDataException("Select a .dat model, .prm parameter, .sc voice script or .mg mission.");
                string source = Path.GetFullPath(file);
                string stem = Path.GetFileNameWithoutExtension(source);
                string bank = null;
                if (ext == ".dat")
                {
                    if (stem.EndsWith("_b", StringComparison.OrdinalIgnoreCase))
                    {
                        string main = Sibling(source, stem.Substring(0, stem.Length - 2));
                        if (main == null) throw new InvalidDataException("Select the base model DAT for this animation bank.");
                        source = main;
                        stem = Path.GetFileNameWithoutExtension(main);
                    }
                    bank = Sibling(source, stem + "_b");
                    string variant = Path.GetFileName(Path.GetDirectoryName(source));
                    if (bank == null && (string.Equals(variant, "low", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(variant, "HG", StringComparison.OrdinalIgnoreCase)))
                        bank = Sibling(Path.GetDirectoryName(source), stem + "_b");
                    // Exclude unrelated .dat tables before creating project files.
                    _ = new HsdArchive(BinaryData.Load(source));
                    if (bank != null && new FileInfo(bank).Length > BinaryData.MaxFileBytes)
                        throw new InvalidDataException("Animation bank exceeds 128 MiB.");
                }
                else if (ext == ".prm") PrmParameters.Read(BinaryData.Load(source), SourceOrder.Auto);
                else if (ext == ".zvssc") VoiceScripts.Read(BinaryData.Load(source), SourceOrder.Auto);
                else Mission.Read(BinaryData.Load(source), SourceOrder.GameCube); // size validation, order inferred on import

                if (ext == ".dat" || ext == ".prm")
                {
                    // Preserve the original path and .meta for a model already under Assets.
                    string assetsRoot = Path.GetFullPath("Assets").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
                    var comparison = Application.platform == RuntimePlatform.WindowsEditor
                        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    if (source.StartsWith(assetsRoot, comparison))
                    {
                        string existingPath = "Assets/" + source.Substring(assetsRoot.Length).Replace('\\', '/');
                        ImportDat(existingPath);
                        return;
                    }
                }

                if (!AssetDatabase.IsValidFolder(Folder))
                    AssetDatabase.CreateFolder("Assets", "ZoidsVSIII");
                if (!AssetDatabase.IsValidFolder(Folder)) throw new IOException("Could not create " + Folder);
                string path = Folder + "/" + stem + ext;
                for (int i = 1; File.Exists(path) || (ext == ".dat" && File.Exists(BankPath(path))); i++)
                    path = Folder + "/" + stem + "_" + i + ext;
                string paired = BankPath(path);
                if (bank != null)
                {
                    File.Copy(bank, paired, false);
                    AssetDatabase.ImportAsset(paired, ImportAssetOptions.ForceSynchronousImport);
                }
                File.Copy(source, path, false);
                if (ext == ".dat" || ext == ".prm") ImportDat(path);
                else
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    SelectAsset(path);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                EditorUtility.DisplayDialog("ZoidsVSIII2Unity", ex.Message, "OK");
            }
        }

        private static string BankPath(string modelPath) =>
            Path.ChangeExtension(modelPath, null) + "_b.dat";

        private static void ImportDat(string path)
        {
            // Register an override for this asset only. Other DAT formats keep their own importer.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.GetImporterOverride(path) != typeof(ZoidsImporter))
                AssetDatabase.SetImporterOverride<ZoidsImporter>(path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            SelectAsset(path);
        }

        private static void SelectAsset(string path)
        {
            Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        internal static string SelectedPath => AssetDatabase.GetAssetPath(Selection.activeObject);

        [MenuItem(Menu + "Audit Selected Model", true)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Audit Selected Model", true)]
        [MenuItem(Menu + "Export Selected Clips", true)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Export Selected Clips", true)]
        internal static bool IsModel() =>
            ZoidsImporter.IsModelPath(SelectedPath) && AssetImporter.GetAtPath(SelectedPath) is ZoidsImporter &&
            AssetDatabase.LoadMainAssetAtPath(SelectedPath) is GameObject;

        [MenuItem(Menu + "Audit Selected Model", false, 25)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Audit Selected Model", false, 45)]
        private static void AuditSelected() => Audit(SelectedPath);

        internal static void Audit(string path)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!root) return;
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            var clips = assets.OfType<AnimationClip>().OrderBy(c => c.name).ToArray();
            var report = assets.OfType<TextAsset>().FirstOrDefault();
            var summary = new System.Text.StringBuilder();
            summary.AppendLine("ZoidsVSIII2Unity model audit: " + path);
            summary.AppendLine($"Meshes: {assets.OfType<Mesh>().Count()}, materials: {assets.OfType<Material>().Count()}, textures: {assets.OfType<Texture2D>().Count()}");
            summary.AppendLine($"Clips: {clips.Length}; bank: {clips.Count(c => c.name.Contains("_Bank_"))}; embedded: {clips.Count(c => c.name.Contains("_Motion_"))}");
            int missing = 0, empty = 0, moving = 0, staticPoses = 0, invalid = 0, visibleMotion = 0;
            var details = new System.Text.StringBuilder();
            var preview = new PreviewRenderUtility();
            try
            {
                var instance = preview.InstantiatePrefabInScene(root);
                var animator = instance.GetComponent<Animator>();
                if (animator) animator.enabled = false;
                AppendRestGeometry(summary, instance);
                using var playback = new PlaybackAudit(instance);
                foreach (var clip in clips)
                {
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    var missingPaths = bindings.Where(b => b.type == typeof(Transform) &&
                        !string.IsNullOrEmpty(b.path) && !root.transform.Find(b.path)).ToArray();
                    int missingInClip = missingPaths.Length;
                    missing += missingInClip;
                    if (bindings.Length == 0 || clip.length <= 0) empty++;
                    int changed = playback.Sample(clip);
                    if (changed < 0) invalid++;
                    else if (changed > 0) moving++;
                    else staticPoses++;
                    if (playback.MovingRenderers > 0) visibleMotion++;
                    string result = changed < 0 ? "non-finite transform" : $"{changed} moving joints, {playback.MovingRenderers} moving visible meshes (sampled)";
                    details.AppendLine($"{clip.name}: {clip.length:F3}s, {clip.frameRate:F0} fps, {bindings.Length} curves, {missingInClip} missing bindings, {result}");
                    foreach (string missingPath in missingPaths.Select(b => b.path).Distinct().Take(5))
                        details.AppendLine("  Missing: " + missingPath);
                }
            }
            finally { preview.Cleanup(); }
            summary.AppendLine($"Missing transform bindings: {missing}; empty or zero-length clips: {empty}");
            summary.AppendLine($"Playback samples: {moving} moving clips, {staticPoses} unchanged at sampled times, {invalid} invalid transform clips");
            summary.AppendLine($"Visible geometry samples: {visibleMotion} clips move at least one enabled mesh");
            if (report) summary.AppendLine(report.text);
            summary.Append(details);
            if (missing > 0 || empty > 0 || invalid > 0) Debug.LogWarning(summary.ToString(), root);
            else Debug.Log(summary.ToString(), root);
        }

        // Use actual vertices, not the serialized bounds, to diagnose the rest
        // shape. Disabled collision/LOD proxies are reported separately.
        private static void AppendRestGeometry(System.Text.StringBuilder summary, GameObject instance)
        {
            summary.AppendLine("Rest geometry (actual vertices, model-root coordinates):");
            int count = 0;
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (count >= 128) break;
                var skin = renderer as SkinnedMeshRenderer;
                Mesh source = skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!source || !source.isReadable || source.vertexCount == 0) continue;
                Mesh baked = null;
                try
                {
                    Mesh actual = source;
                    if (skin)
                    {
                        baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                        skin.BakeMesh(baked, false);
                        actual = baked;
                    }
                    var matrix = instance.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    var vertices = actual.vertices;
                    var bounds = new Bounds();
                    bool hasBounds = false;
                    int invalid = 0;
                    foreach (Vector3 vertex in vertices)
                    {
                        Vector3 point = matrix.MultiplyPoint3x4(vertex);
                        if (float.IsNaN(point.x) || float.IsInfinity(point.x) ||
                            float.IsNaN(point.y) || float.IsInfinity(point.y) ||
                            float.IsNaN(point.z) || float.IsInfinity(point.z)) invalid++;
                        else if (!hasBounds) { bounds = new Bounds(point, Vector3.zero); hasBounds = true; }
                        else bounds.Encapsulate(point);
                    }
                    summary.AppendLine($"  {renderer.name}: {(skin ? "skinned/BakeMesh" : "rigid")}, enabled={renderer.enabled}, vertices={vertices.Length}, center={bounds.center.ToString("F4")}, size={bounds.size.ToString("F4")}, invalid={invalid}");
                    count++;
                }
                finally { if (baked) UnityEngine.Object.DestroyImmediate(baked); }
            }
        }

        // Extract independent, editable assets; never overwrite an existing file.
        // Copy embedded textures first so the .mat does not depend back on its DAT.
        internal static string MaterialFolder(string modelPath) =>
            Path.GetDirectoryName(modelPath).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(modelPath) + "_Materials";

        private static void EnsureAssetFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            if (File.Exists(folder) || Directory.Exists(folder)) throw new IOException("Folder path is occupied: " + folder);
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(folder))) ||
                !AssetDatabase.IsValidFolder(folder))
                throw new IOException("Could not create folder " + folder);
        }

        private static void RequireNewAssetPath(string path)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) || File.Exists(path) || Directory.Exists(path))
                throw new IOException("A different asset already exists at " + path);
        }

        internal static bool ValidExternalMaterial(string modelPath, Material material)
        {
            if (!material || !AssetDatabase.IsMainAsset(material)) return false;
            string path = AssetDatabase.GetAssetPath(material);
            return Path.GetExtension(path).Equals(".mat", StringComparison.OrdinalIgnoreCase) &&
                !AssetDatabase.GetDependencies(path, false).Contains(modelPath);
        }

        internal static Material ExtractMaterial(string modelPath, Material source, out bool created)
        {
            if (!source || AssetDatabase.GetAssetPath(source) != modelPath)
                throw new InvalidDataException("Select a generated material from this model.");
            string folder = MaterialFolder(modelPath);
            EnsureAssetFolder(folder);
            string materialPath = folder + "/" + source.name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (existing)
            {
                if (!ValidExternalMaterial(modelPath, existing))
                    throw new InvalidDataException("Existing material references the source DAT. Move or edit it before extracting: " + materialPath);
                created = false;
                return existing;
            }
            RequireNewAssetPath(materialPath);
            var copy = new Material(source) { name = source.name };
            try
            {
                foreach (string property in source.GetTexturePropertyNames())
                {
                    var texture = source.GetTexture(property) as Texture2D;
                    if (!texture || AssetDatabase.GetAssetPath(texture) != modelPath) continue;
                    string textures = folder + "/Textures";
                    EnsureAssetFolder(textures);
                    string texturePath = textures + "/" + texture.name + ".asset";
                    Texture2D extracted = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                    if (!extracted)
                    {
                        RequireNewAssetPath(texturePath);
                        extracted = UnityEngine.Object.Instantiate(texture);
                        extracted.name = texture.name;
                        extracted.hideFlags = HideFlags.None;
                        AssetDatabase.CreateAsset(extracted, texturePath);
                    }
                    copy.SetTexture(property, extracted);
                }
                AssetDatabase.CreateAsset(copy, materialPath);
                created = true;
                return copy;
            }
            catch
            {
                if (copy && !AssetDatabase.Contains(copy)) UnityEngine.Object.DestroyImmediate(copy);
                throw;
            }
        }

        [MenuItem(Menu + "Export Selected Clips", false, 30)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Export Selected Clips", false, 50)]
        private static void Export() => ExportClips(SelectedPath);

        internal static void ExportClips(string path)
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().ToArray();
            if (clips.Length == 0) { EditorUtility.DisplayDialog("ZoidsVSIII2Unity", "No animation clips found.", "OK"); return; }
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(parent, Path.GetFileNameWithoutExtension(path) + "_Clips"));
            if (string.IsNullOrEmpty(folder)) throw new IOException("Could not create a clip folder.");
            foreach (var clip in clips)
            {
                var copy = UnityEngine.Object.Instantiate(clip);
                copy.name = clip.name;
                AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + copy.name + ".anim"));
            }
            Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(folder);
            EditorGUIUtility.PingObject(Selection.activeObject);
        }
    }

    // A clone in a preview scene is used so the imported model and active scene are never edited.
    internal sealed class PlaybackAudit : IDisposable
    {
        private struct Pose
        {
            internal Vector3 position, scale;
            internal Quaternion rotation;

            internal Pose(Transform joint)
            {
                position = joint.localPosition;
                scale = joint.localScale;
                rotation = joint.localRotation;
            }

            internal void Apply(Transform joint)
            {
                joint.localPosition = position;
                joint.localRotation = rotation;
                joint.localScale = scale;
            }

            internal bool Valid => Finite(position.x) && Finite(position.y) && Finite(position.z) &&
                Finite(scale.x) && Finite(scale.y) && Finite(scale.z) && Finite(rotation.x) &&
                Finite(rotation.y) && Finite(rotation.z) && Finite(rotation.w);

            internal bool Differs(Pose other) =>
                (position - other.position).sqrMagnitude > 1e-10f ||
                (scale - other.scale).sqrMagnitude > 1e-10f ||
                Quaternion.Angle(rotation, other.rotation) > .01f;
        }

        private readonly GameObject instance;
        private readonly Transform[] joints;
        private readonly Pose[] rest, first;
        private readonly bool[] changed;
        private readonly GeometryProbe[] geometry;
        internal int MovingRenderers { get; private set; }

        internal PlaybackAudit(GameObject instance)
        {
            this.instance = instance;
            joints = instance.GetComponentsInChildren<Transform>(true);
            rest = joints.Select(j => new Pose(j)).ToArray();
            first = new Pose[joints.Length];
            changed = new bool[joints.Length];
            geometry = instance.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff)
                .Select(r => new GeometryProbe(r)).Where(p => p.Valid).ToArray();
        }

        public void Dispose()
        {
            foreach (var probe in geometry) probe.Dispose();
        }

        private sealed class GeometryProbe : IDisposable
        {
            private readonly Renderer renderer;
            private readonly SkinnedMeshRenderer skin;
            private readonly Mesh baked;
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly Vector3[] baseline;
            private readonly int stride;
            internal bool Valid => baseline.Length > 0;
            internal bool Changed { get; private set; }

            internal GeometryProbe(Renderer renderer)
            {
                this.renderer = renderer;
                skin = renderer as SkinnedMeshRenderer;
                Mesh mesh = skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                int count = mesh && mesh.isReadable ? mesh.vertexCount : 0;
                stride = Math.Max(1, (count + 31) / 32);
                baseline = new Vector3[(count + stride - 1) / stride];
                if (count == 0) return;
                if (skin) baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                else mesh.GetVertices(vertices);
            }

            internal void Sample(bool firstSample)
            {
                if (firstSample) Changed = false;
                if (Changed) return;
                if (skin)
                {
                    skin.BakeMesh(baked, false);
                    baked.GetVertices(vertices);
                }
                for (int i = 0; i < baseline.Length && i * stride < vertices.Count; i++)
                {
                    Vector3 point = renderer.transform.TransformPoint(vertices[i * stride]);
                    if (firstSample) baseline[i] = point;
                    else if ((point - baseline[i]).sqrMagnitude > 1e-10f)
                    {
                        Changed = true;
                        break;
                    }
                }
            }

            public void Dispose()
            {
                if (baked) UnityEngine.Object.DestroyImmediate(baked);
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // Five evenly spaced samples detect movement without treating static pose clips as failures.
        internal int Sample(AnimationClip clip)
        {
            Array.Clear(changed, 0, changed.Length);
            MovingRenderers = 0;
            for (int i = 0; i < joints.Length; i++) rest[i].Apply(joints[i]);
            for (int sample = 0; sample <= 4; sample++)
            {
                clip.SampleAnimation(instance, clip.length * sample / 4f);
                for (int i = 0; i < joints.Length; i++)
                {
                    var pose = new Pose(joints[i]);
                    if (!pose.Valid) return -1;
                    if (sample == 0) first[i] = pose;
                    else if (!changed[i]) changed[i] = pose.Differs(first[i]);
                }
                foreach (var probe in geometry) probe.Sample(sample == 0);
            }
            MovingRenderers = geometry.Count(p => p.Changed);
            return changed.Count(value => value);
        }
    }
}
