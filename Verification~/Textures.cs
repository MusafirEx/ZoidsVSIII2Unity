using System;
using MusafirEx.ZoidsVSIII2Unity;
using MusafirEx.ZoidsVSIII2Unity.Tests;

internal static partial class Program
{
    // Reference values from gxt_decode (ZoidsPC 8aa3c2cd), with rows reversed for Unity.
    // The non-aligned extent exercises both partial blocks and multiple tile columns.
    static void TplTextures()
    {
        var bytes = Synthetic.RedTpl();
        var decoded = TplReader.Read(bytes);
        Check(decoded.Length == 1 && decoded[0].Width == 2 && decoded[0].Height == 2 &&
            decoded[0].Format == 4 && decoded[0].Pixels.Length == 16, "TPL descriptor");
        for (int i = 0; i < 16; i += 4)
            Check(decoded[0].Pixels[i] == 255 && decoded[0].Pixels[i + 1] == 0 &&
                decoded[0].Pixels[i + 2] == 0 && decoded[0].Pixels[i + 3] == 255, "TPL RGB565 red");
        Reject(() => TplReader.Read(new byte[12]), "TPL magic");
        Put(bytes, 28, 90);
        Reject(() => TplReader.Read(bytes), "TPL truncated texture");
    }

    static void Textures(bool pc)
    {
        int[] formats = { 0,1,2,3,4,5,6,8,9,10,14 };
        uint[] reference = { 2677025920,540310720,370248622,312711659,3007667165,3027376361,
            2285016854,53279723,3182062667,438586977,4007942434 };
        var bytes = Convert.FromBase64String(pc ? Synthetic.ZoidsPC : Synthetic.GameCube);
        var archive = new HsdArchive(bytes);
        // Reuse an existing relocated field as the palette pointer for this isolated test.
        int ptr = pc ? 8 : 4;
        int slot = archive.Models[0].Root + 2 * ptr;
        int start = pc ? 448 : 32;
        int palette = start + 384;
        Check(palette + 512 <= archive.Data.Length && slot + ptr + 10 <= start, "fixture scratch range");
        Put(bytes, 32 + slot, palette, pc);
        Put(bytes, 32 + slot + ptr + 8, 256, pc, 2);
        for (int i = 0; i < 512; i++) bytes[32 + palette + i] = (byte)(i * 139 + 23);
        for (int n = 0; n < formats.Length; n++)
        {
            int fmt = formats[n];
            Put(bytes, 32 + slot + ptr, fmt % 3, pc);
            for (int i = 0; i < 384; i++)
                bytes[32 + start + i] = (byte)((i * 43 + 17) & (fmt == 10 && i % 2 == 0 ? 192 : 255));
            var decoded = archive.Pixels(start, 9, 7, fmt, slot);
            Check(ReferenceEquals(decoded, archive.Pixels(start, 9, 7, fmt, slot)), "shared decoded texture");
            uint check = 0;
            foreach (byte b in decoded) check = unchecked(check * 31 + b);
            Check(check == reference[n], $"GX {fmt} in {archive.Layout}: got {check}, expected {reference[n]}");
        }
    }
}
