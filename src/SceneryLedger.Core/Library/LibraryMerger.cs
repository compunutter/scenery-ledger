using System.Text.RegularExpressions;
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
    public bool CodeFSuggested { get; init; }
    public bool Conflict { get; set; }
    public string ConflictWith { get; set; } = "";
    public string ConflictChoice { get; set; } = "";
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
        var hits = new List<(InstalledPackage Package, string Icao)>();
        foreach (var package in packages)
        {
            foreach (var icao in package.Icaos)
                hits.Add((package, icao.ToUpperInvariant()));
        }

        foreach (var icaoGroup in hits.GroupBy(hit => hit.Icao, StringComparer.Ordinal))
        {
            foreach (var cluster in GroupPackages(icaoGroup.ToList(), icaoGroup.Key))
            {
                var code = icaoGroup.Key;
                covered.Add(code);
                gsxByIcao.TryGetValue(code, out var gsx);
                var bundled = cluster.Any(package => package.BundledGsx.Contains(code, StringComparer.OrdinalIgnoreCase));
                rows.Add(BuildPackageRow(cluster, code, gsx, bundled, library, catalog));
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

        foreach (var group in rows.Where(CountsAsConflict).GroupBy(row => row.Icao, StringComparer.Ordinal))
        {
            if (group.Count() < 2)
                continue;
            foreach (var row in group)
                row.Conflict = true;
        }

        ApplyConflictChoices(rows, library);

        return rows
            .OrderBy(row => row.Icao, StringComparer.Ordinal)
            .ThenBy(row => row.Wishlist ? 2 : row.Source == "GSX" ? 1 : 0)
            .ThenBy(row => row.Developer, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsInstalledScenery(AirportRow row) =>
        !row.Wishlist && row.Source is not ("GSX" or "Watchlist");

    private static bool CountsAsConflict(AirportRow row) =>
        IsInstalledScenery(row) && !row.Disabled;

    private static void ApplyConflictChoices(List<AirportRow> rows, UserLibrary library)
    {
        var choices = library.ConflictChoices ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var groups = rows.Where(CountsAsConflict)
            .GroupBy(row => row.Icao, StringComparer.Ordinal)
            .Where(group => group.Count() >= 2)
            .ToList();
        var drop = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var members = group.ToList();
            foreach (var row in members)
                row.ConflictWith = DescribeOthers(row, members);

            var key = ConflictChoices.Key(group.Key, members.Select(row => row.PackageName));
            if (!choices.TryGetValue(key, out var choice) || string.IsNullOrWhiteSpace(choice))
                continue;

            if (choice.Equals("accept", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var row in members)
                {
                    row.Conflict = false;
                    row.ConflictChoice = "accept";
                }

                continue;
            }

            const string keepPrefix = "keep:";
            if (!choice.StartsWith(keepPrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            var keepName = choice[keepPrefix.Length..];
            var keeper = members.FirstOrDefault(row =>
                row.PackageName.Equals(keepName, StringComparison.OrdinalIgnoreCase));
            if (keeper is null)
                continue;
            keeper.Conflict = false;
            keeper.ConflictChoice = "keep";
            foreach (var row in members)
            {
                if (!string.Equals(row.Key, keeper.Key, StringComparison.Ordinal))
                    drop.Add(row.Key);
            }
        }

        if (drop.Count > 0)
            rows.RemoveAll(row => drop.Contains(row.Key));
    }

    private static string DescribeOthers(AirportRow row, List<AirportRow> members) =>
        string.Join("; ", members.Where(other => other.Key != row.Key).Select(DescribePackage));

    private static string DescribePackage(AirportRow row)
    {
        var who = string.IsNullOrWhiteSpace(row.Developer) ? "Unknown developer" : row.Developer.Trim();
        var version = string.IsNullOrWhiteSpace(row.Version) ? "" : " " + row.Version.Trim();
        var folder = string.IsNullOrWhiteSpace(row.PackageName) ? row.PackagePath : row.PackageName;
        return string.IsNullOrWhiteSpace(folder) ? who + version : who + version + " · " + folder;
    }

    private static readonly Regex LoadOrderPrefix = new(@"^(?:z{2,}|0+)-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static AirportRow BuildPackageRow(
        IReadOnlyList<InstalledPackage> cluster,
        string icao,
        List<GsxProfile>? gsx,
        bool bundled,
        UserLibrary library,
        AirportCatalog catalog)
    {
        var primary = cluster
            .OrderBy(package => IsSupportPackage(package.FolderName) ? 1 : 0)
            .ThenBy(package => LoadOrderPrefix.IsMatch(package.FolderName) ? 1 : 0)
            .ThenByDescending(package => ParseVersion(package.Version))
            .ThenBy(package => package.FolderName, StringComparer.OrdinalIgnoreCase)
            .First();
        var versionSource = cluster.Where(package => !IsSupportPackage(package.FolderName)).ToList();
        if (versionSource.Count == 0)
            versionSource = cluster.ToList();
        var version = versionSource
            .OrderByDescending(package => ParseVersion(package.Version))
            .Select(package => package.Version)
            .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? "";
        var url = !string.IsNullOrWhiteSpace(primary.Url)
            ? primary.Url
            : cluster.Select(package => package.Url).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));
        var companions = cluster
            .Where(package => !string.Equals(package.FolderPath, primary.FolderPath, StringComparison.OrdinalIgnoreCase))
            .Select(package => package.FolderName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var key = RowKeys.Package(primary.FolderPath, icao);
        var builtIn = primary.Source is "Official" or "Streamed";
        var autoNotes = primary.Active == false
            ? "Disabled in Content Manager"
            : !primary.OnDisk
                ? "Built into MSFS · listed in Content Manager"
                : builtIn
                    ? "Built into MSFS"
                    : primary.Linked
                        ? "Update via Contrail"
                        : companions.Count > 0
                            ? "Also installed as " + string.Join(", ", companions)
                            : "";
        var inferredPremium = PremiumHeuristic.Infer(primary.Creator, primary.FolderName, url, primary.Source);
        catalog.TryGet(icao, out var info);
        var catalogueName = info is null ? "" : info.Name;
        var autoName = catalogueName.Length > 0 ? catalogueName : NameCleaner.Clean(primary.Title);
        if (autoName.Length == 0)
            autoName = icao;

        return Compose(
            key,
            ExtraEditKeys(cluster, primary, icao),
            icao,
            info,
            autoName,
            primary.Creator,
            version,
            url ?? "",
            autoNotes,
            primary.Source,
            builtIn,
            primary.Linked,
            primary.Active == false,
            wishlist: false,
            inferredPremium,
            gsx is { Count: > 0 },
            bundled,
            FormatProfiles(gsx),
            primary.OnDisk ? primary.FolderPath : "",
            primary.FolderName,
            primary.ContentType,
            library);
    }

    private static IReadOnlyList<string> ExtraEditKeys(IReadOnlyList<InstalledPackage> cluster, InstalledPackage primary, string icao)
    {
        return cluster
            .Where(package => !string.Equals(package.FolderPath, primary.FolderPath, StringComparison.OrdinalIgnoreCase))
            .Select(package => RowKeys.Package(package.FolderPath, icao))
            .ToList();
    }

    private static List<List<InstalledPackage>> GroupPackages(List<(InstalledPackage Package, string Icao)> pending, string icao)
    {
        var clusters = new List<List<InstalledPackage>>();
        var used = new bool[pending.Count];
        for (var i = 0; i < pending.Count; i++)
        {
            if (used[i])
                continue;
            var cluster = new List<InstalledPackage> { pending[i].Package };
            used[i] = true;
            var grew = true;
            while (grew)
            {
                grew = false;
                for (var j = 0; j < pending.Count; j++)
                {
                    if (used[j])
                        continue;
                    if (!cluster.Any(existing => SameProduct(existing, pending[j].Package, icao)))
                        continue;
                    cluster.Add(pending[j].Package);
                    used[j] = true;
                    grew = true;
                }
            }

            clusters.Add(cluster);
        }

        var supports = clusters.Where(cluster => cluster.All(package => IsSupportPackage(package.FolderName))).ToList();
        foreach (var support in supports)
        {
            var source = support[0].Source;
            var hosts = clusters
                .Where(cluster => !ReferenceEquals(cluster, support)
                    && cluster.Any(package => !IsSupportPackage(package.FolderName))
                    && cluster.Any(package => string.Equals(package.Source, source, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (hosts.Count != 1)
                continue;
            hosts[0].AddRange(support);
            clusters.Remove(support);
        }

        return clusters;
    }

    private static bool IsSupportPackage(string folderName)
    {
        var name = folderName.ToLowerInvariant();
        return name.Contains("static-removal", StringComparison.Ordinal)
            || name.Contains("staticremoval", StringComparison.Ordinal)
            || name.Contains("remove-static", StringComparison.Ordinal)
            || name.Contains("removestatic", StringComparison.Ordinal)
            || name.Contains("exclusion", StringComparison.Ordinal);
    }

    private static bool SameProduct(InstalledPackage left, InstalledPackage right, string icao)
    {
        if (string.Equals(left.FolderPath, right.FolderPath, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.Equals(left.Source, right.Source, StringComparison.OrdinalIgnoreCase))
            return false;

        var leftKey = ProductKey(left.FolderName);
        var rightKey = ProductKey(right.FolderName);
        if (leftKey.Length == 0 || rightKey.Length == 0)
            return false;
        if (string.Equals(leftKey, rightKey, StringComparison.Ordinal))
            return true;
        if (!SameCreator(left.Creator, right.Creator))
            return false;
        if (leftKey.StartsWith(rightKey + "-", StringComparison.Ordinal)
            || rightKey.StartsWith(leftKey + "-", StringComparison.Ordinal))
            return true;
        return SharesProductPrefix(leftKey, rightKey, icao);
    }

    private static bool SharesProductPrefix(string left, string right, string icao)
    {
        var code = icao.ToLowerInvariant();
        var limit = Math.Min(left.Length, right.Length);
        var index = 0;
        while (index < limit && left[index] == right[index])
            index++;
        if (index == 0)
            return false;
        var hyphen = left.LastIndexOf('-', index - 1);
        if (hyphen < 0)
            return false;
        var prefix = left[..hyphen];
        return prefix.Contains(code, StringComparison.Ordinal);
    }

    private static string ProductKey(string folderName)
    {
        var name = folderName.Trim().ToLowerInvariant();
        for (var i = 0; i < 3; i++)
        {
            var stripped = LoadOrderPrefix.Replace(name, "", 1);
            if (stripped == name)
                break;
            name = stripped;
        }

        return name;
    }

    private static bool SameCreator(string left, string right)
    {
        var a = LettersAndDigits(left);
        var b = LettersAndDigits(right);
        return a.Length > 0 && a == b;
    }

    private static string LettersAndDigits(string text)
    {
        var chars = text.Where(char.IsLetterOrDigit).ToArray();
        return new string(chars).ToLowerInvariant();
    }

    private static Version ParseVersion(string text)
    {
        var clean = text.Trim();
        var cut = clean.IndexOfAny(['-', ' ', '+']);
        if (cut > 0)
            clean = clean[..cut];
        return Version.TryParse(clean, out var version) ? version : new Version(0, 0);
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
            [],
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
        IReadOnlyList<string> extraEditKeys,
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
        if (own is null || own.IsEmpty)
        {
            foreach (var extra in extraEditKeys)
            {
                if (library.Edits.TryGetValue(extra, out var inheritedEdit) && !inheritedEdit.IsEmpty)
                {
                    own = inheritedEdit;
                    break;
                }
            }
        }
        library.Edits.TryGetValue(RowKeys.Wish(icao), out var wish);
        var inherited = key == RowKeys.Wish(icao) ? null : wish;

        var nameBaseline = inherited?.Name ?? autoName;
        var notesBaseline = inherited?.Notes ?? autoNotes;
        var urlBaseline = inherited?.Url ?? discoveredUrl;
        var tagBaseline = inherited?.Tag ?? "";
        var suggestedCode = CodeFCatalog.Contains(icao) ? "Yes" : "";
        var codeBaseline = inherited?.CodeF ?? suggestedCode;
        var premiumBaseline = inherited?.Premium ?? inferredPremium;
        var code = own?.CodeF ?? codeBaseline;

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
            CodeF = code,
            CodeFBaseline = codeBaseline,
            CodeFSuggested = own?.CodeF is null && inherited?.CodeF is null && suggestedCode == "Yes",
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
