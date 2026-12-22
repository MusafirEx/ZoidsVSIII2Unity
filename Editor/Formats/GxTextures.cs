using System;
using System.Collections.Generic;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class SurfaceData
    {
        internal int Width, Height, Format;
        internal byte[] Pixels;
        internal byte R = 255, G = 255, B = 255;
        internal float Alpha = 1;
    }

    internal sealed partial class HsdArchive
    {
        internal readonly Dictionary<int, SurfaceData> Materials = new Dictionary<int, SurfaceData>();
        private readonly Dictionary<(int start, int width, int height, int format, int palette), byte[]> decodedTextures =
            new Dictionary<(int, int, int, int, int), byte[]>();

        private SurfaceData Surface(int material, bool textures)
        {
            var s = new SurfaceData();
            if (material < 0) return s;
            try
            {
                int color = Pointer(material + 3 * ptr);
                if (color >= 0)
                {
                    s.R = Data.U8(color + 4);
                    s.G = Data.U8(color + 5);
                    s.B = Data.U8(color + 6);
                    s.Alpha = Data.F32(color + 12);
                }
                if (!textures) return s;
                int tex = Pointer(material + 2 * ptr);
                if (tex < 0) return s;
                int img = Pointer(tex + At(0x4c, 0x58));
                if (img < 0) return s;
                s.Width = Data.U16(img + ptr);
                s.Height = Data.U16(img + ptr + 2);
                s.Format = Data.I32(img + ptr + 4);
                int palette = Pointer(tex + At(0x50, 0x60));
                s.Pixels = Pixels(Required(img), s.Width, s.Height, s.Format, palette);
            }
            catch (InvalidDataException ex) { Warn($"Material 0x{material:X}: {ex.Message}"); }
            return s;
        }

        internal byte[] Pixels(int start, int width, int height, int fmt, int palette = -1)
        {
            Require(width > 0 && width <= 4096 && height > 0 && height <= 4096, "Invalid texture dimensions.");
            Require((fmt >= 0 && fmt <= 6) || (fmt >= 8 && fmt <= 10) || fmt == 14, "Unknown GX texture format.");
            bool indexed = fmt >= 8 && fmt <= 10;
            var key = (start, width, height, fmt, indexed ? palette : -1);
            if (decodedTextures.TryGetValue(key, out byte[] cached)) return cached;

            int pal = 0, palFmt = 0, entries = 0;
            if (indexed)
            {
                Require(palette >= 0, "Missing texture palette.");
                pal = Required(palette);
                palFmt = Data.I32(palette + ptr);
                entries = Data.U16(palette + ptr + 8);
                Require(palFmt >= 0 && palFmt <= 2, "Invalid palette type.");
                gx.Check(pal, 2 * entries);
            }
            var result = GxPixelDecoder.Decode(gx, start, width, height, fmt, pal, palFmt, entries, Warn, ref pixelsLeft);
            decodedTextures.Add(key, result);
            return result;
        }

    }

    internal static class GxPixelDecoder
    {
        private struct Pixel
        {
            internal byte R, G, B, A;
            internal Pixel(int r, int g, int b, int a = 255)
            {
                R = (byte)r; G = (byte)g; B = (byte)b; A = (byte)a;
            }

            internal static Pixel Gray(int i, int a) => new Pixel(i, i, i, a);
            private static int Five(int value) => ((value & 31) << 3) | ((value & 31) >> 2);
            internal static Pixel Color(int bits, int fmt)
            {
                if (fmt == 0) return Gray(bits & 255, bits >> 8);
                if (fmt == 1)
                {
                    int g = (bits >> 5) & 63;
                    return new Pixel(Five(bits >> 11), g << 2 | g >> 4, Five(bits));
                }
                if ((bits & 0x8000) != 0)
                    return new Pixel(Five(bits >> 10), Five(bits >> 5), Five(bits));
                int a = (bits >> 12) & 7;
                return new Pixel((bits >> 8 & 15) * 17, (bits >> 4 & 15) * 17, (bits & 15) * 17,
                    a << 5 | a << 2 | a >> 1);
            }

            internal static Pixel Mix(Pixel a, Pixel b, int weight)
            {
                int other = 8 - weight;
                return new Pixel((weight * a.R + other * b.R) >> 3, (weight * a.G + other * b.G) >> 3,
                    (weight * a.B + other * b.B) >> 3);
            }
        }

        private static Pixel Cmpr(BinaryData gx, int tile, int x, int y)
        {
            int block = tile + ((y >> 2) * 2 + (x >> 2)) * 8;
            int first = gx.U16(block), second = gx.U16(block + 2);
            int index = gx.U8(block + 4 + (y & 3)) >> (6 - 2 * (x & 3)) & 3;
            var a = Pixel.Color(first, 1);
            var b = Pixel.Color(second, 1);
            if (index == 0) return a;
            if (index == 1) return b;
            if (first > second) return Pixel.Mix(a, b, index == 2 ? 5 : 3);
            if (index == 2) return Pixel.Mix(a, b, 4);
            b.A = 0;
            return b;
        }

        // GX block order is top-down. Write bottom-up RGBA for Unity.
        internal static byte[] Decode(BinaryData gx, int start, int width, int height, int fmt,
            int pal, int palFmt, int entries, Action<string> warn, ref int pixelsLeft)
        {
            Require(width > 0 && width <= 4096 && height > 0 && height <= 4096, "Invalid texture dimensions.");
            Require((fmt >= 0 && fmt <= 6) || (fmt >= 8 && fmt <= 10) || fmt == 14, "Unknown GX texture format.");
            if (fmt >= 8 && fmt <= 10)
            {
                Require(entries > 0 && entries <= 16384 && palFmt >= 0 && palFmt <= 2, "Invalid palette.");
                gx.Check(pal, 2 * entries);
            }
            int th = fmt == 0 || fmt == 8 || fmt == 14 ? 8 : 4;
            int tw = th == 8 || fmt == 1 || fmt == 2 || fmt == 9 ? 8 : 4;
            int tileSize = fmt == 6 ? 64 : 32, tiles = (width + tw - 1) / tw;
            gx.Check(start, tileSize * tiles * ((height + th - 1) / th));
            int pixelCount = width * height;
            Require(pixelCount <= pixelsLeft, "Texture budget reached.");
            var result = new byte[width * height * 4];
            bool badIndex = false;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int tile = start + (y / th * tiles + x / tw) * tileSize;
                int i = (y % th) * tw + x % tw;
                int t = tile + i * 2;
                Pixel v;
                switch (fmt)
                {
                    case 0:
                        int c = (gx.U8(tile + (i >> 1)) >> ((1 - (i & 1)) * 4) & 15) * 17;
                        v = Pixel.Gray(c, c); break;
                    case 1: v = Pixel.Gray(gx.U8(tile + i), gx.U8(tile + i)); break;
                    case 2:
                        int raw = gx.U8(tile + i);
                        v = Pixel.Gray((raw & 15) * 17, (raw >> 4) * 17); break;
                    case 3: case 4: case 5: v = Pixel.Color(gx.U16(t), fmt - 3); break;
                    case 6: v = new Pixel(gx.U8(t + 1), gx.U8(t + 32), gx.U8(t + 33), gx.U8(t)); break;
                    case 14: v = Cmpr(gx, tile, x % 8, y % 8); break;
                    default:
                        int idx = fmt == 8 ? (gx.U8(tile + (i >> 1)) >> ((1 - (i & 1)) * 4) & 15)
                            : fmt == 9 ? gx.U8(tile + i) : gx.U16(t) & 0x3fff;
                        if (idx >= entries) { badIndex = true; v = default; }
                        else v = Pixel.Color(gx.U16(pal + idx * 2), palFmt);
                        break;
                }
                int dst = ((height - 1 - y) * width + x) * 4;
                result[dst] = v.R; result[dst + 1] = v.G; result[dst + 2] = v.B; result[dst + 3] = v.A;
            }
            if (badIndex) warn?.Invoke("Out-of-range palette indices were made transparent.");
            pixelsLeft -= pixelCount;
            return result;
        }
    }
}
