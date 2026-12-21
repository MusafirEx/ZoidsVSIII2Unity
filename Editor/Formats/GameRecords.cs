using System;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    public enum SourceOrder { Auto, GameCube, ZoidsPC }

    // Resolve IDP filenames against the user's own local catalog. The record
    // index is the ID; no roster names or game data are bundled in the package.
    internal static class PrmCatalog
    {
        internal const int RecordSize = 0x7FC;
        internal static bool TryId(string path, out int id)
        {
            id = -1;
            string parent = Path.GetDirectoryName(path);
            string folder = Path.GetFileName(parent);
            string zoid = Path.GetFileName(Path.GetDirectoryName(parent));
            string stem = Path.GetFileNameWithoutExtension(path);
            if (!string.Equals(folder, "idp", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(zoid, "zoid", StringComparison.OrdinalIgnoreCase) ||
                !stem.StartsWith("zoid_", StringComparison.OrdinalIgnoreCase)) return false;
            string digits = stem.Substring(5);
            return digits.Length >= 3 && digits.Length <= 5 &&
                int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id);
        }

        internal static string CatalogPath(string prmPath)
        {
            string zoidDir = Path.GetDirectoryName(Path.GetDirectoryName(prmPath));
            string root = Path.GetDirectoryName(zoidDir);
            string etc = ExistingChild(root, "etc", true);
            return ExistingChild(etc, "n_Zoid.dat", false).Replace('\\', '/');
        }

        internal static string ModelPath(string prmPath, string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            foreach (char c in code)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') &&
                    !(c >= '0' && c <= '9') && c != '_' && c != '-') return null;
            return ExistingChild(Path.GetDirectoryName(Path.GetDirectoryName(prmPath)), code + ".dat", false).Replace('\\', '/');
        }

        private static string ExistingChild(string parent, string name, bool directory)
        {
            string fallback = Path.Combine(parent, name);
            try
            {
                if (!Directory.Exists(parent)) return fallback;
                var candidates = directory ? Directory.EnumerateDirectories(parent) : Directory.EnumerateFiles(parent);
                foreach (string path in candidates)
                    if (string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase)) return path;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return fallback;
        }

        private static string FixedAscii(byte[] bytes, int offset, int length)
        {
            int end = offset;
            while (end < offset + length && bytes[end] != 0) end++;
            return System.Text.Encoding.ASCII.GetString(bytes, offset, end - offset).Trim();
        }

        internal static void ReadRecord(byte[] record, out string english, out string model)
        {
            Require(record.Length == RecordSize, "Invalid Zoid catalog record size.");
            english = FixedAscii(record, 0x1F, 0x15);
            model = FixedAscii(record, 0x48, 8);
        }

        internal static bool TryRead(string catalogPath, int id, out string english, out string model, out string status)
        {
            english = model = "";
            status = "Catalog not found";
            try
            {
                if (!File.Exists(catalogPath)) return false;
                using (var stream = File.OpenRead(catalogPath))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length <= 0 || stream.Length > BinaryData.MaxFileBytes ||
                        stream.Length % RecordSize != 0)
                    { status = "Unsupported catalog size/layout"; return false; }
                    if (id < 0 || id >= stream.Length / RecordSize)
                    { status = "ID outside catalog"; return false; }
                    stream.Seek((long)id * RecordSize, SeekOrigin.Begin);
                    byte[] record = reader.ReadBytes(RecordSize);
                    if (record.Length != RecordSize) { status = "Truncated catalog record"; return false; }
                    ReadRecord(record, out english, out model);
                    status = string.IsNullOrEmpty(english) && string.IsNullOrEmpty(model) ? "Empty catalog entry" : "Matched local catalog record";
                    return true;
                }
            }
            catch (IOException ex) { status = "Catalog read failed: " + ex.Message; return false; }
            catch (UnauthorizedAccessException ex) { status = "Catalog read failed: " + ex.Message; return false; }
        }
    }

    // Headerless control-parameter records. Offsets describe the binary schema;
    // unknown words are retained as raw values rather than assigning invented meaning.
    [Serializable]
    internal sealed class PrmWord
    {
        public int offset, integer;
        public string name, group, hex, floatText;
    }

    [Serializable]
    internal sealed class PrmParameters
    {
        public string layout, orderEvidence, rawHex;
        public int idpId = -1;
        public string catalogPath, catalogName, catalogModel, catalogModelPath, catalogStatus;
        public int byteLength;
        public bool decoded, hasVs3Extension;
        public PrmWord[] words;

        internal static bool IsSizeSupported(long size) => size >= 0x310 && size <= 65536;

        // PRM has no identifying header. A verified sibling model header is
        // evidence of byte order, not a guarantee if files are mixed manually.
        internal static SourceOrder ModelOrder(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length < 32 || stream.Length > BinaryData.MaxFileBytes) return SourceOrder.Auto;
                    byte[] header = reader.ReadBytes(32);
                    if (header.Length != 32) return SourceOrder.Auto;
                    var le = new BinaryData(header, true);
                    bool pc = le.I32(24) == 0x4834365a;
                    var b = pc ? le : new BinaryData(header, false);
                    if (b.I32(0) != stream.Length || b.I32(4) <= 0 || b.I32(4) > stream.Length - 32)
                        return SourceOrder.Auto;
                    return pc ? SourceOrder.ZoidsPC : SourceOrder.GameCube;
                }
            }
            catch (IOException) { return SourceOrder.Auto; }
            catch (UnauthorizedAccessException) { return SourceOrder.Auto; }
        }

        private static readonly string[] Movement = {
            "Max center roll", "Unknown 009C", "Unknown 00A0", "Unknown 00A4",
            "Animation 6 rate", "Max reverse speed", "Animation 3 rate", "Animation 4 minimum speed",
            "Animation 4 rate", "Base max speed", "Animation 5 rate", "Max steer",
            "Max base yaw", "Max face yaw", "Step launch Y", "Acceleration", "Deceleration",
            "Stick turn rate", "Sweep radius", "Max unsupported frames", "Unknown float 00E8",
            "Unknown float 00EC", "Unknown float 00F0", "Unknown 00F4", "Unknown 00F8",
            "Sweep joint index", "Unknown 0100"
        };

        private static void Describe(int offset, out string group, out string name)
        {
            group = "Raw / unknown"; name = $"Unknown 0x{offset:X4}";
            if (offset < 0x58) { group = "Ground modes"; name = $"Ground mode {offset / 4}"; }
            else if (offset >= 0x98 && offset <= 0x100)
            { group = "Movement / animation"; name = Movement[(offset - 0x98) / 4]; }
            else if (offset >= 0x140 && offset < 0x190)
            { group = "Action parameters"; name = $"Unknown action {(offset - 0x140) / 4}"; }
            else if (offset == 0x190) { group = "Action parameters"; name = "Attack chain length"; }
            else if (offset >= 0x194 && offset < 0x2D4)
            {
                group = "Camera mounts";
                int index = (offset - 0x194) / 16, field = (offset - 0x194) % 16 / 4;
                name = $"Camera {index}: " + new[] { "Joint slot", "Angle", "Distance", "Height" }[field];
            }
            else
            {
                switch (offset)
                {
                    case 0x2E4: group = "Action parameters"; name = "Pull range offset"; break;
                    case 0x2EC: group = "Action parameters"; name = "Damage 3 launch scale"; break;
                    case 0x2F0: group = "Action parameters"; name = "Down input frames"; break;
                    case 0x2F4: group = "Action parameters"; name = "Max down frames"; break;
                    case 0x308: group = "Movement / animation"; name = "Detail distance"; break;
                    case 0x310: group = "VS III extension"; name = "Stop slide deceleration factor"; break;
                    case 0x314: group = "VS III extension"; name = "Step timer"; break;
                    case 0x338: group = "VS III extension"; name = "Flight B speed increment"; break;
                    case 0x33C: group = "VS III extension"; name = "Flight B deceleration"; break;
                }
            }
        }

        internal static PrmParameters Read(byte[] bytes, SourceOrder order, string evidence = "")
        {
            Require(IsSizeSupported(bytes.Length), "PRM size outside supported range (0x310–0x10000).");
            var result = new PrmParameters
            {
                byteLength = bytes.Length,
                hasVs3Extension = bytes.Length >= 0x340,
                decoded = order != SourceOrder.Auto,
                layout = order == SourceOrder.Auto ? "Byte order unresolved" : order.ToString(),
                orderEvidence = evidence,
                rawHex = BitConverter.ToString(bytes).Replace("-", ""),
                words = Array.Empty<PrmWord>()
            };
            if (!result.decoded) return result;
            var b = new BinaryData(bytes, order == SourceOrder.ZoidsPC);
            var words = new System.Collections.Generic.List<PrmWord>();
            // Converter swaps the first 0x310 bytes, plus four VS III words.
            // Do not interpret the unswapped gaps or arbitrary trailing bytes.
            for (int offset = 0; offset < 0x310; offset += 4)
                Add(offset);
            if (result.hasVs3Extension)
                foreach (int offset in new[] { 0x310, 0x314, 0x338, 0x33C }) Add(offset);
            result.words = words.ToArray();
            return result;

            void Add(int offset)
            {
                int value = b.I32(offset);
                Describe(offset, out string group, out string name);
                var word = new PrmWord { offset = offset, integer = value, group = group, name = name, hex = $"0x{unchecked((uint)value):X8}" };
                if (offset >= 0xE8 && offset <= 0xF0)
                    word.floatText = BitConverter.Int32BitsToSingle(value).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                words.Add(word);
            }
        }
    }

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
