using System;
using System.Collections.Generic;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal struct Corner
    {
        internal Vec Position, Normal;
        internal float U, V;
        internal int Slot;
    }

    internal struct Influence
    {
        internal int Joint;
        internal float Weight;
        internal Influence(int joint, float weight) { Joint = joint; Weight = weight; }
    }

    internal sealed class Part
    {
        internal int Owner, Address, Material;
        internal bool HasNormals, HasUv, Envelope;
        internal readonly List<Influence[]> Palette = new List<Influence[]>();
        internal readonly List<Corner> Vertices = new List<Corner>();
        internal readonly List<int> Triangles = new List<int>();

        private void Face(int a, int b, int c)
        {
            Triangles.Add(a);
            Triangles.Add(b);
            Triangles.Add(c);
        }

        internal void Faces(int primitive, int start, int count)
        {
            int end = start + count;
            switch (primitive)
            {
                case 0x80: case 0x88:
                    Require(count % 4 == 0, "Incomplete GX quad.");
                    for (int i = start; i < end; i += 4)
                    {
                        Face(i, i + 1, i + 2);
                        Face(i, i + 2, i + 3);
                    }
                    break;
                case 0x90:
                    Require(count % 3 == 0, "Incomplete GX triangle.");
                    for (int i = start; i < end; i += 3) Face(i, i + 1, i + 2);
                    break;
                case 0x98:
                    for (int i = start + 2; i < end; i++)
                        if ((i - start) % 2 == 0) Face(i - 2, i - 1, i);
                        else Face(i - 1, i - 2, i);
                    break;
                case 0xa0:
                    for (int i = start + 2; i < end; i++) Face(start, i - 1, i);
                    break;
            }
        }
    }

    internal sealed partial class HsdArchive
    {
        private struct Attribute
        {
            internal int Id, Mode, Count, Type, Fraction, Stride, Base, Width, Size;
        }

        private List<Attribute> Attributes(int p)
        {
            var result = new List<Attribute>();
            var used = new HashSet<int>();
            for (int i = 0; ; i++, p += At(24, 32))
            {
                int id = Data.I32(p);
                if (id == 255) break;
                Require(i < 26, "Missing GX descriptor terminator.");
                int mode = Data.I32(p + 4);
                if (mode == 0) continue;
                if (id == 25) id = 10; // GX_NBT shares the normal channel.
                Require(id >= 0 && id <= 20 && used.Add(id) && mode >= 1 && mode <= 3, "Unsupported GX attribute.");
                var a = new Attribute { Id = id, Mode = mode, Count = Data.I32(p + 8), Type = Data.I32(p + 12),
                    Fraction = Data.U8(p + 16), Stride = Data.U16(p + 18) };
                if (id < 9)
                {
                    a.Mode = 1;
                    a.Size = 1;
                }
                else
                {
                    bool color = id == 11 || id == 12;
                    Require(a.Type >= 0 && a.Type <= (color ? 5 : 4), "Unknown GX component format.");
                    a.Width = a.Type < 2 ? 1 : a.Type < 4 ? 2 : 4;
                    if (color) a.Size = new[] { 2, 3, 4, 2, 3, 4 }[a.Type];
                    else if (id == 10)
                    {
                        a.Size = a.Width * (a.Count == 1 || (a.Count == 2 && mode == 1) ? 9 : 3);
                        a.Fraction = a.Type == 1 ? 6 : a.Type == 3 ? 14 : 0;
                    }
                    else a.Size = a.Width * ((id == 9 ? 2 : 1) + (a.Count == 0 ? 0 : 1));
                    Require(a.Fraction <= 31, "Invalid GX fixed point shift.");
                    if (mode != 1)
                    {
                        a.Base = Required(p + At(20, 24));
                        Require(a.Stride > 0 && a.Stride <= 255, "Invalid GX stride.");
                    }
                }
                result.Add(a);
            }
            Require(used.Contains(9), "GX position attribute missing.");
            result.Sort((a, b) => a.Id.CompareTo(b.Id));
            return result;
        }

        private float Component(Attribute a, int p)
        {
            int n;
            switch (a.Type)
            {
                case 0: n = gx.U8(p); break;
                case 1: n = unchecked((sbyte)gx.U8(p)); break;
                case 2: n = gx.U16(p); break;
                case 3: n = gx.I16(p); break;
                default: return gx.F32(p);
            }
            return (float)n / (1u << a.Fraction);
        }

        private Corner Vertex(List<Attribute> attrs, ref int cursor, int end)
        {
            var v = new Corner();
            foreach (var a in attrs)
            {
                int p = cursor;
                if (a.Mode == 1) cursor += a.Size;
                else
                {
                    int size = a.Mode == 2 ? 1 : 2;
                    int index = size == 1 ? gx.U8(p) : gx.U16(p);
                    cursor += size * (a.Id == 10 && a.Count == 2 ? 3 : 1);
                    p = a.Base + index * a.Stride;
                }
                Require(cursor <= end, "GX read exceeds display list.");
                gx.Check(p, a.Size);
                switch (a.Id)
                {
                    case 0: v.Slot = gx.U8(p) / 3; break;
                    case 9:
                        v.Position = new Vec(Component(a, p), Component(a, p + a.Width),
                            a.Count == 0 ? 0 : Component(a, p + 2 * a.Width));
                        break;
                    case 10:
                        v.Normal = new Vec(Component(a, p), Component(a, p + a.Width), Component(a, p + 2 * a.Width));
                        break;
                    case 13:
                        v.U = Component(a, p);
                        v.V = a.Count == 0 ? 0 : Component(a, p + a.Width);
                        break;
                }
            }
            return v;
        }

        private static int JointIndex(Model model, int address)
        {
            if (!model.ByAddress.TryGetValue(address, out int index))
                throw new InvalidDataException($"Joint 0x{address:X} is outside this model.");
            return index;
        }

        private void ReadPalette(Model model, Part part, int flags, int field)
        {
            int type = flags & 0x3000;
            Require(type == 0 || type == 0x2000, "Unsupported shape or polygon type.");
            int p = Pointer(field);
            if (type == 0)
            {
                part.Palette.Add(new[] { new Influence(part.Owner, 1) });
                if (p >= 0) part.Palette.Add(new[] { new Influence(JointIndex(model, p), 1) });
                return;
            }
            part.Envelope = true;
            foreach (int list in Table(p, 10))
            {
                var weights = new List<Influence>();
                for (int at = list; ; at += ptr * 2)
                {
                    int target = Pointer(at);
                    if (target < 0) break;
                    Require(weights.Count < 32, "Too many envelope weights.");
                    float w = Data.F32(at + ptr);
                    Require(w > 0, "Invalid envelope weight.");
                    weights.Add(new Influence(JointIndex(model, target), w));
                    if (weights.Count == 1 && w >= 1) break;
                }
                Require(weights.Count > 0, "Empty envelope slot.");
                weights.Sort((a,b) => b.Weight.CompareTo(a.Weight));
                if (weights.Count > 4)
                {
                    Warn($"Polygon 0x{part.Address:X}: using the four largest weights.");
                    weights.RemoveRange(4, weights.Count - 4);
                }
                float sum = 0;
                foreach (var weight in weights) sum += weight.Weight;
                for (int i = 0; i < weights.Count; i++)
                    weights[i] = new Influence(weights[i].Joint, weights[i].Weight / sum);
                part.Palette.Add(weights.ToArray());
            }
        }

        private Part Polygon(Model model, int owner, int material, int p)
        {
            int flags = Data.U16(p + 3 * ptr);
            var part = new Part { Owner = owner, Address = p, Material = material };
            ReadPalette(model, part, flags, p + 5 * ptr);
            List<Attribute> attrs = Attributes(Required(p + 2 * ptr));
            part.HasNormals = attrs.Exists(a => a.Id == 10);
            part.HasUv = attrs.Exists(a => a.Id == 13);
            int cursor = Required(p + 4 * ptr), size = Data.U16(p + 3 * ptr + 2) * 32;
            gx.Check(cursor, size);
            int end = cursor + size;
            while (cursor < end)
            {
                int cmd = gx.U8(cursor++);
                if (cmd == 0) continue;
                int primitive = cmd & 0xf8;
                if (primitive < 0x80 || primitive > 0xb8)
                    throw new InvalidDataException($"Unsupported GX command 0x{cmd:X2}.");
                Require(cursor + 2 <= end, "Short GX command.");
                int count = gx.U16(cursor), start = part.Vertices.Count;
                cursor += 2;
                verticesLeft -= count;
                Require(verticesLeft >= 0, "Vertex limit exceeded.");
                for (int i = 0; i < count; i++)
                {
                    var vertex = Vertex(attrs, ref cursor, end);
                    Require(vertex.Slot < part.Palette.Count, "Unknown GX matrix slot.");
                    if (primitive <= 0xa0) part.Vertices.Add(vertex);
                }
                if (primitive <= 0xa0) part.Faces(primitive, start, count);
                else Warn($"Non-surface primitive 0x{primitive:X2} skipped.");
            }
            return part;
        }

        private void Geometry(Model model, bool textures)
        {
            for (int i = 0; i < model.Joints.Count; i++)
            {
                var joint = model.Joints[i];
                if ((joint.Flags & 0x4020) != 0) continue;
                foreach (int d in Chain(Pointer(joint.At + 4 * ptr), ptr, 4096))
                {
                    int mat = Pointer(d + 2 * ptr);
                    if (!Materials.ContainsKey(mat)) Materials.Add(mat, Surface(mat, textures));
                    foreach (int p in Chain(Pointer(d + 3 * ptr), ptr, 4096))
                    {
                        Require(--partsLeft >= 0, "Polygon limit exceeded.");
                        try
                        {
                            var part = Polygon(model, i, mat, p);
                            if (part.Triangles.Count > 0) model.Parts.Add(part);
                        }
                        catch (InvalidDataException ex) { Warn($"Polygon 0x{p:X} skipped. {ex.Message}"); }
                    }
                }
            }
        }
    }
}
