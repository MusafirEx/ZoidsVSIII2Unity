using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    [ScriptedImporter(1, "p_a")]
    public sealed class SliderImporter : ScriptedImporter
    {
        public SourceOrder sourceOrder;

        internal static string FindModel(string path)
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.Equals(Path.GetFileName(folder), "mdp", StringComparison.OrdinalIgnoreCase)) return null;
            return Path.Combine(Path.GetDirectoryName(folder), Path.GetFileNameWithoutExtension(path) + ".dat").Replace('\\', '/');
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            try
            {
                if (new FileInfo(ctx.assetPath).Length > 65536) throw new InvalidDataException("Slider data exceeds 64 KiB.");
                string modelPath = FindModel(ctx.assetPath);
                var order = sourceOrder;
                string evidence = order == SourceOrder.Auto ? "No verified model header; select Source Order." : "Explicit " + order;
                if (!string.IsNullOrEmpty(modelPath))
                {
                    ctx.DependsOnSourceAsset(modelPath);
                    if (order == SourceOrder.Auto)
                    {
                        order = PrmParameters.ModelOrder(modelPath);
                        if (order != SourceOrder.Auto) evidence = "Inferred " + order + " from " + modelPath;
                    }
                }
                var data = SliderRecords.Read(BinaryData.Load(ctx.assetPath), order, evidence, modelPath);
                var asset = new TextAsset(JsonUtility.ToJson(data, true)) { name = Path.GetFileNameWithoutExtension(ctx.assetPath) };
                ctx.AddObjectToAsset("records", asset);
                ctx.SetMainObject(asset);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            { ctx.LogImportError("Zoids slider data: " + ex.Message); }
        }
    }

    [CustomEditor(typeof(SliderImporter))]
    internal sealed class SliderInspector : ScriptedImporterEditor
    {
        private int page;
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("sourceOrder"));
            serializedObject.ApplyModifiedProperties();
            var importer = (SliderImporter)target;
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(importer.assetPath);
            if (asset)
            {
                var r = JsonUtility.FromJson<SliderRecords>(asset.text);
                EditorGUILayout.LabelField(r.layout, EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Size", $"{r.byteLength} bytes (0x{r.byteLength:X})");
                EditorGUILayout.HelpBox(r.orderEvidence, r.decoded ? MessageType.Info : MessageType.Warning);
                if (!string.IsNullOrEmpty(r.modelPath))
                {
                    EditorGUI.BeginDisabledGroup(true);
                    EditorGUILayout.ObjectField("Model", AssetDatabase.LoadMainAssetAtPath(r.modelPath), typeof(UnityEngine.Object), false);
                    EditorGUI.EndDisabledGroup();
                }
                if (r.decoded)
                {
                    EditorGUILayout.LabelField("Joint sliders", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Shared slider range", r.sliders[0].range.ToString());
                    foreach (var slider in r.sliders)
                        if (slider.joint != 0)
                            EditorGUILayout.LabelField($"Slider {slider.index:D2} / spik {slider.joint}", $"{slider.channel}: {slider.min} to {slider.max}");
                    EditorGUILayout.LabelField("Front base rate / limit", $"{r.frontBaseRate} / {r.frontBaseLimit}");
                    EditorGUILayout.LabelField("Rear base rate / limit", $"{r.rearBaseRate} / {r.rearBaseLimit}");
                    EditorGUILayout.LabelField("Motion mappings", EditorStyles.boldLabel);
                    page = EditorGUILayout.IntSlider("Page", page, 0, 9);
                    for (int i = page * 20; i < page * 20 + 20; i++)
                        EditorGUILayout.LabelField($"Motion {i:D3}", $"Index {r.motionIndices[i]} / 0x{r.motionFlags[i]:X2} / 0x{r.secondaryFlags[i]:X2}");
                }
                if (GUILayout.Button("Audit P_A"))
                {
                    var log = new StringBuilder($"Zoids P_A audit: {importer.assetPath}\n{r.layout}; {r.byteLength} bytes; {r.orderEvidence}\n");
                    if (r.decoded)
                    {
                        log.AppendLine($"Front base rate/limit {r.frontBaseRate}/{r.frontBaseLimit}; rear {r.rearBaseRate}/{r.rearBaseLimit}");
                        foreach (var s in r.sliders)
                            log.AppendLine($"Slider {s.index:D2}: range={s.range}; spik={s.joint}; type={s.type} ({s.channel}); min={s.min}; max={s.max}; extra={s.extraHex}");
                        for (int i = 0; i < 200; i++)
                            log.AppendLine($"Motion {i:D3}: {r.motionIndices[i]}, flags={r.motionFlags[i]:X2}/{r.secondaryFlags[i]:X2}");
                    }
                    log.AppendLine("Source hex: " + r.rawHex);
                    Debug.Log(log.ToString(), asset);
                }
                if (GUILayout.Button("Copy JSON")) EditorGUIUtility.systemCopyBuffer = asset.text;
            }
            ApplyRevertGUI();
        }
    }
}
