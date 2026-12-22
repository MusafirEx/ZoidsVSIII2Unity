using System;
using System.IO;
using MusafirEx.ZoidsVSIII2Unity;
using MusafirEx.ZoidsVSIII2Unity.Tests;

internal static partial class Program
{
    static int checks;
    static void Check(bool condition, string test)
    {
        if (!condition) throw new Exception(test);
        checks++;
    }

    static void Reject(Action action, string test)
    {
        try { action(); }
        catch (InvalidDataException) { checks++; return; }
        throw new Exception("Expected rejection: " + test);
    }

    static void Put(byte[] b, int p, int value, bool little = false, int width = 4)
    {
        for (int i = 0; i < width; i++)
            b[p + (little ? i : width - 1 - i)] = (byte)(value >> (8 * i));
    }

    static void Records(bool pc)
    {
        var v = new byte[32];
        Put(v, 0, 3, pc);
        Put(v, 4, 16, pc);
        Put(v, 12, 16, pc);
        v[16] = 1; v[17] = 6; v[20] = 255;
        Put(v, 18, 456, pc, 2);
        var voice = VoiceScripts.Read(v, SourceOrder.Auto);
        Check(voice.rules.Length == 2 && voice.rules[0].value == 456 && voice.rules[0].choices[0] == -1,
            "voice value and signed choices");
        Check(voice.scriptOffsets[1] == 0 && voice.scriptOffsets[2] == voice.scriptOffsets[0], "empty and shared IDs");
        Put(v, 4, 17, pc);
        Reject(() => VoiceScripts.Read(v, SourceOrder.Auto), "misaligned voice");
        var data = new byte[0x3300];
        Put(data, 0x2ad4, 42, pc);
        Put(data, 0x12c + 32, 3, pc);
        Put(data, 0x12c + 0xb0, 0x1fff9, pc);
        Put(data, 0x2c6c + 0x60, 300, pc);
        Put(data, 0x307c, -2, pc, 2);
        var m = Mission.Read(data, SourceOrder.Auto);
        Check(m.stage == 42 && m.units[0].x == -7 && m.units[0].kind == 3, "mission");
        Check(m.target == -2 && m.waves[0].frames == 300, "wave and goal");
    }

    static void Main()
    {
        Records(false);
        Records(true);
        Archive(Synthetic.GameCube, Synthetic.ZoidsPC, false);
        Archive(Synthetic.ZoidsPC, Synthetic.GameCube, true);
        References(false);
        References(true);
        IKReferences(false);
        IKReferences(true);
        Expressions(false);
        Expressions(true);
        Packets();
        Textures(false);
        Textures(true);
        TplTextures();
        Samples();
        Reject(() => Mission.Read(new byte[0x321c], SourceOrder.Auto), "ambiguous order");
        Reject(() => Mission.Read(new byte[4], SourceOrder.GameCube), "truncated mission");
        Reject(() => VoiceScripts.Read(new byte[3], SourceOrder.Auto), "truncated script");
        Console.WriteLine($"Passed {checks} checks.");
    }
}
