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

    internal sealed class JointReference
    {
        internal int Flags, Address, Target = -1;
        internal float Length, Roll;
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
