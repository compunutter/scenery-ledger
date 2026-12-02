using System.Reflection;

namespace SceneryLedger.Core.Catalog;

/// <summary>
/// Airports whose OurAirports runway is at least 60 m wide and 2,440 m long.
/// That is a hint, not an official aerodrome reference code: some Code F airports
/// (Heathrow, for example) have narrower runways and are absent.
/// </summary>
public static class CodeFCatalog
{
    private static readonly Lazy<HashSet<string>> Codes = new(Load);

    public static bool Contains(string icao) =>
        !string.IsNullOrWhiteSpace(icao) && Codes.Value.Contains(icao.Trim().ToUpperInvariant());

    private static HashSet<string> Load()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        using var stream = typeof(CodeFCatalog).Assembly.GetManifestResourceStream("SceneryLedger.Core.code-f.txt");
        if (stream is null)
            return set;

        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var code = line.Trim().ToUpperInvariant();
            if (code.Length == 4 && code.All(char.IsLetter))
                set.Add(code);
        }

        return set;
    }
}
