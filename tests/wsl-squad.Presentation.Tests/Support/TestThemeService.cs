using WslSquad.Presentation.Gui.Ports;

namespace WslSquad.Presentation.Tests.Support;

public sealed class TestThemeService : IUiThemeService
{
    public UiThemeSettings Theme { get; set; } = new();

    public List<string> ColorThemes { get; set; } = ["phosphor", "amber"];

    public List<string> FontChoices { get; set; } = ["VT323", "MesloLGS NF"];

    public string? UploadFontFamily { get; set; } = "Cascadia Mono";

    public string? UploadedThemeName { get; set; } = "mine";

    public List<string> OpenedThemes { get; } = [];

    public List<string> DeletedThemes { get; } = [];

    public List<(string Source, string Target)> ExportedThemes { get; } = [];

    public List<(string FontFamily, int FontSize, string ColourSet, string Variant)> Previewed { get; } = [];

    public HashSet<string> BuiltInThemes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsBuiltInTheme(string name)
    {
        return BuiltInThemes.Contains(name);
    }

    public UiThemeSettings GetTheme()
    {
        return Theme;
    }

    public void Preview(UiThemeSettings settings)
    {
        Previewed.Add((settings.FontFamily, settings.FontSize, settings.ColourSet, settings.ColourVariant));
    }

    public void ApplyTheme(UiThemeSettings settings)
    {
        Theme = new UiThemeSettings
        {
            FontFamily = settings.FontFamily,
            FontSize = settings.FontSize,
            ColourSet = settings.ColourSet,
            ColourVariant = settings.ColourVariant,
        };
        Preview(Theme);
    }

    public IReadOnlyList<string> GetColorThemes()
    {
        return ColorThemes;
    }

    public IReadOnlyList<string> GetFontChoices()
    {
        return FontChoices;
    }

    public string? UploadFont(string source)
    {
        return UploadFontFamily;
    }

    public string UploadTheme(string source)
    {
        return UploadedThemeName ?? "mine";
    }

    public void DeleteTheme(string name)
    {
        DeletedThemes.Add(name);
    }

    public void OpenTheme(string name)
    {
        OpenedThemes.Add(name);
    }

    public void ExportTheme(string source, string target)
    {
        ExportedThemes.Add((source, target));
    }

    public string ThemePathFor(string name)
    {
        return $"/themes/{name}.xaml";
    }

    public string ThemeFileFor(string name)
    {
        return $"{name}.xaml";
    }
}
