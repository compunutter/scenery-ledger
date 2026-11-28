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
        if (!string.IsNullOrWhiteSpace(install.UserCfgPath))
            activationFiles.Add(Path.Combine(Path.GetDirectoryName(install.UserCfgPath)!, "Content.xml"));
        if (!string.IsNullOrWhiteSpace(install.PackagesRoot))
            activationFiles.Add(Path.Combine(install.PackagesRoot, "Content.xml"));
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

        if (!string.IsNullOrWhiteSpace(install.StreamedRoot) &&
            (install.PackagesRoot is null || !IsUnder(install.PackagesRoot, install.StreamedRoot)))
            Take(PackageScanner.Scan(install.StreamedRoot, forcedSource: "Streamed", catalog, activation));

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
