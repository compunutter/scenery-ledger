using System.Text;

namespace SceneryLedger.Core.Scanning;

internal static class TextFiles
{
    public static string ReadString(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes);
        if (LooksLikeUtf16Le(bytes))
            return Encoding.Unicode.GetString(bytes);

        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        // Replacement fallback: a Windows-1252 byte inside an otherwise UTF-8 manifest must not abort the scan.
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static bool LooksLikeUtf16Le(byte[] bytes)
    {
        if (bytes.Length < 8 || (bytes.Length % 2) != 0)
            return false;

        var pairs = Math.Min(bytes.Length, 64) / 2;
        var zeros = 0;
        for (var i = 0; i < pairs; i++)
        {
            if (bytes[(i * 2) + 1] == 0 && bytes[i * 2] is >= 9 and <= 126)
                zeros++;
        }

        return zeros >= (pairs * 3) / 4;
    }
}
