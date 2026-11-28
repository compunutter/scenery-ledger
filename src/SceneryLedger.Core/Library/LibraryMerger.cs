using SceneryLedger.Core.Catalog;
using SceneryLedger.Core.Scanning;

namespace SceneryLedger.Core.Library;

public sealed class AirportRow
{
    public required string Key { get; init; }
    public required string Icao { get; init; }
    public required string Name { get; init; }
    public required string NameBaseline { get; init; }
    public required string Region { get; init; }
    public string Municipality { get; init; } = "";
    public string Country { get; init; } = "";
    public bool Premium { get; init; }
    public bool PremiumBaseline { get; init; }
    public bool Gsx { get; init; }
    public bool GsxBundled { get; init; }
    public string CodeF { get; init; } = "";
    public string CodeFBaseline { get; init; } = "";
    public string Developer { get; init; } = "";
    public string Version { get; init; } = "";
    public string Url { get; init; } = "";
    public string UrlBaseline { get; init; } = "";
    public string Notes { get; init; } = "";
    public string NotesBaseline { get; init; } = "";
    public string Tag { get; init; } = "";
    public string TagBaseline { get; init; } = "";
    public string Source { get; init; } = "";
    public bool BuiltIn { get; init; }
    public bool Linked { get; init; }
    public bool Disabled { get; init; }
    public bool Wishlist { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public string PackagePath { get; init; } = "";
    public string PackageName { get; init; } = "";
    public string ContentType { get; init; } = "";
    public string GsxProfileFiles { get; init; } = "";
}

public static class PremiumHeuristic
{
    private static readonly string[] PaywareMarkers =
    [
        "inibuilds", "ini builds", "ini-builds", "gaya", "simwings", "sim-wings", "aerosoft",
        "sofly", "uk2000", "burning blue", "flyxsim", "flytampa", "flightbeam", "flight beam",
        "mkstudios", "mk studios", "mk-studios", "justsim", "just sim", "digital design",
        "jetstreamdesigns", "jetstream designs", "latinvfr", "latin vfr", "orbx", "fsdreamteam",
        "fsdt", "drzewiecki", "pyreegue", "imaginesim", "nimbus", "amsim", "verticalsim",
        "taxi2gate", "golden jet", "shortfinal", "pacsim", "sim-wings", "australia professional",
    ];

    public static bool Infer(string creator, string folderName, string? url, string source)
    {
        var blob = $"{creator} {folderName} {url}".ToLowerInvariant();
        if (blob.Contains("flightsim.to"))
            return false;
        if (PaywareMarkers.Any(marker => blob.Contains(marker, StringComparison.Ordinal)))
            return true;
        if (source is "Official" or "Streamed")
        {
            var who = creator.ToLowerInvariant();
            if (who.Length == 0 || who.Contains("asobo") || who.Contains("microsoft") || who.Contains("blackshark"))
                return false;
            return true;
        }

        return false;
    }
}

public static class LibraryMerger
{
    public static IReadOnlyList<AirportRow> Merge(
        IReadOnlyList<InstalledPackage> packages,
        IReadOnlyList<GsxProfile> profiles,
        UserLibrary library,
        AirportCatalog catalog)
    {
        var gsxByIcao = profiles
            .GroupBy(profile => profile.Icao, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key.ToUpperInvariant(), group => group.ToList(), StringComparer.Ordinal);

        var rows = new List<AirportRow>();
        var covered = new HashSet<string>(StringComparer.Ordinal);

        foreach (var package in packages)
        {
            foreach (var icao in package.Icaos)
            {
                var code = icao.ToUpperInvariant();
                covered.Add(code);
                gsxByIcao.TryGetValue(code, out var gsx);
                var bundled = package.BundledGsx.Contains(code, StringComparer.OrdinalIgnoreCase);
                rows.Add(BuildPackageRow(package, code, gsx, bundled, library, catalog));
            }
        }

        foreach (var icao in library.Watchlist)
        {
            var code = icao.ToUpperInvariant();
            if (covered.Contains(code))
                continue;
            covered.Add(code);
            gsxByIcao.TryGetValue(code, out var gsx);
            rows.Add(BuildLooseRow(code, "Watchlist", gsx, bundled: false, library, catalog));
        }

        foreach (var (icao, gsx) in gsxByIcao)
        {
            if (covered.Contains(icao))
                continue;
            rows.Add(BuildLooseRow(icao, "GSX", gsx, bundled: false, library, catalog));
        }

        return rows
            .OrderBy(row => row.Icao, StringComparer.Ordinal)
            .ThenBy(row => row.Wishlist ? 2 : row.Source == "GSX" ? 1 : 0)
            .ThenBy(row => row.Developer, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static AirportRow BuildPackageRow(
        InstalledPackage package,
        string icao,
        List<GsxProfile>? gsx,
        bool bundled,
        UserLibrary library,
        AirportCatalog catalog)
    {
        var key = RowKeys.Package(package.FolderPath, icao);
        var builtIn = package.Source is "Official" or "Streamed";
        var autoNotes = package.Active == false
            ? "Disabled in Content Manager"
            : builtIn
                ? "Built into MSFS"
                : package.Linked
                    ? "Update via Contrail"
                    : "";
        var inferredPremium = PremiumHeuristic.Infer(package.Creator, package.FolderName, package.Url, package.Source);
        catalog.TryGet(icao, out var info);
        var catalogueName = info is null ? "" : info.Name;
        var autoName = catalogueName.Length > 0 ? catalogueName : NameCleaner.Clean(package.Title);
        if (autoName.Length == 0)
            autoName = icao;

        return Compose(
            key,
            icao,
            info,
            autoName,
            package.Creator,
            package.Version,
            package.Url ?? "",
            autoNotes,
            package.Source,
            builtIn,
            package.Linked,
            package.Active == false,
            wishlist: false,
            inferredPremium,
            gsx is { Count: > 0 },
            bundled,
            FormatProfiles(gsx),
            package.FolderPath,
            package.FolderName,
            package.ContentType,
            library);
    }

    private static AirportRow BuildLooseRow(
        string icao,
        string source,
        List<GsxProfile>? gsx,
        bool bundled,
        UserLibrary library,
        AirportCatalog catalog)
    {
        catalog.TryGet(icao, out var info);
        var key = source == "Watchlist" ? RowKeys.Wish(icao) : RowKeys.GsxOnly(icao);
        var autoName = info?.Name ?? icao;
        return Compose(
            key,
            icao,
            info,
            autoName,
            developer: "",
            version: "",
            discoveredUrl: "",
            autoNotes: "",
            source,
            builtIn: false,
            linked: false,
            disabled: false,
            wishlist: source == "Watchlist",
            inferredPremium: false,
            gsx is { Count: > 0 },
            bundled,
            FormatProfiles(gsx),
            packagePath: "",
            packageName: "",
            contentType: "",
            library);
    }

    private static AirportRow Compose(
        string key,
        string icao,
        AirportInfo? info,
        string autoName,
        string developer,
        string version,
        string discoveredUrl,
        string autoNotes,
        string source,
        bool builtIn,
        bool linked,
        bool disabled,
        bool wishlist,
        bool inferredPremium,
        bool gsxInstalled,
        bool bundled,
        string profileFiles,
        string packagePath,
        string packageName,
        string contentType,
        UserLibrary library)
    {
        library.Edits.TryGetValue(key, out var own);
        library.Edits.TryGetValue(RowKeys.Wish(icao), out var wish);
        var inherited = key == RowKeys.Wish(icao) ? null : wish;

        var nameBaseline = inherited?.Name ?? autoName;
        var notesBaseline = inherited?.Notes ?? autoNotes;
        var urlBaseline = inherited?.Url ?? discoveredUrl;
        var tagBaseline = inherited?.Tag ?? "";
        var codeBaseline = inherited?.CodeF ?? "";
        var premiumBaseline = inherited?.Premium ?? inferredPremium;

        return new AirportRow
        {
            Key = key,
            Icao = icao,
            Name = own?.Name ?? nameBaseline,
            NameBaseline = nameBaseline,
            Region = RegionMap.Pill(icao, info?.Country),
            Municipality = info?.Municipality ?? "",
            Country = info?.Country ?? "",
            Premium = own?.Premium ?? premiumBaseline,
            PremiumBaseline = premiumBaseline,
            Gsx = gsxInstalled,
            GsxBundled = bundled && !gsxInstalled,
            CodeF = own?.CodeF ?? codeBaseline,
            CodeFBaseline = codeBaseline,
            Developer = developer,
            Version = version,
            Url = own?.Url ?? urlBaseline,
            UrlBaseline = urlBaseline,
            Notes = own?.Notes ?? notesBaseline,
            NotesBaseline = notesBaseline,
            Tag = own?.Tag ?? tagBaseline,
            TagBaseline = tagBaseline,
            Source = source,
            BuiltIn = builtIn,
            Linked = linked,
            Disabled = disabled,
            Wishlist = wishlist,
            Latitude = info?.Latitude,
            Longitude = info?.Longitude,
            PackagePath = packagePath,
            PackageName = packageName,
            ContentType = contentType,
            GsxProfileFiles = profileFiles,
        };
    }

    private static string FormatProfiles(List<GsxProfile>? profiles)
    {
        if (profiles is null || profiles.Count == 0)
            return "";
        return string.Join(", ", profiles.Select(profile => Path.GetFileName(profile.FilePath)).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    public static string ToCsv(IEnumerable<AirportRow> rows)
    {
        var lines = new List<string>
        {
            "ICAO,Name,Region,Premium,GSX,Code F,Developer,Version,URL,Notes,Tag,Source,Package",
        };
        foreach (var row in rows)
        {
            lines.Add(string.Join(",",
                Csv(row.Icao),
                Csv(row.Name),
                Csv(row.Region),
                row.Premium ? "Yes" : "No",
                row.Gsx ? "Yes" : "No",
                Csv(row.CodeF),
                Csv(row.Developer),
                Csv(row.Version),
                Csv(row.Url),
                Csv(row.Notes),
                Csv(row.Tag),
                Csv(row.Source),
                Csv(row.PackagePath)));
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static string Csv(string? value)
    {
        var text = value ?? "";
        if (text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r'))
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        return text;
    }
}
