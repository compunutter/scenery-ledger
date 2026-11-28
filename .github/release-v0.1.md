First release of Scenery Ledger.

Unzip `SceneryLedger-v0.1-win-x64.zip` and run `SceneryLedger.App.exe`. This is a self-contained 64-bit build, so it does not need a separate .NET install or the Windows App Runtime. The map needs WebView2, which current Windows 11 already has, and a network connection for the map tiles. The table works without either.

On first launch it reads the MSFS 2024 scenery library (Community, Official and Streamed) and `%AppData%\Virtuali\GSX\MSFS`. Code F, premium, URL, notes and tags are kept in `%LOCALAPPDATA%\SceneryLedger\library.json` and survive later scans. Use Settings if the packages folder is not detected from `UserCfg.opt`.
