using Velopack;
using Velopack.Sources;

namespace SceneryLedger;

internal static class AppUpdates
{
    public const string GitHubRepo = "https://github.com/compunutter/scenery-ledger";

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
        try
        {
            var manager = new UpdateManager(new GithubSource(GitHubRepo, null, prerelease: false));
            if (!manager.IsInstalled)
                return;

            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
                return;

            await manager.DownloadUpdatesAsync(update).ConfigureAwait(false);
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception ex)
        {
            Log(ex);
        }
    }

    private static void Log(Exception ex)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SceneryLedger");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "update.log"),
                $"--- {DateTimeOffset.Now:u} ---{Environment.NewLine}{ex}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Updating is best-effort; the library still works without it.
        }
    }
}
