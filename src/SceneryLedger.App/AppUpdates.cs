using Velopack;
using Velopack.Sources;

namespace SceneryLedger;

internal static class AppUpdates
{
    private static int _running;

    public const string GitHubRepo = "https://github.com/compunutter/scenery-ledger";

    public static string Status { get; private set; } = "";

    public static event Action<string>? StatusChanged;

    public static string DisplayVersion
    {
        get
        {
            var version = typeof(App).Assembly.GetName().Version;
            return version is null ? "0.0.0" : version.ToString(3);
        }
    }

    public static async Task ApplyOnStartupAsync()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
            return;

        try
        {
            var manager = new UpdateManager(new GithubSource(GitHubRepo, null, prerelease: false));
            if (!manager.IsInstalled)
            {
                SetStatus("This copy was not installed with Setup, so it cannot update. Run SceneryLedger.App-win-Setup.exe and open that shortcut.");
                return;
            }

            SetStatus("Checking GitHub for a newer release...");
            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
            {
                SetStatus($"Version {DisplayVersion} is the latest.");
                return;
            }

            var next = update.TargetFullRelease.Version.ToString();
            SetStatus($"Downloading {next}...");
            await manager.DownloadUpdatesAsync(update).ConfigureAwait(false);
            SetStatus($"Restarting into {next}...");
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception ex)
        {
            Log(ex);
            SetStatus("Update check failed: " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private static void SetStatus(string text)
    {
        Status = text;
        Log(text);
        StatusChanged?.Invoke(text);
    }

    private static void Log(Exception ex) => Log(ex.ToString());

    private static void Log(string text)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SceneryLedger");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "update.log"),
                $"--- {DateTimeOffset.Now:u} ---{Environment.NewLine}{text}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Updating is best-effort; the library still works without it.
        }
    }
}
