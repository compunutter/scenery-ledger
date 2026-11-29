Fixes v0.1, which closed immediately and never opened a window.

Unzip the whole zip and run `SceneryLedger.App.exe`. Keep the `Map` folder beside the executable. This build is one self-contained 64-bit program, so it does not need a separate .NET install or the Windows App Runtime. The map needs WebView2, which current Windows 11 already has.

If it still cannot start, a message names the error and writes `%LOCALAPPDATA%\SceneryLedger\startup.log`.
