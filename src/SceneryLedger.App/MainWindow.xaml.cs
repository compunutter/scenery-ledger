using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

    private bool _syncingNav;

    public void ShowLibrary()
    {
        _syncingNav = true;
        foreach (var item in Nav.MenuItems)
        {
            if (item is NavigationViewItem navItem && navItem.Tag as string == "library")
                Nav.SelectedItem = navItem;
        }

        _syncingNav = false;
        if (ContentFrame.CanGoBack)
            ContentFrame.GoBack();
        else if (ContentFrame.CurrentSourcePageType != typeof(LibraryPage))
            ContentFrame.Navigate(typeof(LibraryPage));
    }

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (_syncingNav)
            return;
        var page = args.IsSettingsInvoked ? typeof(SettingsPage) : typeof(LibraryPage);
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page);
    }
}
