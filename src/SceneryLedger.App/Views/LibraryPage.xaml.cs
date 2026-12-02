using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using SceneryLedger.Core.Library;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SceneryLedger.Views;

public sealed partial class LibraryPage : Page
{
    private readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private CoreWebView2? _core;
    private AirportRowView? _hooked;
    private bool _mapReady;
    private bool _mapStarting;
    private bool _refreshing;
    private string _sort = "icao";
    private bool _descending;
    private bool _viewReady;

    public LibraryPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        App.Session.LibraryChanged += OnLibraryChanged;
        AppUpdates.StatusChanged += OnUpdateStatus;
        if (!string.IsNullOrWhiteSpace(AppUpdates.Status))
            ShowUpdateStatus(AppUpdates.Status);
        if (RegionBox.ItemsSource is null)
            RegionBox.ItemsSource = new List<string> { "All regions" };

        SelectSource(App.Session.Library.SourceFilter);
        _viewReady = true;
        ApplyView(App.Session.Library.ViewMode, persist: false);
        ApplyFilter(fromScan: false);
        UpdateSortHeaders();
        _ = EnsureMapAsync();
    }

    protected override void OnNavigatedFrom(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        App.Session.LibraryChanged -= OnLibraryChanged;
        AppUpdates.StatusChanged -= OnUpdateStatus;
        if (_hooked is not null)
            _hooked.PropertyChanged -= OnRowEdited;
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => ApplyFilter(fromScan: true);

    private void OnUpdateStatus(string message) => DispatcherQueue.TryEnqueue(() => ShowUpdateStatus(message));

    private void ShowUpdateStatus(string message)
    {
        var trouble = message.StartsWith("Update check failed", StringComparison.Ordinal)
            || message.StartsWith("This copy was not installed", StringComparison.Ordinal);
        var busy = message.StartsWith("Checking", StringComparison.Ordinal)
            || message.StartsWith("Downloading", StringComparison.Ordinal)
            || message.StartsWith("Restarting", StringComparison.Ordinal);
        UpdateText.Text = message;
        ToolTipService.SetToolTip(UpdateChip, message);
        UpdateIcon.Glyph = trouble ? "\uE7BA" : busy ? "\uE895" : "\uE73E";
        UpdateIcon.Foreground = trouble
            ? new SolidColorBrush(Microsoft.UI.Colors.Firebrick)
            : (Brush)Application.Current.Resources["LedgerMutedBrush"];
        UpdateChip.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        if (App.Session.IsScanning)
            return;
        ScanButton.IsEnabled = false;
        await App.Session.ScanAsync(fitMap: true);
        ScanButton.IsEnabled = true;
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        if (App.MainAppWindow is MainWindow window)
            window.ShowSettings();
    }

    private void OnScanAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OnScan(this, new RoutedEventArgs());
    }

    private void OnViewClick(object sender, RoutedEventArgs e) =>
        ApplyView((sender as FrameworkElement)?.Tag as string ?? "split", persist: true);

    private void ApplyView(string mode, bool persist)
    {
        if (!_viewReady)
            return;
        mode = mode is "table" or "map" or "split" ? mode : "split";
        MapRow.Height = mode == "table" ? new GridLength(0) : new GridLength(mode == "map" ? 1 : 5, GridUnitType.Star);
        TableRow.Height = mode == "map" ? new GridLength(0) : new GridLength(mode == "table" ? 1 : 6, GridUnitType.Star);
        PaintViewButton(TableButton, mode == "table");
        PaintViewButton(SplitButton, mode == "split");
        PaintViewButton(MapButton, mode == "map");
        if (persist)
            App.Session.RememberView(mode);
        if (_mapReady)
            _core?.PostWebMessageAsJson("""{"type":"resize"}""");
    }

    private static void PaintViewButton(Button button, bool on)
    {
        button.Background = on ? (Brush)Application.Current.Resources["LedgerAccentBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Foreground = on ? new SolidColorBrush(Microsoft.UI.Colors.White) : (Brush)Application.Current.Resources["LedgerInkBrush"];
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter(false);

    private void OnComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewReady && ReferenceEquals(sender, SourceBox))
            App.Session.RememberSource(CurrentSource());
        ApplyFilter(false);
    }

    private void SelectSource(string? tag)
    {
        tag = tag is "All" or "Addons" or "Community" or "Official" or "Streamed" or "GSX" or "Watchlist"
            ? tag
            : "Addons";
        var match = SourceBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (item.Tag as string) == tag);
        if (match is not null && !ReferenceEquals(SourceBox.SelectedItem, match))
            SourceBox.SelectedItem = match;
    }

    private string CurrentSource() =>
        (SourceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Addons";

    private void OnToggleFilter(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, GsxFilter) && GsxFilter.IsChecked == true)
            MissingGsxFilter.IsChecked = false;
        if (ReferenceEquals(sender, MissingGsxFilter) && MissingGsxFilter.IsChecked == true)
            GsxFilter.IsChecked = false;
        ApplyFilter(false);
    }

    private void OnSort(object sender, RoutedEventArgs e)
    {
        var tag = (sender as FrameworkElement)?.Tag as string ?? "icao";
        if (_sort == tag)
            _descending = !_descending;
        else
        {
            _sort = tag;
            _descending = false;
        }

        ApplyFilter(false);
        UpdateSortHeaders();
    }

    private void ApplyFilter(bool fromScan)
    {
        if (!_viewReady)
            return;
        var session = App.Session;
        if (fromScan)
            RefreshRegions();

        var search = SearchBox.Text?.Trim() ?? "";
        var region = RegionBox.SelectedItem as string;
        var source = (SourceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var premiumOnly = PremiumFilter.IsChecked == true;
        var gsxOnly = GsxFilter.IsChecked == true;
        var missingGsx = MissingGsxFilter.IsChecked == true;
        var codeFOnly = CodeFFilter.IsChecked == true;
        var conflictsOnly = ConflictFilter.IsChecked == true;
        HashSet<string>? addons = null;
        if (source == "Addons")
        {
            var facts = session.Rows.Select(row => new SceneryFact(row.Icao, row.Source, row.Developer, row.Wishlist)).ToList();
            addons = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < session.Rows.Count; i++)
            {
                if (AddonView.Include(facts, facts[i]))
                    addons.Add(session.Rows[i].Key);
            }
        }

        var filtered = session.Rows.Where(row =>
        {
            if (search.Length > 0 &&
                !row.Icao.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !row.Name.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !row.Developer.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !row.Notes.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !row.Region.Contains(search, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrEmpty(region) && region != "All regions" && row.Region != region)
                return false;
            if (addons is not null)
            {
                if (!addons.Contains(row.Key))
                    return false;
            }
            else if (source != "All" && row.Source != source)
            {
                return false;
            }
            if (premiumOnly && !row.Premium)
                return false;
            if (gsxOnly && !row.Gsx)
                return false;
            if (missingGsx && (row.Gsx || !row.HasPackage))
                return false;
            if (codeFOnly && !row.CodeF.Equals("Yes", StringComparison.OrdinalIgnoreCase))
                return false;
            if (conflictsOnly && !row.Conflict)
                return false;
            return true;
        }).ToList();

        filtered = Sort(filtered);
        var selectedKey = (AirportList.SelectedItem as AirportRowView)?.Key;
        _refreshing = true;
        AirportList.ItemsSource = filtered;
        if (selectedKey is not null)
            AirportList.SelectedItem = filtered.FirstOrDefault(row => row.Key == selectedKey);
        _refreshing = false;

        CountText.Text = $"{filtered.Count} of {session.Rows.Count}";
        ScanButton.IsEnabled = !session.IsScanning;
        ScanButton.Content = session.IsScanning ? "Scanning…" : "Scan";
        var noData = session.Rows.Count == 0;
        EmptyState.Visibility = noData ? Visibility.Visible : Visibility.Collapsed;
        Workspace.Visibility = noData ? Visibility.Collapsed : Visibility.Visible;
        DetailsPane.Visibility = noData ? Visibility.Collapsed : Visibility.Visible;
        DetailsColumn.Width = noData ? new GridLength(0) : new GridLength(300);
        EmptyRing.IsActive = session.IsScanning;
        EmptyCopy.Text = session.IsScanning
            ? "Reading the MSFS 2024 packages folder and the GSX profile folder."
            : "Scenery Ledger could not see an MSFS 2024 library yet. It reads InstalledPackagesPath from UserCfg.opt, then Community, Official and StreamedPackages, plus %AppData%\\Virtuali\\GSX\\MSFS. Point it at those folders in Settings if detection missed.";
        if (fromScan)
        {
            if (string.IsNullOrWhiteSpace(session.Banner))
            {
                Notice.IsOpen = false;
            }
            else
            {
                Notice.Title = session.Status.StartsWith("Scan failed", StringComparison.Ordinal) ? "Scan failed" : "";
                Notice.Message = session.Banner;
                Notice.Severity = session.Status.StartsWith("Scan failed", StringComparison.Ordinal)
                    ? InfoBarSeverity.Error
                    : InfoBarSeverity.Informational;
                Notice.IsOpen = true;
            }
        }

        SendMap(filtered, fromScan && session.FitMap);
        ShowDetails(AirportList.SelectedItem as AirportRowView);
    }

    private void RefreshRegions()
    {
        var current = RegionBox.SelectedItem as string ?? "All regions";
        var regions = App.Session.Rows.Select(row => row.Region).Where(region => region.Length > 0)
            .Distinct(StringComparer.Ordinal).OrderBy(region => region, StringComparer.Ordinal).ToList();
        var items = new List<string> { "All regions" };
        items.AddRange(regions);
        RegionBox.SelectionChanged -= OnComboChanged;
        RegionBox.ItemsSource = items;
        RegionBox.SelectedItem = items.Contains(current) ? current : items[0];
        RegionBox.SelectionChanged += OnComboChanged;
    }

    private List<AirportRowView> Sort(List<AirportRowView> rows)
    {
        Func<AirportRowView, string> text = _sort switch
        {
            "name" => row => row.Name,
            "region" => row => row.Region,
            "developer" => row => row.Developer,
            "version" => row => row.Version,
            "url" => row => row.Url,
            "notes" => row => row.Notes,
            "codef" => row => row.CodeF,
            _ => row => row.Icao,
        };
        IOrderedEnumerable<AirportRowView> ordered = _sort switch
        {
            "premium" => _descending ? rows.OrderBy(row => row.Premium) : rows.OrderByDescending(row => row.Premium),
            "gsx" => _descending ? rows.OrderBy(row => row.Gsx) : rows.OrderByDescending(row => row.Gsx),
            _ => _descending
                ? rows.OrderByDescending(text, StringComparer.OrdinalIgnoreCase)
                : rows.OrderBy(text, StringComparer.OrdinalIgnoreCase),
        };
        return ordered.ThenBy(row => row.Icao, StringComparer.Ordinal).ToList();
    }

    private void UpdateSortHeaders()
    {
        Mark(HIcao, "icao", "ICAO");
        Mark(HName, "name", "Name");
        Mark(HRegion, "region", "Region");
        Mark(HPremium, "premium", "Premium");
        Mark(HGsx, "gsx", "GSX");
        Mark(HCode, "codef", "Code F");
        Mark(HDeveloper, "developer", "Developer");
        Mark(HVersion, "version", "Version");
        Mark(HUrl, "url", "URL");
        Mark(HNotes, "notes", "Notes");
    }

    private void Mark(Button button, string key, string label)
    {
        button.Content = label + (_sort == key ? (_descending ? " ↓" : " ↑") : "");
        button.Foreground = _sort == key
            ? (Brush)Application.Current.Resources["LedgerInkBrush"]
            : (Brush)Application.Current.Resources["LedgerMutedBrush"];
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing)
            return;
        var row = AirportList.SelectedItem as AirportRowView;
        ShowDetails(row);
        if (_mapReady && row is not null)
            _core?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "select", key = row.Key }, _json));
    }

    private void ShowDetails(AirportRowView? row)
    {
        if (_hooked is not null)
            _hooked.PropertyChanged -= OnRowEdited;
        _hooked = row;
        if (row is null)
        {
            DetailsScroll.Visibility = Visibility.Collapsed;
            DetailsEmpty.Visibility = Visibility.Visible;
            return;
        }

        row.PropertyChanged += OnRowEdited;
        DetailsEmpty.Visibility = Visibility.Collapsed;
        DetailsScroll.Visibility = Visibility.Visible;
        DetailsScroll.DataContext = row;
        DetailCodeButton.Content = row.CodeF.Length == 0 ? "Code F  –" : "Code F  " + row.CodeF;
        DetailCodeHint.Visibility = row.CodeFSuggested ? Visibility.Visible : Visibility.Collapsed;
        DetailCodeHint.Text = "Suggested because a runway is at least 60 m wide and 2,440 m long. This is not a complete Code F list — Heathrow is missing. Click to set your own Yes or No.";
        var reviewing = row.Conflict || row.ConflictChoice.Length > 0;
        DetailConflict.Visibility = reviewing ? Visibility.Visible : Visibility.Collapsed;
        DetailConflict.Text = row.ConflictChoice switch
        {
            "keep" => "Hidden as the same scenery: " + row.ConflictWith,
            "accept" => "Conflict ignored. Also installed: " + row.ConflictWith,
            _ => "Also installed: " + row.ConflictWith,
        };
        KeepThisButton.Visibility = row.Conflict ? Visibility.Visible : Visibility.Collapsed;
        AcceptConflictButton.Visibility = row.Conflict ? Visibility.Visible : Visibility.Collapsed;
        ResetConflictButton.Visibility = row.ConflictChoice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ResetConflictButton.Content = row.ConflictChoice == "keep" ? "Show the hidden package" : "Flag this conflict again";
        DetailSource.Text = row.Source switch
        {
            "Official" or "Streamed" => row.Source + " · built into MSFS" + (row.Linked ? "" : ""),
            "Community" when row.Linked => "Community · this folder is a link, which is how Contrail installs",
            "Watchlist" => "Not installed. Added so it stays on the list.",
            "GSX" => "GSX profile only. No scenery package was found for this ICAO.",
            _ => row.Source,
        };
        if (row.Disabled)
            DetailSource.Text += " · disabled in Content Manager";
        DetailGsx.Text = row.GsxTip;
        var listedOnly = !row.HasPackage && row.PackageName.Length > 0 && row.BuiltIn;
        DetailPath.Header = listedOnly ? "Content Manager" : "Package";
        DetailPath.Text = row.HasPackage ? row.PackagePath : row.PackageName;
        DetailPath.Visibility = row.HasPackage || listedOnly ? Visibility.Visible : Visibility.Collapsed;
        OpenFolderButton.Visibility = row.HasPackage ? Visibility.Visible : Visibility.Collapsed;
        OpenUrlButton.Visibility = row.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        FindGsxButton.Content = row.Gsx ? "More GSX profiles" : "Find GSX profile";
        FindGsxHint.Visibility = row.Gsx ? Visibility.Collapsed : Visibility.Visible;
        RemoveButton.Visibility = row.Wishlist ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnRowEdited(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not AirportRowView row)
            return;
        if (e.PropertyName is nameof(AirportRowView.CodeF))
        {
            DetailCodeButton.Content = row.CodeF.Length == 0 ? "Code F  –" : "Code F  " + row.CodeF;
            DetailCodeHint.Visibility = row.CodeFSuggested ? Visibility.Visible : Visibility.Collapsed;
        }
        if (e.PropertyName is nameof(AirportRowView.Url))
            OpenUrlButton.Visibility = row.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnKeepThis(object sender, RoutedEventArgs e) =>
        await ChooseConflict("keep");

    private async void OnAcceptConflict(object sender, RoutedEventArgs e) =>
        await ChooseConflict("accept");

    private async void OnResetConflict(object sender, RoutedEventArgs e)
    {
        var row = AirportList.SelectedItem as AirportRowView;
        if (row is null || App.Session.IsScanning || row.PackageName.Length == 0)
            return;
        App.Session.ClearConflictChoices(row.Icao, row.PackageName);
        await App.Session.ScanAsync(fitMap: false);
    }

    private async Task ChooseConflict(string mode)
    {
        var row = AirportList.SelectedItem as AirportRowView;
        if (row is null || App.Session.IsScanning || row.PackageName.Length == 0)
            return;
        var names = App.Session.Rows
            .Where(other => other.Icao.Equals(row.Icao, StringComparison.OrdinalIgnoreCase)
                && !other.Wishlist
                && !other.Disabled
                && other.Source is not ("GSX" or "Watchlist")
                && other.PackageName.Length > 0)
            .Select(other => other.PackageName)
            .ToList();
        if (names.Count < 2)
            return;
        var choice = mode == "keep" ? "keep:" + row.PackageName : "accept";
        App.Session.SetConflictChoice(row.Icao, names, choice);
        await App.Session.ScanAsync(fitMap: false);
    }

    private void CycleCodeFClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AirportRowView row)
            row.CycleCodeF();
    }

    private void CycleSelectedCodeF(object sender, RoutedEventArgs e) =>
        (AirportList.SelectedItem as AirportRowView)?.CycleCodeF();

    private async void OnAddAirport(object sender, RoutedEventArgs e)
    {
        var box = new TextBox { PlaceholderText = "EGHI", MaxLength = 4 };
        var hint = new TextBlock { Text = "Four-letter ICAO code.", TextWrapping = TextWrapping.Wrap };
        box.TextChanged += (_, _) =>
        {
            var code = box.Text.Trim().ToUpperInvariant();
            hint.Text = code.Length == 4 && App.Session.Catalog.TryGet(code, out var info)
                ? info.Name
                : code.Length == 4 ? "Not in the airport catalogue. It can still be added." : "Four-letter ICAO code.";
        };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(box);
        panel.Children.Add(hint);
        var dialog = new ContentDialog
        {
            Title = "Add airport",
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var code = box.Text.Trim().ToUpperInvariant();
            if (code.Length != 4 || code.Any(ch => ch is < 'A' or > 'Z'))
            {
                args.Cancel = true;
                hint.Text = "Enter four letters, for example EGHI.";
            }
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        var icao = box.Text.Trim().ToUpperInvariant();
        App.Session.Watch(icao);
        await App.Session.ScanAsync(fitMap: false);
        SelectKey(App.Session.Rows.FirstOrDefault(row => row.Icao == icao)?.Key);
    }

    private void SelectKey(string? key)
    {
        if (key is null)
            return;
        if ((AirportList.ItemsSource as IEnumerable<AirportRowView>)?.Any(row => row.Key == key) != true)
        {
            SearchBox.Text = "";
            RegionBox.SelectedIndex = 0;
            SourceBox.SelectedIndex = 0;
            PremiumFilter.IsChecked = false;
            GsxFilter.IsChecked = false;
            MissingGsxFilter.IsChecked = false;
            CodeFFilter.IsChecked = false;
            ConflictFilter.IsChecked = false;
            ApplyFilter(false);
        }

        var match = (AirportList.ItemsSource as IEnumerable<AirportRowView>)?.FirstOrDefault(row => row.Key == key);
        if (match is null)
            return;
        AirportList.SelectedItem = match;
        AirportList.ScrollIntoView(match);
    }

    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (AirportList.SelectedItem is not AirportRowView row || !row.Wishlist)
            return;
        App.Session.Unwatch(row.Icao);
        await App.Session.ScanAsync(fitMap: false);
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (AirportList.SelectedItem is not AirportRowView row || !row.HasPackage)
            return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{row.PackagePath}\"",
            UseShellExecute = true,
        });
    }

    private void OnOpenUrl(object sender, RoutedEventArgs e)
    {
        if (AirportList.SelectedItem is not AirportRowView row || !row.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = row.Url, UseShellExecute = true });
    }

    private void OnFindGsx(object sender, RoutedEventArgs e)
    {
        if (AirportList.SelectedItem is not AirportRowView row)
            return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = row.GsxSearchUrl,
            UseShellExecute = true,
        });
    }

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainAppWindow));
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeChoices.Add("CSV", new List<string> { ".csv" });
        picker.SuggestedFileName = "scenery-ledger";
        var file = await picker.PickSaveFileAsync();
        if (file is null)
            return;
        var shown = (AirportList.ItemsSource as IEnumerable<AirportRowView> ?? App.Session.Rows).ToList();
        var lines = new List<string> { "ICAO,Name,Region,Premium,GSX,Code F,Developer,Version,URL,Notes,Tag,Source,Package" };
        foreach (var row in shown)
        {
            lines.Add(string.Join(",",
                Csv(row.Icao), Csv(row.Name), Csv(row.Region), row.Premium ? "Yes" : "No", row.Gsx ? "Yes" : "No",
                Csv(row.CodeF), Csv(row.Developer), Csv(row.Version), Csv(row.Url), Csv(row.Notes), Csv(row.Tag),
                Csv(row.Source), Csv(row.PackagePath)));
        }

        await FileIO.WriteTextAsync(file, string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    private async Task EnsureMapAsync()
    {
        if (_mapReady || _mapStarting)
            return;
        _mapStarting = true;
        try
        {
            await MapWeb.EnsureCoreWebView2Async();
            _core = MapWeb.CoreWebView2;
            _core.Settings.AreDefaultContextMenusEnabled = false;
            _core.Settings.IsStatusBarEnabled = false;
            var folder = ExtractMapPage();
            _core.SetVirtualHostNameToFolderMapping("scenery-ledger.local", folder, CoreWebView2HostResourceAccessKind.Allow);
            _core.WebMessageReceived += OnMapMessage;
            _core.Navigate("https://scenery-ledger.local/map.html");
        }
        catch (Exception)
        {
            MapFallback.Visibility = Visibility.Visible;
            _mapStarting = false;
        }
    }

    private static string ExtractMapPage()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SceneryLedger", "map");
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, "map.html");
        using var stream = typeof(App).Assembly.GetManifestResourceStream("SceneryLedger.Map.map.html")
            ?? throw new InvalidOperationException("The map page is missing from the application.");
        using var reader = new StreamReader(stream);
        var html = reader.ReadToEnd();
        if (!File.Exists(destination) || File.ReadAllText(destination) != html)
            File.WriteAllText(destination, html);
        return folder;
    }

    private void OnMapMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            using var doc = JsonDocument.Parse(args.WebMessageAsJson);
            var type = doc.RootElement.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : "";
            if (type == "ready")
            {
                _mapReady = true;
                ApplyFilter(false);
                return;
            }

            if (type == "select" && doc.RootElement.TryGetProperty("key", out var keyElement))
                SelectKey(keyElement.GetString());
        }
        catch (JsonException)
        {
            // Ignore a malformed message from the map page.
        }
    }

    private void SendMap(IReadOnlyList<AirportRowView> rows, bool fit)
    {
        if (!_mapReady || _core is null)
            return;
        var used = new Dictionary<(int, int), int>();
        var airports = new List<object>();
        foreach (var row in rows)
        {
            if (row.Latitude is not double lat || row.Longitude is not double lon)
                continue;
            var bucket = ((int)Math.Round(lat * 250), (int)Math.Round(lon * 250));
            used.TryGetValue(bucket, out var index);
            used[bucket] = index + 1;
            airports.Add(new
            {
                key = row.Key,
                icao = row.Icao,
                name = row.Name,
                lat = lat + index * 0.006,
                lon = lon + index * 0.006,
                gsx = row.Gsx,
                premium = row.Premium,
                wishlist = row.Wishlist,
                conflict = row.Conflict,
                conflictWith = row.Conflict ? row.ConflictWith : "",
                developer = row.Developer,
                version = row.Version,
                notes = row.Notes,
            });
        }

        var selected = (AirportList.SelectedItem as AirportRowView)?.Key;
        _core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "data", fit, select = selected, airports }, _json));
    }
}
