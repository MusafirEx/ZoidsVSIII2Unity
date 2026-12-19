using System;
using System.IO;
using System.Linq;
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
            string file = EditorUtility.OpenFilePanelWithFilters("Choose a model, pilot script or mission", "",
                new[] { "VS III data", "dat,sc,mg", "All files", "*" });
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
                if (ext == null) throw new InvalidDataException("Select a .dat model, .sc voice script or .mg mission.");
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
                else if (ext == ".zvssc") VoiceScripts.Read(BinaryData.Load(source), SourceOrder.Auto);
                else Mission.Read(BinaryData.Load(source), SourceOrder.GameCube); // size validation, order inferred on import

                if (ext == ".dat")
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
                if (ext == ".dat") ImportDat(path);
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
            int missing = 0, empty = 0;
            foreach (var clip in clips)
            {
                var bindings = AnimationUtility.GetCurveBindings(clip);
                var missingPaths = bindings.Where(b => b.type == typeof(Transform) &&
                    !string.IsNullOrEmpty(b.path) && !root.transform.Find(b.path)).ToArray();
                int missingInClip = missingPaths.Length;
                missing += missingInClip;
                if (bindings.Length == 0 || clip.length <= 0) empty++;
                summary.AppendLine($"{clip.name}: {clip.length:F3}s, {clip.frameRate:F0} fps, {bindings.Length} curves, {missingInClip} missing bindings");
                foreach (string missingPath in missingPaths.Select(b => b.path).Distinct().Take(5))
                    summary.AppendLine("  Missing: " + missingPath);
            }
            summary.AppendLine($"Missing transform bindings: {missing}; empty or zero-length clips: {empty}");
            if (report) summary.AppendLine(report.text);
            if (missing > 0 || empty > 0) Debug.LogWarning(summary.ToString(), root);
            else Debug.Log(summary.ToString(), root);
        }

        [MenuItem(Menu + "Export Selected Clips", false, 30)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Export Selected Clips", false, 50)]
        private static void Export()
        {
            string path = SelectedPath;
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
}
