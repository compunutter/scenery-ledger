using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SceneryLedger.Views;

public sealed partial class SettingsPage : Page
{
    private bool _ready;

    public SettingsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        var library = App.Session.Library;
        PackagesBox.Text = library.PackagesPath ?? "";
        GsxBox.Text = library.GsxPath ?? "";
        StartupSwitch.IsOn = library.ScanOnStartup;
        VersionText.Text = $"Version {AppUpdates.DisplayVersion}. The installer checks GitHub for a newer release when the app starts and restarts if one is found.";
        var install = App.Session.Install;
        Detected.Text = install is null
            ? "No scan yet. Save and scan to detect the MSFS 2024 edition."
            : $"Edition: {install.Edition}\nPackages: {install.PackagesRoot ?? "not found"}\nStreamed: {install.StreamedRoot ?? "not found"}\nGSX: {install.GsxRoot ?? "not found"}\nUserCfg.opt: {install.UserCfgPath ?? "not found"}";
        _ready = true;
    }

    private void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_ready)
            App.Session.RememberScanOnStartup(StartupSwitch.IsOn);
    }

    private async void OnBrowsePackages(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
            PackagesBox.Text = folder.Path;
    }

    private async void OnBrowseGsx(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
            GsxBox.Text = folder.Path;
    }

    private void OnClearPackages(object sender, RoutedEventArgs e) => PackagesBox.Text = "";

    private void OnClearGsx(object sender, RoutedEventArgs e) => GsxBox.Text = "";

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        App.Session.SetPaths(PackagesBox.Text, GsxBox.Text);
        await App.Session.ScanAsync(fitMap: true);
        if (App.MainAppWindow is MainWindow window)
            window.ShowLibrary();
        else if (Frame.CanGoBack)
            Frame.GoBack();
        else
            Frame.Navigate(typeof(LibraryPage));
    }

    private void OnOpenLibrary(object sender, RoutedEventArgs e)
    {
        var path = App.Session.StorePath;
        App.Session.SaveNow();
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{path}\"",
            UseShellExecute = true,
        });
    }

    private static async Task<Windows.Storage.StorageFolder?> PickFolderAsync()
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
        return await picker.PickSingleFolderAsync();
    }
}
