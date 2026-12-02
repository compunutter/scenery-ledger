using SceneryLedger.Core.Catalog;
using SceneryLedger.Core.Scanning;

namespace SceneryLedger.Core.Library;

public sealed class ScanOutput
{
    public required IReadOnlyList<AirportRow> Rows { get; init; }
    public required LocatedInstall Install { get; init; }
    public int PackagesRead { get; init; }
    public int PackagesKept { get; init; }
    public int GsxProfiles { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}

public static class LibraryScanner
{
    public static ScanOutput Scan(UserLibrary library, string localAppData, string roamingAppData, AirportCatalog catalog)
    {
        var install = InstallLocator.Locate(localAppData, roamingAppData, library.PackagesPath, library.GsxPath);
        var activationFiles = new List<string>();
        void AddFile(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            if (activationFiles.Contains(path, StringComparer.OrdinalIgnoreCase))
                return;
            activationFiles.Add(path);
        }

        if (!string.IsNullOrWhiteSpace(install.UserCfgPath))
            AddFile(Path.Combine(Path.GetDirectoryName(install.UserCfgPath)!, "Content.xml"));
        if (!string.IsNullOrWhiteSpace(install.PackagesRoot))
        {
            AddFile(Path.Combine(install.PackagesRoot, "Content.xml"));
            var parent = Directory.GetParent(install.PackagesRoot)?.FullName;
            if (!string.IsNullOrWhiteSpace(parent))
                AddFile(Path.Combine(parent, "Content.xml"));
        }

        foreach (var extra in install.AdditionalPackageRoots)
            AddFile(Path.Combine(extra, "Content.xml"));
        AddFile(Path.Combine(localAppData, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "Content.xml"));
        AddFile(Path.Combine(roamingAppData, "Microsoft Flight Simulator 2024", "Content.xml"));
        var activation = PackageScanner.ReadActivation(activationFiles);

        var warnings = new List<string>(install.Notes);
        var packages = new List<InstalledPackage>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var manifests = 0;

        void Take(PackageScanResult scanned)
        {
            manifests += scanned.ManifestsRead;
            warnings.AddRange(scanned.Warnings);
            foreach (var package in scanned.Packages)
            {
                if (seen.Add(package.FolderPath))
                    packages.Add(package);
            }
        }

        if (!string.IsNullOrWhiteSpace(install.PackagesRoot))
            Take(PackageScanner.Scan(install.PackagesRoot, forcedSource: null, catalog, activation));
        foreach (var extra in install.AdditionalPackageRoots)
            Take(PackageScanner.Scan(extra, forcedSource: null, catalog, activation));

        void TakeStream(string? root)
        {
            if (string.IsNullOrWhiteSpace(root))
                return;
            if (!string.IsNullOrWhiteSpace(install.PackagesRoot) && IsUnder(install.PackagesRoot, root))
                return;
            if (install.AdditionalPackageRoots.Any(extra => IsUnder(extra, root)))
                return;
            Take(PackageScanner.Scan(root, forcedSource: "Streamed", catalog, activation));
        }

        TakeStream(install.StreamedRoot);
        foreach (var extra in install.AdditionalStreamedRoots)
            TakeStream(extra);

        var installedNames = packages.Select(package => package.FolderName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var listed in PackageScanner.AirportsListedOnly(activationFiles, installedNames, catalog))
        {
            if (seen.Add(listed.FolderPath))
                packages.Add(listed);
        }

        var profiles = GsxScanner.Scan(install.GsxRoot);
        var rows = LibraryMerger.Merge(packages, profiles, library, catalog);
        return new ScanOutput
        {
            Rows = rows,
            Install = install,
            PackagesRead = manifests,
            PackagesKept = packages.Count,
            GsxProfiles = profiles.Count,
            Warnings = warnings,
        };
    }

    private static bool IsUnder(string parent, string child)
    {
        var fullParent = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var fullChild = Path.GetFullPath(child).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return fullChild.StartsWith(fullParent, StringComparison.OrdinalIgnoreCase);
    }
}
