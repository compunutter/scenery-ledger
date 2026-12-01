using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;
using Velopack.Windows;
using WinRT;

namespace SceneryLedger;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => EnsureShortcuts())
            .OnAfterUpdateFastCallback(_ => EnsureShortcuts())
            .Run();
        ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    private static void EnsureShortcuts()
    {
        try
        {
            new Shortcuts().CreateShortcutForThisExe(ShortcutLocation.Desktop | ShortcutLocation.StartMenuRoot);
        }
        catch (Exception)
        {
            // The installer also creates these. A failure here must not stop the app.
        }
    }
}