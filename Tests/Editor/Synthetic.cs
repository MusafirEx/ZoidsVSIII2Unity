// Generated from Verification~/fixture.py. A triangle and a weighted strip.
namespace MusafirEx.ZoidsVSIII2Unity.Tests
{
    internal static class Synthetic
    {
        internal static byte[] RedTpl()
        {
            var bytes = new byte[96];
            void Put(int p, int value, int width = 4)
            {
                for (int i = 0; i < width; i++) bytes[p + width - 1 - i] = (byte)(value >> (8 * i));
            }
            Put(0, 0x0020AF30); Put(4, 1); Put(8, 12);
            Put(12, 20); Put(16, 0);
            Put(20, 2, 2); Put(22, 2, 2); Put(24, 4); Put(28, 64);
            for (int p = 64; p < 96; p += 2) Put(p, 0xf800, 2);
            return bytes;
        }

        // Add a sibling to the animated control joint, with an active cross-branch
        // position reference. This is wholly synthetic, not game data.
        internal static byte[] WithReference(bool pc)
        {
            byte[] source = System.Convert.FromBase64String(pc ? ZoidsPC : GameCube);
            int Read(int pos)
            {
                int v = 0;
                for (int i = 0; i < 4; i++) v |= source[pos + (pc ? i : 3 - i)] << (8 * i);
                return v;
            }
            int size = Read(4), count = Read(8), ptr = pc ? 8 : 4;
            int sibling = size, reference = size + (pc ? 96 : 64);
            int extra = reference - size + (pc ? 24 : 12);
            var bytes = new byte[source.Length + extra + 12];
            void Put(int pos, int value)
            {
                for (int i = 0; i < 4; i++) bytes[pos + (pc ? i : 3 - i)] = (byte)(value >> (8 * i));
            }
            System.Array.Copy(source, 0, bytes, 0, 32 + size);
            System.Array.Copy(source, 32 + size, bytes, 32 + size + extra, count * 4);
            System.Array.Copy(source, 32 + size + count * 4, bytes,
                32 + size + extra + (count + 3) * 4, source.Length - (32 + size + count * 4));
            int child = pc ? 32 : 64;
            int nextSlot = child + 3 * ptr;
            int refSlot = sibling + (pc ? 0x58 : 0x3c);
            int targetSlot = reference + (pc ? 16 : 8);
            Put(32 + nextSlot, sibling);
            Put(32 + refSlot, reference);
            Put(32 + reference + ptr, unchecked((int)0x90000001));
            Put(32 + targetSlot, child);
            for (int i = 0; i < 3; i++) Put(32 + sibling + 5 * ptr + 12 + i * 4, 0x3f800000);
            Put(32 + size + extra + count * 4, nextSlot);
            Put(32 + size + extra + (count + 1) * 4, refSlot);
            Put(32 + size + extra + (count + 2) * 4, targetSlot);
            Put(0, bytes.Length); Put(4, size + extra); Put(8, count + 3);
            return bytes;
        }

        // A sibling two-segment chain targets the existing animated synthetic joint.
        internal static byte[] WithIK(bool pc, bool limit = false)
        {
            byte[] source = System.Convert.FromBase64String(pc ? ZoidsPC : GameCube);
            int Read(int pos)
            {
                int v = 0;
                for (int i = 0; i < 4; i++) v |= source[pos + (pc ? i : 3 - i)] << (8 * i);
                return v;
            }
            int size = Read(4), count = Read(8), ptr = pc ? 8 : 4;
            int jointSize = pc ? 96 : 64, descriptorSize = pc ? 24 : 12;
            int a = size, b = a + jointSize, e = b + jointSize;
            int ra = e + jointSize, rb = ra + descriptorSize, re = rb + descriptorSize;
            int hintA = re + descriptorSize, hintB = hintA + 8;
            int limitRef = hintB + 8;
            int extra = limitRef + (limit ? descriptorSize : 0) - size;
            int target = pc ? 32 : 64, refOffset = pc ? 0x58 : 0x3c;
            int payload = pc ? 16 : 8;
            int[] slots = { target + 3 * ptr, a + 2 * ptr, b + 2 * ptr, a + refOffset,
                b + refOffset, e + refOffset, ra + payload, rb + payload, re + payload };
            int[] addresses = { a, b, e, ra, rb, re, hintA, hintB, target };
            if (limit)
            {
                System.Array.Resize(ref slots, slots.Length + 1);
                System.Array.Resize(ref addresses, addresses.Length + 1);
                slots[slots.Length - 1] = rb;
                addresses[addresses.Length - 1] = limitRef;
            }
            var bytes = new byte[source.Length + extra + slots.Length * 4];
            void Put(int pos, int value)
            {
                for (int i = 0; i < 4; i++) bytes[pos + (pc ? i : 3 - i)] = (byte)(value >> (8 * i));
            }
            System.Array.Copy(source, 0, bytes, 0, 32 + size);
            System.Array.Copy(source, 32 + size, bytes, 32 + size + extra, count * 4);
            System.Array.Copy(source, 32 + size + count * 4, bytes,
                32 + size + extra + (count + slots.Length) * 4, source.Length - (32 + size + count * 4));
            for (int i = 0; i < slots.Length; i++)
            {
                Put(32 + slots[i], addresses[i]);
                Put(32 + size + extra + (count + i) * 4, slots[i]);
            }
            foreach (int j in new[] { a, b, e })
                for (int i = 0; i < 3; i++) Put(32 + j + 5 * ptr + 12 + i * 4, 0x3f800000);
            Put(32 + a + ptr, 1 << 21);
            Put(32 + b + ptr, 2 << 21);
            Put(32 + e + ptr, 3 << 21);
            Put(32 + ra + ptr, unchecked((int)0xC0000001));
            Put(32 + rb + ptr, unchecked((int)0xC0000001));
            Put(32 + re + ptr, unchecked((int)0x90000001));
            Put(32 + hintA, 0x40400000); // length 3
            Put(32 + hintB, 0x40800000); // length 4
            if (limit)
            {
                Put(32 + limitRef + ptr, unchecked((int)0xA0000005));
                Put(32 + limitRef + payload, 0); // minimum bend angle 0 degrees
            }
            Put(0, bytes.Length); Put(4, size + extra); Put(8, count + slots.Length);
            return bytes;
        }

        internal static byte[] WithExpression(bool pc, bool rotation = false)
        {
            byte[] source = System.Convert.FromBase64String(pc ? ZoidsPC : GameCube);
            int Read(int pos)
            {
                int v = 0;
                for (int i = 0; i < 4; i++) v |= source[pos + (pc ? i : 3 - i)] << (8 * i);
                return v;
            }
            int size = Read(4), count = Read(8), ptr = pc ? 8 : 4;
            int joint = size, robj = joint + (pc ? 96 : 64);
            int expr = robj + (pc ? 24 : 12), args = expr + 2 * ptr, code = args + 4 * ptr;
            int limit = code + 16;
            int extra = limit + (rotation ? (pc ? 24 : 12) : 0) - size, control = pc ? 32 : 64;
            int[] slots = {control + 3 * ptr, joint + (pc ? 0x58 : 0x3c),
                robj + (pc ? 16 : 8), expr, expr + ptr, args + ptr};
            int[] addresses = {joint, robj, expr, code, args, control};
            if (rotation)
            {
                System.Array.Resize(ref slots, slots.Length + 1);
                System.Array.Resize(ref addresses, addresses.Length + 1);
                slots[slots.Length - 1] = robj;
                addresses[addresses.Length - 1] = limit;
            }
            var bytes = new byte[source.Length + extra + slots.Length * 4];
            void Put(int pos, int val)
            {
                for (int i = 0; i < 4; i++) bytes[pos + (pc ? i : 3 - i)] = (byte)(val >> (8 * i));
            }
            System.Array.Copy(source, 0, bytes, 0, 32 + size);
            System.Array.Copy(source, 32 + size, bytes, 32 + size + extra, count * 4);
            System.Array.Copy(source, 32 + size + count * 4, bytes,
                32 + size + extra + (count + slots.Length) * 4, source.Length - (32 + size + count * 4));
            for (int i = 0; i < slots.Length; i++)
            {
                Put(32 + slots[i], addresses[i]);
                Put(32 + size + extra + (count + i) * 4, slots[i]);
            }
            for (int i = 0; i < 3; i++) Put(32 + joint + 5 * ptr + 12 + i * 4, 0x3f800000);
            Put(32 + robj + ptr, unchecked((int)0xB0000008)); // scale X
            Put(32 + args, 0x10); // input local translation X
            byte[] program = {2, 0, 0, 6, 0x40, 0, 0, 0, 0x19, 1}; // argument times 2
            if (rotation)
            {
                // Control has source X=0, Y=180 degrees: quaternion decomposition
                // can represent the same orientation with X=180, Y=0, Z=180.
                Put(32 + control + 5 * ptr, 0);
                Put(32 + control + 5 * ptr + 4, 0x40490fdb);
                Put(32 + control + 5 * ptr + 8, 0);
                Put(32 + joint + 5 * ptr + 4, 0x40490fdb);
                Put(32 + robj + ptr, unchecked((int)0xB0000001)); // rotation X
                Put(32 + args, 1); // input local X angle
                Put(32 + limit + ptr, unchecked((int)0xA0000004)); // Y maximum
                Put(32 + limit + (pc ? 16 : 8), 0x41f00000); // 30 degrees
                program = new byte[] {2, 0, 0, 1};
            }
            System.Array.Copy(program, 0, bytes, 32 + code, program.Length);
            Put(0, bytes.Length); Put(4, size + extra); Put(8, count + slots.Length);
            return bytes;
        }

        internal const string GameCube =
            "AAAEYwAAA6AAAAAfAAAAAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAD+AAAA/gAAA" +
            "P4AAAAAAAAAAAAAAAAAAAAAAAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAKgAAAAAAAAAAAAAAAA/gAAAP4AAAD+AAABAAAAA" +
            "AAAAAAAAAAAAAAIwAAAAAAAAAJAAAAAAAAAAAAAAAAAAAACYAAAAAAAAAAAAAAMgAAAAAAAAAAAAAAAAAAAAAAAAAmAAAAC4" +
            "AAAAAAAAANAAAADoAAAAAQAAAaAAAAAAAAAAAAAAAAAAAADoIAAAAQAAAcAAAAHgAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAA" +
            "AAAACQAAAAIAAAABAAAAAwEAAAYAAAFgAAAACgAAAAEAAAAAAAAAAQAAAAAAAAAAAAAADQAAAAMAAAABAAAAAwEAAAQAAAF4" +
            "AAAA/wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIAAAAAAAAAAgAAAAIAAgAAAAAAAAACAAAAAAACAAIAAgAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAJAAAwAAAABAAAAAAQAAQAABAAIAAEAAAgAAAAAAAAAAmAAEAAAAAEAAAAABAABAAAEAAgAAQAAC" +
            "AAMAAEAAAwAAAAHoAAAAAAAAAAA+gAAAAAAAQD9AAAAAAAAAAAAAAD+AAAAAAAAAAAAAAAAAAAAAAAAAP4AAAAAAAAAAAAAA" +
            "AAAAAAAAAAA/gAAAAAAAAD+AAAAAAAAAAAAAAMAAAAAAAAAAP4AAAAAAAAAAAAAAAAAAAAAAAAA/gAAAAAAAAAAAAAAAAAAA" +
            "AAACeAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAALUAAAAAAAAAAAAAAAAAAADAAACAAIAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAD4AAfgAAAAAAAf//8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAygAAAAAAAADPAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAA1AAAAAAAAAAACAAAABAwAAAAAADYAAAAAAAAAN0AAAABgAAAAAFIQAAAAADiAAAAAAAAAAKAAAAAAMAAAAAAAOQ" +
            "EgQABhAAAAASAAAAAAbbD8k/AAAAAAAAAAAACAAAADgAAABQAAAAeAAAAIAAAACQAAAAmAAAAJwAAACwAAAAtAAAALwAAADA" +
            "AAAAyAAAANgAAADgAAAA5AAAARQAAAFEAAAB4AAAAegAAAHwAAACaAAAAsQAAALUAAADIAAAAygAAANEAAADWAAAA2AAAANw" +
            "AAADhAAAAIAAAAAAAAAAQAAAAAtzY2VuZV9kYXRhAG10cF8wX2pvaW50AA==";
        internal const string ZoidsPC =
            "IwYAAGAFAAAfAAAAAgAAAAAAAAAAAAAAWjY0SAEAAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAsAAAAAAAAAAAAAAAAAAAAAAAAAAAAIA/AACAPwAAgD8AAABAAAAAAAAAAAAAAAAA" +
            "4AAAAAAAAAAAAAAAAAAAAJAAAAAAAAAAAAAAAAAAAAAQAQAAAAAAAHABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAACoAQAAAAAAANgBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAMAAAAAAAACAPwAAAAAAAAAA" +
            "AAAAAAAAAAAAAIA/AAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIA/" +
            "AACAPwAAgD8AAAAAAAAAAAAAAAAAAAAAIAIAAAAAAAAAAAAAAAAAAIABAAAAAAAAAAAAAAAAAABQAgAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHgCAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAADwAgAAAAAAACADAAAAAAAAAAABAAAAAADAAwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AACAPwAAAAAAAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAAAAAAAAAAAAAOADAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD4AwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAgAwAAAAAAAAAgAQAAAAAAIAQAAAAAAABABAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "CQAAAAIAAAABAAAAAwAAAAEABgAAAAAAgAQAAAAAAAAKAAAAAQAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAA0AAAADAAAA" +
            "AQAAAAMAAAABAAQAAAAAAKAEAAAAAAAA/wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACQAAMAAAAAQAAAAAEAAEAA" +
            "AQACAABAAAIAAAAAAAAAAAAAACAAAMBAyAQAAAAAAAAAAAAAAAAAAAAFAAAAAAAAAgACAAQAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAACYAAQAAAAAQAAAAAEAAEAAAQACAABAAAIAAwAAQAADAFAEAAAAAAAAAAAAAAAAAAAQAQAAAAAAAAAAgD4AAAAA" +
            "IAAAAAAAAAAAAEA/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAAAAAACAAAAAgACAAAAAAAAAAAAAAAAAAAAAgAA" +
            "AAAAAgACAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgBQAAAAAAAAYAAAAAAAAABSEAAAAAAABABQAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAPgAB+AAAAAAAB///wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAKAAAAAAAAAAMAAAAAAAAA" +
            "SAUAAAAAAAASBAAGEAAAABIAAAAABtsPyT8AAAAAAAAAAAAAAAAAAAAAAABAAAAAcAAAAIAAAACQAAAAmAAAAMAAAADIAAAA" +
            "IAEAAGABAABwAQAAgAEAALgBAADgAQAA6AEAAPgBAABgAgAA0AIAAAADAAAQAwAAGAMAAFgDAACYAwAA6AMAAPgDAABABAAA" +
            "UAQAAGAEAADIBAAA4AQAADgFAAAAAAAAAAAAACAAAAALAAAAc2NlbmVfZGF0YQBtdHBfMF9qb2ludAA=";
    }
}
