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
}
