namespace SceneryLedger.Core.Catalog;

public static class RegionMap
{
    // Pill labels follow the buckets in the hand-kept sheet.
    // EB/EH/EL share "BE" (Benelux, including Luxembourg). LO/LS share "AU/SW".
    private static readonly Dictionary<string, string> TwoLetter = new(StringComparer.Ordinal)
    {
        ["EG"] = "UK",
        ["EI"] = "EI",
        ["ED"] = "DE",
        ["ET"] = "DE",
        ["EB"] = "BE",
        ["EH"] = "BE",
        ["EL"] = "BE",
        ["LF"] = "FR",
        ["LE"] = "ESP",
        ["GC"] = "ESP",
        ["GE"] = "ESP",
        ["LO"] = "AU/SW",
        ["LS"] = "AU/SW",
        ["OM"] = "ME",
        ["OT"] = "ME",
        ["OE"] = "ME",
        ["OI"] = "ME",
        ["OJ"] = "ME",
        ["OK"] = "ME",
        ["OB"] = "ME",
        ["OO"] = "ME",
        ["OY"] = "ME",
        ["PA"] = "US",
        ["PH"] = "US",
        ["PJ"] = "US",
        ["PF"] = "US",
        ["CY"] = "CA",
        ["CZ"] = "CA",
    };

    private static readonly HashSet<string> MiddleEastCountries = new(StringComparer.Ordinal)
    {
        "AE", "SA", "QA", "BH", "KW", "OM", "IR", "IQ", "JO", "IL", "SY", "YE", "LB",
    };

    public static string Pill(string icao, string? country)
    {
        if (string.IsNullOrWhiteSpace(icao))
            return "";

        var code = icao.Trim().ToUpperInvariant();
        if (code.Length >= 2 && TwoLetter.TryGetValue(code[..2], out var pill))
            return pill;
        if (code.Length == 4 && code[0] == 'K')
            return "US";

        var iso = (country ?? "").Trim().ToUpperInvariant();
        if (iso == "GB")
            return "UK";
        if (iso is "AT" or "CH")
            return "AU/SW";
        if (MiddleEastCountries.Contains(iso))
            return "ME";
        if (iso == "IE")
            return "EI";
        if (iso == "ES")
            return "ESP";
        return iso;
    }
}
