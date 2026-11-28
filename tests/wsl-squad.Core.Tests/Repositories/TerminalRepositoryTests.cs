using System.Text.Json.Nodes;

using FluentAssertions;

using WslSquad.Core.Dtos;
using WslSquad.Core.Entities;
using WslSquad.Core.Repositories;
using WslSquad.Core.Tests.Support;

namespace WslSquad.Core.Tests.Repositories;

public class TerminalRepositoryTests
{
    [Fact]
    public void Exposes_the_reference_icon_pairs()
    {
        TerminalRepository repository = new(string.Empty);

        IReadOnlyList<WslIconPairDto> pairs = repository.GetIconPairs();

        pairs.Should().HaveCount(8);
        pairs.Should().Contain(pair => pair.Name == "orange" && pair.Top == "#CF7040");
    }

    [Fact]
    public void Builds_the_fragment_path_from_the_instance_name()
    {
        TerminalRepository repository = new(string.Empty);

        repository.GetFragmentPath("alpha").Should().EndWith(Path.Combine("wsl-squad", "alpha.json"));
    }

    [Fact]
    public void DeleteFragment_survives_a_directory_at_the_fragment_path()
    {
        TerminalRepository repository = new(string.Empty);
        string name = $"catch-{Guid.NewGuid():N}";
        string path = repository.GetFragmentPath(name);
        Directory.CreateDirectory(path);

        try
        {
            Action act = () => repository.DeleteFragment(name);

            act.Should().NotThrow();
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void ReadTerminalJson_returns_null_for_malformed_or_non_object_json()
    {
        using TemporaryDirectory temp = new();
        string malformed = temp.Write("broken.json", "{ not json");
        string array = temp.Write("array.json", "[1, 2, 3]");

        TerminalRepository.ReadTerminalJson(malformed).Should().BeNull();
        TerminalRepository.ReadTerminalJson(array).Should().BeNull();
    }

    [Fact]
    public void DrawIcon_handles_whitespace_text_without_dividing_by_zero()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using TemporaryDirectory temp = new();
        string iconPath = temp.Combine("alpha", "icon.png");
        TerminalRepository repository = new(temp.Path);

        IconDrawing result = repository.DrawIcon("alpha", iconPath, new IconDrawing("   ", "#CF7040", "#B95E30", "#FFFFFF"));

        result.Text.Should().Be("AL");
        File.Exists(iconPath).Should().BeTrue();
        new FileInfo(iconPath).Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void SaveFragment_writes_profile_json_and_omits_missing_icon()
    {
        using TemporaryDirectory temp = new();
        string fragments = temp.Combine("fragments");
        TerminalRepository repository = CreateIsolated(temp, fragments);

        string existingIcon = temp.Write("alpha.png", "png");
        WslTheme withIcon = new()
        {
            FontName = "MesloLGS NF",
            ColorScheme = "Campbell",
            IconPath = existingIcon,
        };
        repository.SaveFragment("alpha", "{guid-alpha}", withIcon);

        JsonObject parsedWithIcon = JsonNode.Parse(File.ReadAllText(repository.GetFragmentPath("alpha")))!.AsObject();
        JsonObject profileWithIcon = parsedWithIcon["profiles"]![0]!.AsObject();
        profileWithIcon["updates"]!.GetValue<string>().Should().Be("{guid-alpha}");
        profileWithIcon["icon"]!.GetValue<string>().Should().Be(existingIcon);
        profileWithIcon["font"]!["face"]!.GetValue<string>().Should().Be("MesloLGS NF");
        profileWithIcon["colorScheme"]!.GetValue<string>().Should().Be("Campbell");
        profileWithIcon["suppressApplicationTitle"]!.GetValue<bool>().Should().BeTrue();
        profileWithIcon["closeOnExit"]!.GetValue<string>().Should().Be("graceful");

        WslTheme missingIcon = new()
        {
            FontName = "Cascadia Mono",
            ColorScheme = "One Half Dark",
            IconPath = temp.Combine("does-not-exist.png"),
        };
        repository.SaveFragment("beta", "{guid-beta}", missingIcon);

        JsonObject parsedNoIcon = JsonNode.Parse(File.ReadAllText(repository.GetFragmentPath("beta")))!.AsObject();
        parsedNoIcon["profiles"]![0]!.AsObject().ContainsKey("icon").Should().BeFalse();
    }

    [Fact]
    public void GetWslGuids_collects_live_guids_and_matches_instance_profile()
    {
        using TemporaryDirectory temp = new();
        string wslFragments = temp.Combine("wsl-fragments");
        Directory.CreateDirectory(wslFragments);
        File.WriteAllText(
            Path.Combine(wslFragments, "a.json"),
            """
            {
              "profiles": [
                { "name": "alpha", "guid": "{11111111-1111-1111-1111-111111111111}" },
                { "name": "beta", "guid": "{22222222-2222-2222-2222-222222222222}" }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(wslFragments, "broken.json"), "{ invalid");

        TerminalRepository repository = CreateIsolated(temp, temp.Combine("fragments"), wslFragments);

        WslGuids found = repository.GetWslGuids("beta");

        found.Guids.Should().BeEquivalentTo(
            "{11111111-1111-1111-1111-111111111111}",
            "{22222222-2222-2222-2222-222222222222}");
        found.ProfileGuid.Should().Be("{22222222-2222-2222-2222-222222222222}");
        repository.HasWslProfile("alpha").Should().BeTrue();
        repository.HasWslProfile("missing").Should().BeFalse();
    }

    [Fact]
    public void PruneGhostEntries_removes_stale_wsl_entries_backs_up_settings_and_reports_unreadable()
    {
        using TemporaryDirectory temp = new();
        string validSettings = temp.Write(
            "terminal/settings.json",
            """
            {
              "profiles": {
                "list": [
                  { "source": "Microsoft.WSL", "name": "alpha", "guid": "{live}" },
                  { "source": "Microsoft.WSL", "name": "alpha", "guid": "{stale}" },
                  { "source": "Windows.Terminal.PowershellCore", "name": "alpha", "guid": "{pwsh}" }
                ]
              }
            }
            """);
        string corruptSettings = temp.Write("terminal-preview/settings.json", "{ broken");
        TerminalRepository repository = CreateIsolated(temp, settingsPaths: [validSettings, corruptSettings]);

        PruneReport report = repository.PruneGhostEntries("alpha", ["{live}"]);

        report.Pruned.Should().Be(1);
        report.Unreadable.Should().Equal(corruptSettings);
        File.Exists(validSettings + ".bak").Should().BeTrue();

        JsonArray remaining = JsonNode.Parse(File.ReadAllText(validSettings))!["profiles"]!["list"]!.AsArray();
        remaining.Should().HaveCount(2);
        remaining.Select(node => node!["guid"]!.GetValue<string>())
            .Should().Equal("{live}", "{pwsh}");
    }

    [Fact]
    public void RemoveStaleFragments_deletes_only_orphaned_fragments()
    {
        using TemporaryDirectory temp = new();
        string fragments = temp.Combine("fragments");
        TerminalRepository repository = CreateIsolated(temp, fragments);

        repository.RemoveStaleFragments([]).Should().BeEmpty();

        repository.SaveFragment("keep", "{live-guid}", WslTheme.Default());
        repository.SaveFragment("drop", "{dead-guid}", WslTheme.Default());

        IReadOnlyList<string> removed = repository.RemoveStaleFragments(["{live-guid}"]);

        removed.Should().Equal("drop.json");
        File.Exists(repository.GetFragmentPath("keep")).Should().BeTrue();
        File.Exists(repository.GetFragmentPath("drop")).Should().BeFalse();
    }

    [Fact]
    public void GetAppearance_reads_fragment_and_applies_settings_override()
    {
        using TemporaryDirectory temp = new();
        string fragments = temp.Combine("fragments");
        string settingsPath = temp.Write(
            "terminal/settings.json",
            """
            {
              "profiles": {
                "list": [
                  {
                    "source": "Microsoft.WSL",
                    "name": "alpha",
                    "font": { "face": "Cascadia Code" },
                    "colorScheme": "Solarized Dark"
                  }
                ]
              }
            }
            """);
        TerminalRepository repository = CreateIsolated(temp, fragments, settingsPaths: [settingsPath]);
        repository.SaveFragment(
            "alpha",
            "{live}",
            new WslTheme { FontName = "MesloLGS NF", ColorScheme = "Campbell" });

        WslTheme theme = repository.GetAppearance("alpha");

        theme.FontName.Should().Be("Cascadia Code");
        theme.ColorScheme.Should().Be("Solarized Dark");
    }

    [Fact]
    public void GetColorSchemes_merges_defaults_settings_and_fragment_names()
    {
        using TemporaryDirectory temp = new();
        string defaultsPath = temp.Write(
            "defaults.json",
            """
            {
              "schemes": [
                { "name": "Solarized", "background": "#000000", "foreground": "#FFFFFF" },
                {
                  "name": "PaletteScheme",
                  "palette": [
                    "#000", "#111", "#222", "#333", "#444", "#555", "#666", "#777",
                    "#888", "#999", "#AAA", "#BBB", "#CCC", "#DDD", "#EEE", "#FFF"
                  ]
                }
              ]
            }
            """);
        string settingsPath = temp.Write(
            "settings.json",
            """
            {
              "schemes": [
                { "name": "Solarized", "background": "#002B36", "foreground": "#839496" }
              ]
            }
            """);
        string fragments = temp.Combine("fragments");
        TerminalRepository repository = CreateIsolated(
            temp,
            fragments,
            settingsPaths: [settingsPath],
            defaultsPaths: () => [defaultsPath]);
        repository.SaveFragment(
            "alpha",
            "{live}",
            new WslTheme { FontName = "MesloLGS NF", ColorScheme = "FragmentOnly" });

        IReadOnlyList<WslColorSchemeDto> schemes = repository.GetColorSchemes();

        schemes.Select(scheme => scheme.Name).Should().Equal("FragmentOnly", "PaletteScheme", "Solarized");
        schemes.Single(scheme => scheme.Name == "Solarized").Background.Should().Be("#002B36");
        WslColorSchemeDto palette = schemes.Single(scheme => scheme.Name == "PaletteScheme");
        palette.Black.Should().Be("#000");
        palette.White.Should().Be("#FFF");
    }

    [Fact]
    public void TouchSettings_updates_last_write_time_of_existing_settings()
    {
        using TemporaryDirectory temp = new();
        string settingsPath = temp.Write("settings.json", "{}");
        DateTime earlier = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Local);
        File.SetLastWriteTime(settingsPath, earlier);

        TerminalRepository repository = CreateIsolated(temp, settingsPaths: [settingsPath, temp.Combine("missing.json")]);
        repository.TouchSettings();

        File.GetLastWriteTime(settingsPath).Should().BeAfter(earlier);
    }

    private static TerminalRepository CreateIsolated(
        TemporaryDirectory temp,
        string? fragments = null,
        string? wslFragments = null,
        IReadOnlyList<string>? settingsPaths = null,
        Func<IReadOnlyList<string>>? defaultsPaths = null)
    {
        return new TerminalRepository(
            temp.Path,
            fragments ?? temp.Combine("fragments"),
            wslFragments ?? temp.Combine("wsl-fragments"),
            settingsPaths ?? [],
            defaultsPaths);
    }
}
