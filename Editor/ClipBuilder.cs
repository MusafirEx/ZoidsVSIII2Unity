using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    // Sample the three HSD Euler channels together, then mirror the resulting basis.
    // Unity Quaternion.Euler uses a different order than HSD's Rz * Ry * Rx.
    internal sealed class ClipBuilder
    {
        private readonly ZoidsImporter settings;
        private long samplesLeft;
        internal ClipBuilder(ZoidsImporter settings, long sampleBudget = 8000000)
        {
            this.settings = settings;
            samplesLeft = sampleBudget;
        }

        internal Vector3 Position(Vec v) => new Vector3(settings.mirrorX ? -v.X : v.X, v.Y, v.Z) * settings.scale;

        internal Quaternion Rotation(Vec v)
        {
            float yz = settings.mirrorX ? -Mathf.Rad2Deg : Mathf.Rad2Deg;
            return Quaternion.AngleAxis(v.Z * yz, Vector3.forward)
                 * Quaternion.AngleAxis(v.Y * yz, Vector3.up)
                 * Quaternion.AngleAxis(v.X * Mathf.Rad2Deg, Vector3.right);
        }

        private static Vec Read(Track[] tracks, int first, float frame, Vec rest)
        {
            return new Vec(tracks[first]?.Sample(frame, rest.X) ?? rest.X,
                tracks[first + 1]?.Sample(frame, rest.Y) ?? rest.Y,
                tracks[first + 2]?.Sample(frame, rest.Z) ?? rest.Z);
        }

        private static bool Any(Track[] tracks, int start) =>
            tracks[start] != null || tracks[start + 1] != null || tracks[start + 2] != null;

        internal AnimationClip Build(string id, Transform root, Transform[] bones, Model model, Motion motion)
        {
            int last = Mathf.CeilToInt(motion.End);
            long cost = 0;
            foreach (var tracks in motion.Tracks.Values)
                cost += (long)(last + 1) * ((Any(tracks, 1) ? 4 : 0) + (Any(tracks, 5) ? 3 : 0) + (Any(tracks, 8) ? 3 : 0));
            if (cost > samplesLeft) throw new InvalidDataException("Animation sampling budget reached.");
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (var entry in motion.Tracks)
            {
                var rest = model.Joints[entry.Key];
                Track[] tracks = entry.Value;
                string path = AnimationUtility.CalculateTransformPath(bones[entry.Key], root);
                foreach (int first in new[] { 1, 5, 8 })
                {
                    if (!Any(tracks, first)) continue;
                    int size = first == 1 ? 4 : 3;
                    string property = first == 1 ? "m_LocalRotation." : first == 5 ? "m_LocalPosition." : "m_LocalScale.";
                    var keys = new Keyframe[size][];
                    for (int c = 0; c < size; c++) keys[c] = new Keyframe[last + 1];
                    Quaternion previous = Quaternion.identity;
                    for (int i = 0; i <= last; i++)
                    {
                        float f = Mathf.Min(i, motion.End), t = f / settings.framesPerSecond;
                        if (first == 1)
                        {
                            Quaternion q = Rotation(Read(tracks, 1, f, rest.Rotation));
                            if (i > 0 && Quaternion.Dot(previous, q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                            for (int c = 0; c < size; c++) keys[c][i] = new Keyframe(t, q[c]);
                            previous = q;
                        }
                        else
                        {
                            Vec raw = Read(tracks, first, f, first == 5 ? rest.Position : rest.Scale);
                            Vector3 v = first == 5 ? Position(raw) : new Vector3(raw.X, raw.Y, raw.Z);
                            for (int c = 0; c < size; c++) keys[c][i] = new Keyframe(t, v[c]);
                        }
                    }
                    for (int c = 0; c < size; c++)
                    {
                        var values = keys[c];
                        bool constant = true;
                        for (int i = 1; i <= last; i++)
                        {
                            float delta = values[i].value - values[i - 1].value;
                            if (delta != 0) constant = false;
                            float slope = delta / (values[i].time - values[i - 1].time);
                            values[i - 1].outTangent = slope;
                            values[i].inTangent = slope;
                        }
                        if (constant && last > 1) values = new[] { values[0], values[last] };
                        bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), property + "xyzw"[c]));
                        curves.Add(new AnimationCurve(values));
                    }
                }
            }
            var clip = new AnimationClip { name = id, frameRate = settings.framesPerSecond };
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            clip.EnsureQuaternionContinuity();
            var options = AnimationUtility.GetAnimationClipSettings(clip);
            options.loopTime = motion.Loop;
            AnimationUtility.SetAnimationClipSettings(clip, options);
            samplesLeft -= cost;
            return clip;
        }
    }
}
