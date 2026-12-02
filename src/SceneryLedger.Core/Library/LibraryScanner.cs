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
            AddContentFolder(Path.GetDirectoryName(install.UserCfgPath));
        AddContentFolder(install.PackagesRoot);
        if (!string.IsNullOrWhiteSpace(install.PackagesRoot))
            AddContentFolder(Directory.GetParent(install.PackagesRoot)?.FullName);
        foreach (var extra in install.AdditionalPackageRoots)
            AddContentFolder(extra);
        AddContentFolder(Path.Combine(localAppData, "Packages", InstallLocator.StorePackageFamily, "LocalCache"));
        AddContentFolder(Path.Combine(roamingAppData, "Microsoft Flight Simulator 2024"));

        void AddContentFolder(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return;
            AddFile(Path.Combine(directory, "Content.xml"));
            try
            {
                foreach (var child in Directory.EnumerateDirectories(directory))
                    AddFile(Path.Combine(child, "Content.xml"));
            }
            catch (IOException)
            {
                // One unreadable folder should not hide the rest of the library.
            }
            catch (UnauthorizedAccessException)
            {
                // One unreadable folder should not hide the rest of the library.
            }
        }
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
                if (seen.Add(PackageIdentity(package)))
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

    private static string PackageIdentity(InstalledPackage package)
    {
        if (!package.OnDisk)
            return package.FolderPath;
        try
        {
            var info = new DirectoryInfo(package.FolderPath);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            var full = target?.FullName ?? info.FullName;
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return package.FolderPath;
        }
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
