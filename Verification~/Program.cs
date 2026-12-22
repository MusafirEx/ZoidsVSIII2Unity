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

    static void Catalogs(bool pc)
    {
        var zoids = new byte[CatalogReader.UnitSize * 4];
        var parts = new byte[CatalogReader.PartSize * 2];
        var bullets = new byte[CatalogReader.ProjectileSize * 2];
        var pilot = new byte[CatalogReader.PilotSize];
        var effect = new byte[CatalogReader.EffectSize];
        int z = CatalogReader.UnitSize, p = CatalogReader.PartSize, b = CatalogReader.ProjectileSize;
        zoids[z + 0x48] = (byte)'x';
        byte[] reserved = { 0x81, 0xA1, 0x8C, 0x87, 0x94, 0xD4, 0x81, 0xA1 };
        Array.Copy(reserved, 0, zoids, z * 2, reserved.Length);
        zoids[z * 2 + 0x48] = (byte)'r';
        byte[] placeholder = { 0x83, 0x5D, 0x83, 0x43, 0x83, 0x68, 0x95, 0xE5, 0x8F, 0x57, 0x92, 0x86 };
        Array.Copy(placeholder, 0, zoids, z * 3, placeholder.Length);
        zoids[z * 3 + 0x48] = (byte)'t';
        parts[p + 0x33] = (byte)'P';
        parts[p + 0x48] = (byte)'w';
        bullets[b] = (byte)'b';
        pilot[0] = (byte)'T';
        Put(zoids, z + 0x74, 1, pc, 2);
        Put(zoids, z + 0x88, 7, pc, 2);
        Put(zoids, z + 0x84, 1, pc, 2);
        Put(zoids, z + 0x98, 10, pc, 2);
        Put(zoids, z + 0x86, -1, pc, 2);
        Put(zoids, z + 0x9C, 9, pc, 2);
        Put(zoids, z + 0x9E, 1, pc, 2);
        Put(zoids, z + 0x7A2, 2, pc, 2);
        Put(zoids, z + 0x7AA, 4, pc, 2);
        Put(zoids, z + 0x7BE, 1, pc, 2);
        Put(parts, p + 0x5C, 1, pc);
        Put(parts, p + 0x60, -1, pc);
        Put(parts, p + 0x6C, 99, pc, 2);
        Put(parts, p + 0xB4, 1, pc, 2);
        Put(bullets, b + 8, 123, pc);
        Put(pilot, 0x20, -3, pc, 2);
        Put(effect, 0xC, 55, pc, 2);
        SourceOrder order = pc ? SourceOrder.ZoidsPC : SourceOrder.GameCube;
        var db = CatalogReader.Read(zoids, parts, bullets, pilot, effect, order);
        var unit = db.zoids[1];
        Check(db.zoids.Length == 4 && db.zoids[0].empty && unit.id == 1 && unit.modelCode == "x", "catalog row IDs");
        Check(unit.defaultParts[0].hasValidMount && unit.defaultParts[0].mountSlot == 7 && unit.defaultParts[9].partId == -1, "paired part/mount IDs");
        Check(unit.superAttackSlot == 9 && unit.superAttackPartId == 1 && unit.defaultColor == 2 &&
            unit.weaponPoints[0] == 4 && unit.mountParts[0] == 1, "unit metadata offsets");
        var part = db.FindPart(unit.defaultParts[0].partId);
        Check(part != null && part.alternateName == "P" && part.englishName == "" && part.power == 99 && part.compatibleZoidIds[0] == 1 &&
            part.bulletIds[1] == -1, "part lookup and signed fields");
        Check(db.FindProjectile(part.bulletIds[0]).damage == 123 && db.FindProjectile(-1) == null &&
            db.FindPart(99) == null, "projectile lookup and bounds");
        Check(db.schemaVersion == 2 && db.zoids[2].reserved && db.zoids[2].recordStatus == "reservedWithModel" &&
            db.zoids[3].placeholder && db.zoids[3].recordStatus == "placeholder", "raw name marker classification");
        Check(unit.defaultParts[0].selectedByDefaultRule && unit.defaultParts[0].mountGroupStatus == "matched" &&
            unit.defaultParts[0].mountGroupIndices[0] == 0, "resolved standard mount");
        Check(unit.defaultParts[8].hasValidMount && !unit.defaultParts[8].selectedByDefaultRule &&
            db.validation.optionNotSelected == 1, "option requires point flag");
        Check(part.bulletReferenceStatus[0] == "resolved" && part.bulletReferenceStatus[1] == "notPositive",
            "reference status");
        Put(zoids, z + 0xBC, 1, pc, 2);
        var selectedOption = CatalogReader.Read(zoids, parts, bullets, pilot, effect, order);
        Check(selectedOption.zoids[1].defaultParts[8].selectedByDefaultRule && selectedOption.validation.optionSelections == 1,
            "option flag selects candidate");
        Check(db.pilots[0].meleePowerBonus == -3 && db.effects[0].wordsAt08[2] == 55, "optional tables");
        Check(CatalogReader.Read(zoids, parts, bullets, null, null, order).pilots.Length == 0, "optional catalogs absent");
        Reject(() => CatalogReader.Read(new byte[3], parts, bullets, null, null, order), "invalid catalog size");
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
        Catalogs(false);
        Catalogs(true);
        Samples();
        Reject(() => Mission.Read(new byte[0x321c], SourceOrder.Auto), "ambiguous order");
        Reject(() => Mission.Read(new byte[4], SourceOrder.GameCube), "truncated mission");
        Reject(() => VoiceScripts.Read(new byte[3], SourceOrder.Auto), "truncated script");
        Console.WriteLine($"Passed {checks} checks.");
    }
}
