using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SceneryLedger.Core.Catalog;

namespace SceneryLedger.Core.Scanning;

public sealed class InstalledPackage
{
    public required string FolderPath { get; init; }
    public required string FolderName { get; init; }
    public required string Source { get; init; }
    public string Title { get; init; } = "";
    public string Creator { get; init; } = "";
    public string Version { get; init; } = "";
    public string ContentType { get; init; } = "";
    public string? Url { get; init; }
    public bool Linked { get; init; }
    public bool? Active { get; init; }
    public bool OnDisk { get; init; } = true;
    public required IReadOnlyList<string> Icaos { get; init; }
    public required IReadOnlyList<string> BundledGsx { get; init; }
}

public sealed class PackageScanResult
{
    public List<InstalledPackage> Packages { get; } = [];
    public int ManifestsRead { get; set; }
    public List<string> Warnings { get; } = [];
}

public static partial class PackageScanner
{
    private const int LayoutIcaoCap = 24;

    public static PackageScanResult Scan(string root, string? forcedSource, AirportCatalog catalog, IReadOnlyDictionary<string, bool> activation)
    {
        var result = new PackageScanResult();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return result;

        foreach (var directory in EnumeratePackageDirs(root, catalog))
        {
            var manifestPath = Path.Combine(directory, "manifest.json");
            if (File.Exists(manifestPath))
                result.ManifestsRead++;
            try
            {
                var package = ReadPackage(directory, manifestPath, root, forcedSource, catalog, activation);
                if (package is not null)
                    result.Packages.Add(package);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or DecoderFallbackException)
            {
                if (result.Warnings.Count < 12)
                    result.Warnings.Add($"Skipped {Path.GetFileName(directory)}: {ex.Message}");
            }
        }

        return result;
    }

    public static Dictionary<string, bool> ReadActivation(IEnumerable<string> candidateFiles)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in candidateFiles)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
                continue;
            try
            {
                var doc = XDocument.Load(file);
                foreach (var node in doc.Descendants().Where(e => e.Name.LocalName == "Package"))
                {
                    var name = (string?)node.Attribute("name");
                    if (string.IsNullOrWhiteSpace(name))
                        continue;
                    var active = (string?)node.Attribute("active");
                    map[name] = !string.Equals(active, "false", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(active, "0", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex) when (ex is IOException or System.Xml.XmlException)
            {
                // A broken Content.xml should not hide the packages on disk.
            }
        }

        return map;
    }

    public static List<InstalledPackage> AirportsListedOnly(
        IEnumerable<string> contentFiles,
        IReadOnlySet<string> installedFolderNames,
        AirportCatalog catalog)
    {
        var listed = ReadActivation(contentFiles);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenCanonical = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<InstalledPackage>();
        foreach (var (name, active) in listed)
        {
            if (!seen.Add(name) || IsCommunityListing(name) || AlreadyInstalled(name, installedFolderNames))
                continue;
            if (!name.Contains("airport", StringComparison.OrdinalIgnoreCase))
                continue;
            if (ShouldSkipFolder(name))
                continue;

            var icaos = IcaoExtractor.FromText(name, catalog, allowUnknown: false);
            if (icaos.Count is 0 or > 4)
                continue;
            if (!seenCanonical.Add(CanonicalPackageName(name)))
                continue;

            result.Add(new InstalledPackage
            {
                FolderPath = "content:" + name,
                FolderName = name,
                Source = "Official",
                Creator = CreatorFromPackageName(name),
                ContentType = "SCENERY",
                Active = active,
                OnDisk = false,
                Icaos = icaos,
                BundledGsx = [],
            });
        }

        return result;
    }

    private static bool IsCommunityListing(string name)
    {
        var head = PackageHead(name);
        return head.StartsWith("community", StringComparison.Ordinal);
    }

    private static bool AlreadyInstalled(string contentName, IReadOnlySet<string> installedFolderNames)
    {
        var listed = CanonicalPackageName(contentName);
        foreach (var installed in installedFolderNames)
        {
            var folder = CanonicalPackageName(installed);
            if (folder.Length == 0 || listed.Length == 0)
                continue;
            if (folder.Equals(listed, StringComparison.OrdinalIgnoreCase)
                || listed.StartsWith(folder + "-", StringComparison.OrdinalIgnoreCase)
                || folder.StartsWith(listed + "-", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    // Content Manager keeps the MSFS 2020 id (fs20-asobo-airport-eddf-frankfurt)
    // beside the streamed MSFS 2024 folder (fs24-asobo-airport-eddf-frankfurt).
    private static string CanonicalPackageName(string name)
    {
        var lower = name.Trim().ToLowerInvariant();
        if (PackageHead(lower).StartsWith("community", StringComparison.Ordinal))
        {
            var dash = lower.IndexOf('-');
            if (dash > 0)
                lower = lower[(dash + 1)..];
        }

        if (IsSimGeneration(PackageHead(lower)))
        {
            var dash = lower.IndexOf('-');
            if (dash > 0)
                lower = lower[(dash + 1)..];
        }

        return lower;
    }

    private static bool IsSimGeneration(string head) =>
        head is "fs20" or "fs24" or "msfs2020" or "msfs2024";

    private static bool? LookupActive(string folderName, IReadOnlyDictionary<string, bool> activation)
    {
        if (activation.Count == 0)
            return null;
        if (activation.TryGetValue(folderName, out var exact))
            return exact;

        var folder = CanonicalPackageName(folderName);
        bool? inactive = null;
        foreach (var (name, active) in activation)
        {
            var listed = CanonicalPackageName(name);
            if (listed.Length == 0 || folder.Length == 0)
                continue;
            var same = listed.Equals(folder, StringComparison.OrdinalIgnoreCase)
                || listed.StartsWith(folder + "-", StringComparison.OrdinalIgnoreCase)
                || folder.StartsWith(listed + "-", StringComparison.OrdinalIgnoreCase);
            if (!same)
                continue;
            if (active)
                return true;
            inactive = false;
        }

        return inactive;
    }

    private static string PackageHead(string name)
    {
        var lower = name.Trim().ToLowerInvariant();
        var dash = lower.IndexOf('-');
        return dash > 0 ? lower[..dash] : lower;
    }

    private static string CreatorFromPackageName(string name)
    {
        var lower = name.ToLowerInvariant();
        var cut = lower.IndexOf("-airport", StringComparison.Ordinal);
        var head = cut > 0 ? lower[..cut] : lower;
        if (head.Contains("asobo", StringComparison.Ordinal))
            return "Asobo Studio";
        if (head.Contains("microsoft", StringComparison.Ordinal))
            return "Microsoft";
        if (head.Contains("blackshark", StringComparison.Ordinal))
            return "Blackshark.ai";
        if (head.Length == 0)
            return "";
        return string.Join(' ', head.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static InstalledPackage? ReadPackage(
        string directory,
        string manifestPath,
        string root,
        string? forcedSource,
        AirportCatalog catalog,
        IReadOnlyDictionary<string, bool> activation)
    {
        var folderName = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (ShouldSkipFolder(folderName))
            return null;

        if (!File.Exists(manifestPath))
            return ReadNamedAirport(directory, folderName, root, forcedSource, catalog, activation);

        var json = TextFiles.ReadString(manifestPath);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        var rootElement = document.RootElement;
        var contentType = ReadString(rootElement, "content_type") ?? "";
        if (ShouldSkipType(contentType, folderName))
            return null;

        var title = ReadString(rootElement, "title") ?? "";
        var creator = ReadString(rootElement, "creator") ?? ReadString(rootElement, "manufacturer") ?? "";
        var version = ReadString(rootElement, "package_version") ?? "";
        var releaseNotes = ReadReleaseNotes(rootElement);

        var pinned = new List<string>();
        AddDistinct(pinned, IcaoExtractor.FromText(folderName, catalog, allowUnknown: false));
        AddDistinct(pinned, IcaoExtractor.FromText(title, catalog, allowUnknown: false));

        var fromLayout = IcaoExtractor.FromLayout(Path.Combine(directory, "layout.json"), catalog);
        IReadOnlyList<string> icaos;
        if (pinned.Count is >= 1 and <= 4 && fromLayout.Count > LayoutIcaoCap)
            icaos = pinned;
        else if (fromLayout.Count > LayoutIcaoCap && pinned.Count == 0)
            return null;
        else
        {
            var union = new List<string>(pinned);
            AddDistinct(union, fromLayout);
            if (union.Count == 0 || union.Count > LayoutIcaoCap)
                return null;
            icaos = union;
        }

        var source = forcedSource ?? Classify(root, directory);
        var active = LookupActive(folderName, activation);
        var linked = IsLink(directory);
        var url = ChooseUrl(releaseNotes + "\n" + title, directory);

        return new InstalledPackage
        {
            FolderPath = directory,
            FolderName = folderName,
            Source = source,
            Title = title,
            Creator = creator,
            Version = version,
            ContentType = contentType,
            Url = url,
            Linked = linked,
            Active = active,
            Icaos = icaos,
            BundledGsx = FindBundledGsx(directory, icaos),
        };
    }

    private static InstalledPackage? ReadNamedAirport(
        string directory,
        string folderName,
        string root,
        string? forcedSource,
        AirportCatalog catalog,
        IReadOnlyDictionary<string, bool> activation)
    {
        if (!folderName.Contains("airport", StringComparison.OrdinalIgnoreCase))
            return null;
        var icaos = IcaoExtractor.FromText(folderName, catalog, allowUnknown: false);
        if (icaos.Count is 0 or > 4)
            return null;

        return new InstalledPackage
        {
            FolderPath = directory,
            FolderName = folderName,
            Source = forcedSource ?? Classify(root, directory),
            Creator = CreatorFromPackageName(folderName),
            ContentType = "SCENERY",
            Active = LookupActive(folderName, activation),
            OnDisk = true,
            Linked = IsLink(directory),
            Icaos = icaos,
            BundledGsx = [],
        };
    }

    private static IReadOnlyList<string> FindBundledGsx(string directory, IReadOnlyList<string> icaos)
    {
        var hits = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.ini", SearchOption.TopDirectoryOnly))
                ConsiderIni(file, icaos, hits);

            foreach (var sub in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(sub);
                if (name.Contains("gsx", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("profile", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var file in Directory.EnumerateFiles(sub, "*.ini", SearchOption.AllDirectories))
                        ConsiderIni(file, icaos, hits);
                }
            }
        }
        catch (IOException)
        {
            // Ignore unreadable package trees.
        }
        catch (UnauthorizedAccessException)
        {
            // Ignore unreadable package trees.
        }

        return hits;
    }

    private static void ConsiderIni(string file, IReadOnlyList<string> icaos, List<string> hits)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        foreach (var icao in icaos)
        {
            if (hits.Contains(icao))
                continue;
            if (name.StartsWith(icao, StringComparison.OrdinalIgnoreCase))
                hits.Add(icao);
        }
    }

    private static void AddDistinct(List<string> target, IReadOnlyList<string> extra)
    {
        foreach (var code in extra)
        {
            if (!target.Contains(code, StringComparer.OrdinalIgnoreCase))
                target.Add(code);
        }
    }

    public static string Classify(string packagesRoot, string folderPath)
    {
        var relative = Path.GetRelativePath(packagesRoot, folderPath);
        var top = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        if (top.Contains("Stream", StringComparison.OrdinalIgnoreCase))
            return "Streamed";
        if (top.Contains("Official", StringComparison.OrdinalIgnoreCase))
            return "Official";
        return "Community";
    }

    private static bool ShouldSkipFolder(string folder)
    {
        var name = folder.ToLowerInvariant();
        if (name is "fs-base" or "fs-base-scenery" or "fs-base-genericairports" or "fs-base-aircraft" or "fs-base-ui")
            return true;
        if (name.Contains("modellib") || name.Contains("materiallib") || name.Contains("vcockpit"))
            return true;
        if ((name.Contains("aircraft") || name.Contains("livery") || name.Contains("simobject")) && !name.Contains("airport"))
            return true;
        var utility = name.Contains("fsuipc") || name.Contains("lvar") || name.Contains("wasm");
        if (utility && !name.Contains("airport") && !name.Contains("scenery"))
            return true;
        return false;
    }

    private static bool ShouldSkipType(string contentType, string folder)
    {
        var type = contentType.ToUpperInvariant();
        if (type is not ("AIRCRAFT" or "LIVERY" or "INSTRUMENT" or "INSTRUMENTS" or "MISSION" or "PANEL" or "CAMERA" or "EFFECT" or "VEHICLE"))
            return false;
        var name = folder.ToLowerInvariant();
        return !name.Contains("airport") && !name.Contains("scenery");
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string ReadReleaseNotes(JsonElement element)
    {
        if (!element.TryGetProperty("release_notes", out var notes))
            return "";
        return notes.ToString();
    }

    [GeneratedRegex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    private static string? ChooseUrl(string manifestText, string directory)
    {
        var candidates = new List<string>();
        CollectUrls(manifestText, candidates);
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(file);
                if (!(name.Contains("readme", StringComparison.OrdinalIgnoreCase) ||
                      name.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ||
                      name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
                    continue;
                var info = new FileInfo(file);
                if (info.Length > 100_000)
                    continue;
                CollectUrls(TextFiles.ReadString(file), candidates);
            }
        }
        catch (IOException)
        {
            // The manifest URL is enough.
        }

        string? best = null;
        var bestScore = 0;
        foreach (var url in candidates)
        {
            var score = ScoreUrl(url);
            if (score > bestScore)
            {
                bestScore = score;
                best = url.TrimEnd('.', ',', ')');
            }
        }

        return best;
    }

    private static void CollectUrls(string text, List<string> into)
    {
        foreach (Match match in UrlPattern().Matches(text))
        {
            var url = match.Value.TrimEnd('.', ',', ')');
            if (!into.Contains(url, StringComparer.OrdinalIgnoreCase))
                into.Add(url);
        }
    }

    private static int ScoreUrl(string url)
    {
        var value = url.ToLowerInvariant();
        if (value.Contains("microsoft.com") || value.Contains("aka.ms") || value.Contains("flightsimulator.com") || value.Contains("aka.ms"))
            return 0;
        if (value.Contains("flightsim.to"))
            return 5;
        if (value.Contains("contrail.") || value.Contains("parallel42"))
            return 4;
        if (value.Contains("inibuilds") || value.Contains("aerosoft") || value.Contains("flightbeam") || value.Contains("justsim"))
            return 3;
        return 1;
    }

    private static bool IsLink(string directory)
    {
        try
        {
            var attributes = File.GetAttributes(directory);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                return true;
            var info = new DirectoryInfo(directory);
            return info.LinkTarget is not null;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private const int MaxPackageDepth = 6;

    private static IEnumerable<string> EnumeratePackageDirs(string root, AirportCatalog catalog)
    {
        if (IsPackageDirectory(root, catalog))
        {
            yield return root;
            yield break;
        }

        foreach (var found in WalkPackages(root, 0, catalog))
            yield return found;
    }

    private static IEnumerable<string> WalkPackages(string directory, int depth, AirportCatalog catalog)
    {
        if (depth >= MaxPackageDepth)
            yield break;

        List<string> children;
        try
        {
            children = Directory.EnumerateDirectories(directory).ToList();
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var child in children)
        {
            if (IsPackageDirectory(child, catalog))
            {
                yield return child;
                continue;
            }

            foreach (var found in WalkPackages(child, depth + 1, catalog))
                yield return found;
        }
    }

    private static bool IsPackageDirectory(string directory, AirportCatalog catalog)
    {
        if (File.Exists(Path.Combine(directory, "manifest.json")))
            return true;
        var folder = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (ShouldSkipFolder(folder) || !folder.Contains("airport", StringComparison.OrdinalIgnoreCase))
            return false;
        var icaos = IcaoExtractor.FromText(folder, catalog, allowUnknown: false);
        return icaos.Count is >= 1 and <= 4;
    }
}
