using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class TxtPreview : EditorWindow
    {
        [SerializeField] private string path;
        [SerializeField] private TxtEncoding encoding;
        private byte[] bytes;
        private string decoded, display, status;
        private Vector2 scroll;

        [MenuItem(ImportMenu.Menu + "Decode Selected TXT", true)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Decode Selected TXT", true)]
        private static bool Valid() => string.Equals(Path.GetExtension(AssetDatabase.GetAssetPath(Selection.activeObject)), ".txt", StringComparison.OrdinalIgnoreCase);

        [MenuItem(ImportMenu.Menu + "Decode Selected TXT", false, 61)]
        [MenuItem("Assets/ZoidsVSIII2Unity/Decode Selected TXT", false, 61)]
        private static void Open()
        {
            var window = GetWindow<TxtPreview>("TXT Decoder");
            window.path = AssetDatabase.GetAssetPath(Selection.activeObject);
            window.encoding = TxtEncoding.Auto;
            window.Load();
            window.Show();
            window.Audit();
        }

        private void Load()
        {
            try
            {
                if (new FileInfo(path).Length > TextRecords.MaxBytes) throw new InvalidDataException("TXT exceeds the 1 MiB inspection limit.");
                bytes = File.ReadAllBytes(path);
                Decode();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                bytes = null;
                decoded = display = "";
                status = ex.Message;
            }
        }

        private void Decode()
        {
            decoded = TextRecords.Decode(bytes, encoding, out status);
            display = TextRecords.Display(decoded);
        }

        private void Audit()
        {
            if (bytes == null) { Debug.LogWarning("Zoids TXT audit: " + path + "\n" + status); return; }
            int prefix = Math.Min(bytes.Length, 256);
            string sample = display.Substring(0, Math.Min(display.Length, 4000));
            Debug.Log($"Zoids TXT audit: {path}\n{status}; {bytes.Length} bytes; {decoded.Length} characters\nHex prefix: {BitConverter.ToString(bytes, 0, prefix)}\nDecoded preview:\n{sample}" +
                (sample.Length < display.Length ? "\n[preview truncated; full content in TXT Decoder]" : ""));
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(path)) return;
            if (bytes == null && status == null) Load();
            EditorGUILayout.LabelField(path, EditorStyles.wordWrappedLabel);
            var next = (TxtEncoding)EditorGUILayout.EnumPopup("Encoding", encoding);
            if (next != encoding) { encoding = next; if (bytes != null) Decode(); }
            EditorGUILayout.HelpBox(status ?? "", MessageType.Info);
            if (bytes == null) return;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy displayed text")) EditorGUIUtility.systemCopyBuffer = display;
            if (GUILayout.Button("Audit TXT")) Audit();
            if (GUILayout.Button("Copy source hex")) EditorGUIUtility.systemCopyBuffer = BitConverter.ToString(bytes).Replace("-", "");
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.TextArea(display ?? "", GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }
    }
}
