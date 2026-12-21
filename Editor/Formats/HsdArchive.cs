using System;
using System.Collections.Generic;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal struct Vec
    {
        internal float X, Y, Z;
        internal Vec(float x, float y, float z) { X = x; Y = y; Z = z; }
    }

    internal struct ExpressionInput
    {
        internal int Joint, Flags;
    }

    // Bounded, deterministic expression VM. Slots retain their original 32-bit
    // representation so integer comparisons and floating-point arithmetic coexist.
    internal static class ExpressionVM
    {
        private static int OperandBytes(int op) =>
            op == 2 || op == 3 || op == 4 ? 2 : op == 6 ? 4 : op == 5 || op == 0x3c ? 1 : 0;

        internal static bool Measure(byte[] code, out int length)
        {
            length = 0;
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(0);
            while (pending.Count != 0)
            {
                int p = pending.Pop();
                while (true)
                {
                    if (p < 0 || p >= code.Length) return false;
                    if (!seen.Add(p)) break;
                    int op = code[p++];
                    if (op > 0x3c || op == 0x0b || op == 0x0c || op == 0x27) return false;
                    int n = OperandBytes(op), operand = 0;
                    if (p > code.Length - n) return false;
                    for (int i = 0; i < n; i++) operand = unchecked((operand << 8) | code[p++]);
                    length = Math.Max(length, p);
                    if (op == 1) break;
                    if (op == 3) pending.Push(p + operand);
                    if (op == 4) p += operand;
                    if (seen.Count > 2048) return false;
                }
            }
            return length > 0;
        }

        internal static bool Evaluate(byte[] code, IList<float> args, int[] stack, out float result)
        {
            result = 0;
            if (code == null) return false;
            int p = 0, sp = 0;
            float F(int i) => BitConverter.Int32BitsToSingle(i);
            int B(float x) => BitConverter.SingleToInt32Bits(x);
            bool Push(int value)
            {
                if (sp >= stack.Length) return false;
                stack[sp++] = value;
                return true;
            }
            for (int steps = 0; steps < 2048 && p < code.Length; steps++)
            {
                int op = code[p++];
                int n = OperandBytes(op), operand = 0;
                if (p > code.Length - n) return false;
                for (int i = 0; i < n; i++) operand = unchecked((operand << 8) | code[p++]);
                if (op == 0) continue;
                if (op == 1)
                {
                    if (sp == 0) return false;
                    result = F(stack[sp - 1]);
                    return !float.IsNaN(result) && !float.IsInfinity(result);
                }
                if (op == 2)
                {
                    if (operand < 0 || operand >= args.Count || !Push(B(args[operand]))) return false;
                    continue;
                }
                if (op == 3 || op == 4)
                {
                    if (op == 3 && sp == 0) return false;
                    if (op == 4 || stack[--sp] != 0) p += operand;
                    if (p < 0 || p >= code.Length) return false;
                    continue;
                }
                if (op == 5) { sp = Math.Max(0, sp - operand); continue; }
                if (op == 6) { if (!Push(operand)) return false; continue; }
                if (op == 0x3c)
                {
                    if (operand >= sp || !Push(stack[sp - 1 - operand])) return false;
                    continue;
                }
                if (sp == 0) return false;
                int top = stack[sp - 1];
                float x = F(top);
                int v;
                const double rad = Math.PI / 180.0;
                switch (op)
                {
                    case 7: if (float.IsNaN(x) || x >= int.MaxValue || x < int.MinValue) return false; v = (int)x; break;
                    case 8: v = B(top); break;
                    case 9: v = B(-x); break;
                    case 10: v = unchecked(-top); break;
                    case 0x0d: v = B((float)Math.Sin(x * rad)); break;
                    case 0x0e: v = B((float)Math.Cos(x * rad)); break;
                    case 0x0f: v = B((float)Math.Tan(x * rad)); break;
                    case 0x10: v = B((float)(Math.Asin(x) / rad)); break;
                    case 0x11: v = B((float)(Math.Acos(x) / rad)); break;
                    case 0x12: v = B((float)(Math.Atan(x) / rad)); break;
                    case 0x13: v = B((float)Math.Log(x)); break;
                    case 0x14: v = B((float)Math.Exp(x)); break;
                    case 0x15: v = B(Math.Abs(x)); break;
                    case 0x16: v = B(x > 0 ? (float)Math.Sqrt(x) : x); break;
                    case 0x28: v = top < 0 ? unchecked(-top) : top; break;
                    case 0x31: v = top == 0 ? 1 : 0; break;
                    default:
                        if (sp < 2) return false;
                        int lhs = stack[sp - 2];
                        float y = F(lhs);
                        sp--;
                        switch (op)
                        {
                            case 0x17: v = B(y + x); break;
                            case 0x18: v = B(y - x); break;
                            case 0x19: v = B(y * x); break;
                            case 0x1a: v = B(y / x); break;
                            case 0x1b: v = B(Math.Abs(x) <= Math.Abs(y) && y / x > 0 ? y - x * (float)Math.Truncate(y / x) : y); break;
                            case 0x1c: v = unchecked(lhs + top); break;
                            case 0x1d: v = unchecked(lhs - top); break;
                            case 0x1e: v = unchecked(lhs * top); break;
                            case 0x1f: v = top == 0 ? 0 : unchecked((int)((long)lhs / top)); break;
                            case 0x20: v = top == 0 ? 0 : (int)((long)lhs % top); break;
                            case 0x21: v = B((float)Math.Pow(y, x)); break;
                            case 0x22: v = B(Math.Min(y, x)); break;
                            case 0x23: v = B(Math.Max(y, x)); break;
                            case 0x24: v = Math.Min(lhs, top); break;
                            case 0x25: v = Math.Max(lhs, top); break;
                            case 0x26: v = B(x == 0 ? (y >= 0 ? 90 : -90) : (float)(Math.Atan2(y, x) / rad)); break;
                            case 0x29: v = lhs < top ? 1 : 0; break;
                            case 0x2a: v = lhs > top ? 1 : 0; break;
                            case 0x2b: v = lhs <= top ? 1 : 0; break;
                            case 0x2c: v = lhs >= top ? 1 : 0; break;
                            case 0x2d: v = lhs == top ? 1 : 0; break;
                            case 0x2e: v = lhs != top ? 1 : 0; break;
                            case 0x2f: v = lhs != 0 && top != 0 ? 1 : 0; break;
                            case 0x30: v = lhs != 0 || top != 0 ? 1 : 0; break;
                            case 0x32: v = (lhs != 0) != (top != 0) ? 1 : 0; break;
                            case 0x33: v = y < x ? 1 : 0; break;
                            case 0x34: v = y > x ? 1 : 0; break;
                            case 0x35: v = y <= x ? 1 : 0; break;
                            case 0x36: v = y >= x ? 1 : 0; break;
                            case 0x37: v = y == x ? 1 : 0; break;
                            case 0x38: v = y != x ? 1 : 0; break;
                            case 0x39: v = lhs & top; break;
                            case 0x3a: v = lhs | top; break;
                            case 0x3b: v = lhs ^ top; break;
                            default: return false;
                        }
                        break;
                }
                stack[sp - 1] = v;
            }
            return false;
        }
    }

    internal sealed class JointReference
    {
        internal int Flags, Address, Target = -1;
        internal float Length, Roll, Limit;
        internal byte[] Code;
        internal readonly List<ExpressionInput> Inputs = new List<ExpressionInput>();
        internal int Type => Flags & 0x70000000;
        internal int Subtype => Flags & 0x0fffffff;
        internal bool Active => (Flags & unchecked((int)0x80000000)) != 0;
    }

    internal sealed class Joint
    {
        internal string Name;
        internal int At, Parent, Flags;
        internal Vec Position, Rotation, Scale;
        internal float[] InverseBind;
        internal readonly List<JointReference> References = new List<JointReference>();
        internal readonly List<int> Children = new List<int>();
    }

    internal sealed class Model
    {
        internal int Root, Motions;
        internal readonly List<Joint> Joints = new List<Joint>();
        internal readonly Dictionary<int, int> ByAddress = new Dictionary<int, int>();
        internal readonly List<Part> Parts = new List<Part>();
        internal readonly List<Motion> Clips = new List<Motion>();
    }

    internal sealed partial class HsdArchive
    {
        internal readonly BinaryData Data;
        private readonly BinaryData gx;
        private readonly BinaryData keys;
        private readonly int ptr;
        private readonly HashSet<int> slots = new HashSet<int>();
        private readonly Dictionary<int, string> names = new Dictionary<int, string>();
        private readonly List<KeyValuePair<string, int>> roots = new List<KeyValuePair<string, int>>();
        internal readonly List<Model> Models = new List<Model>();
        internal readonly List<string> Warnings = new List<string>();
        internal string Layout => Data.Little ? "ZoidsPC Z64H v1" : "GameCube HSD";
        internal int Relocations => slots.Count;
        internal int Symbols => roots.Count;
        private int nodesLeft = 32768, partsLeft = 16384, verticesLeft = 2000000;
        private int motionNodesLeft = 1000000, keysLeft = 2000000, pixelsLeft = 33554432;

        internal void Warn(string text)
        {
            if (Warnings.Count < 64) Warnings.Add(text);
            else if (Warnings.Count == 64) Warnings.Add("Further warnings omitted.");
        }

        // Scalars and pointer slots change layout in Z64H. GX packets remain big endian
        // and the compressed animation payload remains little endian in both formats.
        internal HsdArchive(byte[] bytes)
        {
            Require(bytes.Length >= 32 && bytes.Length <= MaxFileBytes, "Invalid HSD size.");
            var little = new BinaryData(bytes, true);
            bool pc = little.I32(24) == 0x4834365a;
            Require(!pc || little.I32(28) == 1, "Unsupported Z64H version.");
            var b = pc ? little : new BinaryData(bytes, false);
            ptr = pc ? 8 : 4;
            int size = b.I32(4), rel = b.I32(8), count = b.I32(12);
            Require(b.I32(0) == bytes.Length && size > 0 && rel >= 0 && rel <= 2000000
                && count > 0 && count <= 65536 && 32L + size + 4L * rel + 8L * count <= bytes.Length,
                "Invalid HSD size or table counts. Select a model archive.");
            Require(b.I32(16) == 0, "External references are not supported.");
            Data = new BinaryData(bytes, pc, 32, size);
            gx = new BinaryData(bytes, false, 32, size);
            keys = new BinaryData(bytes, true, 32, size);
            int table = 32 + size;
            for (int i = 0; i < rel; i++, table += 4)
            {
                int slot = b.I32(table);
                Data.Check(slot, ptr);
                Require(slot % ptr == 0 && slots.Add(slot), "Invalid or duplicate relocation.");
                Require(!pc || Data.I32(slot + 4) == 0, "Invalid 64-bit pointer.");
                Data.Check(Data.I32(slot), 1);
            }
            int strings = table + count * 8;
            for (int i = 0; i < count; i++, table += 8)
            {
                int address = b.I32(table), offset = b.I32(table + 4);
                Data.Check(address, 1);
                Require(offset >= 0 && offset < bytes.Length - strings, "Invalid public name.");
                string name = b.StringAt(strings + offset);
                roots.Add(new KeyValuePair<string, int>(name, address));
                if (name.EndsWith("_joint", StringComparison.Ordinal)) names[address] = name;
            }
            FindModels();
        }

        private int At(int gc, int pc) => Data.Little ? pc : gc;

        // A relocated word containing zero points to the first object. -1 denotes null.
        private int Pointer(int field)
        {
            Data.Check(field, ptr);
            if (slots.Contains(field)) return Data.I32(field);
            if (Data.I32(field) != 0 || (ptr == 8 && Data.I32(field + 4) != 0))
                throw new InvalidDataException($"Missing relocation at 0x{field:X}.");
            return -1;
        }

        private int Required(int field)
        {
            int target = Pointer(field);
            if (target < 0) throw new InvalidDataException($"Missing pointer at 0x{field:X}.");
            return target;
        }

        private IEnumerable<int> Table(int p, int limit)
        {
            if (p < 0) yield break;
            for (int i = 0; i <= limit; i++, p += ptr)
            {
                int item = Pointer(p);
                if (item < 0) yield break;
                Require(i < limit, "Unterminated pointer table.");
                yield return item;
            }
        }

        private IEnumerable<int> Chain(int p, int link, int limit)
        {
            var seen = new HashSet<int>();
            while (p >= 0)
            {
                Require(seen.Count < limit && seen.Add(p), "Cyclic or oversized linked list.");
                yield return p;
                p = Pointer(p + link);
            }
        }

        private void FindModels()
        {
            var visited = new HashSet<int>();
            foreach (var root in roots)
            {
                if (root.Key != "scene_data") continue;
                foreach (int entry in Table(Pointer(root.Value), 512))
                    if (visited.Add(entry)) AddModel(entry);
            }
            foreach (var root in roots)
                if (root.Key.EndsWith("_model_set", StringComparison.Ordinal) && visited.Add(root.Value))
                    AddModel(root.Value);
            // Public *_joint symbols usually label sockets in the scene's existing tree.
            if (Models.Count == 0 && names.Count != 0)
            {
                var children = new HashSet<int>();
                foreach (int joint in names.Keys)
                {
                    children.Add(Pointer(joint + 2 * ptr));
                    children.Add(Pointer(joint + 3 * ptr));
                }
                foreach (int joint in names.Keys)
                    if (!children.Contains(joint)) Models.Add(new Model { Root = joint, Motions = -1 });
            }
            Require(Models.Count > 0 && Models.Count <= 512, "No supported scene_data, *_model_set or *_joint root.");
        }

        private void AddModel(int p)
        {
            Data.Check(p, ptr * 4);
            Models.Add(new Model { Root = Pointer(p), Motions = Pointer(p + ptr) });
        }

        private Vec Vector(int p) => new Vec(Data.F32(p), Data.F32(p + 4), Data.F32(p + 8));

        private void Joints(Model model, int address, int parent, int depth)
        {
            Require(depth <= 192, "Joint hierarchy too deep.");
            foreach (int p in Chain(address, 3 * ptr, 8192))
            {
                Require(--nodesLeft >= 0 && !model.ByAddress.ContainsKey(p), "Cyclic or excessive joint graph.");
                Data.Check(p, At(64, 96));
                int index = model.Joints.Count;
                int srt = p + 5 * ptr;
                // The first JObj field can be a class name. Socket symbols are authoritative.
                var joint = new Joint {
                    At = p, Parent = parent, Name = names.TryGetValue(p, out string name) ? name : $"joint_{index:D4}",
                    Flags = Data.I32(p + ptr), Rotation = Vector(srt), Scale = Vector(srt + 12),
                    Position = Vector(srt + 24)
                };
                int bind = Pointer(p + At(0x38, 0x50));
                if (bind >= 0)
                {
                    joint.InverseBind = new float[12];
                    for (int j = 0; j < 12; j++) joint.InverseBind[j] = Data.F32(bind + 4 * j);
                }
                model.ByAddress.Add(p, index);
                model.Joints.Add(joint);
                if (parent >= 0) model.Joints[parent].Children.Add(index);
                if ((joint.Flags & 0x20000) != 0) Warn(joint.Name + " uses quaternion flags. SRT is approximate.");
                if ((joint.Flags & 0x1000) == 0)
                    Joints(model, Pointer(p + 2 * ptr), index, depth + 1);
                else Warn(joint.Name + " references an instance. Its shared child was skipped.");
            }
        }

        // RObj descriptors follow the inverse bind pointer. References are resolved only
        // after the complete skeleton has been read (forward references are normal).
        private int expressionBytesLeft = 4000000;

        private void ReadExpression(Model model, JointReference r, int payload)
        {
            int descriptor = Required(payload);
            int code = Required(descriptor);
            int table = Pointer(descriptor + ptr);
            int stride = 2 * ptr;
            const int mask = 0x03f703f7;
            if (table >= 0)
            {
                bool ended = false;
                for (int i = 0; i < 128; i++, table += stride)
                {
                    int target = Pointer(table + ptr);
                    if (target < 0) { ended = true; break; }
                    int flags = Data.I32(table);
                    Require((flags & ~mask) == 0, "Unsupported expression input flags.");
                    Require(model.ByAddress.TryGetValue(target, out int joint), "Unresolved expression input.");
                    r.Inputs.Add(new ExpressionInput { Joint = joint, Flags = flags });
                }
                Require(ended, "Expression input list too long.");
            }
            var bytes = new byte[Math.Min(4096, Data.Length - code)];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = Data.U8(code + i);
            Require(ExpressionVM.Measure(bytes, out int length), "Unsupported or malformed expression program.");
            Require(length <= expressionBytesLeft, "Expression byte budget reached.");
            expressionBytesLeft -= length;
            Array.Resize(ref bytes, length);
            r.Code = bytes;
        }

        private void ReadReferences(Model model)
        {
            foreach (var joint in model.Joints)
            {
                try
                {
                    foreach (int p in Chain(Pointer(joint.At + At(0x3c, 0x58)), 0, 256))
                    {
                        Data.Check(p, At(12, 24));
                        int flags = Data.I32(p + ptr);
                        var reference = new JointReference { Flags = flags, Address = p };
                        joint.References.Add(reference);
                        int payload = p + At(8, 16);
                        if (reference.Type == 0x10000000)
                        {
                            int address = Pointer(payload);
                            if (model.ByAddress.TryGetValue(address, out int target)) reference.Target = target;
                            else Warn(joint.Name + " has an unresolved joint reference.");
                        }
                        else if (reference.Type == 0x20000000)
                        {
                            // RObj limit is an inline float, not a relocated pointer.
                            // Rotation subtypes 1–6 are stored in degrees.
                            reference.Limit = Data.F32(payload);
                        }
                        else if (reference.Type == 0x30000000)
                        {
                            try { ReadExpression(model, reference, payload); }
                            catch (InvalidDataException ex) { Warn(joint.Name + " expression: " + ex.Message); }
                        }
                        else if (reference.Type == 0x40000000)
                        {
                            int hint = Required(payload);
                            reference.Length = Data.F32(hint);
                            reference.Roll = Data.F32(hint + 4);
                        }
                    }
                }
                catch (InvalidDataException ex) { Warn(joint.Name + " RObj: " + ex.Message); }
            }
        }

        internal void Decode(bool geometry = true, bool animation = true, bool textures = true)
        {
            foreach (var model in Models)
            {
                if (model.Root < 0) { Warn("Animation-only model. Import with its base archive."); continue; }
                Joints(model, model.Root, -1, 0);
                ReadReferences(model);
                if (geometry) Geometry(model, textures);
                if (animation) Motions(model, model.Motions, false);
            }
        }

        internal void BindBank(HsdArchive bank)
        {
            int count = Math.Min(Models.Count, bank.Models.Count);
            if (Models.Count != bank.Models.Count) Warn("Bank/model counts differ. Matched by model index.");
            for (int i = 0; i < count; i++)
                if (Models[i].Joints.Count > 0) bank.Motions(Models[i], bank.Models[i].Motions, true);
            foreach (string note in bank.Warnings) Warn("Bank: " + note);
        }
    }
}
