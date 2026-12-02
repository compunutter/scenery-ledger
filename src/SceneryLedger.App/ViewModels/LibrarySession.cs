using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using SceneryLedger.Core.Catalog;
using SceneryLedger.Core.Library;
using SceneryLedger.Core.Scanning;
using Windows.UI;

namespace SceneryLedger;

public sealed class LibrarySession : INotifyPropertyChanged
{
    private readonly DispatcherQueue _dispatcher;
    private readonly string _storePath;
    private DispatcherQueueTimer? _saveTimer;
    private bool _scanning;

    public LibrarySession(DispatcherQueue dispatcher, string? storePath = null)
    {
        _dispatcher = dispatcher;
        _storePath = storePath ?? LibraryStore.DefaultPath();
        Library = new UserLibrary();
        Catalog = AirportCatalog.LoadEmbedded();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? LibraryChanged;

    public UserLibrary Library { get; private set; }
    public AirportCatalog Catalog { get; }
    public List<AirportRowView> Rows { get; private set; } = [];
    public LocatedInstall? Install { get; private set; }
    public bool IsScanning { get; private set; }
    public string Status { get; private set; } = "Not scanned yet";
    public string Banner { get; private set; } = "";
    public bool FitMap { get; private set; }

    public void Load()
    {
        Library = LibraryStore.Load(_storePath);
    }

    public async Task ScanAsync(bool fitMap)
    {
        if (_scanning)
            return;
        _scanning = true;
        IsScanning = true;
        Status = "Scanning scenery library and GSX profiles…";
        Banner = "";
        FitMap = false;
        Notify(nameof(IsScanning));
        Notify(nameof(Status));
        Notify(nameof(Banner));
        RaiseChanged();

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var library = Snapshot(Library);
        var catalog = Catalog;
        ScanOutput output;
        try
        {
            output = await Task.Run(() => LibraryScanner.Scan(library, local, roaming, catalog));
        }
        catch (Exception ex)
        {
            PublishFailure(ex.Message);
            return;
        }

        void Apply()
        {
            Install = output.Install;
            Rows = output.Rows.Select(row => new AirportRowView(row, this)).ToList();
            FitMap = fitMap;
            var gsxAirports = output.Rows.Count(row => row.Gsx);
            Status = $"{output.PackagesKept} scenery packages · {output.GsxProfiles} GSX profiles · {gsxAirports} airports with GSX";
            Banner = string.Join(" ", output.Warnings.Where(note => !string.IsNullOrWhiteSpace(note)).Distinct().Take(4));
            IsScanning = false;
            _scanning = false;
            Notify(nameof(IsScanning));
            Notify(nameof(Status));
            Notify(nameof(Banner));
            Notify(nameof(Install));
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }

        if (_dispatcher.HasThreadAccess)
            Apply();
        else
            _dispatcher.TryEnqueue(Apply);
    }

    public void SetPremium(string key, bool? premium) => Edit(key, edit => edit.Premium = premium);

    public void SetText(string key, Action<RowEdit> mutate) => Edit(key, mutate);

    public bool Watch(string icao)
    {
        icao = icao.Trim().ToUpperInvariant();
        if (icao.Length != 4)
            return false;
        if (!Library.Watchlist.Contains(icao, StringComparer.Ordinal))
            Library.Watchlist.Add(icao);
        SaveNow();
        return true;
    }

    public void Unwatch(string icao)
    {
        icao = icao.Trim().ToUpperInvariant();
        Library.Watchlist.RemoveAll(code => string.Equals(code, icao, StringComparison.OrdinalIgnoreCase));
        Library.Edits.Remove(RowKeys.Wish(icao));
        SaveNow();
    }

    public void RememberView(string mode)
    {
        Library.ViewMode = mode;
        SaveSoon();
    }

    public void RememberSource(string source)
    {
        if (string.Equals(Library.SourceFilter, source, StringComparison.Ordinal))
            return;
        Library.SourceFilter = source;
        SaveSoon();
    }

    public void RememberScanOnStartup(bool enabled)
    {
        Library.ScanOnStartup = enabled;
        SaveSoon();
    }

    public void SetPaths(string? packages, string? gsx)
    {
        Library.PackagesPath = string.IsNullOrWhiteSpace(packages) ? null : packages.Trim();
        Library.GsxPath = string.IsNullOrWhiteSpace(gsx) ? null : gsx.Trim();
        SaveNow();
    }

    public void SetConflictChoice(string icao, IEnumerable<string> packageNames, string choice)
    {
        Library.ConflictChoices ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Library.ConflictChoices[ConflictChoices.Key(icao, packageNames)] = choice;
        SaveNow();
    }

    public void ClearConflictChoices(string icao, string packageName)
    {
        Library.ConflictChoices ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var prefix = icao.Trim().ToUpperInvariant() + "|";
        var needle = packageName.Trim().ToLowerInvariant();
        var doomed = Library.ConflictChoices.Keys.Where(key =>
            key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && key.Split('|').Skip(1).Any(name => name.Equals(needle, StringComparison.Ordinal))).ToList();
        foreach (var key in doomed)
            Library.ConflictChoices.Remove(key);
        SaveNow();
    }

    public string StorePath => _storePath;

    private void Edit(string key, Action<RowEdit> mutate)
    {
        if (!Library.Edits.TryGetValue(key, out var edit))
        {
            edit = new RowEdit();
            Library.Edits[key] = edit;
        }

        mutate(edit);
        if (edit.IsEmpty)
            Library.Edits.Remove(key);
        SaveSoon();
    }

    private void SaveSoon()
    {
        _saveTimer ??= _dispatcher.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(350);
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick -= SaveTick;
        _saveTimer.Tick += SaveTick;
        _saveTimer.Start();
    }

    private void SaveTick(DispatcherQueueTimer sender, object args) => SaveNow();

    public void SaveNow()
    {
        _saveTimer?.Stop();
        LibraryStore.Save(_storePath, Library);
    }

    private static UserLibrary Snapshot(UserLibrary source)
    {
        var copy = new UserLibrary
        {
            Version = source.Version,
            PackagesPath = source.PackagesPath,
            GsxPath = source.GsxPath,
            ScanOnStartup = source.ScanOnStartup,
            ViewMode = source.ViewMode,
            SourceFilter = source.SourceFilter,
            Watchlist = source.Watchlist.ToList(),
            ConflictChoices = new Dictionary<string, string>(
                source.ConflictChoices ?? new Dictionary<string, string>(),
                StringComparer.OrdinalIgnoreCase),
        };
        foreach (var (key, edit) in source.Edits)
        {
            copy.Edits[key] = new RowEdit
            {
                Premium = edit.Premium,
                CodeF = edit.CodeF,
                Url = edit.Url,
                Notes = edit.Notes,
                Name = edit.Name,
                Tag = edit.Tag,
            };
        }

        return copy;
    }

    private void PublishFailure(string message)
    {
        void Apply()
        {
            Status = "Scan failed: " + message;
            Banner = Status;
            IsScanning = false;
            _scanning = false;
            Notify(nameof(IsScanning));
            Notify(nameof(Status));
            Notify(nameof(Banner));
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }

        if (_dispatcher.HasThreadAccess)
            Apply();
        else
            _dispatcher.TryEnqueue(Apply);
    }

    private void RaiseChanged()
    {
        if (_dispatcher.HasThreadAccess)
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        else
            _dispatcher.TryEnqueue(() => LibraryChanged?.Invoke(this, EventArgs.Empty));
    }

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class AirportRowView : INotifyPropertyChanged
{
    private readonly LibrarySession _session;
    private readonly AirportRow _row;
    private string _name;
    private bool _premium;
    private string _codeF;
    private string _url;
    private string _notes;
    private string _tag;

    public AirportRowView(AirportRow row, LibrarySession session)
    {
        _row = row;
        _session = session;
        _name = row.Name;
        _premium = row.Premium;
        _codeF = row.CodeF;
        _url = row.Url;
        _notes = row.Notes;
        _tag = row.Tag;
        RowTint = row.Conflict
            ? new SolidColorBrush(Color.FromArgb(255, 255, 247, 237))
            : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Key => _row.Key;
    public string Icao => _row.Icao;
    public string Region => _row.Region;
    public string Developer => _row.Developer;
    public string Version => _row.Version;
    public bool Gsx => _row.Gsx;
    public bool GsxBundled => _row.GsxBundled;
    public string Source => _row.Source;
    public bool BuiltIn => _row.BuiltIn;
    public bool Linked => _row.Linked;
    public bool Wishlist => _row.Wishlist;
    public bool Disabled => _row.Disabled;
    public bool HasPackage => _row.PackagePath.Length > 0;
    public double? Latitude => _row.Latitude;
    public double? Longitude => _row.Longitude;
    public string PackagePath => _row.PackagePath;
    public string PackageName => _row.PackageName;
    public string GsxProfileFiles => _row.GsxProfileFiles;
    public string Municipality => _row.Municipality;
    public string Country => _row.Country;
    public bool Conflict => _row.Conflict;
    public string ConflictWith => _row.ConflictWith;
    public string ConflictChoice => _row.ConflictChoice;
    public string ConflictLabel => Conflict ? "Conflict" : "";
    public string ConflictTip => ConflictWith.Length > 0
        ? "Also installed: " + ConflictWith
        : "Another scenery package is also installed for this airport.";
    public Brush RowTint { get; }
    public bool CodeFSuggested =>
        _codeF.Equals("Yes", StringComparison.OrdinalIgnoreCase)
        && _row.CodeFBaseline.Equals("Yes", StringComparison.OrdinalIgnoreCase)
        && string.Equals(_codeF, _row.CodeFBaseline, StringComparison.Ordinal);
    public string CodeFTip => CodeFSuggested
        ? "Suggested from runway width, not an official Code F list. Click to change."
        : "Click to cycle blank, Yes and No. Your choice is kept.";
    public string GsxSearchUrl => "https://flightsim.to/search?q=" + Uri.EscapeDataString(Icao.ToLowerInvariant()) + "&sub_cat=gsx-pro";

    public string Place
    {
        get
        {
            var bits = new List<string>();
            if (Municipality.Length > 0)
                bits.Add(Municipality);
            if (Country.Length > 0)
                bits.Add(Country);
            return string.Join(" · ", bits);
        }
    }

    public string GsxTip => Gsx
        ? "GSX profile installed: " + GsxProfileFiles
        : GsxBundled
            ? "A GSX profile is inside the scenery package, but it is not in the GSX folder."
            : "No GSX profile found for this ICAO.";

    public string Name
    {
        get => _name;
        set => SetText(ref _name, value, nameof(Name), edit => edit.Name = Store(value, _row.NameBaseline));
    }

    public bool Premium
    {
        get => _premium;
        set
        {
            if (_premium == value)
                return;
            _premium = value;
            _session.SetPremium(Key, value == _row.PremiumBaseline ? null : value);
            Notify(nameof(Premium));
        }
    }

    public string CodeF
    {
        get => _codeF;
        set
        {
            SetText(ref _codeF, value, nameof(CodeF), edit => edit.CodeF = Store(value, _row.CodeFBaseline));
            Notify(nameof(CodeFSuggested));
            Notify(nameof(CodeFTip));
        }
    }

    public string Url
    {
        get => _url;
        set => SetText(ref _url, value, nameof(Url), edit => edit.Url = Store(value, _row.UrlBaseline));
    }

    public string Notes
    {
        get => _notes;
        set => SetText(ref _notes, value, nameof(Notes), edit => edit.Notes = Store(value, _row.NotesBaseline));
    }

    public string Tag
    {
        get => _tag;
        set => SetText(ref _tag, value, nameof(Tag), edit => edit.Tag = Store(value, _row.TagBaseline));
    }

    public void CycleCodeF()
    {
        CodeF = CodeF switch
        {
            "" => "Yes",
            "Yes" => "No",
            _ => "",
        };
    }

    private void SetText(ref string field, string value, string property, Action<RowEdit> mutate)
    {
        value ??= "";
        if (field == value)
            return;
        field = value;
        _session.SetText(Key, mutate);
        Notify(property);
    }

    private static string? Store(string value, string baseline) => value == baseline ? null : value;

    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
