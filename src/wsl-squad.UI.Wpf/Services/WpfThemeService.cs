using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

using WslSquad.Core.Repositories;
using WslSquad.Presentation.Gui.Ports;
using WslSquad.Presentation.Localization;
using WslSquad.UI.Wpf.Views;

namespace WslSquad.UI.Wpf.Services;

public sealed class WpfThemeService : IUiThemeService
{
    private const string _presentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string _xamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] _builtIns = ["phosphor", "amber", "ice"];
    private static readonly HashSet<string> _allowedThemeElements = new(StringComparer.Ordinal)
    {
        "ResourceDictionary",
        "SolidColorBrush",
        "Color",
        "LinearGradientBrush",
        "LinearGradientBrush.GradientStops",
        "RadialGradientBrush",
        "RadialGradientBrush.GradientStops",
        "GradientStop",
        "Thickness",
        "CornerRadius",
        "FontFamily",
    };

    private static readonly HashSet<string> _allowedXamlAttributes = new(StringComparer.Ordinal)
    {
        "Key",
        "Name",
    };

    private readonly string _assetsRoot;
    private readonly string _settingsPath;
    private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    private readonly UiThemeSettings _settings;
    private ResourceDictionary? _applied;

    public WpfThemeService(string assetsRoot)
    {
        _assetsRoot = assetsRoot;
        _settingsPath = Path.Combine(_assetsRoot, "gui-settings.json");
        _settings = Load();
        EnsureBuiltInThemes();
    }

    public UiThemeSettings GetTheme()
    {
        return _settings;
    }

    public void Preview(UiThemeSettings settings)
    {
        ApplyPaletteTheme(settings.ColourSet, settings.ColourVariant);
        ApplyLook(settings.FontFamily, settings.FontSize);
        RefreshFrames();
    }

    public void ApplyTheme(UiThemeSettings settings)
    {
        _settings.FontFamily = settings.FontFamily;
        _settings.FontSize = settings.FontSize;
        _settings.ColourSet = settings.ColourSet;
        _settings.ColourVariant = settings.ColourVariant;
        Preview(_settings);
        Save();
    }

    public IReadOnlyList<string> GetColorThemes()
    {
        string root = Path.Combine(_assetsRoot, "themes");
        HashSet<string> names = new(_builtIns, StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(root))
        {
            foreach (string file in Directory.EnumerateFiles(root, "*.xaml"))
            {
                names.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return [.. names.Order(StringComparer.OrdinalIgnoreCase)];
    }

    public IReadOnlyList<string> GetFontChoices()
    {
        List<string> names = [];

        try
        {
            ConfigRepository config = new(_assetsRoot);

            foreach (string name in config.GetFontNames())
            {
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }

            TerminalRepository terminal = new(_assetsRoot);

            foreach (TerminalFont font in terminal.GetTerminalFonts())
            {
                if (!names.Contains(font.Name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(font.Name);
                }
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Trace.TraceWarning($"[WpfThemeService] Could not assemble font choices: {exception.Message}");
        }

        return names;
    }

    public string? UploadFont(string source)
    {
        try
        {
            string fingerprint = ShortHash(source);
            string folder = Path.Combine(
                _assetsRoot,
                "fonts",
                $"{Path.GetFileNameWithoutExtension(source)}-{fingerprint}");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, Path.GetFileName(source));
            File.Copy(source, target, overwrite: true);

            Uri baseUri = new(folder + Path.DirectorySeparatorChar);
            FontFamily? family = Fonts.GetFontFamilies(baseUri)
                .FirstOrDefault(candidate => !candidate.Source.Contains("Font Awesome", StringComparison.OrdinalIgnoreCase));
            string? name = family?.FamilyNames.Values.FirstOrDefault();

            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            FontFaceResolver.Register(target, name);

            return name;
        }
        catch (Exception exception) when (exception is IOException or FileFormatException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string UploadTheme(string source)
    {
        if (!LoadsAsTheme(source))
        {
            throw new InvalidOperationException(Localizer.Instance["ErrorNotATheme"]);
        }

        string name = ThemeStem(Path.GetFileName(source));
        string target = Path.Combine(_assetsRoot, "themes", $"{name}.xaml");
        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? _assetsRoot);
        File.Copy(source, target, overwrite: true);

        return name;
    }

    public bool IsBuiltInTheme(string name)
    {
        string stem = ThemeStem(name);

        return _builtIns.Contains(stem, StringComparer.OrdinalIgnoreCase);
    }

    public void DeleteTheme(string name)
    {
        string stem = ThemeStem(name);

        if (IsBuiltInTheme(stem))
        {
            throw new InvalidOperationException(Localizer.Instance.Format("ErrorBuiltInThemeProtected", name));
        }

        string target = Path.Combine(_assetsRoot, "themes", $"{stem}.xaml");

        if (!File.Exists(target))
        {
            throw new InvalidOperationException(Localizer.Instance.Format("ErrorThemeMissing", name));
        }

        File.Delete(target);
    }

    public void OpenTheme(string name)
    {
        string stem = ThemeStem(name);
        string target = Path.Combine(_assetsRoot, "themes", $"{stem}.xaml");

        if (!File.Exists(target))
        {
            throw new InvalidOperationException(Localizer.Instance.Format("ErrorThemeMissing", name));
        }

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    public void ExportTheme(string source, string target)
    {
        File.Copy(source, target, overwrite: true);
    }

    public string ThemePathFor(string name)
    {
        string chosen = string.IsNullOrEmpty(name) ? "phosphor" : name;

        return Path.Combine(_assetsRoot, "themes", $"{ThemeStem(chosen)}.xaml");
    }

    public string ThemeFileFor(string name)
    {
        string stem = ThemeStem(name);

        return string.IsNullOrEmpty(stem) ? "theme.xaml" : $"{stem}.xaml";
    }

    public void ApplyPalette()
    {
        ApplyPaletteTheme(_settings.ColourSet, _settings.ColourVariant);
        RefreshFrames();
    }

    public void ApplyFace()
    {
        ApplyLook(_settings.FontFamily, _settings.FontSize);
    }

    private static void ApplyLook(string fontFamily, int fontSize)
    {
        if (Application.Current is null)
        {
            return;
        }

        ChromeWindow.UiFont = FontFaceResolver.Resolve(fontFamily);
        ChromeWindow.UiSize = fontSize;

        foreach (Window window in Application.Current.Windows)
        {
            window.FontFamily = ChromeWindow.UiFont;
            window.FontSize = ChromeWindow.UiSize;
        }

        if (Application.Current.MainWindow is Window main)
        {
            main.FontFamily = ChromeWindow.UiFont;
            main.FontSize = ChromeWindow.UiSize;
        }
    }

    private void ApplyPaletteTheme(string colourSet, string variant)
    {
        if (Application.Current is null)
        {
            return;
        }

        ResourceDictionary? palette = LoadTheme(colourSet) ?? LoadTheme("phosphor");
        ResourceDictionary chosen = palette?[variant] as ResourceDictionary
            ?? palette?["Dark"] as ResourceDictionary
            ?? [];

        Collection<ResourceDictionary> merged = Application.Current.Resources.MergedDictionaries;

        if (_applied is not null)
        {
            merged.Remove(_applied);
        }

        merged.Add(chosen);
        _applied = chosen;
    }

    private ResourceDictionary? LoadTheme(string colourSet)
    {
        string stem = ThemeStem(colourSet);

        if (string.IsNullOrEmpty(stem))
        {
            return null;
        }

        try
        {
            string uploaded = Path.Combine(_assetsRoot, "themes", $"{stem}.xaml");

            if (File.Exists(uploaded) && ValidateThemeXml(uploaded))
            {
                try
                {
                    return new ResourceDictionary
                    {
                        Source = new Uri(uploaded, UriKind.Absolute),
                    };
                }
                catch (Exception exception) when (exception is XamlParseException or IOException)
                {
                    Trace.TraceWarning($"[WpfThemeService] Could not load uploaded theme '{uploaded}': {exception.Message}");
                }
            }

            return new ResourceDictionary
            {
                Source = new Uri($"Themes/{stem}.xaml", UriKind.Relative),
            };
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or XamlParseException or NotSupportedException)
        {
            Trace.TraceWarning($"[WpfThemeService] Could not load theme '{colourSet}': {exception.Message}");

            return null;
        }
    }

    private static void RefreshFrames()
    {
        if (Application.Current is null)
        {
            return;
        }

        foreach (Window window in Application.Current.Windows)
        {
            if (window is ChromeWindow chrome)
            {
                chrome.RefreshFrame();
            }
        }
    }

    private void Save()
    {
        string directory = Path.GetDirectoryName(_settingsPath) ?? _assetsRoot;
        string temp = $"{_settingsPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            Directory.CreateDirectory(directory);

            try
            {
                File.WriteAllText(
                    temp,
                    JsonSerializer.Serialize(_settings, _jsonOptions));
                File.Move(temp, _settingsPath, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
                catch (Exception cleanupException) when (
                    cleanupException is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"[WpfThemeService] Could not clean up temporary settings '{temp}': {cleanupException.Message}");
                }

                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[WpfThemeService] Could not save GUI settings: {ex.Message}");
        }
    }

    private UiThemeSettings Load()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                UiThemeSettings? saved = JsonSerializer.Deserialize<UiThemeSettings>(File.ReadAllText(_settingsPath));

                if (saved is not null && saved.FontSize > 0)
                {
                    return saved;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            Trace.TraceWarning($"[WpfThemeService] Could not load GUI settings, using defaults: {exception.Message}");
        }

        return new UiThemeSettings();
    }

    private void EnsureBuiltInThemes()
    {
        string root = Path.Combine(_assetsRoot, "themes");
        Directory.CreateDirectory(root);

        foreach (string name in _builtIns)
        {
            string target = Path.Combine(root, $"{name}.xaml");

            if (IsXamlFile(target) && File.ReadAllText(target).Contains('\n', StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                ResourceDictionary compiled = new()
                {
                    Source = new Uri($"Themes/{name}.xaml", UriKind.Relative),
                };
                using FileStream output = File.Create(target);
                using XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings
                {
                    Indent = true,
                    IndentChars = "    ",
                    NewLineChars = Environment.NewLine,
                });
                XamlWriter.Save(compiled, writer);
            }
            catch (Exception exception) when (
                exception is IOException or XamlParseException or InvalidOperationException or NotSupportedException)
            {
                Trace.TraceWarning($"[WpfThemeService] Failed to generate built-in theme '{name}': {exception.Message}");

                try
                {
                    File.Delete(target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning($"[WpfThemeService] Could not delete invalid theme target '{target}': {ex.Message}");
                }
            }
        }
    }

    private static bool IsXamlFile(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            return File.ReadAllText(path).TrimStart().StartsWith('<');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"[WpfThemeService] Could not read file to check XAML format '{path}': {ex.Message}");
            return false;
        }
    }

    internal static string ThemeStem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        string file = Path.GetFileName(name.Trim());

        return file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
            ? file[..^5]
            : file;
    }

    internal static bool ValidateThemeXml(string path)
    {
        try
        {
            XmlReaderSettings settings = new()
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };

            using XmlReader reader = XmlReader.Create(path, settings);
            XDocument document = XDocument.Load(reader);

            if (document.Root is not XElement root ||
                root.Name.NamespaceName != _presentationNamespace ||
                !string.Equals(root.Name.LocalName, "ResourceDictionary", StringComparison.Ordinal))
            {
                return false;
            }

            foreach (XElement element in document.Descendants())
            {
                if (!IsAllowedElement(element))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool LoadsAsTheme(string path)
    {
        if (!ValidateThemeXml(path))
        {
            return false;
        }

        try
        {
            XmlReaderSettings settings = new()
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };

            using XmlReader reader = XmlReader.Create(path, settings);
            object? loaded = XamlReader.Load(reader);

            return loaded is ResourceDictionary dictionary &&
                   dictionary["Dark"] is ResourceDictionary &&
                   dictionary["Light"] is ResourceDictionary;
        }
        catch (XamlParseException)
        {
            return false;
        }
        catch (XmlException)
        {
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsAllowedElement(XElement element)
    {
        if (element.Name.NamespaceName != _presentationNamespace ||
            !_allowedThemeElements.Contains(element.Name.LocalName))
        {
            return false;
        }

        foreach (XAttribute attribute in element.Attributes())
        {
            if (!IsAllowedAttribute(element, attribute))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAllowedAttribute(XElement element, XAttribute attribute)
    {
        if (attribute.IsNamespaceDeclaration)
        {
            return attribute.Value is _presentationNamespace or _xamlNamespace;
        }

        if (attribute.Name.NamespaceName == _xamlNamespace)
        {
            return _allowedXamlAttributes.Contains(attribute.Name.LocalName);
        }

        if (attribute.Name.NamespaceName.Length > 0)
        {
            return false;
        }

        if (string.Equals(element.Name.LocalName, "ResourceDictionary", StringComparison.Ordinal) &&
            string.Equals(attribute.Name.LocalName, "Source", StringComparison.Ordinal))
        {
            return false;
        }

        string trimmed = attribute.Value.Trim();

        return !trimmed.StartsWith('{') || IsSafeStaticResource(trimmed);
    }

    private static bool IsSafeStaticResource(string value)
    {
        return value.StartsWith("{StaticResource ", StringComparison.Ordinal) &&
               value.EndsWith('}') &&
               !value.Contains(':', StringComparison.Ordinal) &&
               value.IndexOf('{', 1) < 0;
    }

    private static string ShortHash(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] hash = SHA256.HashData(stream);

        return Convert.ToHexStringLower(hash)[..8];
    }
}
