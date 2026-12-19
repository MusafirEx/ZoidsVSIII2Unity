using System;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    public enum SourceOrder { Auto, GameCube, ZoidsPC }

    [Serializable]
    internal sealed class VoiceRule
    {
        public int offset, flags, kind, value;
        public string condition;
        public int[] choices;
    }

    [Serializable]
    internal sealed class VoiceScripts
    {
        public string layout;
        public int[] scriptOffsets;
        public VoiceRule[] rules;

        private static readonly string[] Conditions =
        {
            "End", "Always", "Pilot", "Model", "Partner pilot", "Partner model",
            "Target pilot", "Target model", "State 1E68", "State 1E64"
        };

        // Keep the actual table. Two IDs can share a start, or start inside a longer sequence.
        internal static VoiceScripts Read(byte[] bytes, SourceOrder order)
        {
            if (order == SourceOrder.Auto)
            {
                VoiceScripts gc = null, pc = null;
                try { gc = Read(bytes, SourceOrder.GameCube); } catch (InvalidDataException) { }
                try { pc = Read(bytes, SourceOrder.ZoidsPC); } catch (InvalidDataException) { }
                Require(gc != null || pc != null, "Invalid voice script header, offset or record size.");
                Require(gc == null || pc == null, "Ambiguous voice script. Choose Source Order.");
                return gc ?? pc;
            }
            var b = new BinaryData(bytes, order == SourceOrder.ZoidsPC);
            int count = b.I32(0);
            Require(count > 0 && count <= 65536, "Invalid voice script count.");
            int start = 4 + 4 * count;
            b.Check(0, start);
            Require((bytes.Length - start) % 8 == 0 && (bytes.Length - start) / 8 <= 131072,
                "Invalid voice record section.");
            var s = new VoiceScripts { layout = order.ToString(), scriptOffsets = new int[count],
                rules = new VoiceRule[(bytes.Length - start) / 8] };
            for (int i = 0; i < count; i++)
            {
                int p = b.I32(4 + 4 * i);
                Require(p == 0 || (p >= start && p < bytes.Length && (p - start) % 8 == 0),
                    $"Invalid offset for script {i}.");
                s.scriptOffsets[i] = p;
            }
            for (int i = 0; i < s.rules.Length; i++)
            {
                int p = start + i * 8, kind = unchecked((sbyte)b.U8(p + 1));
                var rule = new VoiceRule { offset = p, flags = b.U8(p), kind = kind, value = b.U16(p + 2),
                    condition = kind >= 0 && kind < Conditions.Length ? Conditions[kind] : "Unknown",
                    choices = new int[4] };
                for (int n = 0; n < 4; n++) rule.choices[n] = unchecked((sbyte)b.U8(p + 4 + n));
                s.rules[i] = rule;
            }
            return s;
        }
    }

    [Serializable]
    internal sealed class UnitRecord
    {
        public int slot, kind, species, x, heading, z, healthBonus;
        public bool enabled;
        public int[] additionalParts, weaponSlots, weaponParts;
    }

    [Serializable]
    internal sealed class Wave
    {
        public int slot, species, x, z, frames, count;
        public bool active;
    }

    [Serializable]
    internal sealed class Mission
    {
        public string layout;
        public int stage, endKind, endCondition;
        public int target, health, kills, x, z, radius, type, time, holdX, holdZ, holdRadius;
        public UnitRecord[] units;
        public Wave[] waves;

        // .mg has no endian tag. Infer only where the small integer fields disagree.
        private static int Score(BinaryData b)
        {
            int result = 0;
            for (int i = 0; i < 18; i++)
            {
                int p = 0x12c + i * 0x24c;
                if (b.I32(p + 0x20) > 0 && b.I32(p + 0x20) < 32) result++;
                if (b.I32(p + 0xc0) > 0 && b.I32(p + 0xc0) < 4096) result++;
            }
            int stageId = b.I32(0x2ad4);
            return result + (stageId > 0 && stageId < 1024 ? 1 : 0);
        }

        private static int[] Shorts(BinaryData b, int start, int count)
        {
            int[] values = new int[count];
            for (int i = 0; i < count; i++) values[i] = b.I16(start + i * 2);
            return values;
        }

        internal static Mission Read(byte[] bytes, SourceOrder order)
        {
            int size = bytes.Length;
            Require(size == 0x3218 || size == 0x321c || (size >= 0x3248 && size <= 0x3300),
                "Unsupported mission size.");
            if (order == SourceOrder.Auto)
            {
                int delta = Score(new BinaryData(bytes, false)) - Score(new BinaryData(bytes, true));
                Require(delta != 0, "Ambiguous mission. Choose GameCube or ZoidsPC under Source Order.");
                order = delta > 0 ? SourceOrder.GameCube : SourceOrder.ZoidsPC;
            }
            var b = new BinaryData(bytes, order == SourceOrder.ZoidsPC);
            var m = new Mission {
                layout = order.ToString(), stage = b.I32(0x2ad4), endKind = b.I32(0x2aa4),
                endCondition = b.I32(0x2aa8), units = new UnitRecord[18], waves = new Wave[10],
                target = b.I16(0x307c), health = b.I16(0x307e), kills = b.I16(0x3080),
                x = b.I16(0x3082), z = b.I16(0x3084), radius = b.I16(0x3086),
                type = b.I16(0x3088), time = b.I16(0x308a), holdX = b.I16(0x308c),
                holdZ = b.I16(0x308e), holdRadius = b.I16(0x3090)
            };
            for (int i = 0; i < m.units.Length; i++)
            {
                int p = 0x12c + i * 0x24c, info = p + 0xc0;
                m.units[i] = new UnitRecord { slot = i, kind = b.I32(p + 32), enabled = b.U8(p + 0xbc) != 0,
                    species = b.I32(info), x = unchecked((short)b.I32(p + 0xb0)), heading = b.I32(p + 0xb4),
                    z = unchecked((short)b.I32(p + 0xb8)), healthBonus = b.I16(info + 10),
                    additionalParts = Shorts(b, info + 4, 3), weaponSlots = Shorts(b, info + 0x18, 10),
                    weaponParts = Shorts(b, info + 0x2c, 10) };
            }
            for (int i = 0; i < m.waves.Length; i++)
            {
                int p = 0x2c6c + i * 0x68;
                m.waves[i] = new Wave { slot = i, active = b.U8(p) != 0, species = b.I32(p + 4),
                    x = b.I32(p + 0x58), z = b.I32(p + 0x5c), frames = b.I32(p + 0x60), count = b.I32(p + 0x64) };
            }
            return m;
        }
    }
}
