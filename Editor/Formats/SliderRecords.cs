using System;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    [Serializable]
    internal sealed class SliderEntry
    {
        public int index, range, joint, type, min, max;
        public string channel, extraHex;
    }

    [Serializable]
    internal sealed class SliderRecords
    {
        public string layout, orderEvidence, modelPath, rawHex;
        public int byteLength, frontBaseRate, frontBaseLimit, rearBaseRate, rearBaseLimit;
        public bool decoded, vs3;
        public SliderEntry[] sliders;
        public int[] motionIndices, motionFlags, secondaryFlags, damageBytes, flags, vs3Tail;

        internal static bool IsSizeSupported(int size) => size == 0x752 || (size >= 0x70A && size <= 0x732);

        private static string Hex(byte[] bytes, int offset, int count) =>
            BitConverter.ToString(bytes, offset, count).Replace("-", "");

        private static int[] Bytes(BinaryData b, int start, int end)
        {
            if (start >= b.Length) return Array.Empty<int>();
            int[] result = new int[Math.Min(end, b.Length) - start];
            for (int i = 0; i < result.Length; i++) result[i] = b.U8(start + i);
            return result;
        }

        internal static SliderRecords Read(byte[] bytes, SourceOrder order, string evidence, string modelPath)
        {
            Require(bytes.Length <= 65536, "Slider data exceeds 64 KiB.");
            bool supported = IsSizeSupported(bytes.Length);
            var r = new SliderRecords {
                byteLength = bytes.Length, vs3 = bytes.Length == 0x752,
                layout = !supported ? "Unsupported size" : bytes.Length == 0x752 ? "VS III slider data" : "Battle Legends slider layout",
                orderEvidence = evidence, modelPath = modelPath, rawHex = Hex(bytes, 0, bytes.Length),
                decoded = supported && order != SourceOrder.Auto,
                sliders = Array.Empty<SliderEntry>(), motionIndices = Array.Empty<int>(),
                motionFlags = Array.Empty<int>(), secondaryFlags = Array.Empty<int>(),
                damageBytes = Array.Empty<int>(), flags = Array.Empty<int>(), vs3Tail = Array.Empty<int>()
            };
            if (!r.decoded) return r;
            var b = new BinaryData(bytes, order == SourceOrder.ZoidsPC);
            string[] channels = { "Rotation X", "Rotation Y", "Rotation Z", "Scale X", "Scale Y", "Scale Z" };
            r.sliders = new SliderEntry[20];
            for (int i = 0; i < 20; i++)
            {
                int p = i * 16, type = unchecked((sbyte)b.U8(p + 3));
                r.sliders[i] = new SliderEntry {
                    index = i, range = b.U16(p), joint = unchecked((sbyte)b.U8(p + 2)),
                    type = type, min = b.I16(p + 4), max = b.I16(p + 6),
                    channel = type >= 0 && type < channels.Length ? channels[type] : "Unknown",
                    extraHex = Hex(bytes, p + 8, 8)
                };
            }
            r.motionIndices = new int[200];
            for (int i = 0; i < 200; i++) r.motionIndices[i] = b.U16(0x142 + i * 2);
            r.motionFlags = Bytes(b, 0x2D2, 0x39A);
            r.secondaryFlags = Bytes(b, 0x39A, 0x462);
            r.damageBytes = Bytes(b, 0x6BA, 0x702);
            r.frontBaseRate = b.U16(0x702);
            r.frontBaseLimit = b.U16(0x704);
            r.rearBaseRate = b.U16(0x706);
            r.rearBaseLimit = b.U16(0x708);
            r.flags = Bytes(b, 0x70A, 0x712);
            if (r.vs3) r.vs3Tail = Bytes(b, 0x712, 0x752);
            return r;
        }
    }
}
