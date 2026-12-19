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
                case ".dat": return ".zvsdat";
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
                if (ext == ".zvsdat")
                {
                    if (stem.EndsWith("_b", StringComparison.OrdinalIgnoreCase))
                    {
                        string main = Sibling(source, stem.Substring(0, stem.Length - 2));
                        if (main != null) { source = main; stem = Path.GetFileNameWithoutExtension(main); }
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

                if (!AssetDatabase.IsValidFolder(Folder))
                    AssetDatabase.CreateFolder("Assets", "ZoidsVSIII");
                if (!AssetDatabase.IsValidFolder(Folder)) throw new IOException("Could not create " + Folder);
                string path = Folder + "/" + stem + ext;
                for (int i = 1; File.Exists(path) || (ext == ".zvsdat" && File.Exists(Path.ChangeExtension(path, ".zvsbank"))); i++)
                    path = Folder + "/" + stem + "_" + i + ext;
                string paired = Path.ChangeExtension(path, ".zvsbank");
                if (bank != null)
                {
                    File.Copy(bank, paired, false);
                    AssetDatabase.ImportAsset(paired, ImportAssetOptions.ForceSynchronousImport);
                }
                File.Copy(source, path, false);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
                EditorGUIUtility.PingObject(Selection.activeObject);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                EditorUtility.DisplayDialog("ZoidsVSIII2Unity", ex.Message, "OK");
            }
        }

        internal static string SelectedPath => AssetDatabase.GetAssetPath(Selection.activeObject);

        [MenuItem(Menu + "Export Selected Clips", true)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Export Selected Clips", true)]
        internal static bool IsModel() =>
            string.Equals(Path.GetExtension(SelectedPath), ".zvsdat", StringComparison.OrdinalIgnoreCase);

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
