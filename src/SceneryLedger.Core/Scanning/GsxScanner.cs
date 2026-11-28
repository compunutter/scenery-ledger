using System.Text.RegularExpressions;

namespace SceneryLedger.Core.Scanning;

public sealed record GsxProfile(string Icao, string FilePath);

public static partial class GsxScanner
{
    [GeneratedRegex(@"(?im)^\s*icao\s*[=:]\s*([A-Z]{4})\b")]
    private static partial Regex IcaoKeyPattern();

    [GeneratedRegex(@"^[A-Z]{4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingCodePattern();

    private static readonly HashSet<string> IgnoredNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "presets", "settings", "config", "couatl", "gsx", "options", "readme",
    };

    public static IReadOnlyList<GsxProfile> Scan(string? root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return [];

        var found = new List<GsxProfile>();
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories);
        }
        catch (IOException)
        {
            return found;
        }
        catch (UnauthorizedAccessException)
        {
            return found;
        }

        foreach (var file in files)
        {
            var extension = Path.GetExtension(file);
            if (!extension.Equals(".ini", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".py", StringComparison.OrdinalIgnoreCase))
                continue;

            var stem = Path.GetFileNameWithoutExtension(file);
            if (IgnoredNames.Contains(stem))
                continue;

            var codes = new List<string>();
            var leading = LeadingCodePattern().Match(stem.ToUpperInvariant());
            if (leading.Success)
                codes.Add(leading.Value[..4]);

            if (extension.Equals(".ini", StringComparison.OrdinalIgnoreCase))
            {
                string head;
                try
                {
                    head = ReadHead(file, 16 * 1024);
                }
                catch (IOException)
                {
                    continue;
                }

                var keyed = IcaoKeyPattern().Matches(head)
                    .Select(match => match.Groups[1].Value)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (keyed.Count > 20)
                    continue;
                foreach (var code in keyed)
                {
                    if (!codes.Contains(code, StringComparer.Ordinal))
                        codes.Add(code);
                }
            }

            foreach (var code in codes)
                found.Add(new GsxProfile(code, file));
        }

        return found;
    }

    private static string ReadHead(string path, int maxBytes)
    {
        using var stream = File.OpenRead(path);
        var length = (int)Math.Min(maxBytes, stream.Length);
        var buffer = new byte[length];
        var read = stream.Read(buffer, 0, length);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
    }
}
