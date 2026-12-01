using Microsoft.UI.Xaml;
using SceneryLedger.Views;
using Windows.Graphics;

namespace SceneryLedger;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        try
        {
            AppWindow.Resize(new SizeInt32(1440, 920));
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "SceneryLedger.ico");
            if (File.Exists(icon))
                AppWindow.SetIcon(icon);
        }
        catch (Exception)
        {
            // The default window size is fine if AppWindow is not ready yet.
        }

        ContentFrame.Navigate(typeof(LibraryPage));
    }

    public void ShowLibrary()
    {
        if (ContentFrame.CurrentSourcePageType != typeof(LibraryPage))
            ContentFrame.Navigate(typeof(LibraryPage));
    }

    public void ShowSettings()
    {
        if (ContentFrame.CurrentSourcePageType != typeof(SettingsPage))
            ContentFrame.Navigate(typeof(SettingsPage));
    }
}