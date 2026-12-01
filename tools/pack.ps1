# Publish the unpackaged WinUI app and wrap it in a Velopack installer.
param(
    [string]$Version,
    [string]$OutputDir = "Releases"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$csproj = "src/SceneryLedger.App/SceneryLedger.App.csproj"
if (-not $Version) {
    $Version = ([xml](Get-Content $csproj)).Project.PropertyGroup.Version |
        Where-Object { $_ } |
        Select-Object -First 1
}

dotnet publish $csproj -c Release -p:Platform=x64 -r win-x64 -o publish
$exe = Get-Item publish\SceneryLedger.App.exe
if ($exe.Length -lt 30MB) {
    throw "SceneryLedger.App.exe is only $($exe.Length) bytes. The single-file publish did not include the runtime."
}

Get-ChildItem publish -Recurse -Filter *.pdb | Remove-Item -Force
dotnet tool update -g vpk --version 1.2.161 | Out-Null

$notes = ".github/release-v$Version.md"
$packArgs = @(
    "pack",
    "-u", "SceneryLedger.App",
    "-v", $Version,
    "-p", "publish",
    "-e", "SceneryLedger.App.exe",
    "-r", "win-x64",
    "-o", $OutputDir,
    "--packTitle", "Scenery Ledger",
    "--packAuthors", "Scenery Ledger",
    "--shortcuts", "Desktop,StartMenuRoot",
    "--icon", "src/SceneryLedger.App/Assets/SceneryLedger.ico"
)
if (Test-Path $notes) {
    $packArgs += @("--releaseNotes", $notes)
}

vpk @packArgs
if ($LASTEXITCODE -ne 0) {
    throw "vpk pack failed with exit code $LASTEXITCODE."
}
Write-Host "Installer is in $OutputDir (Setup.exe). Version $Version."
