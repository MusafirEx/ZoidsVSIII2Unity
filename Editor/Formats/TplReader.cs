using System;
using System.Collections.Generic;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    // Nintendo GX texture palette container. Offsets are absolute, big endian.
    internal static class TplReader
    {
        internal static SurfaceData[] Read(byte[] bytes, Action<string> warn = null)
        {
            var data = new BinaryData(bytes, false);
            Require(data.I32(0) == 0x0020AF30, "Not a supported TPL container.");
            int count = data.I32(4), table = data.I32(8);
            Require(count > 0 && count <= 256, "Invalid TPL image count.");
            data.Check(table, count * 8);
            int budget = 33554432;
            var images = new SurfaceData[count];
            for (int i = 0; i < count; i++)
            {
                int header = data.I32(table + i * 8), palette = data.I32(table + i * 8 + 4);
                data.Check(header, 36);
                var image = new SurfaceData
                {
                    Height = data.U16(header), Width = data.U16(header + 2),
                    Format = data.I32(header + 4)
                };
                int pal = 0, palFmt = 0, entries = 0;
                if (image.Format >= 8 && image.Format <= 10)
                {
                    Require(palette > 0, "Missing TPL palette.");
                    data.Check(palette, 12);
                    entries = data.U16(palette);
                    palFmt = data.I32(palette + 4);
                    pal = data.I32(palette + 8);
                }
                image.Pixels = GxPixelDecoder.Decode(data, data.I32(header + 8),
                    image.Width, image.Height, image.Format, pal, palFmt, entries, warn, ref budget);
                images[i] = image;
            }
            return images;
        }
    }

    internal static class TextureVariants
    {
        // Find the nearest sibling all_tex directory, including parents of low/HG model folders.
        internal static string DirectoryFor(string modelPath)
        {
            string directory = Path.GetDirectoryName(modelPath);
            string candidate = Path.Combine(directory ?? "", "all_tex");
            for (string parent = directory; !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
            {
                string name = Path.GetFileName(parent);
                if (name.Equals("Assets", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Packages", StringComparison.OrdinalIgnoreCase)) break;
                string probe = Path.Combine(parent, "all_tex");
                if (Directory.Exists(probe)) return probe.Replace('\\', '/');
            }
            return candidate.Replace('\\', '/');
        }

        internal static SortedDictionary<string, string> Find(string modelPath)
        {
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            string directory = DirectoryFor(modelPath);
            if (!Directory.Exists(directory)) return result;
            string prefix = Path.GetFileNameWithoutExtension(modelPath) + "_";
            foreach (string file in Directory.GetFiles(directory))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (!Path.GetExtension(file).Equals(".tpl", StringComparison.OrdinalIgnoreCase) ||
                    name.Length != prefix.Length + 1 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                char label = char.ToUpperInvariant(name[name.Length - 1]);
                if (label < 'A' || label > 'Z') continue;
                string key = label.ToString();
                string normalized = file.Replace('\\', '/');
                // Deterministic when files differ only in case.
                if (!result.TryGetValue(key, out string previous) || string.CompareOrdinal(normalized, previous) < 0)
                    result[key] = normalized;
            }
            return result;
        }

        internal static string PathFor(string modelPath, string variant)
        {
            if (string.IsNullOrEmpty(variant) || variant.Length != 1 || variant[0] < 'A' || variant[0] > 'Z')
                throw new InvalidDataException("Invalid texture variant.");
            if (Find(modelPath).TryGetValue(variant, out string path)) return path;
            return DirectoryFor(modelPath) + "/" + Path.GetFileNameWithoutExtension(modelPath) + "_" + variant + ".tpl";
        }
    }
}
