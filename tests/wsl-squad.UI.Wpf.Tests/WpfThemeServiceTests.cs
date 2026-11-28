using System.IO;

using FluentAssertions;

using WslSquad.Presentation.Gui.Ports;
using WslSquad.UI.Wpf.Services;

namespace WslSquad.UI.Wpf.Tests;

[Collection("Localizer state")]
public sealed class WpfThemeServiceTests : IDisposable
{
    private const string _validThemeXaml = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <ResourceDictionary x:Key="Dark">
                <SolidColorBrush x:Key="AppForegroundBrush" Color="#33FF66"/>
                <Color x:Key="AppGlowColor">#33FF66</Color>
            </ResourceDictionary>
            <ResourceDictionary x:Key="Light">
                <SolidColorBrush x:Key="AppForegroundBrush" Color="#145C28"/>
                <Color x:Key="AppGlowColor">#145C28</Color>
            </ResourceDictionary>
        </ResourceDictionary>
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wsl-squad-wpf-theme-{Guid.NewGuid():N}");

    [Fact]
    public void ThemeStem_preserves_dotted_names_and_strips_traversal()
    {
        WpfThemeService.ThemeStem("solarized.dark").Should().Be("solarized.dark");
        WpfThemeService.ThemeStem("solarized.dark.xaml").Should().Be("solarized.dark");
        WpfThemeService.ThemeStem("../../evil.xaml").Should().Be("evil");
        WpfThemeService.ThemeStem(@"C:\temp\my.custom.theme.XAML").Should().Be("my.custom.theme");
        WpfThemeService.ThemeStem("   ").Should().BeEmpty();
    }

    [Fact]
    public void IsBuiltInTheme_identifies_builtins_case_insensitively()
    {
        WpfThemeService service = new(_root);

        service.IsBuiltInTheme("phosphor").Should().BeTrue();
        service.IsBuiltInTheme("AMBER").Should().BeTrue();
        service.IsBuiltInTheme("ice.xaml").Should().BeTrue();
        service.IsBuiltInTheme("solarized.dark").Should().BeFalse();
    }

    [Fact]
    public void ThemePathFor_and_ThemeFileFor_preserve_dotted_names()
    {
        WpfThemeService service = new(_root);

        service.ThemeFileFor("solarized.dark").Should().Be("solarized.dark.xaml");
        service.ThemeFileFor(string.Empty).Should().Be("theme.xaml");
        service.ThemePathFor("solarized.dark")
            .Should().Be(Path.Combine(_root, "themes", "solarized.dark.xaml"));
        service.ThemePathFor(string.Empty)
            .Should().Be(Path.Combine(_root, "themes", "phosphor.xaml"));
    }

    [Fact]
    public void DeleteTheme_refuses_builtin_themes_and_deletes_custom_dotted_themes()
    {
        string themesDir = Path.Combine(_root, "themes");
        Directory.CreateDirectory(themesDir);
        string builtinPath = Path.Combine(themesDir, "phosphor.xaml");
        string customPath = Path.Combine(themesDir, "solarized.dark.xaml");
        File.WriteAllText(builtinPath, _validThemeXaml);
        File.WriteAllText(customPath, _validThemeXaml);

        WpfThemeService service = new(_root);

        Action deleteBuiltin = () => service.DeleteTheme("phosphor");
        deleteBuiltin.Should().Throw<InvalidOperationException>();
        File.Exists(builtinPath).Should().BeTrue();

        service.DeleteTheme("solarized.dark");
        File.Exists(customPath).Should().BeFalse();

        Action deleteMissing = () => service.DeleteTheme("missing.theme");
        deleteMissing.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ApplyTheme_persists_settings_under_assets_root_and_corrupt_json_falls_back()
    {
        WpfThemeService service = new(_root);
        service.ApplyTheme(new UiThemeSettings
        {
            FontFamily = "Cascadia Mono",
            FontSize = 19,
            ColourSet = "amber",
            ColourVariant = "Light",
        });

        string settingsPath = Path.Combine(_root, "gui-settings.json");
        File.Exists(settingsPath).Should().BeTrue();

        WpfThemeService reloaded = new(_root);
        UiThemeSettings restored = reloaded.GetTheme();
        restored.FontFamily.Should().Be("Cascadia Mono");
        restored.FontSize.Should().Be(19);
        restored.ColourSet.Should().Be("amber");
        restored.ColourVariant.Should().Be("Light");

        File.WriteAllText(settingsPath, "{not valid json");
        WpfThemeService fallback = new(_root);
        fallback.GetTheme().FontSize.Should().BeGreaterThan(0);
    }

    [Fact]
    public void LoadsAsTheme_accepts_valid_and_repo_builtin_theme_xaml()
    {
        string path = WriteTempXaml("valid.theme.xaml", _validThemeXaml);
        string repoPhosphor = Path.Combine(FindRepoRoot(), "Assets", "themes", "phosphor.xaml");

        StaThread.Run(() => WpfThemeService.LoadsAsTheme(path)).Should().BeTrue();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(repoPhosphor)).Should().BeTrue();
    }

    [Fact]
    public void LoadsAsTheme_rejects_missing_variant_and_unsafe_xaml()
    {
        string missingLight = WriteTempXaml(
            "missing-light.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <ResourceDictionary x:Key="Dark">
                    <SolidColorBrush x:Key="AppForegroundBrush" Color="#33FF66"/>
                </ResourceDictionary>
            </ResourceDictionary>
            """);

        string objectDataProvider = WriteTempXaml(
            "exploit-odp.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:diag="clr-namespace:System.Diagnostics;assembly=System">
                <ObjectDataProvider x:Key="Dark" ObjectType="{x:Type diag:Process}" MethodName="Start"/>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        string withClass = WriteTempXaml(
            "exploit-class.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                x:Class="Evil.Payload">
                <ResourceDictionary x:Key="Dark"/>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        string withDtd = WriteTempXaml(
            "exploit-dtd.xaml",
            """
            <!DOCTYPE ResourceDictionary [<!ENTITY xxe "test">]>
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <ResourceDictionary x:Key="Dark"/>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        string withExternalSource = WriteTempXaml(
            "exploit-source.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                Source="https://example.com/evil.xaml">
                <ResourceDictionary x:Key="Dark"/>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        string withStaticExtension = WriteTempXaml(
            "exploit-xstatic.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <ResourceDictionary x:Key="Dark">
                    <SolidColorBrush x:Key="AppForegroundBrush" Color="{x:Static SystemColors.WindowTextColor}"/>
                </ResourceDictionary>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        StaThread.Run(() => WpfThemeService.LoadsAsTheme(missingLight)).Should().BeFalse();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(objectDataProvider)).Should().BeFalse();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(withClass)).Should().BeFalse();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(withDtd)).Should().BeFalse();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(withExternalSource)).Should().BeFalse();
        StaThread.Run(() => WpfThemeService.LoadsAsTheme(withStaticExtension)).Should().BeFalse();
    }

    [Fact]
    public void UploadTheme_imports_dotted_theme_and_rejects_malicious_xaml()
    {
        WpfThemeService service = new(_root);
        string validSource = WriteTempXaml("solarized.dark.xaml", _validThemeXaml);
        string evilSource = WriteTempXaml(
            "evil.xaml",
            """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:sys="clr-namespace:System;assembly=mscorlib">
                <ResourceDictionary x:Key="Dark"/>
                <ResourceDictionary x:Key="Light"/>
            </ResourceDictionary>
            """);

        string imported = StaThread.Run(() => service.UploadTheme(validSource));
        imported.Should().Be("solarized.dark");
        File.Exists(Path.Combine(_root, "themes", "solarized.dark.xaml")).Should().BeTrue();
        service.GetColorThemes().Should().Contain("solarized.dark");

        Action uploadEvil = () => StaThread.Run(() => service.UploadTheme(evilSource));
        uploadEvil.Should().Throw<InvalidOperationException>();
    }

    private string WriteTempXaml(string fileName, string content)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, fileName);
        File.WriteAllText(path, content);

        return path;
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);

        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "wsl-squad.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
