using FluentAssertions;

using WslSquad.Core.Infrastructure;
using WslSquad.Core.Tests.Support;

namespace WslSquad.Core.Tests.Infrastructure;

public class AtomicFileTests
{
    [Fact]
    public void A_failed_replace_removes_the_temporary_file()
    {
        using TemporaryDirectory temp = new();
        string target = temp.Combine("settings.json");
        Directory.CreateDirectory(target);

        Action act = () => AtomicFile.WriteText(target, "content");

        act.Should().Throw<Exception>();
        Directory.GetFiles(temp.Path, "settings.json*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void Concurrent_writes_leave_valid_content_and_no_temp_files()
    {
        using TemporaryDirectory temp = new();
        string target = temp.Combine("settings.json");

        Parallel.For(0, 16, index =>
        {
            AtomicFile.WriteText(target, $"payload-{index}");
        });

        File.ReadAllText(target).Should().StartWith("payload-");
        Directory.GetFiles(temp.Path, "settings.json*.tmp").Should().BeEmpty();
    }
}
