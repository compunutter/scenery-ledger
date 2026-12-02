# Scenery Ledger

A Windows app that reads the Microsoft Flight Simulator 2024 scenery library and the GSX Pro airport-profile folder, and keeps a list of what is actually installed. It replaces a hand-kept Notion table: ICAO, name, region, premium, GSX, Code F, developer, version, URL and notes, plus a map.

The scanning and merge logic lives in a .NET 8 class library and is covered by tests. The window is an unpackaged WinUI 3 app and builds on Windows only.

## Download

[v0.1.16](https://github.com/compunutter/scenery-ledger/releases/tag/v0.1.16) is a 64-bit Windows installer (`SceneryLedger.App-win-Setup.exe`). It does not need a separate .NET or Windows App Runtime install. The map needs WebView2 (already on current Windows 11) and a network connection for the tiles.

The installer puts **Scenery Ledger** on the desktop and in the Start menu, with the app icon. Installed copies check GitHub for a newer release when they start, download it in the background, and restart into it. The library file stays in `%LOCALAPPDATA%\SceneryLedger\library.json`. A zip of the raw program is still attached for a portable run without updates.

## What a scan fills in

| Column | Where it comes from |
| --- | --- |
| ICAO | Folder name, manifest title, paths inside `layout.json`, and the GSX file name |
| Name | Embedded OurAirports catalogue, otherwise the package title. Editable |
| Region | ICAO prefix, using the same buckets as the sheet (UK, DE, EI, BE, US, ESP, FR, AU/SW, ME, and the country code otherwise) |
| Premium | Guessed from the publisher, or from a third-party airport in Official or Streamed. A flightsim.to link is not premium. Click the box to override |
| GSX | Ticked only when a profile for that ICAO is in the GSX folder. A profile that is still inside the scenery package is mentioned, not ticked |
| Code F | Suggested when OurAirports lists a runway at least 60 m wide and 2,440 m long. Not an official code, and Heathrow is missing. Click the cell to cycle blank, Yes, No. Your choice is kept |
| Developer | `creator` in `manifest.json` |
| Version | `package_version` |
| URL | A link found in a readme or url file in the package, preferring flightsim.to. Editable |
| Notes | “Built into MSFS”, “Update via Contrail” for a linked Community package, or “Disabled in Content Manager”. Editable |
| Tag | Free text, shown as a small pill beside the name (for example Open). Not detected |

Two packages for the same ICAO stay as two rows. When they are different products, both rows are marked Conflict and the Conflicts filter shows only those airports. Airports you add with **Add airport** stay on the list until a package or a GSX profile covers them, and any name, notes, URL, tag, Code F or premium you set on that wishlist row is kept when the package later appears. Edits are stored in `%LOCALAPPDATA%\SceneryLedger\library.json`. A scan does not write to the simulator or to GSX.

Source (Community, Official, Streamed, GSX, or not installed) is in the details pane rather than a table column. The Addons filter shows your packages: Community, third-party Official and Streamed, GSX-only profiles, and airports you added. Asobo, Microsoft and Blackshark airports stay hidden unless one of your packages is installed for the same ICAO. The app opens on Addons, and remembers the last source you chose.

## Where it looks

MSFS 2024, Microsoft Store and Steam:

- `InstalledPackagesPath` inside `UserCfg.opt`
- Store: `%LOCALAPPDATA%\Packages\Microsoft.Limitless_8wekyb3d8bbwe\LocalCache\`
- Steam: `%APPDATA%\Microsoft Flight Simulator 2024\`
- `Community`, `Community2024`, `Official`, `Official2020`, `Official2024` and `StreamedPackages`

A packages folder set in Settings does not hide the built-in airports. The Store and Steam package folders and both `StreamedPackages` folders are scanned as well. If the chosen folder is Community and `Official2024` or `StreamedPackages` sits beside it, that parent folder is scanned too. The walk goes deep enough for `Official2024\OneStore\` and `StreamedPackages\Official\OneStore\`. A folder named like `asobo-airport-egll-london` is kept even when it has no manifest yet, which is how streamed airports are often stored. `Content.xml` is also read from the Xbox user folder under LocalCache, and adds official airports that are listed but not downloaded. Those rows have no folder to open.

GSX Pro airport profiles (shared by MSFS 2020 and 2024):

- `%APPDATA%\Virtuali\GSX\MSFS`

Aircraft profiles under `%APPDATA%\Virtuali\Airplanes` are ignored. `presets.ini` and any file with more than 20 `icao=` keys are ignored. Override either folder in Settings if the sim is on another drive.

## Map

The map is a WebView2 page. The basemap is the OpenFreeMap Positron style, which does not need an API key. A diamond means a GSX profile is installed, and a circle means it is not. Amber means premium, and slate means it is not. Not installed airports stay pale grey. Nearby airports are clustered. Hovering a marker shows the airport, including when two scenery packages are installed for it. Clicking it selects the row, and selecting a row pans the map. The map needs the WebView2 runtime and a network connection for the tiles and the map script. The table works without either.

## Build

Requirements on Windows:

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (the app) and the .NET 8 SDK (the tests; the .NET 10 SDK can build both)
- [WebView2 runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (already present on current Windows 11)

The published app carries its own .NET and Windows App SDK runtime. A separate Windows App Runtime install is not required.

```powershell
dotnet test tests/SceneryLedger.Core.Tests/SceneryLedger.Core.Tests.csproj -c Release
dotnet publish src/SceneryLedger.App/SceneryLedger.App.csproj -c Release -p:Platform=x64 -r win-x64
```

The executable is `SceneryLedger.App.exe` in the publish folder (`src/SceneryLedger.App/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/publish/`).

To wrap that publish folder in an installer (needs the `vpk` .NET tool):

```powershell
powershell -File tools/pack.ps1
```

The Setup.exe lands in `Releases/`. Auto-update only runs after that installer (or a later Velopack update) has been used; a raw `dotnet publish` exe does not.

On Linux or macOS only the library tests can be built. The WinUI project needs the Windows SDK.

To refresh the embedded airport list (about 20,000 four-letter idents from [OurAirports](https://ourairports.com/data/)):

```bash
python3 tools/build-airport-db.py
```

Then rebuild. Only catalogue ICAOs are taken from folder names and layout files, so a utility such as the FSUIPC WASM module is not turned into an airport.

## Limits

- Code F is a suggestion from runway width, not an official aerodrome reference code. Airports with narrower runways, including Heathrow, are left blank. Click the cell to override; clearing it back to the suggestion drops the override.
- Premium is a guess. Asobo and Microsoft airports are not ticked, including the handcrafted ones shipped with MSFS. Override it when the guess is wrong; clearing the value back to the guess drops the override.
- A Community junction or symlink is labelled “Update via Contrail”. A folder you linked yourself gets the same note.
- A package with more than 24 ICAO codes and no ICAO in its folder name is treated as world data and skipped. Folders whose names contain FSUIPC, LVAR or WASM, and which are not an airport or scenery package, are skipped.
- Two Community folders for one airport are shown once when they are the same product: the names match after a `zzz-` or `00-` load-order prefix is removed, one name extends the other, or the same developer used a shared name such as `vcf-ehle-runways` and `vcf-ehle-aerial-imagery`. A static-removal or exclusion folder is folded into the airport it supports when there is only one. Different products for the same ICAO stay separate and are marked Conflict, unless one of them is switched off in Content Manager. A disabled package stays on the list and does not count. A Community package is also named in Content Manager with a `communityfs20-` prefix; that is the same package, not a second scenery. The same applies to a built-in airport listed as `fs20-asobo-airport-eddf-frankfurt` when the streamed folder is `fs24-asobo-airport-eddf-frankfurt`. A payware airport and the Microsoft airport for the same ICAO stay as two rows. The details pane names the other package, and the map popup does the same. **Same package — keep this one** hides the other row. **Keep all — stop flagging** leaves both rows and clears the Conflict mark. Either choice is stored in `library.json` and kept on the next scan, until the set of packages for that airport changes.
- A GSX profile file inside another airport's package is not treated as that airport. Installed profiles still come from the GSX folder. **Find GSX profile** opens `flightsim.to/search` for that ICAO under the GSX Pro category. flightsim.to does not provide a download the app can install.
- Official packages are read, never written. A built-in airport that is only named in Content Manager is listed without a package folder.
- GSX ini files are not filtered into 2020-only versus 2024-only profiles.
- The Windows build of this repository is what produces the app. The scanner tests do not compile the WinUI project.
