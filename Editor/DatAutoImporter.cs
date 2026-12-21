using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("MusafirEx.ZoidsVSIII2Unity.Editor.Tests")]

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class DatAutoImporter : AssetPostprocessor
    {
        private const string ScanKey = "MusafirEx.ZoidsVSIII2Unity.DatAutoImporter.ScanV3";
        private static readonly Queue<string> pending = new Queue<string>();
        private static readonly HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);
        private static bool scheduled;
        private static bool initialScan;
        private static bool scanningExisting;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || SessionState.GetBool(ScanKey, false))
                return;

            initialScan = true;
            Schedule();
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            foreach (string path in imported) Enqueue(path);
            foreach (string path in moved) Enqueue(path);
        }

        private static bool IsModelCandidate(string path) =>
            path.StartsWith("Assets/", StringComparison.Ordinal) &&
            string.Equals(Path.GetExtension(path), ".dat", StringComparison.OrdinalIgnoreCase) &&
            !Path.GetFileNameWithoutExtension(path).EndsWith("_b", StringComparison.OrdinalIgnoreCase);

        private static bool IsPrmCandidate(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) &&
            Path.GetExtension(path).Equals(".prm", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "zoid", StringComparison.OrdinalIgnoreCase) ||
                PrmCatalog.TryId(path, out _));

        private static void Enqueue(string path)
        {
            if ((!IsModelCandidate(path) && !IsPrmCandidate(path)) || !queued.Add(path)) return;
            pending.Enqueue(path);
            Schedule();
        }

        private static void Schedule()
        {
            if (scheduled) return;
            scheduled = true;
            EditorApplication.delayCall += ProcessPending;
        }

        private static void ProcessPending()
        {
            scheduled = false;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                Schedule();
                return;
            }

            if (initialScan)
            {
                foreach (string path in AssetDatabase.GetAllAssetPaths()) Enqueue(path);
                initialScan = false;
                scanningExisting = true;
            }

            // Assign only a few models per Editor update to keep large imports responsive.
            for (int i = 0; i < 8 && pending.Count > 0; i++)
            {
                string path = pending.Dequeue();
                queued.Remove(path);
                TryAssign(path);
            }

            if (pending.Count > 0) Schedule();
            else if (scanningExisting)
            {
                SessionState.SetBool(ScanKey, true);
                scanningExisting = false;
            }
        }

        internal static bool TryAssign(string path)
        {
            bool prm = IsPrmCandidate(path);
            if ((!IsModelCandidate(path) && !prm) || !File.Exists(path)) return false;
            var importer = AssetImporter.GetAtPath(path);
            if (importer == null || AssetDatabase.GetImporterOverride(path) != null) return false;

            // Respect dedicated importers installed by other packages.
            Type type = importer.GetType();
            if (type != typeof(AssetImporter) && type.FullName != "UnityEditor.DefaultImporter") return false;

            try
            {
                if (prm)
                {
                    if (!PrmParameters.IsSizeSupported(new FileInfo(path).Length)) return false;
                    string modelPath = Path.ChangeExtension(path, ".dat");
                    if (PrmCatalog.TryId(path, out int id))
                    {
                        if (!PrmCatalog.TryRead(PrmCatalog.CatalogPath(path), id, out _, out string code, out _)) return false;
                        modelPath = PrmCatalog.ModelPath(path, code);
                    }
                    if (string.IsNullOrEmpty(modelPath) || PrmParameters.ModelOrder(modelPath) == SourceOrder.Auto) return false;
                }
                else
                {
                // Check the size field before reading the entire file.
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length < 32 || stream.Length > BinaryData.MaxFileBytes) return false;
                    byte[] header = reader.ReadBytes(32);
                    if (header.Length != 32) return false;
                    var little = new BinaryData(header, true);
                    bool pc = little.I32(24) == 0x4834365a;
                    var data = pc ? little : new BinaryData(header, false);
                    if (data.I32(0) != stream.Length) return false;
                }

                var archive = new HsdArchive(BinaryData.Load(path));
                if (!archive.Models.Exists(model => model.Root >= 0)) return false;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }

            // The override is persisted in the asset metadata. Do this outside the import callback.
            try
            {
                // SetImporterOverride already reimports the asset.
                AssetDatabase.SetImporterOverride<ZoidsImporter>(path);
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                Debug.LogWarning("ZoidsVSIII2Unity: Could not assign importer to " + path + ". " + ex.Message);
                return false;
            }
        }
    }
}
