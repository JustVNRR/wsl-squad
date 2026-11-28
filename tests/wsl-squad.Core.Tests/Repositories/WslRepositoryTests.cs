using FluentAssertions;

using WslSquad.Core.Exceptions;
using WslSquad.Core.Repositories;

namespace WslSquad.Core.Tests.Repositories;

public class WslRepositoryTests
{
    [Fact]
    public void ParseLines_removes_nul_bytes_and_empty_lines()
    {
        IReadOnlyList<string> lines = WslRepository.ParseLines("a\0l\0p\0h\0a\0\r\n\0\r\n  b\0e\0t\0a  \r\n");

        lines.Should().Equal("alpha", "beta");
    }

    [Theory]
    [InlineData(new[] { "ID=debian" }, "debian")]
    [InlineData(new[] { "ID=ubuntu", "ID_LIKE=\"debian\"" }, "debian")]
    [InlineData(new[] { "ID=\"alpine\"" }, "alpine")]
    [InlineData(new string[0], "")]
    public void ParseFamily_extracts_distro_family(string[] releaseLines, string expected)
    {
        WslRepository.ParseFamily(releaseLines).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"C:\Users\me\packs", "/mnt/c/Users/me/packs")]
    [InlineData(@"D:\WSL\packs", "/mnt/d/WSL/packs")]
    public void ToWslPath_maps_absolute_drive_paths(string windowsPath, string expected)
    {
        WslRepository.ToWslPath(windowsPath).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/path")]
    [InlineData(@"\\server\share\packs")]
    public void ToWslPath_rejects_unmappable_paths(string invalidPath)
    {
        Action act = () => WslRepository.ToWslPath(invalidPath);

        act.Should().Throw<WslSquadException>()
            .Which.Code.Should().Be(WslSquadErrorCode.FileOperationFailed);
    }
}
