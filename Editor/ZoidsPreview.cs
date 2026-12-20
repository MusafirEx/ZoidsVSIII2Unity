using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class ZoidsPreview : EditorWindow
    {
        [SerializeField] private string path;
        private PreviewRenderUtility preview;
        private GameObject instance;
        private AnimationClip[] clips;
        private string[] titles;
        private int selected;
        private float time, zoom = 1, yaw = 145, pitch = 16;
        private bool playing;
        private double last;
        private Vector3 center;
        private float radius;

        [MenuItem(ImportMenu.Menu + "Preview Selected Model", true)]
        private static bool CanOpen() => ImportMenu.IsModel();

        [MenuItem(ImportMenu.Menu + "Preview Selected Model", false, 20)]
        private static void Preview() => Open(ImportMenu.SelectedPath);

        internal static void Open(string source)
        {
            var window = GetWindow<ZoidsPreview>("VS III Preview");
            window.minSize = new Vector2(390, 300);
            window.path = source;
            window.Load();
            window.Show();
        }

        private void OnDisable()
        {
            playing = false;
            preview?.Cleanup();
            preview = null;
            instance = null;
        }

        private void OnProjectChange() { OnDisable(); Repaint(); }

        private void Load()
        {
            OnDisable();
            if (string.IsNullOrEmpty(path)) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) return;
            clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().OrderBy(c => c.name).ToArray();
            titles = new[] { "Rest pose" }.Concat(clips.Select(c => c.name)).ToArray();
            selected = 0;
            time = 0;
            zoom = 1;
            preview = new PreviewRenderUtility();
            preview.cameraFieldOfView = 32;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(.045f, .077f, .13f, 1);
            preview.ambientColor = new Color(.42f, .46f, .53f);
            preview.lights[0].intensity = 1.3f;
            preview.lights[0].transform.rotation = Quaternion.Euler(35, 45, 0);
            preview.lights[1].intensity = .8f;
            preview.lights[1].transform.rotation = Quaternion.Euler(340, 220, 0);
            ResetPose(prefab);
            Frame();
        }

        private void ResetPose(GameObject prefab)
        {
            if (instance) DestroyImmediate(instance);
            instance = preview.InstantiatePrefabInScene(prefab);
            var animator = instance.GetComponent<Animator>();
            if (animator) animator.enabled = false;
            playing = false;
            time = 0;
        }

        private void Frame()
        {
            Bounds bounds = default;
            bool first = true;
            foreach (var r in instance.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (first) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                first = false;
            }
            center = bounds.center;
            radius = first ? 1 : Mathf.Max(.0001f, bounds.extents.magnitude);
            zoom = 1;
        }

        private void Update()
        {
            if (!playing || !instance || selected == 0) return;
            var clip = clips[selected - 1];
            if (!clip || clip.length <= 0) { playing = false; return; }
            double now = EditorApplication.timeSinceStartup;
            time += (float)(now - last);
            last = now;
            if (time >= clip.length)
            {
                if (clip.isLooping) time %= clip.length;
                else { time = clip.length; playing = false; }
            }
            Repaint();
        }

        private void OnGUI()
        {
            if (preview == null) Load();
            if (!instance) { EditorGUILayout.HelpBox("Select an imported .dat or .zvsdat model.", MessageType.Info); return; }
            int index = EditorGUILayout.Popup("Motion", selected, titles);
            if (index != selected)
            {
                selected = index;
                ResetPose(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(selected == 0))
                {
                    if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(60)))
                    {
                        if (time >= clips[selected - 1].length) time = 0;
                        playing = !playing;
                        last = EditorApplication.timeSinceStartup;
                    }
                    if (GUILayout.Button("Stop", GUILayout.Width(50))) { playing = false; time = 0; }
                    float duration = selected == 0 ? 1 : clips[selected - 1].length;
                    time = EditorGUILayout.Slider(time, 0, duration);
                }
                if (GUILayout.Button("Frame", GUILayout.Width(55))) Frame();
            }
            if (selected > 0)
            {
                var clip = clips[selected - 1];
                float rate = clip.frameRate > 0 ? clip.frameRate : 60;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Previous frame", GUILayout.Width(110)))
                    {
                        playing = false;
                        time = Mathf.Max(0, (Mathf.Ceil(time * rate - .0001f) - 1) / rate);
                    }
                    int frame = Mathf.RoundToInt(time * rate);
                    int maxFrame = Mathf.CeilToInt(clip.length * rate);
                    int next = EditorGUILayout.IntField($"Frame / {maxFrame}", frame);
                    if (next != frame)
                    {
                        playing = false;
                        time = Mathf.Clamp(next, 0, maxFrame) / rate;
                        time = Mathf.Min(time, clip.length);
                    }
                    if (GUILayout.Button("Next frame", GUILayout.Width(90)))
                    {
                        playing = false;
                        time = Mathf.Min(clip.length, (Mathf.Floor(time * rate + .0001f) + 1) / rate);
                    }
                }
            }
            EditorGUILayout.LabelField("Drag to orbit   •   Scroll to zoom   •   Time in seconds", EditorStyles.miniLabel);
            Rect rect = GUILayoutUtility.GetRect(1, 10000, 1, 10000, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
            Event e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.ScrollWheel)
                {
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(e.delta.y * .065f), .08f, 12f);
                    e.Use(); Repaint();
                }
                else if (e.type == EventType.MouseDrag && e.button == 0)
                {
                    yaw += e.delta.x * .6f;
                    pitch = Mathf.Clamp(pitch + e.delta.y * .6f, -89, 89);
                    e.Use(); Repaint();
                }
            }
            if (e.type != EventType.Repaint || rect.width < 2 || rect.height < 2) return;
            if (selected > 0) clips[selected - 1].SampleAnimation(instance, time);
            var camera = preview.camera;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            float distance = radius * 4 * zoom * Mathf.Max(1, rect.height / rect.width);
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
            camera.nearClipPlane = Mathf.Max(.00001f, radius * .005f);
            camera.farClipPlane = distance + radius * 40;
            preview.BeginPreview(rect, GUIStyle.none);
            preview.Render(true);
            GUI.DrawTexture(rect, preview.EndPreview(), ScaleMode.StretchToFill, false);
        }
    }
}
