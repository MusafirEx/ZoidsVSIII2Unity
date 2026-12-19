using System;
using System.IO;
using System.Text;

namespace MusafirEx.ZoidsVSIII2Unity
{
    // A bounded view. HSD offsets are relative to its data section, not the file.
    internal sealed class BinaryData
    {
        private readonly byte[] bytes;
        private readonly int origin;
        internal readonly int Length;
        internal readonly bool Little;
        internal const int MaxFileBytes = 128 * 1024 * 1024;

        internal static byte[] Load(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                Require(file.Length <= MaxFileBytes, "File exceeds 128 MiB.");
                int size = (int)file.Length;
                var bytes = reader.ReadBytes(size);
                Require(bytes.Length == size, "File changed during import.");
                return bytes;
            }
        }

        internal BinaryData(byte[] bytes, bool little, int start = 0, int? length = null)
        {
            this.bytes = bytes;
            origin = start;
            Little = little;
            Length = length ?? (bytes.Length - start);
            Require(start >= 0 && Length >= 0 && start <= bytes.Length - Length, "Invalid data section.");
        }

        internal static void Require(bool condition, string error)
        {
            if (!condition) throw new InvalidDataException(error);
        }

        internal void Check(int p, int size)
        {
            if (p < 0 || size < 0 || p > Length - size)
                throw new InvalidDataException($"Range 0x{p:X} + {size} exceeds 0x{Length:X} bytes.");
        }

        internal byte U8(int p)
        {
            Check(p, 1);
            return bytes[origin + p];
        }

        internal int U16(int p) => Little ? U8(p) | U8(p + 1) << 8 : U8(p) << 8 | U8(p + 1);
        internal int I16(int p) => unchecked((short)U16(p));
        internal int I32(int p) => Little ? U16(p) | U16(p + 2) << 16 : U16(p) << 16 | U16(p + 2);
        internal float F32(int p)
        {
            float number = BitConverter.Int32BitsToSingle(I32(p));
            if (float.IsInfinity(number) || float.IsNaN(number))
                throw new InvalidDataException($"Invalid float at 0x{p:X}.");
            return number;
        }

        internal string StringAt(int p)
        {
            Check(p, 1);
            int end = Array.IndexOf(bytes, (byte)0, origin + p, Math.Min(Length - p, 1024));
            Require(end >= 0, "Missing string terminator.");
            return Encoding.ASCII.GetString(bytes, origin + p, end - origin - p);
        }
    }
}
