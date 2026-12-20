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
        internal int ReferenceBakeSkipped { get; private set; }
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

        private static int JointKind(Joint j) => (j.Flags >> 21) & 3;

        private static bool IsLink(JointReference r) =>
            r.Active && r.Type == 0x10000000 && r.Target >= 0;

        private static bool HasLink(Joint j, int subtype)
        {
            foreach (var r in j.References)
                if (IsLink(r) && r.Subtype == subtype) return true;
            return false;
        }

        private static bool Driven(Joint j)
        {
            if ((j.Flags & 0x800000) != 0) return false;
            if (JointKind(j) != 0) return false; // IK chains need their own solver, not direct copying.
            return HasLink(j, 1) || HasLink(j, 2) || HasLink(j, 4);
        }

        // Evaluate ordinary cross-branch position, direction/up and orientation links.
        // Use parent-relative Unity transforms after solving reference dependencies.
        // A cyclic dependency is ignored instead of recursing indefinitely.
        private sealed class ReferencePose
        {
            private readonly Model model;
            private readonly Transform[] bones;
            private readonly bool mirror;
            private readonly byte[] state;
            internal ReferencePose(Model model, Transform[] bones, bool mirror)
            {
                this.model = model; this.bones = bones; this.mirror = mirror;
                state = new byte[bones.Length];
            }

            private bool Resolve(int i, int depth = 0)
            {
                if (state[i] == 2) return true;
                if (state[i] == 1 || state[i] == 3 || depth > 256) return false;
                state[i] = 1;
                var joint = model.Joints[i];
                if (joint.Parent >= 0 && !Resolve(joint.Parent, depth + 1)) { state[i] = 3; return false; }
                if (Driven(joint))
                {
                    foreach (var r in joint.References)
                        if (IsLink(r) && r.Subtype >= 1 && r.Subtype <= 4 && !Resolve(r.Target, depth + 1))
                        { state[i] = 3; return false; }
                    var bone = bones[i];
                    if (Average(joint, 1, out Vector3 position)) bone.position = position;
                    if (Average(joint, 2, out Vector3 target))
                    {
                        Vector3 direction = target - bone.position;
                        if (mirror) direction = -direction;
                        Vector3 up = Average(joint, 3, out Vector3 upTarget) ?
                            upTarget - bone.position : Vector3.up;
                        Vector3 side = Vector3.Cross(direction, up);
                        if (side.sqrMagnitude > 1e-12f && direction.sqrMagnitude > 1e-12f)
                            bone.rotation = Quaternion.LookRotation(side, Vector3.Cross(side, direction));
                    }
                    foreach (var r in joint.References)
                        if (IsLink(r) && r.Subtype == 4) { bone.rotation = bones[r.Target].rotation; break; }
                }
                state[i] = 2;
                return true;
            }

            private bool Average(Joint joint, int subtype, out Vector3 result)
            {
                result = Vector3.zero;
                int count = 0;
                foreach (var r in joint.References)
                    if (IsLink(r) && r.Subtype == subtype)
                    { result += bones[r.Target].position; count++; }
                if (count == 0) return false;
                result /= count;
                return true;
            }

            internal void Solve()
            {
                System.Array.Clear(state, 0, state.Length);
                for (int i = 0; i < bones.Length; i++) Resolve(i);
            }
        }

        private void BakeReferences(Transform root, Transform[] bones, Model model, Motion motion,
            int last, List<EditorCurveBinding> bindings, List<AnimationCurve> curves)
        {
            var driven = new List<int>();
            for (int i = 0; i < bones.Length; i++) if (Driven(model.Joints[i])) driven.Add(i);
            if (driven.Count == 0 || !settings.bakeJointReferences) return;
            long cost = (long)(last + 1) * (bones.Length + driven.Count * 7L);
            if (cost > samplesLeft) { ReferenceBakeSkipped++; return; }

            var keys = new Keyframe[driven.Count][][];
            var previous = new Quaternion[driven.Count];
            var savedPosition = new Vector3[bones.Length];
            var savedRotation = new Quaternion[bones.Length];
            var savedScale = new Vector3[bones.Length];
            for (int j = 0; j < bones.Length; j++)
            {
                savedPosition[j] = bones[j].localPosition;
                savedRotation[j] = bones[j].localRotation;
                savedScale[j] = bones[j].localScale;
            }
            for (int k = 0; k < driven.Count; k++)
            {
                keys[k] = new Keyframe[7][];
                for (int c = 0; c < 7; c++) keys[k][c] = new Keyframe[last + 1];
            }
            var pose = new ReferencePose(model, bones, settings.mirrorX);
            try
            {
                for (int i = 0; i <= last; i++)
                {
                    float f = Mathf.Min(i, motion.End), t = f / settings.framesPerSecond;
                    for (int j = 0; j < bones.Length; j++)
                    {
                        var rest = model.Joints[j];
                        if (motion.Tracks.TryGetValue(j, out Track[] tracks))
                        {
                            bones[j].localPosition = Position(Read(tracks, 5, f, rest.Position));
                            bones[j].localRotation = Rotation(Read(tracks, 1, f, rest.Rotation));
                            Vec s = Read(tracks, 8, f, rest.Scale);
                            bones[j].localScale = new Vector3(s.X, s.Y, s.Z);
                        }
                        else
                        {
                            bones[j].localPosition = savedPosition[j];
                            bones[j].localRotation = savedRotation[j];
                            bones[j].localScale = savedScale[j];
                        }
                    }
                    pose.Solve();
                    for (int k = 0; k < driven.Count; k++)
                    {
                        var bone = bones[driven[k]];
                        Vector3 p = bone.localPosition;
                        Quaternion q = bone.localRotation;
                        if (i > 0 && Quaternion.Dot(previous[k], q) < 0)
                            q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        previous[k] = q;
                        for (int c = 0; c < 3; c++) keys[k][c][i] = new Keyframe(t, p[c]);
                        for (int c = 0; c < 4; c++) keys[k][c + 3][i] = new Keyframe(t, q[c]);
                    }
                }
            }
            finally
            {
                for (int j = 0; j < bones.Length; j++)
                {
                    bones[j].localPosition = savedPosition[j];
                    bones[j].localRotation = savedRotation[j];
                    bones[j].localScale = savedScale[j];
                }
            }
            for (int k = 0; k < driven.Count; k++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[driven[k]], root);
                for (int c = 0; c < 7; c++)
                {
                    string property = c < 3 ? "m_LocalPosition." + "xyz"[c] : "m_LocalRotation." + "xyzw"[c - 3];
                    var binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), property);
                    var values = keys[k][c];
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
                    int existing = bindings.IndexOf(binding);
                    if (existing >= 0) curves[existing] = new AnimationCurve(values);
                    else { bindings.Add(binding); curves.Add(new AnimationCurve(values)); }
                }
            }
            samplesLeft -= cost;
        }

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
            // Keep raw curves for unhandled joint types. The extra bake replaces only
            // position and rotation on explicitly linked ordinary joints.
            samplesLeft -= cost;
            BakeReferences(root, bones, model, motion, last, bindings, curves);
            var clip = new AnimationClip { name = id, frameRate = settings.framesPerSecond };
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            clip.EnsureQuaternionContinuity();
            var options = AnimationUtility.GetAnimationClipSettings(clip);
            options.loopTime = motion.Loop;
            AnimationUtility.SetAnimationClipSettings(clip, options);
            return clip;
        }
    }
}
