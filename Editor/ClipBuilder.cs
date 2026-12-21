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
        internal long IKFrameAttempts { get; private set; }
        internal long IKFrameSolved { get; private set; }
        internal long ExpressionAttempts { get; private set; }
        internal long ExpressionSolved { get; private set; }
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

        internal static bool SupportedIKLimit(Joint j, JointReference r) =>
            JointKind(j) == 2 && r.Active && r.Type == 0x20000000 &&
            (r.Subtype == 5 || r.Subtype == 6) && !float.IsNaN(r.Limit) && !float.IsInfinity(r.Limit);

        internal static bool SupportedRotationLimit(Joint j, JointReference r) =>
            JointKind(j) == 0 && (j.Flags & 0x800000) == 0 && r.Active && r.Type == 0x20000000 &&
            r.Subtype >= 1 && r.Subtype <= 6 && !float.IsNaN(r.Limit) && !float.IsInfinity(r.Limit);

        private static bool HasLink(Joint j, int subtype)
        {
            foreach (var r in j.References)
                if (IsLink(r) && r.Subtype == subtype) return true;
            return false;
        }

        internal static bool SupportedExpression(JointReference r) =>
            r.Active && r.Type == 0x30000000 && r.Code != null &&
            ((r.Subtype >= 1 && r.Subtype <= 3) || (r.Subtype >= 5 && r.Subtype <= 10));

        private static bool ExpressionDriven(Joint j)
        {
            if (JointKind(j) != 0 || (j.Flags & 0x800000) != 0) return false;
            foreach (var r in j.References) if (SupportedExpression(r)) return true;
            return false;
        }

        private static bool Driven(Joint j)
        {
            if ((j.Flags & 0x800000) != 0) return false;
            if (JointKind(j) != 0) return false; // IK chains need their own solver, not direct copying.
            foreach (var r in j.References) if (SupportedRotationLimit(j, r)) return true;
            return HasLink(j, 1) || HasLink(j, 2) || HasLink(j, 4);
        }

        private sealed class IKChain
        {
            internal int First, Second = -1, End;
            internal JointReference FirstHint, SecondHint;
        }

        private static JointReference Hint(Joint j)
        {
            foreach (var r in j.References)
                if (r.Active && r.Type == 0x40000000 && r.Length > 0) return r;
            return null;
        }

        private static int ChildOfKind(Model model, int index, int kind)
        {
            foreach (int child in model.Joints[index].Children)
                if (JointKind(model.Joints[child]) == kind &&
                    (model.Joints[child].Flags & 0x800000) == 0) return child;
            return -1;
        }

        private static List<IKChain> Chains(Model model)
        {
            var result = new List<IKChain>();
            for (int i = 0; i < model.Joints.Count; i++)
            {
                var first = model.Joints[i];
                if (JointKind(first) != 1 || first.Parent < 0 ||
                    (first.Flags & 0x800000) != 0) continue;
                var h1 = Hint(first);
                if (h1 == null) continue;
                int second = ChildOfKind(model, i, 2);
                var h2 = second < 0 ? null : Hint(model.Joints[second]);
                if (second >= 0 && h2 == null) continue;
                int end = ChildOfKind(model, second < 0 ? i : second, 3);
                if (end < 0 || !HasLink(model.Joints[end], 1)) continue;
                result.Add(new IKChain { First = i, Second = second, End = end,
                    FirstHint = h1, SecondHint = h2 });
            }
            return result;
        }

        internal static int CountIKChains(Model model, out int coveredJoints)
        {
            var chains = Chains(model);
            coveredJoints = 0;
            foreach (var c in chains) coveredJoints += c.Second < 0 ? 2 : 3;
            return chains.Count;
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
            // HSD stores local Euler channels separately from its evaluated matrix.
            // Preserve the descriptor/animation values for per-channel expressions.
            private readonly Vector3[] sourceRotations;
            private readonly float scale;
            private readonly bool expressions;
            private readonly int[] expressionStack = new int[256];
            private readonly List<float> expressionArgs = new List<float>();
            internal long ExpressionAttempts { get; private set; }
            internal long ExpressionSolved { get; private set; }
            private readonly Dictionary<int, IKChain> chains = new Dictionary<int, IKChain>();
            internal long Solved { get; private set; }
            internal ReferencePose(Model model, Transform[] bones, bool mirror, float scale, List<IKChain> ik, bool expressions)
            {
                this.model = model; this.bones = bones; this.mirror = mirror;
                state = new byte[bones.Length];
                sourceRotations = new Vector3[bones.Length];
                for (int i = 0; i < bones.Length; i++) SetSourceRotation(i, model.Joints[i].Rotation);
                this.scale = scale;
                this.expressions = expressions;
                foreach (var c in ik) chains.Add(c.First, c);
            }

            internal void SetSourceRotation(int index, Vec radians)
            {
                sourceRotations[index] = new Vector3(radians.X, radians.Y, radians.Z) * Mathf.Rad2Deg;
            }

            private void WriteSourceRotation(int index, Vector3 degrees)
            {
                sourceRotations[index] = degrees;
                float sign = mirror ? -1 : 1;
                bones[index].localRotation = Quaternion.AngleAxis(degrees.z * sign, Vector3.forward) *
                    Quaternion.AngleAxis(degrees.y * sign, Vector3.up) *
                    Quaternion.AngleAxis(degrees.x, Vector3.right);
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
                        if (TryAim(direction, up, out Quaternion aim))
                        {
                            bone.rotation = aim;
                            sourceRotations[i] = SourceEuler(bone.localRotation);
                        }
                    }
                    foreach (var r in joint.References)
                        if (IsLink(r) && r.Subtype == 4)
                        {
                            bone.rotation = bones[r.Target].rotation;
                            sourceRotations[i] = SourceEuler(bone.localRotation);
                            break;
                        }
                    // HSD applies ordinary joint limits after position/aim/orientation,
                    // before evaluating the expression list.
                    Vector3 limited = sourceRotations[i];
                    bool hasLimit = false;
                    foreach (var r in joint.References)
                    {
                        if (!SupportedRotationLimit(joint, r)) continue;
                        int axis = (r.Subtype - 1) / 2;
                        limited[axis] = (r.Subtype & 1) != 0 ? Mathf.Max(limited[axis], r.Limit) : Mathf.Min(limited[axis], r.Limit);
                        hasLimit = true;
                    }
                    if (hasLimit) WriteSourceRotation(i, limited);
                }
                if (expressions && ExpressionDriven(joint)) EvaluateExpressions(i, depth);
                if (chains.TryGetValue(i, out IKChain chain))
                {
                    if (!SolveChain(chain, depth)) { state[i] = 3; return false; }
                    Solved++;
                }
                state[i] = 2;
                return true;
            }

            // Convert Unity's mirrored rotation back to the Rz*Ry*Rx convention.
            // Do not use Quaternion.eulerAngles (Unity's axis order differs).
            private Vector3 SourceEuler(Quaternion q)
            {
                var m = Matrix4x4.Rotate(q);
                float y = Mathf.Asin(Mathf.Clamp(-m[2, 0], -1, 1));
                float x, z;
                if (Mathf.Abs(Mathf.Cos(y)) > 1e-5f)
                {
                    x = Mathf.Atan2(m[2, 1], m[2, 2]);
                    z = Mathf.Atan2(m[1, 0], m[0, 0]);
                }
                else
                {
                    // Match HSD's X-only representation at the Euler singularity.
                    x = Mathf.Atan2((y >= 0 ? 1f : -1f) * m[0, 1], m[1, 1]);
                    z = 0;
                }
                float sign = mirror ? -1 : 1;
                return new Vector3(x, y * sign, z * sign) * Mathf.Rad2Deg;
            }

            private Vector3 SourcePosition(Vector3 p)
            {
                if (mirror) p.x = -p.x;
                return p / scale;
            }

            private void AddArguments(ExpressionInput input)
            {
                var t = bones[input.Joint];
                void Add(int start, Vector3 value)
                {
                    for (int axis = 0; axis < 3; axis++)
                        if ((input.Flags & (start << axis)) != 0) expressionArgs.Add(value[axis]);
                }
                Add(1, sourceRotations[input.Joint]);
                Add(0x10, SourcePosition(t.localPosition));
                Add(0x80, t.localScale);
                Add(0x10000, SourceEuler(t.rotation));
                Add(0x100000, SourcePosition(t.position));
                Add(0x800000, t.lossyScale);
            }

            private void EvaluateExpressions(int index, int depth)
            {
                var joint = model.Joints[index];
                var bone = bones[index];
                foreach (var r in joint.References)
                {
                    if (!SupportedExpression(r)) continue;
                    ExpressionAttempts++;
                    bool ready = true;
                    foreach (var input in r.Inputs)
                        if (input.Joint != index && !Resolve(input.Joint, depth + 1)) { ready = false; break; }
                    if (!ready) continue;
                    expressionArgs.Clear();
                    foreach (var input in r.Inputs) AddArguments(input);
                    if (!ExpressionVM.Evaluate(r.Code, expressionArgs, expressionStack, out float value)) continue;
                    int channel = r.Subtype;
                    if (channel <= 3)
                    {
                        Vector3 euler = sourceRotations[index];
                        euler[channel - 1] = value;
                        WriteSourceRotation(index, euler);
                    }
                    else if (channel <= 7)
                    {
                        Vector3 p = bone.localPosition;
                        p[channel - 5] = value * scale * (channel == 5 && mirror ? -1 : 1);
                        if (float.IsNaN(p[channel - 5]) || float.IsInfinity(p[channel - 5])) continue;
                        bone.localPosition = p;
                    }
                    else
                    {
                        Vector3 s = bone.localScale;
                        s[channel - 8] = value;
                        bone.localScale = s;
                    }
                    ExpressionSolved++;
                }
            }

            // Normalize before LookRotation: Unity rejects very small viewing
            // vectors even if their squared magnitude passes a looser test.
            private static bool Unit(Vector3 v, out Vector3 unit)
            {
                float sq = v.sqrMagnitude;
                if (!(sq > 1e-16f) || float.IsInfinity(sq)) { unit = Vector3.zero; return false; }
                unit = v / Mathf.Sqrt(sq);
                return true;
            }

            private static bool TryAim(Vector3 x, Vector3 up, out Quaternion rotation)
            {
                rotation = Quaternion.identity;
                if (!Unit(x, out x) || !Unit(up, out up)) return false;
                if (!Unit(Vector3.Cross(x, up), out Vector3 z)) return false;
                if (!Unit(Vector3.Cross(z, x), out Vector3 y)) return false;
                rotation = Quaternion.LookRotation(z, y);
                return true;
            }

            private static Vector3 Perpendicular(Vector3 direction, Vector3 candidate)
            {
                return candidate - direction * Vector3.Dot(candidate, direction);
            }

            private bool ResolveLinks(Joint joint, int subtype, int depth)
            {
                foreach (var r in joint.References)
                    if (IsLink(r) && r.Subtype == subtype && !Resolve(r.Target, depth + 1)) return false;
                return true;
            }

            // Analytic one/two-segment IK. The descriptor provides the lengths,
            // the end-effector location reference and (optionally) a pole reference.
            // Work in world space and write ordinary parent-relative Unity transforms.
            private bool SolveChain(IKChain c, int depth)
            {
                var first = bones[c.First];
                var end = bones[c.End];
                var firstJoint = model.Joints[c.First];
                var endJoint = model.Joints[c.End];
                if (!ResolveLinks(endJoint, 1, depth) || !ResolveLinks(firstJoint, 3, depth) ||
                    !Average(endJoint, 1, out Vector3 target)) return false;
                Vector3 origin = first.parent.position;
                Vector3 delta = target - origin;
                if (!Unit(delta, out Vector3 direction)) return false;
                float distance = delta.magnitude;
                float l1 = Mathf.Abs(c.FirstHint.Length * scale * first.lossyScale.x);
                float l2 = c.Second < 0 ? 0 :
                    Mathf.Abs(c.SecondHint.Length * scale * bones[c.Second].lossyScale.x);
                if (!(l1 > 1e-7f) || float.IsInfinity(l1) ||
                    (c.Second >= 0 && (!(l2 > 1e-7f) || float.IsInfinity(l2)))) return false;

                Vector3 pole;
                bool hasPole = Average(firstJoint, 3, out Vector3 poleTarget);
                if (hasPole)
                    pole = poleTarget - origin;
                else
                {
                    pole = Vector3.Cross(first.rotation * Vector3.forward, direction);
                    if (mirror) pole = -pole;
                }
                if (!Unit(Perpendicular(direction, pole), out pole) &&
                    !Unit(Perpendicular(direction, first.rotation * Vector3.up), out pole) &&
                    !Unit(Perpendicular(direction, Vector3.up), out pole) &&
                    !Unit(Perpendicular(direction, Vector3.forward), out pole)) return false;
                if (hasPole && c.FirstHint.Roll != 0)
                    pole = Quaternion.AngleAxis(c.FirstHint.Roll * Mathf.Rad2Deg * (mirror ? -1 : 1), direction) * pole;

                Vector3 upper = direction, lower = direction;
                Vector3 elbow = origin + direction * l1;
                Vector3 tip = elbow;
                if (c.Second >= 0)
                {
                    // Clamp reach without changing lengths; choose bend sign from IK hints.
                    float d = Mathf.Clamp(distance, Mathf.Max(1e-7f, Mathf.Abs(l1 - l2)), l1 + l2);
                    float along = (l1 * l1 - l2 * l2 + d * d) / (2 * d);
                    float height = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
                    if ((c.SecondHint.Flags & 4) != 0) height = -height;
                    if (!Unit(direction * along + pole * height, out upper)) return false;
                    elbow = origin + upper * l1;
                    // HSD's second joint aims at the actual effector, not the
                    // reach-clamped point used for choosing the first segment.
                    if (!Unit(target - elbow, out lower)) lower = upper;
                    tip = elbow + lower * l2;
                }

                // Keep both joints' Z axes in the same bend plane. Reflection
                // reverses the signed local X axis, not the world-space endpoint.
                Vector3 axis = mirror ? -direction : direction;
                if (!Unit(Vector3.Cross(axis, pole), out Vector3 side)) return false;
                Vector3 x1 = mirror ? -upper : upper;
                if (!TryAim(x1, Vector3.Cross(side, x1), out Quaternion q1)) return false;
                Quaternion q2 = Quaternion.identity;
                if (c.Second >= 0)
                {
                    // HSD joint2 limits are signed relative to joint1's Z axis.
                    // Apply them in source degrees; mirror reverses the angle.
                    var secondJoint = model.Joints[c.Second];
                    float minimum = float.NegativeInfinity, maximum = float.PositiveInfinity;
                    foreach (var r in secondJoint.References)
                    {
                        if (!SupportedIKLimit(secondJoint, r)) continue;
                        if (r.Subtype == 5) minimum = Mathf.Max(minimum, r.Limit);
                        else maximum = Mathf.Min(maximum, r.Limit);
                    }
                    if (minimum <= maximum && (minimum != float.NegativeInfinity || maximum != float.PositiveInfinity))
                    {
                        float angle = Vector3.Angle(upper, lower);
                        if ((c.SecondHint.Flags & 4) == 0) angle = -angle;
                        float limited = Mathf.Clamp(angle, minimum, maximum);
                        if (limited != angle)
                        {
                            lower = Quaternion.AngleAxis(limited * (mirror ? -1f : 1f), side) * upper;
                            tip = elbow + lower * l2;
                        }
                    }
                    Vector3 x2 = mirror ? -lower : lower;
                    if (!TryAim(x2, Vector3.Cross(side, x2), out q2)) return false;
                }
                first.position = origin;
                first.rotation = q1;
                if (c.Second >= 0)
                {
                    bones[c.Second].position = elbow;
                    bones[c.Second].rotation = q2;
                }
                end.position = tip;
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

        // The model's descriptor pose is not necessarily the rendered pose:
        // its target controls must be evaluated before rigid/skinned parts are created.
        internal void ResolveRestPose(Model model, Transform[] bones, out int changed,
            out long ikAttempts, out long ikSolved, out long expressionAttempts, out long expressionSolved)
        {
            changed = 0;
            ikAttempts = ikSolved = expressionAttempts = expressionSolved = 0;
            if (!settings.resolveRestPose) return;
            var positions = new Vector3[bones.Length];
            var rotations = new Quaternion[bones.Length];
            var scales = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                positions[i] = bones[i].localPosition;
                rotations[i] = bones[i].localRotation;
                scales[i] = bones[i].localScale;
            }
            var ik = settings.bakeIKChains ? Chains(model) : new List<IKChain>();
            var pose = new ReferencePose(model, bones, settings.mirrorX, settings.scale, ik, settings.bakeExpressions);
            pose.Solve();
            ikAttempts = ik.Count;
            ikSolved = pose.Solved;
            expressionAttempts = pose.ExpressionAttempts;
            expressionSolved = pose.ExpressionSolved;
            for (int i = 0; i < bones.Length; i++)
                if ((bones[i].localPosition - positions[i]).sqrMagnitude > 1e-12f ||
                    Quaternion.Angle(bones[i].localRotation, rotations[i]) > 0.001f ||
                    (bones[i].localScale - scales[i]).sqrMagnitude > 1e-12f) changed++;
        }

        private void BakeReferences(Transform root, Transform[] bones, Model model, Motion motion,
            int last, List<EditorCurveBinding> bindings, List<AnimationCurve> curves)
        {
            var driven = new List<int>();
            for (int i = 0; i < bones.Length; i++)
                if (Driven(model.Joints[i]) || (settings.bakeExpressions && ExpressionDriven(model.Joints[i]))) driven.Add(i);
            if (!settings.bakeJointReferences) return;
            var ik = settings.bakeIKChains ? Chains(model) : new List<IKChain>();
            foreach (var c in ik)
            {
                driven.Add(c.First);
                if (c.Second >= 0) driven.Add(c.Second);
                driven.Add(c.End);
            }
            if (driven.Count == 0) return;
            long cost = (long)(last + 1) * (bones.Length + driven.Count * 10L);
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
                keys[k] = new Keyframe[10][];
                for (int c = 0; c < 10; c++) keys[k][c] = new Keyframe[last + 1];
            }
            var pose = new ReferencePose(model, bones, settings.mirrorX, settings.scale, ik, settings.bakeExpressions);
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
                            Vec rotation = Read(tracks, 1, f, rest.Rotation);
                            bones[j].localRotation = Rotation(rotation);
                            pose.SetSourceRotation(j, rotation);
                            Vec s = Read(tracks, 8, f, rest.Scale);
                            bones[j].localScale = new Vector3(s.X, s.Y, s.Z);
                        }
                        else
                        {
                            // Reset to the source SRT, not the previously solved
                            // prefab pose; otherwise constraints are applied twice.
                            bones[j].localPosition = Position(rest.Position);
                            bones[j].localRotation = Rotation(rest.Rotation);
                            pose.SetSourceRotation(j, rest.Rotation);
                            bones[j].localScale = new Vector3(rest.Scale.X, rest.Scale.Y, rest.Scale.Z);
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
                        Vector3 s = bone.localScale;
                        for (int c = 0; c < 3; c++) keys[k][c + 7][i] = new Keyframe(t, s[c]);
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
                for (int c = 0; c < 10; c++)
                {
                    string property = c < 3 ? "m_LocalPosition." + "xyz"[c] :
                        c < 7 ? "m_LocalRotation." + "xyzw"[c - 3] : "m_LocalScale." + "xyz"[c - 7];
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
            IKFrameAttempts += (long)(last + 1) * ik.Count;
            IKFrameSolved += pose.Solved;
            ExpressionAttempts += pose.ExpressionAttempts;
            ExpressionSolved += pose.ExpressionSolved;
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
            // position and rotation on explicitly linked joints and supported IK chains.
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
