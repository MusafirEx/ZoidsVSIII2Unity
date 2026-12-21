using System;
using System.Linq;
using MusafirEx.ZoidsVSIII2Unity;
using MusafirEx.ZoidsVSIII2Unity.Tests;

internal static partial class Program
{
    static void Archive(string source, string bankData, bool pc)
    {
        var bytes = Convert.FromBase64String(source);
        var archive = new HsdArchive(bytes);
        archive.Decode();
        archive.BindBank(new HsdArchive(Convert.FromBase64String(bankData)));
        Check(archive.Warnings.Count == 0, string.Join(", ", archive.Warnings));
        Check(archive.Data.Little == pc && archive.Models.Count == 1 && archive.Symbols == 2, "header");
        var m = archive.Models[0];
        Check(m.Joints.Count == 2 && m.Joints[1].Parent == 0 && m.Joints[1].Name == "mtp_0_joint", "socket");
        Check(m.Joints[1].Position.X == 2 && m.Joints[1].InverseBind[3] == -2, "joint data");
        Check(m.Parts.Count == 2 && m.Parts[0].Triangles.Count == 3, "triangle");
        var part = m.Parts[1];
        Check(part.Triangles.SequenceEqual(new[] { 0, 1, 2, 2, 1, 3 }), "strip");
        Check(part.Vertices[3].U == 1 && part.Vertices[3].V == 1 && part.Vertices[3].Position.Y == 1, "indexed attributes");
        Check(part.Vertices[3].Normal.Z == 1 && part.Vertices[0].Slot == 0, "direct attributes");
        Check(part.Envelope && part.Palette[0].Length == 2 && part.Palette[0][0].Weight == .75f &&
            part.Palette[0][0].Joint == 1 && part.Palette[0][1].Joint == 0, "weights");
        var tex = archive.Materials[part.Material];
        Check(tex.Width == 2 && tex.Height == 2 && tex.Pixels.SequenceEqual(new byte[]
            { 0,0,255,255, 255,255,255,255, 255,0,0,255, 0,255,0,255 }), "RGB565 and row orientation");
        Check(m.Clips.Count == 2 && !m.Clips[0].Bank && m.Clips[1].Bank && m.Clips[1].Loop, "bank");
        foreach (var clip in m.Clips)
        {
            Check(clip.End == 6 && clip.Tracks.Count == 1 && clip.Tracks.ContainsKey(1), "hierarchy");
            var t = clip.Tracks[1];
            Check(t[5].Sample(0, 0) == 2 && t[5].Sample(3, 0) == 5 && t[5].Sample(6, 0) == 8, "linear");
            Check(Math.Abs(t[3].Sample(6, 0) - Math.PI / 2) < 0.00001, "little-endian float");
        }
        var b = (byte[])bytes.Clone();
        Put(b, 8, int.MaxValue, pc);
        Reject(() => new HsdArchive(b), "bad table");
        b = (byte[])bytes.Clone();
        Put(b, 32 + archive.Data.Length, -1, pc);
        Reject(() => new HsdArchive(b), "bad relocation");
        b = (byte[])bytes.Clone();
        int joint = 32 + m.Joints[0].At;
        Put(b, joint + (pc ? 16 : 8), m.Joints[0].At, pc);
        Reject(() => new HsdArchive(b).Decode(), "joint cycle");
        b = (byte[])bytes.Clone();
        Put(b, 32 + part.Address + (pc ? 26 : 14), 65535, pc, 2);
        var damaged = new HsdArchive(b);
        damaged.Decode();
        Check(damaged.Warnings.Count == 1 && damaged.Models[0].Parts.Count == 1, "isolate broken polygon");
        if (pc)
        {
            b = (byte[])bytes.Clone();
            Put(b, 28, 2, true);
            Reject(() => new HsdArchive(b), "unsupported Z64H");
        }
    }

    static void References(bool pc)
    {
        var archive = new HsdArchive(Synthetic.WithReference(pc));
        archive.Decode();
        var joints = archive.Models[0].Joints;
        Check(joints.Count == 3 && joints[2].Parent == 0, "synthetic sibling");
        var reference = joints[2].References.Single();
        Check(reference.Active && reference.Type == 0x10000000 && reference.Subtype == 1 &&
            reference.Target == 1, "active RObj link to animated sibling");
    }

    static void IKReferences(bool pc)
    {
        var archive = new HsdArchive(Synthetic.WithIK(pc));
        archive.Decode();
        var j = archive.Models[0].Joints;
        Check(j.Count == 5 && j[2].Parent == 0 && j[3].Parent == 2 && j[4].Parent == 3, "IK hierarchy");
        Check(j[2].References.Single().Length == 3 && j[3].References.Single().Length == 4, "IK lengths");
        Check(j[4].References.Single().Target == 1, "IK target resolution");
    }

    static void Expressions(bool pc)
    {
        var archive = new HsdArchive(Synthetic.WithExpression(pc));
        archive.Decode();
        var reference = archive.Models[0].Joints[2].References.Single();
        Check(reference.Subtype == 8 && reference.Inputs.Count == 1 && reference.Inputs[0].Joint == 1, "expression inputs");
        var stack = new int[256];
        Check(ExpressionVM.Evaluate(reference.Code, new float[] { 5 }, stack, out float val) && val == 10, "expression arithmetic");
        Check(!ExpressionVM.Measure(new byte[] {0x0c, 1}, out _), "reject random expression");
        Check(!ExpressionVM.Measure(new byte[] {6, 0, 0}, out _), "reject truncated operand");
        Check(!ExpressionVM.Evaluate(new byte[] {0x19, 1}, new float[0], stack, out _), "reject expression underflow");
        byte[] branch = {6, 0, 0, 0, 1, 3, 0, 6, 6, 0x3f, 0x80, 0, 0, 1, 6, 0x40, 0, 0, 0, 1};
        Check(ExpressionVM.Measure(branch, out int len) && len == branch.Length &&
            ExpressionVM.Evaluate(branch, new float[0], stack, out val) && val == 2, "conditional branch");
    }

    static void Packets()
    {
        byte[] bytes = Convert.FromBase64String(Synthetic.GameCube);
        var a = new HsdArchive(bytes);
        Track Packet(params byte[] packet)
        {
            Array.Copy(packet, 0, bytes, 32, packet.Length);
            return a.ReadTrack(0, packet.Length, 0, 0x60, 0x60);
        }
        Check(Packet(0x11, 0xf8, 5, 7).Sample(4, 0) == -8, "hold");
        Check(Packet(0x13, 0, 4, 16).Sample(1, 0) == 2.5f, "zero slope");
        Check(Packet(0x14, 0, 2, 4, 8, 0).Sample(2, 0) == 5, "Hermite");
        Check(Packet(0x16, 14, 4, 20).Sample(4, 0) == 20, "event");
        Check(Packet(0x12, 0, 0x80, 1, 16).Sample(64, 0) == 8, "long wait");
        Check(Packet(0x82, 1, 0,1, 1,1, 2,1, 3,1, 4,1, 5,1, 6,1, 7,1, 8).Keys.Count == 9, "long packet");
        Check(Packet(4, 0, 0, 4, 5, 2, 2, 8).Sample(2, 0) == 3, "tangent packet");
        Reject(() => Packet(2, 1, 128), "short wait");
        Reject(() => Packet(0x12, 4), "missing value");
        Reject(() => Packet(0x0f, 0), "bad opcode");
        Reject(() => Packet(0x82, 0x80, 0x80, 0x80, 0), "long integer overflow");
        var face = new Part();
        face.Faces(0x80, 0, 4);
        face.Faces(0xa0, 4, 4);
        Check(face.Triangles.SequenceEqual(new[] {0,1,2, 0,2,3, 4,5,6, 4,6,7}), "quad and fan");
        Array.Clear(bytes, 32, 64);
        bytes[32] = 0xf8;
        bytes[34] = 0x07; bytes[35] = 0xe0;
        bytes[36] = 0x1b;
        var cmpr = a.Pixels(0, 4, 1, 14);
        Check(cmpr[0] == 255 && cmpr[5] == 255 && cmpr[8] == 159 && cmpr[9] == 95, "CMPR");
        bytes[32] = 220; bytes[33] = 10; bytes[64] = 20; bytes[65] = 30;
        Check(a.Pixels(0, 1, 1, 6).SequenceEqual(new byte[] {10,20,30,220}), "RGBA8 planes");
        Reject(() => a.Pixels(0, 4096, 4096, 6), "invalid texture extent");
    }
}
