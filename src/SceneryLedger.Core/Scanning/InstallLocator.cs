namespace SceneryLedger.Core.Scanning;

public sealed record LocatedInstall(
    string? PackagesRoot,
    string? GsxRoot,
    string? StreamedRoot,
    string Edition,
    string? UserCfgPath,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> AdditionalPackageRoots,
    IReadOnlyList<string> AdditionalStreamedRoots);

public static class UserCfgReader
{
    public static string? ReadInstalledPackagesPath(string userCfgPath)
    {
        if (!File.Exists(userCfgPath))
            return null;

        foreach (var line in File.ReadLines(userCfgPath))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("InstalledPackagesPath", StringComparison.OrdinalIgnoreCase))
                continue;
            var first = trimmed.IndexOf('"');
            var last = trimmed.LastIndexOf('"');
            if (first >= 0 && last > first)
                return trimmed[(first + 1)..last];
        }

        return null;
    }
}

public static class InstallLocator
{
    public const string StorePackageFamily = "Microsoft.Limitless_8wekyb3d8bbwe";

    public static LocatedInstall Locate(string localAppData, string roamingAppData, string? packagesOverride, string? gsxOverride)
    {
        var notes = new List<string>();
        var storeCfg = Path.Combine(localAppData, "Packages", StorePackageFamily, "LocalCache", "UserCfg.opt");
        var steamCfg = Path.Combine(roamingAppData, "Microsoft Flight Simulator 2024", "UserCfg.opt");
        var storeStream = Path.Combine(localAppData, "Packages", StorePackageFamily, "LocalState", "StreamedPackages");
        var steamStream = Path.Combine(roamingAppData, "Microsoft Flight Simulator 2024", "StreamedPackages");
        var storePackages = Path.Combine(localAppData, "Packages", StorePackageFamily, "LocalCache", "Packages");
        var steamPackages = Path.Combine(roamingAppData, "Microsoft Flight Simulator 2024", "Packages");

        var candidates = new List<(string Path, string Edition, DateTime Written)>();
        ConsiderCfg(candidates, storeCfg, "Microsoft Store");
        ConsiderCfg(candidates, steamCfg, "Steam");

        string? packages = null;
        string edition = "Unknown";
        string? userCfg = null;

        if (!string.IsNullOrWhiteSpace(packagesOverride))
        {
            packages = packagesOverride;
            edition = "Custom";
            notes.Add("Using the packages folder chosen in settings.");
            var detected = candidates.FirstOrDefault(c => Directory.Exists(c.Path));
            if (detected.Path is not null)
                userCfg = MatchingCfg(detected.Edition, storeCfg, steamCfg);
        }
        else
        {
            var existing = candidates.Where(c => Directory.Exists(c.Path)).OrderByDescending(c => c.Written).ToList();
            if (existing.Count > 0)
            {
                packages = existing[0].Path;
                edition = existing[0].Edition;
                userCfg = MatchingCfg(edition, storeCfg, steamCfg);
            }
            else if (Directory.Exists(storePackages))
            {
                packages = storePackages;
                edition = "Microsoft Store";
                notes.Add("UserCfg.opt had no usable InstalledPackagesPath. Using the Microsoft Store packages folder.");
            }
            else if (Directory.Exists(steamPackages))
            {
                packages = steamPackages;
                edition = "Steam";
                notes.Add("UserCfg.opt had no usable InstalledPackagesPath. Using the Steam packages folder.");
            }
            else
            {
                notes.Add("No MSFS 2024 packages folder was found. Choose it in Settings.");
            }
        }

        string? streamed = edition switch
        {
            "Microsoft Store" => Directory.Exists(storeStream) ? storeStream : null,
            "Steam" => Directory.Exists(steamStream) ? steamStream : null,
            _ => Directory.Exists(storeStream) ? storeStream : Directory.Exists(steamStream) ? steamStream : null,
        };

        var additional = new List<string>();
        var extraStreamed = new List<string>();
        if (!string.IsNullOrWhiteSpace(packages))
        {
            var trimmed = packages.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var leaf = Path.GetFileName(trimmed);
            if (leaf.Equals("Community", StringComparison.OrdinalIgnoreCase) ||
                leaf.Equals("Community2024", StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(trimmed);
                if (parent is not null && HasSimFolders(parent))
                    AddExtra(additional, packages, parent);
            }

            if (!string.IsNullOrWhiteSpace(packagesOverride))
            {
                foreach (var candidate in candidates)
                    AddExtra(additional, packages, candidate.Path);
                AddExtra(additional, packages, storePackages);
                AddExtra(additional, packages, steamPackages);
                foreach (var path in new[] { storeStream, steamStream })
                {
                    if (!Directory.Exists(path) || (streamed is not null && SameDir(streamed, path)))
                        continue;
                    if (extraStreamed.Any(existing => SameDir(existing, path)))
                        continue;
                    extraStreamed.Add(path);
                }
            }
        }

        if (additional.Count > 0 || extraStreamed.Count > 0)
            notes.Add("Also scanning the default MSFS folders so built-in airports are included.");

        var gsxDefault = Path.Combine(roamingAppData, "Virtuali", "GSX", "MSFS");
        string? gsx = !string.IsNullOrWhiteSpace(gsxOverride) ? gsxOverride : gsxDefault;
        if (!Directory.Exists(gsx))
        {
            notes.Add("GSX folder was not found. Profiles in %AppData%\\Virtuali\\GSX\\MSFS will be picked up once that folder exists.");
            if (string.IsNullOrWhiteSpace(gsxOverride))
                gsx = null;
        }

        return new LocatedInstall(packages, gsx, streamed, edition, userCfg, notes, additional, extraStreamed);
    }

    private static bool HasSimFolders(string path) =>
        Directory.Exists(Path.Combine(path, "Official"))
        || Directory.Exists(Path.Combine(path, "Official2020"))
        || Directory.Exists(Path.Combine(path, "Official2024"))
        || Directory.Exists(Path.Combine(path, "StreamedPackages"));

    private static void AddExtra(List<string> additional, string? primary, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return;
        if (primary is not null && SameDir(primary, path))
            return;
        if (additional.Any(existing => SameDir(existing, path)))
            return;
        additional.Add(Path.GetFullPath(path));
    }

    private static bool SameDir(string left, string right)
    {
        var a = Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var b = Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static void ConsiderCfg(List<(string Path, string Edition, DateTime Written)> candidates, string cfgPath, string edition)
    {
        var packages = UserCfgReader.ReadInstalledPackagesPath(cfgPath);
        if (string.IsNullOrWhiteSpace(packages))
            return;
        var written = File.Exists(cfgPath) ? File.GetLastWriteTimeUtc(cfgPath) : DateTime.MinValue;
        candidates.Add((packages, edition, written));
    }

    private static string MatchingCfg(string edition, string storeCfg, string steamCfg) =>
        edition == "Steam" ? steamCfg : storeCfg;
}
