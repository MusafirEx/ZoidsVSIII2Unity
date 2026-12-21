using System;
using System.Text;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal enum TxtEncoding { Auto, CP932, UTF8 }
    internal static class TextRecords
    {
        internal const int MaxBytes = 1024 * 1024;
        internal static string Decode(byte[] bytes, TxtEncoding mode, out string status)
        {
            if (bytes == null || bytes.Length > MaxBytes) throw new System.IO.InvalidDataException("TXT exceeds the 1 MiB inspection limit.");
            if (mode != TxtEncoding.CP932)
            {
                try
                {
                    if (mode == TxtEncoding.Auto && bytes.Length >= 2 &&
                        ((bytes[0] == 0xff && bytes[1] == 0xfe) || (bytes[0] == 0xfe && bytes[1] == 0xff)))
                    {
                        bool big = bytes[0] == 0xfe;
                        status = big ? "UTF-16 BE (BOM)" : "UTF-16 LE (BOM)";
                        return new UnicodeEncoding(big, true, true).GetString(bytes, 2, bytes.Length - 2);
                    }
                    int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
                    string value = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
                    status = "UTF-8 / ASCII";
                    return value;
                }
                catch (DecoderFallbackException)
                {
                    if (mode == TxtEncoding.UTF8)
                    {
                        status = "Invalid UTF-8; replacement characters shown";
                        return Encoding.UTF8.GetString(bytes);
                    }
                }
            }

            // Preserve literal NUL separators, including when the Windows decoder
            // would otherwise stop marshalling at an embedded NUL.
            StringBuilder text = new StringBuilder();
            status = "CP932 / ASCII";
            int start = 0;
            for (int i = 0; i <= bytes.Length; i++)
            {
                if (i < bytes.Length && bytes[i] != 0) continue;
                string value = PrmCatalog.DecodeCp932(bytes, start, i - start, out string segmentStatus);
                if (segmentStatus.Contains("unavailable") || segmentStatus.Contains("Invalid") || segmentStatus.Contains("Partial"))
                    status = segmentStatus;
                text.Append(value);
                if (i < bytes.Length) text.Append('\0');
                start = i + 1;
            }
            return text.ToString();
        }

        internal static string Display(string value)
        {
            var text = new StringBuilder();
            foreach (char c in value)
            {
                if (char.IsControl(c) && c != '\n' && c != '\r' && c != '\t')
                    text.Append("\\x").Append(((int)c).ToString("X2"));
                else text.Append(c);
            }
            return text.ToString();
        }
    }
}
