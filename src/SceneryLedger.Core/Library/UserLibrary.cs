using System.Text.Json;
using System.Text.Json.Serialization;

namespace SceneryLedger.Core.Library;

public sealed class RowEdit
{
    public bool? Premium { get; set; }
    public string? CodeF { get; set; }
    public string? Url { get; set; }
    public string? Notes { get; set; }
    public string? Name { get; set; }
    public string? Tag { get; set; }

    [JsonIgnore]
    public bool IsEmpty =>
        Premium is null && CodeF is null && Url is null && Notes is null && Name is null && Tag is null;
}

public sealed class UserLibrary
{
    public int Version { get; set; } = 1;
    public string? PackagesPath { get; set; }
    public string? GsxPath { get; set; }
    public bool ScanOnStartup { get; set; } = true;
    public string ViewMode { get; set; } = "split";
    public Dictionary<string, RowEdit> Edits { get; set; } = new(StringComparer.Ordinal);
    public List<string> Watchlist { get; set; } = [];
}

public static class RowKeys
{
    public static string Package(string path, string icao) =>
        "pkg|" + Uri.EscapeDataString(path) + "|" + icao.ToUpperInvariant();

    public static string Wish(string icao) => "wish|" + icao.ToUpperInvariant();

    public static string GsxOnly(string icao) => "gsx|" + icao.ToUpperInvariant();
}

public static class LibraryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string DefaultPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "SceneryLedger", "library.json");
    }

    public static UserLibrary Load(string path)
    {
        if (!File.Exists(path))
            return new UserLibrary();
        try
        {
            var json = File.ReadAllText(path);
            var library = JsonSerializer.Deserialize<UserLibrary>(json, Options) ?? new UserLibrary();
            library.Edits ??= new Dictionary<string, RowEdit>(StringComparer.Ordinal);
            library.Watchlist ??= [];
            library.Watchlist = library.Watchlist
                .Select(code => code.Trim().ToUpperInvariant())
                .Where(code => code.Length == 4)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            return library;
        }
        catch (JsonException)
        {
            return new UserLibrary();
        }
    }

    public static void Save(string path, UserLibrary library)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(library, Options);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }
}
