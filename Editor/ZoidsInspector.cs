using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    [CustomEditor(typeof(ZoidsImporter))]
    internal sealed class ZoidsInspector : ScriptedImporterEditor
    {
        private TextAsset current;
        private VoiceScripts voice;
        private Mission mission;
        private int script;
        private bool details;

        private void Field(string name) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name));

        public override void OnInspectorGUI()
        {
            var importer = (ZoidsImporter)target;
            string path = importer.assetPath, ext = Path.GetExtension(path).ToLowerInvariant();
            serializedObject.Update();
            bool isModel = ZoidsImporter.IsModelPath(path);
            if (isModel)
            {
                Field("scale");
                Field("mirrorX");
                Field("resolveRestPose");
                Field("importGeometry");
                if (serializedObject.FindProperty("importGeometry").boolValue)
                {
                    Field("flipV");
                    Field("reverseWinding");
                    Field("importTextures");
                    Field("shaderOverride");
                }
                Field("importAnimations");
                if (serializedObject.FindProperty("importAnimations").boolValue)
                {
                    Field("framesPerSecond");
                    Field("pairAnimationBank");
                    Field("bakeJointReferences");
                }
                if (serializedObject.FindProperty("resolveRestPose").boolValue ||
                    (serializedObject.FindProperty("importAnimations").boolValue && serializedObject.FindProperty("bakeJointReferences").boolValue))
                {
                    Field("bakeIKChains");
                    Field("bakeExpressions");
                }
            }
            else Field("sourceOrder");
            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
            if (!target) return;
            var data = AssetDatabase.LoadAllAssetsAtPath(path).OfType<TextAsset>().FirstOrDefault();
            if (!data) return;
            if (current != data)
            {
                current = data;
                script = 0;
                voice = ext == ".zvssc" || ext == ".sc" ? JsonUtility.FromJson<VoiceScripts>(data.text) : null;
                mission = ext == ".zvsmg" || ext == ".mg" ? JsonUtility.FromJson<Mission>(data.text) : null;
            }
            EditorGUILayout.Space();
            if (voice != null) Voice();
            else if (mission != null) MissionView();
            else
            {
                if (GUILayout.Button("Preview Model and Animations")) ZoidsPreview.Open(path);
                if (isModel && GUILayout.Button("Audit Model and Animation Bindings")) ImportMenu.Audit(path);
                EditorGUILayout.HelpBox(data.text, MessageType.None);
            }
            if (GUILayout.Button(isModel ? "Copy Import Report" : "Copy JSON"))
                EditorGUIUtility.systemCopyBuffer = data.text;
        }

        private void Voice()
        {
            int count = voice.scriptOffsets?.Length ?? 0;
            EditorGUILayout.LabelField(voice.layout + "  •  " + count + " script slots", EditorStyles.boldLabel);
            if (count == 0)
            {
                EditorGUILayout.HelpBox("No script slots in this asset.", MessageType.Info);
                return;
            }

            int last = count - 1;
            script = Mathf.Clamp(script, 0, last);
            if (last > 0)
                script = Mathf.Clamp(EditorGUILayout.IntSlider("Script ID", script, 0, last), 0, last);
            else
                EditorGUILayout.LabelField("Script ID", "0");

            int offset = voice.scriptOffsets[script];
            if (offset == 0) { EditorGUILayout.LabelField("Empty script slot"); return; }
            long relative = offset - 4L - 4L * count;
            if (relative < 0 || relative % 8 != 0 || voice.rules == null || relative / 8 >= voice.rules.Length)
            {
                EditorGUILayout.HelpBox($"Invalid rule offset for script {script}: {offset}", MessageType.Warning);
                return;
            }
            int start = (int)(relative / 8);
            for (int i = start; i < voice.rules.Length && i < start + 20; i++)
            {
                var rule = voice.rules[i];
                if (rule.kind == 0) break;
                if (rule.choices == null || rule.choices.Length == 0)
                {
                    EditorGUILayout.HelpBox($"No choices for rule at 0x{rule.offset:X}", MessageType.Warning);
                    continue;
                }
                string choice = (rule.flags & 1) == 0 ? rule.choices[0].ToString()
                    : "random [" + string.Join(", ", rule.choices) + "]";
                EditorGUILayout.LabelField($"0x{rule.offset:X}   {rule.condition} ({rule.kind}) = {rule.value}   →   {choice}",
                    EditorStyles.wordWrappedLabel);
            }
        }

        private void MissionView()
        {
            EditorGUILayout.LabelField($"{mission.layout}  •  Stage {mission.stage}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"End kind {mission.endKind}   Condition {mission.endCondition}   Target {mission.target}");
            EditorGUILayout.LabelField($"Health {mission.health}   Kills {mission.kills}   Time {mission.time}");
            details = EditorGUILayout.Foldout(details, "Unit positions and waves", true);
            if (!details) return;
            foreach (var unit in mission.units)
                if (unit.kind != 0)
                    EditorGUILayout.LabelField($"#{unit.slot}   Kind {unit.kind}   Model {unit.species}   X {unit.x}   Z {unit.z}   Enabled {unit.enabled}",
                        EditorStyles.wordWrappedLabel);
            foreach (var wave in mission.waves)
                if (wave.active)
                    EditorGUILayout.LabelField($"Wave {wave.slot}   Model {wave.species} × {wave.count}   Frames {wave.frames}",
                        EditorStyles.wordWrappedLabel);
        }
    }
}
