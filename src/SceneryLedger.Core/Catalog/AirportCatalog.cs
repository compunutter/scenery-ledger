using System.Globalization;
using System.IO.Compression;
using System.Reflection;

namespace SceneryLedger.Core.Catalog;

public sealed record AirportInfo(
    string Icao,
    string Name,
    double Latitude,
    double Longitude,
    string Country,
    string Municipality);

public sealed class AirportCatalog
{
    private readonly Dictionary<string, AirportInfo> _byIcao;

    public AirportCatalog(IEnumerable<AirportInfo> airports)
    {
        _byIcao = new Dictionary<string, AirportInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var airport in airports)
        {
            if (airport.Icao.Length == 4)
                _byIcao[airport.Icao.ToUpperInvariant()] = airport;
        }
    }

    public int Count => _byIcao.Count;

    public bool Contains(string icao) => _byIcao.ContainsKey(icao);

    public bool TryGet(string icao, out AirportInfo info) => _byIcao.TryGetValue(icao, out info!);

    public static AirportCatalog LoadEmbedded()
    {
        var assembly = typeof(AirportCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("SceneryLedger.Core.airports.tsv.gz")
            ?? throw new InvalidOperationException("Embedded airport catalogue was not found.");
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var list = new List<AirportInfo>(20000);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#')
                continue;
            var parts = line.Split('\t');
            if (parts.Length < 6)
                continue;
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat))
                continue;
            if (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                continue;
            list.Add(new AirportInfo(parts[0], parts[1], lat, lon, parts[4], parts[5]));
        }

        return new AirportCatalog(list);
    }
}

public static class NameCleaner
{
    private static readonly string[] Suffixes =
    [
        " International Airport",
        " Intl Airport",
        " International",
        " Airport",
        " Airfield",
        " Aerodrome",
        " Airstrip",
        " Air Base",
        " Airbase",
        " Heliport",
        " Helipad",
    ];

    public static string Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        var cleaned = name.Trim();
        var changed = true;
        while (changed && cleaned.Length > 0)
        {
            changed = false;
            foreach (var suffix in Suffixes)
            {
                if (cleaned.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && cleaned.Length > suffix.Length + 1)
                {
                    cleaned = cleaned[..^suffix.Length].Trim(' ', '-', ',');
                    changed = true;
                }
            }
        }

        return cleaned.Length == 0 ? name.Trim() : cleaned;
    }
}
