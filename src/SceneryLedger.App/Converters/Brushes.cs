using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace SceneryLedger.Converters;

public sealed class RegionBackgroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var region = value as string ?? "";
        var color = region switch
        {
            "UK" => Color.FromArgb(255, 252, 228, 234),
            "DE" => Color.FromArgb(255, 214, 240, 224),
            "EI" => Color.FromArgb(255, 232, 234, 237),
            "BE" => Color.FromArgb(255, 219, 232, 250),
            "US" => Color.FromArgb(255, 247, 236, 214),
            "ESP" => Color.FromArgb(255, 255, 243, 205),
            "FR" => Color.FromArgb(255, 232, 234, 240),
            "AU/SW" => Color.FromArgb(255, 236, 226, 247),
            "ME" => Color.FromArgb(255, 226, 238, 234),
            _ => Color.FromArgb(255, 236, 239, 243),
        };
        return new SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class DeveloperBackgroundConverter : IValueConverter
{
    private static readonly Color[] Palette =
    [
        Color.FromArgb(255, 232, 240, 254),
        Color.FromArgb(255, 252, 231, 243),
        Color.FromArgb(255, 220, 242, 228),
        Color.FromArgb(255, 255, 237, 213),
        Color.FromArgb(255, 237, 233, 254),
        Color.FromArgb(255, 224, 242, 241),
        Color.FromArgb(255, 254, 226, 226),
        Color.FromArgb(255, 241, 245, 249),
    ];

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var text = value as string ?? "";
        if (text.Length == 0)
            return new SolidColorBrush(Colors.Transparent);
        var hash = 0;
        foreach (var ch in text)
            hash = (hash * 31 + char.ToLowerInvariant(ch)) & 0x7fffffff;
        return new SolidColorBrush(Palette[hash % Palette.Length]);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class CodeFBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var code = value as string ?? "";
        var foreground = parameter as string == "fg";
        if (code == "Yes")
            return new SolidColorBrush(foreground ? Color.FromArgb(255, 21, 122, 69) : Color.FromArgb(255, 222, 245, 230));
        if (code == "No")
            return new SolidColorBrush(foreground ? Color.FromArgb(255, 180, 35, 24) : Color.FromArgb(255, 253, 226, 226));
        return new SolidColorBrush(foreground ? Color.FromArgb(255, 120, 128, 140) : Color.FromArgb(255, 243, 245, 248));
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class NonEmptyVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class CodeFLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var code = value as string ?? "";
        return code.Length == 0 ? "–" : code;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
