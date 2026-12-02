using System.Text;
using SceneryLedger.Core.Catalog;
using SceneryLedger.Core.Library;
using SceneryLedger.Core.Scanning;
using Xunit;

namespace SceneryLedger.Core.Tests;

public class LibraryTests
{
    private static readonly AirportCatalog Catalog = AirportCatalog.LoadEmbedded();

    [Fact]
    public void Catalogue_knows_the_airports_on_the_sheet()
    {
        Assert.True(Catalog.TryGet("EGLL", out var heathrow));
        Assert.InRange(heathrow.Latitude, 51.0, 52.0);
        Assert.Equal("UK", RegionMap.Pill("EGLL", heathrow.Country));
        Assert.Equal("UK", RegionMap.Pill("EGHI", "GB"));
        Assert.Equal("DE", RegionMap.Pill("EDDF", "DE"));
        Assert.Equal("BE", RegionMap.Pill("ELLX", "LU"));
        Assert.Equal("AU/SW", RegionMap.Pill("LOWI", "AT"));
        Assert.Equal("AU/SW", RegionMap.Pill("LSGG", "CH"));
        Assert.Equal("US", RegionMap.Pill("KDEN", "US"));
        Assert.Equal("ME", RegionMap.Pill("OMDB", "AE"));
        Assert.Equal("ESP", RegionMap.Pill("LEMD", "ES"));
        Assert.Equal("EI", RegionMap.Pill("EICK", "IE"));
    }

    [Fact]
    public void Name_cleaner_drops_airport_suffixes()
    {
        Assert.Equal("London Heathrow", NameCleaner.Clean("London Heathrow Airport"));
        Assert.Equal("Compton Abbas", NameCleaner.Clean("Compton Abbas Airfield"));
        Assert.Equal("Frankfurt am Main", NameCleaner.Clean("Frankfurt am Main International Airport"));
    }

    [Fact]
    public void UserCfg_reads_a_quoted_packages_path()
    {
        var root = Temp();
        var cfg = Path.Combine(root, "UserCfg.opt");
        File.WriteAllText(cfg, """
            GraphicsVR { }
            InstalledPackagesPath "D:\Flight\MSFS 2024 Packages"
            """);
        Assert.Equal(@"D:\Flight\MSFS 2024 Packages", UserCfgReader.ReadInstalledPackagesPath(cfg));
    }

    [Fact]
    public void Locator_uses_the_packages_path_from_the_newer_UserCfg()
    {
        var local = Temp();
        var roaming = Temp();
        var storePackages = Temp();
        var steamPackages = Temp();
        Directory.CreateDirectory(storePackages);
        Directory.CreateDirectory(steamPackages);

        var storeCfgDir = Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache");
        Directory.CreateDirectory(storeCfgDir);
        File.WriteAllText(Path.Combine(storeCfgDir, "UserCfg.opt"), $"InstalledPackagesPath \"{storePackages}\"");
        File.SetLastWriteTimeUtc(Path.Combine(storeCfgDir, "UserCfg.opt"), DateTime.UtcNow.AddDays(-2));

        var steamCfgDir = Path.Combine(roaming, "Microsoft Flight Simulator 2024");
        Directory.CreateDirectory(steamCfgDir);
        File.WriteAllText(Path.Combine(steamCfgDir, "UserCfg.opt"), $"InstalledPackagesPath \"{steamPackages}\"");

        var located = InstallLocator.Locate(local, roaming, packagesOverride: null, gsxOverride: null);
        Assert.Equal(steamPackages, located.PackagesRoot);
        Assert.Equal("Steam", located.Edition);
    }

    [Fact]
    public void Scan_builds_the_sheet_from_packages_gsx_and_the_watchlist()
    {
        var root = Temp();
        var packages = Path.Combine(root, "Packages");
        var gsx = Path.Combine(root, "GSX");
        Directory.CreateDirectory(gsx);

        WritePackage(
            Path.Combine(packages, "Community", "inibuilds-airport-eghi-southampton"),
            "Southampton Airport",
            "iniBuilds",
            "1.2.0",
            "SCENERY",
            """{"content":[{"path":"scenery/world/scenery/EGHI.bgl","size":10,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Official2024", "OneStore", "gaya-airport-eddf-frankfurt"),
            "Frankfurt",
            "Gaya Simulations",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDF/EDDF.bgl","size":10,"date":1},{"path":"scenery/EDDF/EDDF_lights.bgl","size":10,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "flightbeam-kden"),
            "Denver International",
            "Flightbeam",
            "2.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.bgl","size":10,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Official2024", "OneStore", "asobo-airport-kden-denver"),
            "Denver",
            "Asobo Studio",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.xml","size":10,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "pmdg-aircraft-738"),
            "PMDG 737",
            "PMDG",
            "3.0.0",
            "AIRCRAFT",
            """{"content":[{"path":"SimObjects/Airplanes/PMDG/aircraft.cfg","size":10,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "fs-base-genericairports"),
            "Generic Airports",
            "Asobo",
            "1.0.0",
            "SCENERY",
            LayoutWithManyAirports());
        WritePackage(
            Path.Combine(packages, "Community", "freeware-eghq-newquay"),
            "Newquay",
            "Community Author",
            "0.9.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHQ.bgl","size":10,"date":1}]}""",
            extraFiles: new Dictionary<string, string>
            {
                ["readme.txt"] = "Download page https://flightsim.to/file/12345/newquay",
            });

        var linked = Path.Combine(packages, "Community", "flightbeam-lfbo-real");
        var linkedTarget = Path.Combine(root, "Contrail", "lfbo");
        WritePackage(linkedTarget, "Toulouse", "Flightbeam", "1.1.0", "SCENERY",
            """{"content":[{"path":"scenery/LFBO.bgl","size":10,"date":1}]}""");
        Directory.CreateSymbolicLink(linked, linkedTarget);

        File.WriteAllText(Path.Combine(gsx, "EGHI.ini"), "[GENERAL]\r\nicao = EGHI\r\n");
        File.WriteAllText(Path.Combine(gsx, "EGLL-gaya.ini"), "icao=EGLL\r\n");
        File.WriteAllText(Path.Combine(gsx, "presets.ini"), string.Join("\n", Enumerable.Range(0, 25).Select(i => $"icao=E{i:000}")));
        File.WriteAllText(Path.Combine(packages, "Content.xml"), """
            <Content><Package name="asobo-airport-kden-denver" active="false"/></Content>
            """);

        var library = new UserLibrary
        {
            PackagesPath = packages,
            GsxPath = gsx,
            Watchlist = ["EBBR", "EGHI"],
            Edits =
            {
                [RowKeys.Wish("EBBR")] = new RowEdit { Notes = "Want this one", CodeF = "No" },
                [RowKeys.Package(Path.Combine(packages, "Community", "inibuilds-airport-eghi-southampton"), "EGHI")] =
                    new RowEdit { CodeF = "No", Url = "https://inibuilds.com/eghi" },
            },
        };

        var output = LibraryScanner.Scan(library, Temp(), Temp(), Catalog);
        var rows = output.Rows;

        Assert.DoesNotContain(rows, row => row.Developer == "PMDG");
        Assert.DoesNotContain(rows, row => row.PackageName == "fs-base-genericairports");
        Assert.Contains(rows, row => row.Icao == "EGLL" && row.Source == "GSX" && row.Gsx);

        var southampton = Assert.Single(rows, row => row.Icao == "EGHI");
        Assert.Equal("Southampton", southampton.Name);
        Assert.Equal("UK", southampton.Region);
        Assert.True(southampton.Premium);
        Assert.True(southampton.Gsx);
        Assert.Equal("No", southampton.CodeF);
        Assert.False(southampton.CodeFSuggested);
        Assert.False(southampton.Conflict);
        Assert.Equal("iniBuilds", southampton.Developer);
        Assert.Equal("1.2.0", southampton.Version);
        Assert.Equal("https://inibuilds.com/eghi", southampton.Url);
        Assert.Equal("Community", southampton.Source);
        Assert.DoesNotContain(rows, row => row.Icao == "EGHI" && row.Wishlist);

        var frankfurt = Assert.Single(rows, row => row.Icao == "EDDF");
        Assert.True(frankfurt.Premium);
        Assert.True(frankfurt.BuiltIn);
        Assert.Equal("Built into MSFS", frankfurt.Notes);
        Assert.Equal("Official", frankfurt.Source);
        Assert.Equal("Yes", frankfurt.CodeF);
        Assert.True(frankfurt.CodeFSuggested);
        Assert.False(frankfurt.Conflict);

        var denvers = rows.Where(row => row.Icao == "KDEN").ToList();
        Assert.Equal(2, denvers.Count);
        Assert.Contains(denvers, row => row.Developer == "Flightbeam" && row.Premium && row.Source == "Community");
        var asoboDenver = Assert.Single(denvers, row => row.CreatorMatchesAsobo());
        Assert.False(asoboDenver.Premium);
        Assert.Equal("Disabled in Content Manager", asoboDenver.Notes);
        Assert.True(asoboDenver.Disabled);
        Assert.All(denvers, row => Assert.False(row.Conflict));

        var newquay = Assert.Single(rows, row => row.Icao == "EGHQ");
        Assert.False(newquay.Premium);
        Assert.Contains("flightsim.to", newquay.Url, StringComparison.OrdinalIgnoreCase);

        var toulouse = Assert.Single(rows, row => row.Icao == "LFBO");
        Assert.True(toulouse.Linked);
        Assert.Equal("Update via Contrail", toulouse.Notes);

        var brussels = Assert.Single(rows, row => row.Icao == "EBBR");
        Assert.True(brussels.Wishlist);
        Assert.Equal("No", brussels.CodeF);
        Assert.Equal("Want this one", brussels.Notes);
        Assert.False(string.IsNullOrWhiteSpace(brussels.Name));
        Assert.NotNull(brussels.Latitude);
        Assert.DoesNotContain(rows, row => row.Icao is "GAYA" or "REAL");
    }

    [Fact]
    public void Layout_picks_up_a_second_airport_shipped_in_the_same_package()
    {
        var root = Temp();
        WritePackage(
            Path.Combine(root, "Community", "mkstudios-airport-eick-cork"),
            "Cork",
            "MK Studios",
            "1.0.0",
            "SCENERY",
            """
            {"content":[
              {"path":"scenery/EICK/EICK.bgl","size":1,"date":1},
              {"path":"scenery/EIKY/EIKY.bgl","size":1,"date":1}
            ]}
            """);
        var library = new UserLibrary { PackagesPath = root, GsxPath = Path.Combine(root, "missing-gsx") };
        var output = LibraryScanner.Scan(library, Temp(), Temp(), Catalog);
        var codes = output.Rows.Select(row => row.Icao).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("EICK", codes);
        Assert.Contains("EIKY", codes);
    }

    [Fact]
    public void A_gsx_profile_inside_another_package_does_not_claim_that_airport()
    {
        var root = Temp();
        var gsx = Path.Combine(root, "GSX");
        Directory.CreateDirectory(gsx);
        WritePackage(
            Path.Combine(root, "Community", "inibuilds-airport-kmke-milwaukee"),
            "Milwaukee",
            "iniBuilds",
            "1.0.1",
            "SCENERY",
            """
            {"content":[
              {"path":"scenery/KMKE.bgl","size":1,"date":1},
              {"path":"gsx/eghi-inibuilds.ini","size":1,"date":1},
              {"path":"texture/EGHI_albedo.png","size":1,"date":1}
            ]}
            """);
        File.WriteAllText(Path.Combine(gsx, "eghi-inibuilds.ini"), "[general]\r\nicao = EGHI\r\n");

        var output = LibraryScanner.Scan(new UserLibrary { PackagesPath = root, GsxPath = gsx }, Temp(), Temp(), Catalog);
        var milwaukee = Assert.Single(output.Rows, row => row.Icao == "KMKE");
        Assert.Contains("milwaukee", milwaukee.PackagePath, StringComparison.OrdinalIgnoreCase);
        var southampton = Assert.Single(output.Rows, row => row.Icao == "EGHI");
        Assert.Equal("GSX", southampton.Source);
        Assert.Equal("", southampton.PackagePath);
        Assert.True(southampton.Gsx);
    }

    [Fact]
    public void Load_order_folders_for_the_same_scenery_collapse_to_one_row()
    {
        var root = Temp();
        WritePackage(
            Path.Combine(root, "Community", "vbcorp-airport-lfat-Le-Touquet"),
            "Le Touquet",
            "Vincent Bazillio",
            "4.1.2",
            "SCENERY",
            """{"content":[{"path":"scenery/LFAT.bgl","size":1,"date":1}]}""",
            extraFiles: new Dictionary<string, string>
            {
                ["readme.url"] = "https://sketchfab.com/3d-models/le-touquet",
            });
        WritePackage(
            Path.Combine(root, "Community", "zzz-vbcorp-airport-lfat-le-touquet"),
            "Le Touquet",
            "Vincent Bazillio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/LFAT.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "flightbeam-kden"),
            "Denver",
            "Flightbeam",
            "2.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Official", "asobo-airport-kden-denver"),
            "Denver",
            "Asobo",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.bgl","size":1,"date":1}]}""");

        var output = LibraryScanner.Scan(new UserLibrary { PackagesPath = root }, Temp(), Temp(), Catalog);
        var touquet = Assert.Single(output.Rows, row => row.Icao == "LFAT");
        Assert.Contains("vbcorp-airport-lfat-Le-Touquet", touquet.PackagePath);
        Assert.DoesNotContain("zzz-", touquet.PackagePath);
        Assert.Equal("4.1.2", touquet.Version);
        Assert.Contains("sketchfab.com", touquet.Url, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("zzz-vbcorp-airport-lfat-le-touquet", touquet.Notes);
        Assert.Equal(2, output.Rows.Count(row => row.Icao == "KDEN"));
    }

    [Fact]
    public void Split_folders_from_the_same_developer_collapse_to_one_airport()
    {
        var root = Temp();
        WritePackage(
            Path.Combine(root, "Community", "vcf-ehle-aerial-imagery"),
            "Lelystad imagery",
            "Neutrino",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EHLE.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "vcf-ehle-runways"),
            "Lelystad runways",
            "neutrino",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EHLE.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "pilotplus-airport-eggd-bristol"),
            "Bristol",
            "Pilot Plus",
            "1.0.1",
            "SCENERY",
            """{"content":[{"path":"scenery/EGGD.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "zzz-eggd-bristolinternational-static-removal"),
            "Bristol static removal",
            "GamerClark",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGGD.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "flightbeam-kden"),
            "Denver",
            "Flightbeam",
            "2.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "orbx-kden"),
            "Denver",
            "Orbx",
            "3.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/KDEN.bgl","size":1,"date":1}]}""");

        var output = LibraryScanner.Scan(new UserLibrary { PackagesPath = root }, Temp(), Temp(), Catalog);

        var lelystad = Assert.Single(output.Rows, row => row.Icao == "EHLE");
        Assert.Contains("vcf-ehle", lelystad.PackagePath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("neutrino", lelystad.Developer, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            lelystad.Notes.Contains("vcf-ehle-aerial-imagery", StringComparison.OrdinalIgnoreCase)
            || lelystad.Notes.Contains("vcf-ehle-runways", StringComparison.OrdinalIgnoreCase));

        var bristol = Assert.Single(output.Rows, row => row.Icao == "EGGD");
        Assert.Contains("pilotplus-airport-eggd-bristol", bristol.PackagePath);
        Assert.Equal("Pilot Plus", bristol.Developer);
        Assert.Equal("1.0.1", bristol.Version);
        Assert.Contains("static-removal", bristol.Notes, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, output.Rows.Count(row => row.Icao == "KDEN"));
    }

    [Fact]
    public void Invalid_utf8_in_a_manifest_does_not_abort_the_scan()
    {
        var root = Temp();
        var bad = Path.Combine(root, "Community", "latin-eghi");
        Directory.CreateDirectory(bad);
        var manifest = Encoding.Latin1.GetBytes("""
            {
              "content_type": "SCENERY",
              "title": "Café view",
              "creator": "Aérosoft",
              "package_version": "1.0.0"
            }
            """);
        File.WriteAllBytes(Path.Combine(bad, "manifest.json"), manifest);
        File.WriteAllText(Path.Combine(bad, "layout.json"), """{"content":[{"path":"scenery/EGHI.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "gaya-airport-eddf"),
            "Frankfurt",
            "Gaya",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDF.bgl","size":1,"date":1}]}""");

        var output = LibraryScanner.Scan(new UserLibrary { PackagesPath = root }, Temp(), Temp(), Catalog);

        Assert.Contains(output.Rows, row => row.Icao == "EGHI");
        Assert.Contains(output.Rows, row => row.Icao == "EDDF");
        Assert.DoesNotContain(output.Warnings, warning => warning.Contains("transcode", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Utility_modules_are_skipped_and_two_products_for_one_airport_conflict()
    {
        var root = Temp();
        WritePackage(
            Path.Combine(root, "Community", "fsuipc-lvar-module"),
            "FSUIPC7 WASM Event Module",
            "John L. Dowson",
            "1.1.0",
            "MISC",
            """{"content":[{"path":"modules/LVAR.bgl","size":1,"date":1},{"path":"modules/WASM.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "eddh-hamburg"),
            "Hamburg Helmut Schmidt",
            "cs",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1},{"path":"scenery/LVAR.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "justsim-airport-eddh-hamburg"),
            "Hamburg Helmut Schmidt",
            "JustSim",
            "1.2.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "inibuilds-airport-eghi-southampton"),
            "Southampton",
            "iniBuilds",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHI.bgl","size":1,"date":1}]}""");

        var library = new UserLibrary
        {
            PackagesPath = root,
            GsxPath = Path.Combine(root, "missing-gsx"),
            Edits =
            {
                [RowKeys.Package(Path.Combine(root, "Community", "inibuilds-airport-eghi-southampton"), "EGHI")] =
                    new RowEdit { CodeF = "No" },
            },
        };
        var rows = LibraryScanner.Scan(library, Temp(), Temp(), Catalog).Rows;

        Assert.DoesNotContain(rows, row => row.Icao is "LVAR" or "WASM" or "FSUIPC");
        Assert.DoesNotContain(rows, row => row.PackageName.Contains("fsuipc", StringComparison.OrdinalIgnoreCase));
        var hamburg = rows.Where(row => row.Icao == "EDDH").ToList();
        Assert.Equal(2, hamburg.Count);
        Assert.Contains(hamburg, row => row.Developer == "cs" && row.Version == "0.1.0");
        Assert.Contains(hamburg, row => row.Developer == "JustSim" && row.Version == "1.2.0");
        Assert.All(hamburg, row => Assert.True(row.Conflict));
        Assert.All(hamburg, row => Assert.False(row.CodeFSuggested));

        var southampton = Assert.Single(rows, row => row.Icao == "EGHI");
        Assert.Equal("No", southampton.CodeF);
        Assert.False(southampton.CodeFSuggested);
        Assert.False(CodeFCatalog.Contains("EGHI"));
        Assert.False(CodeFCatalog.Contains("EGLL"));
        Assert.True(CodeFCatalog.Contains("EDDF"));
    }

    [Fact]
    public void A_custom_community_folder_still_includes_store_airports_and_content_xml()
    {
        var local = Temp();
        var roaming = Temp();
        var community = Path.Combine(Temp(), "Community");
        Directory.CreateDirectory(Path.Combine(Directory.GetParent(community)!.FullName, "Official"));
        var storePackages = Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "Packages");
        WritePackage(
            Path.Combine(community, "inibuilds-airport-eghi-southampton"),
            "Southampton",
            "iniBuilds",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHI.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(storePackages, "Official", "OneStore", "asobo-airport-egll-london"),
            "London Heathrow",
            "Asobo Studio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGLL.bgl","size":1,"date":1}]}""");
        File.WriteAllText(
            Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "Content.xml"),
            """<Content><Package name="asobo-airport-eham-schiphol" active="true"/><Package name="asobo-airport-egll-london" active="true"/></Content>""");

        var output = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = community, GsxPath = Path.Combine(community, "missing-gsx") },
            local,
            roaming,
            Catalog);
        var rows = output.Rows;

        Assert.Contains(output.Install.AdditionalPackageRoots, path => SamePath(path, Directory.GetParent(community)!.FullName));
        Assert.Contains(output.Install.AdditionalPackageRoots, path => SamePath(path, storePackages));
        Assert.Contains(rows, row => row.Icao == "EGHI" && row.Source == "Community");

        var heathrow = Assert.Single(rows, row => row.Icao == "EGLL");
        Assert.Equal("Official", heathrow.Source);
        Assert.True(heathrow.BuiltIn);
        Assert.False(heathrow.Premium);
        Assert.Equal("Asobo Studio", heathrow.Developer);
        Assert.Equal("Built into MSFS", heathrow.Notes);
        Assert.False(string.IsNullOrWhiteSpace(heathrow.PackagePath));

        var schiphol = Assert.Single(rows, row => row.Icao == "EHAM");
        Assert.Equal("Official", schiphol.Source);
        Assert.True(schiphol.BuiltIn);
        Assert.False(schiphol.Premium);
        Assert.Equal("Asobo Studio", schiphol.Developer);
        Assert.Equal("", schiphol.PackagePath);
        Assert.Equal("asobo-airport-eham-schiphol", schiphol.PackageName);
        Assert.Contains("Content Manager", schiphol.Notes);
        Assert.Equal("Yes", schiphol.CodeF);
        Assert.True(schiphol.CodeFSuggested);
        Assert.False(heathrow.Conflict);
        Assert.False(schiphol.Conflict);
    }

    [Fact]
    public void Official2024_and_streamed_airport_folders_are_found_below_the_packages_folder()
    {
        var root = Temp();
        WritePackage(
            Path.Combine(root, "Official2024", "OneStore", "asobo-airport-egll-london"),
            "London Heathrow",
            "Asobo Studio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGLL.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "StreamedPackages", "Official", "OneStore", "microsoft-airport-egss-stansted"),
            "Stansted",
            "Microsoft",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGSS.bgl","size":1,"date":1}]}""");
        Directory.CreateDirectory(Path.Combine(root, "StreamedPackages", "asobo-airport-eghc-lands-end"));

        var output = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = root, GsxPath = Path.Combine(root, "missing-gsx") },
            Temp(),
            Temp(),
            Catalog);

        var heathrow = Assert.Single(output.Rows, row => row.Icao == "EGLL");
        Assert.Equal("Official", heathrow.Source);
        Assert.True(heathrow.BuiltIn);
        Assert.False(heathrow.Premium);

        var stansted = Assert.Single(output.Rows, row => row.Icao == "EGSS");
        Assert.Equal("Streamed", stansted.Source);
        Assert.True(stansted.BuiltIn);

        var landsEnd = Assert.Single(output.Rows, row => row.Icao == "EGHC");
        Assert.Equal("Streamed", landsEnd.Source);
        Assert.Equal("Asobo Studio", landsEnd.Developer);
        Assert.True(Directory.Exists(landsEnd.PackagePath));
    }

    [Fact]
    public void Official2024_beside_community_and_content_xml_under_the_xbox_id_are_included()
    {
        var parent = Temp();
        var community = Path.Combine(parent, "Community");
        Directory.CreateDirectory(community);
        WritePackage(
            Path.Combine(parent, "Official2024", "asobo-airport-lfpg-paris"),
            "Paris",
            "Asobo Studio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/LFPG.bgl","size":1,"date":1}]}""");

        var local = Temp();
        var xbox = Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "253327479234");
        Directory.CreateDirectory(xbox);
        File.WriteAllText(Path.Combine(xbox, "Content.xml"), """
            <Content><Package name="microsoft-airport-lowi-innsbruck" active="Activated"/></Content>
            """);

        var output = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = community, GsxPath = Path.Combine(parent, "missing-gsx") },
            local,
            Temp(),
            Catalog);

        var paris = Assert.Single(output.Rows, row => row.Icao == "LFPG");
        Assert.Equal("Official", paris.Source);
        Assert.True(paris.BuiltIn);

        var innsbruck = Assert.Single(output.Rows, row => row.Icao == "LOWI");
        Assert.Equal("Official", innsbruck.Source);
        Assert.Equal("", innsbruck.PackagePath);
        Assert.Contains("Content Manager", innsbruck.Notes);
    }

    [Fact]
    public void A_community_package_listed_in_content_xml_is_not_a_second_airport()
    {
        var root = Temp();
        var packages = Path.Combine(root, "Packages");
        WritePackage(
            Path.Combine(packages, "Community", "burningbluedesign-airport-egha-compton-abbas"),
            "Compton Abbas",
            "Burning Blue Design",
            "1.0.10",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHA.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Official2024", "microsoft-airport-eghc-lands-end"),
            "Land's End",
            "Microsoft",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHC.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "superspud-airport-eghc-lands-end"),
            "Land's End",
            "superspud",
            "1.8.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHC.bgl","size":1,"date":1}]}""");

        var local = Temp();
        var xbox = Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "253327");
        Directory.CreateDirectory(xbox);
        File.WriteAllText(Path.Combine(xbox, "Content.xml"), """
            <Content>
              <Package name="communityfs20-burningbluedesign-airport-egha-compton-abbas" active="true"/>
              <Package name="communityfs20-superspud-airport-eghc-lands-end" active="true"/>
              <Package name="asobo-airport-egll-london" active="true"/>
            </Content>
            """);

        var output = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = packages, GsxPath = Path.Combine(root, "missing-gsx") },
            local,
            Temp(),
            Catalog);

        var compton = Assert.Single(output.Rows, row => row.Icao == "EGHA");
        Assert.Equal("Burning Blue Design", compton.Developer);
        Assert.Equal("Community", compton.Source);
        Assert.False(compton.Conflict);

        var landsEnd = output.Rows.Where(row => row.Icao == "EGHC").ToList();
        Assert.Equal(2, landsEnd.Count);
        Assert.All(landsEnd, row => Assert.True(row.Conflict));
        Assert.Contains(landsEnd, row => row.Developer == "Microsoft");
        Assert.Contains(landsEnd, row => row.Developer == "superspud");

        var heathrow = Assert.Single(output.Rows, row => row.Icao == "EGLL");
        Assert.Contains("Content Manager", heathrow.Notes);
    }

    [Fact]
    public void An_fs20_content_manager_name_matches_the_fs24_streamed_folder()
    {
        var root = Temp();
        Directory.CreateDirectory(Path.Combine(root, "StreamedPackages", "fs24-asobo-airport-eddf-frankfurt"));
        WritePackage(
            Path.Combine(root, "Community", "sim-wings-airport-eddm-munich"),
            "Munich",
            "sim-wings",
            "2.3.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDM.bgl","size":1,"date":1}]}""");
        Directory.CreateDirectory(Path.Combine(root, "Official2024", "microsoft-airport-eddm-munich"));

        var local = Temp();
        var xbox = Path.Combine(local, "Packages", InstallLocator.StorePackageFamily, "LocalCache", "253327");
        Directory.CreateDirectory(xbox);
        File.WriteAllText(Path.Combine(xbox, "Content.xml"), """
            <Content>
              <Package name="fs20-asobo-airport-eddf-frankfurt" active="true"/>
              <Package name="fs24-asobo-airport-eddf-frankfurt" active="true"/>
              <Package name="fs20-asobo-airport-egll-london" active="true"/>
              <Package name="fs24-asobo-airport-egll-london" active="true"/>
            </Content>
            """);

        var output = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = root, GsxPath = Path.Combine(root, "missing-gsx") },
            local,
            Temp(),
            Catalog);

        var frankfurt = Assert.Single(output.Rows, row => row.Icao == "EDDF");
        Assert.Equal("Streamed", frankfurt.Source);
        Assert.Equal("Asobo Studio", frankfurt.Developer);
        Assert.False(frankfurt.Conflict);
        Assert.Contains("fs24-asobo-airport-eddf-frankfurt", frankfurt.PackagePath, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Content Manager", frankfurt.Notes);

        var heathrow = Assert.Single(output.Rows, row => row.Icao == "EGLL");
        Assert.Contains("Content Manager", heathrow.Notes);
        Assert.False(heathrow.Conflict);

        var munich = output.Rows.Where(row => row.Icao == "EDDM").ToList();
        Assert.Equal(2, munich.Count);
        Assert.All(munich, row => Assert.True(row.Conflict));
        Assert.Contains(munich, row => row.Developer == "Microsoft");
        Assert.Contains(munich, row => row.Developer == "sim-wings");
        Assert.DoesNotContain(output.Warnings, warning => warning.Contains("packages folder chosen", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Conflict_choices_are_kept_and_addons_hide_stock_airports()
    {
        var root = Temp();
        var gsx = Path.Combine(root, "gsx");
        Directory.CreateDirectory(gsx);
        File.WriteAllText(Path.Combine(gsx, "EGSS.ini"), "icao=EGSS\r\n");
        WritePackage(
            Path.Combine(root, "Official2024", "asobo-airport-eddf-frankfurt"),
            "Frankfurt",
            "Asobo Studio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDF.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Official", "inibuilds-airport-eghi-southampton"),
            "Southampton",
            "iniBuilds",
            "4.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EGHI.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Official2024", "microsoft-airport-eddm-munich"),
            "Munich",
            "Microsoft",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDM.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "sim-wings-airport-eddm-munich"),
            "Munich",
            "sim-wings",
            "2.3.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDM.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(root, "Community", "justsim-airport-eddh-hamburg"),
            "Hamburg",
            "JustSim",
            "1.2.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1}]}""");

        ScanOutput Scan(UserLibrary library) =>
            LibraryScanner.Scan(library, Temp(), Temp(), Catalog);

        var library = new UserLibrary
        {
            PackagesPath = root,
            GsxPath = gsx,
            Watchlist = ["LFPG"],
        };
        var rows = Scan(library).Rows;
        var facts = rows.Select(row => new SceneryFact(row.Icao, row.Source, row.Developer, row.Wishlist)).ToList();
        bool Addon(AirportRow row) =>
            AddonView.Include(facts, new SceneryFact(row.Icao, row.Source, row.Developer, row.Wishlist));

        Assert.False(Addon(Assert.Single(rows, row => row.Icao == "EDDF")));
        Assert.True(Addon(Assert.Single(rows, row => row.Icao == "EGHI")));
        Assert.True(Addon(Assert.Single(rows, row => row.Icao == "EDDH")));
        Assert.True(Addon(Assert.Single(rows, row => row.Icao == "EGSS" && row.Source == "GSX")));
        Assert.True(Addon(Assert.Single(rows, row => row.Icao == "LFPG")));
        Assert.True(AddonView.IsStockPublisher("Blackshark.ai"));
        Assert.False(AddonView.IsStockPublisher("iniBuilds"));

        var munich = rows.Where(row => row.Icao == "EDDM").ToList();
        Assert.Equal(2, munich.Count);
        Assert.All(munich, row => Assert.True(Addon(row)));
        var wings = Assert.Single(munich, row => row.Developer == "sim-wings");
        Assert.Contains("Microsoft 1.0.0", wings.ConflictWith, StringComparison.Ordinal);
        Assert.Contains("microsoft-airport-eddm-munich", wings.ConflictWith, StringComparison.OrdinalIgnoreCase);
        var microsoft = Assert.Single(munich, row => row.Developer == "Microsoft");
        Assert.Contains("sim-wings 2.3.0", microsoft.ConflictWith, StringComparison.Ordinal);
        Assert.Contains("sim-wings-airport-eddm-munich", microsoft.ConflictWith, StringComparison.OrdinalIgnoreCase);

        var key = ConflictChoices.Key("EDDM", munich.Select(row => row.PackageName));
        var accepted = Scan(new UserLibrary
        {
            PackagesPath = root,
            GsxPath = gsx,
            ConflictChoices = { [key] = "accept" },
        }).Rows.Where(row => row.Icao == "EDDM").ToList();
        Assert.Equal(2, accepted.Count);
        Assert.All(accepted, row => Assert.False(row.Conflict));
        Assert.All(accepted, row => Assert.Equal("accept", row.ConflictChoice));

        var kept = Scan(new UserLibrary
        {
            PackagesPath = root,
            GsxPath = gsx,
            ConflictChoices = { [key] = "keep:" + wings.PackageName },
        }).Rows.Where(row => row.Icao == "EDDM").ToList();
        var only = Assert.Single(kept);
        Assert.Equal("sim-wings", only.Developer);
        Assert.False(only.Conflict);
        Assert.Equal("keep", only.ConflictChoice);
        Assert.Contains("Microsoft 1.0.0", only.ConflictWith, StringComparison.Ordinal);

        var stale = Scan(new UserLibrary
        {
            PackagesPath = root,
            GsxPath = gsx,
            ConflictChoices = { ["EDDM|some-other-package"] = "accept" },
        }).Rows.Where(row => row.Icao == "EDDM").ToList();
        Assert.Equal(2, stale.Count);
        Assert.All(stale, row => Assert.True(row.Conflict));
    }

    [Fact]
    public void A_package_disabled_in_content_manager_is_not_a_conflict()
    {
        var root = Temp();
        var packages = Path.Combine(root, "Packages");
        WritePackage(
            Path.Combine(packages, "Community", "justsim-airport-eddh-hamburg"),
            "Hamburg",
            "JustSim",
            "1.2.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "eddh-hamburg"),
            "Hamburg",
            "cs",
            "0.1.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Official2024", "asobo-airport-eddh-hamburg"),
            "Hamburg",
            "Asobo Studio",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDH.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Community", "sim-wings-airport-eddm-munich"),
            "Munich",
            "sim-wings",
            "2.3.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDM.bgl","size":1,"date":1}]}""");
        WritePackage(
            Path.Combine(packages, "Official2024", "microsoft-airport-eddm-munich"),
            "Munich",
            "Microsoft",
            "1.0.0",
            "SCENERY",
            """{"content":[{"path":"scenery/EDDM.bgl","size":1,"date":1}]}""");
        Directory.CreateDirectory(Path.Combine(packages, "StreamedPackages", "fs24-asobo-airport-eddf-frankfurt"));
        File.WriteAllText(Path.Combine(packages, "Content.xml"), """
            <Content>
              <Package name="communityfs20-sim-wings-airport-eddm-munich" active="false"/>
              <Package name="fs20-asobo-airport-eddf-frankfurt" active="false"/>
              <Package name="asobo-airport-eddh-hamburg" active="false"/>
            </Content>
            """);

        var rows = LibraryScanner.Scan(
            new UserLibrary { PackagesPath = packages, GsxPath = Path.Combine(root, "missing-gsx") },
            Temp(),
            Temp(),
            Catalog).Rows;

        var hamburg = rows.Where(row => row.Icao == "EDDH").ToList();
        Assert.Equal(3, hamburg.Count);
        var justsim = Assert.Single(hamburg, row => row.Developer == "JustSim");
        var custom = Assert.Single(hamburg, row => row.Developer == "cs");
        var asobo = Assert.Single(hamburg, row => row.Developer == "Asobo Studio");
        Assert.False(justsim.Disabled);
        Assert.False(custom.Disabled);
        Assert.True(justsim.Conflict);
        Assert.True(custom.Conflict);
        Assert.True(asobo.Disabled);
        Assert.False(asobo.Conflict);

        var munich = rows.Where(row => row.Icao == "EDDM").ToList();
        Assert.Equal(2, munich.Count);
        Assert.True(Assert.Single(munich, row => row.Developer == "sim-wings").Disabled);
        Assert.False(Assert.Single(munich, row => row.Developer == "Microsoft").Disabled);
        Assert.All(munich, row => Assert.False(row.Conflict));

        var frankfurt = Assert.Single(rows, row => row.Icao == "EDDF");
        Assert.True(frankfurt.Disabled);
        Assert.False(frankfurt.Conflict);
        Assert.Contains("Disabled in Content Manager", frankfurt.Notes);
    }

    [Fact]
    public void Edits_round_trip_through_the_library_file()
    {
        var path = Path.Combine(Temp(), "library.json");
        var library = new UserLibrary
        {
            PackagesPath = @"D:\MSFS",
            SourceFilter = "Community",
            Watchlist = ["egss"],
            Edits = { ["wish|EGSS"] = new RowEdit { CodeF = "Yes", Notes = "Stansted" } },
            ConflictChoices = { ["EDDM|microsoft-airport-eddm-munich|sim-wings-airport-eddm-munich"] = "accept" },
        };
        LibraryStore.Save(path, library);
        var loaded = LibraryStore.Load(path);
        Assert.Equal(@"D:\MSFS", loaded.PackagesPath);
        Assert.Equal("Community", loaded.SourceFilter);
        Assert.Equal("EGSS", Assert.Single(loaded.Watchlist));
        Assert.Equal("Yes", loaded.Edits["wish|EGSS"].CodeF);
        Assert.Equal("accept", loaded.ConflictChoices["eddm|microsoft-airport-eddm-munich|sim-wings-airport-eddm-munich"]);
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static string Temp()
    {
        var path = Path.Combine(Path.GetTempPath(), "ledger-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WritePackage(
        string directory,
        string title,
        string creator,
        string version,
        string contentType,
        string layout,
        Dictionary<string, string>? extraFiles = null)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "manifest.json"), $$"""
            {
              "dependencies": [],
              "content_type": "{{contentType}}",
              "title": "{{title}}",
              "manufacturer": "",
              "creator": "{{creator}}",
              "package_version": "{{version}}"
            }
            """);
        File.WriteAllText(Path.Combine(directory, "layout.json"), layout);
        if (extraFiles is null)
            return;
        foreach (var (name, contents) in extraFiles)
            File.WriteAllText(Path.Combine(directory, name), contents);
    }

    private static string LayoutWithManyAirports()
    {
        var paths = Enumerable.Range(0, 30).Select(i =>
            $"{{\"path\":\"scenery/E{i:000}.bgl\",\"size\":1,\"date\":1}}");
        return "{\"content\":[" + string.Join(",", paths) + "]}";
    }
}

file static class RowAssert
{
    public static bool CreatorMatchesAsobo(this AirportRow row) =>
        row.Developer.Contains("Asobo", StringComparison.OrdinalIgnoreCase);
}
