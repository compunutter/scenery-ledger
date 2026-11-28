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
        InitializeComponent();
        UnhandledException += (_, args) => args.Handled = false;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        Session = new LibrarySession(queue);
        Session.Load();
        _window = new MainWindow();
        MainAppWindow = _window;
        _window.Activate();
        if (Session.Library.ScanOnStartup)
            _ = Session.ScanAsync(fitMap: true);
    }
}
