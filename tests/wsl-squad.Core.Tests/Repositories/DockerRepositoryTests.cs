using System.Text.Json.Nodes;

using FluentAssertions;

using WslSquad.Core.Exceptions;
using WslSquad.Core.Repositories;
using WslSquad.Core.Tests.Support;

namespace WslSquad.Core.Tests.Repositories;

public class DockerRepositoryTests
{
    [Fact]
    public void Deletes_a_saved_image_and_its_empty_folder()
    {
        using TemporaryDirectory temp = new();
        string image = temp.Write("dockerimages/base/base.tar", "image");
        string folder = temp.Combine("dockerimages", "base");
        DockerRepository repository = new(temp.Path);

        repository.DeleteSavedImage("base").Should().BeTrue();

        File.Exists(image).Should().BeFalse();
        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void Refuses_to_delete_a_file_outside_the_saved_image_root()
    {
        using TemporaryDirectory temp = new();
        string outside = temp.Write("outside.tar", "image");
        DockerRepository repository = new(temp.Path);

        repository.DeleteSavedImage("../outside").Should().BeFalse();

        File.Exists(outside).Should().BeTrue();
    }

    [Theory]
    [InlineData("Loaded image ID: sha256:abc123\n", "sha256:abc123")]
    [InlineData("Loaded image: ubuntu:24.04\n", "ubuntu:24.04")]
    public void Parses_loaded_image_output(string output, string expected)
    {
        DockerRepository.ParseLoadedImage(output, "base.tar").Should().Be(expected);
    }

    [Fact]
    public void Rejects_unusable_docker_load_output()
    {
        Action act = () => DockerRepository.ParseLoadedImage("something unexpected\n", "base.tar");

        act.Should().Throw<WslSquadException>()
            .Which.Code.Should().Be(WslSquadErrorCode.DockerOperationFailed);
    }

    [Fact]
    public void ReadDesktopSettings_returns_null_for_missing_corrupt_or_locked_files()
    {
        using TemporaryDirectory temp = new();

        DockerRepository.ReadDesktopSettings(temp.Combine("missing.json")).Should().BeNull();

        string corrupt = temp.Write("corrupt.json", "{ not json");
        DockerRepository.ReadDesktopSettings(corrupt).Should().BeNull();

        string array = temp.Write("array.json", "[1, 2, 3]");
        DockerRepository.ReadDesktopSettings(array).Should().BeNull();

        string valid = temp.Write("valid.json", """{ "IntegratedWslDistros": ["alpha"] }""");
        JsonObject? parsed = DockerRepository.ReadDesktopSettings(valid);
        parsed.Should().NotBeNull();
        parsed!["IntegratedWslDistros"]!.AsArray().Should().ContainSingle();

        if (OperatingSystem.IsWindows())
        {
            using FileStream lockStream = new(valid, FileMode.Open, FileAccess.Read, FileShare.None);
            DockerRepository.ReadDesktopSettings(valid).Should().BeNull();
        }
    }

    [Fact]
    public void GetDesktopNames_and_GetDesktopState_read_integrated_distros()
    {
        using TemporaryDirectory temp = new();
        string settingsPath = temp.Combine("Docker", "settings-store.json");
        DockerRepository repository = new(temp.Path, settingsPath);

        repository.GetDesktopNames().Should().BeNull();
        repository.GetDesktopState("alpha").Should().Be("unknown");

        File.WriteAllText(
            temp.Write("Docker/settings-store.json", """{ "IntegratedWslDistros": ["alpha", "beta"] }"""),
            File.ReadAllText(settingsPath));

        repository.GetDesktopNames().Should().Equal("alpha", "beta");
        repository.GetDesktopState("alpha").Should().Be("yes");
        repository.GetDesktopState("gamma").Should().Be("no");
    }

    [Fact]
    public void SetDesktopState_adds_distro_deduplicates_preserves_keys_and_writes_backup()
    {
        using TemporaryDirectory temp = new();
        string settingsPath = temp.Write(
            "Docker/settings-store.json",
            """
            {
              "Theme": "dark",
              "IntegratedWslDistros": ["alpha", "beta", "alpha"]
            }
            """);
        DockerRepository repository = new(temp.Path, settingsPath);

        repository.SetDesktopState("alpha");

        File.Exists(settingsPath + ".bak").Should().BeTrue();
        JsonObject updated = JsonNode.Parse(File.ReadAllText(settingsPath))!.AsObject();
        updated["Theme"]!.GetValue<string>().Should().Be("dark");
        updated["IntegratedWslDistros"]!.AsArray()
            .Select(node => node!.GetValue<string>())
            .Should().Equal("beta", "alpha");
    }

    [Fact]
    public void RemoveDesktopState_removes_distro_and_noops_when_absent()
    {
        using TemporaryDirectory temp = new();
        string settingsPath = temp.Write(
            "Docker/settings-store.json",
            """{ "IntegratedWslDistros": ["alpha", "beta"] }""");
        DockerRepository repository = new(temp.Path, settingsPath);

        repository.RemoveDesktopState("missing");
        File.Exists(settingsPath + ".bak").Should().BeFalse();

        repository.RemoveDesktopState("alpha");
        File.Exists(settingsPath + ".bak").Should().BeTrue();
        repository.GetDesktopNames().Should().Equal("beta");
    }

    [Fact]
    public void SetDesktopState_and_RemoveDesktopState_throw_when_settings_missing()
    {
        using TemporaryDirectory temp = new();
        DockerRepository repository = new(temp.Path, temp.Combine("Docker", "missing.json"));

        Action setAct = () => repository.SetDesktopState("alpha");
        Action removeAct = () => repository.RemoveDesktopState("alpha");

        setAct.Should().Throw<WslSquadException>()
            .Which.Code.Should().Be(WslSquadErrorCode.DockerSettingsUnreadable);
        removeAct.Should().Throw<WslSquadException>()
            .Which.Code.Should().Be(WslSquadErrorCode.DockerSettingsUnreadable);
    }
}
