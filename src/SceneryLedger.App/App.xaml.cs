using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace SceneryLedger;

public partial class App : Application
{
    private Window? _window;

    public static Window? MainAppWindow { get; private set; }
    public static LibrarySession Session { get; private set; } = null!;

    public App()
    {
        try
        {
            InitializeComponent();
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex);
            throw;
        }

        UnhandledException += (_, args) =>
        {
            ReportStartupFailure(args.Exception);
            args.Handled = false;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            var queue = DispatcherQueue.GetForCurrentThread()
                ?? throw new InvalidOperationException("The window dispatcher is not running.");
            Session = new LibrarySession(queue);
            Session.Load();
            _window = new MainWindow();
            MainAppWindow = _window;
            _window.Activate();
            _ = AppUpdates.ApplyOnStartupAsync();
            if (Session.Library.ScanOnStartup)
                _ = Session.ScanAsync(fitMap: true);
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex);
        }
    }

    internal static void ReportStartupFailure(Exception ex)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SceneryLedger");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "startup.log");
            File.AppendAllText(path, $"--- {DateTimeOffset.Now:u} ---{Environment.NewLine}{ex}{Environment.NewLine}");
            MessageBox(IntPtr.Zero, ex.Message + Environment.NewLine + Environment.NewLine + "Details were written to:" + Environment.NewLine + path, "Scenery Ledger", 0x10);
        }
        catch (Exception)
        {
            // Last resort: the process is already failing.
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
}
