using FluentAssertions;

using WslSquad.UI.Wpf.Services;

namespace WslSquad.UI.Wpf.Tests;

public class UserPathRegistrationTests
{
    [Fact]
    public void AddDirectory_appends_once_and_ignores_case_and_trailing_slashes()
    {
        string first = UserPathRegistration.AddDirectory(
            @"C:\Windows\System32;C:\Tools",
            @"C:\Users\dev\AppData\Local\WslSquad\current\");

        first.Should().Be(@"C:\Windows\System32;C:\Tools;C:\Users\dev\AppData\Local\WslSquad\current");

        string duplicate = UserPathRegistration.AddDirectory(
            first,
            @"c:\users\dev\appdata\local\wslsquad\current");

        duplicate.Should().Be(first);
    }

    [Fact]
    public void RemoveDirectory_strips_matching_entries_and_preserves_others()
    {
        string path = @"C:\Windows\System32;C:\Users\dev\AppData\Local\WslSquad\current\;C:\Tools";

        string removed = UserPathRegistration.RemoveDirectory(
            path,
            @"c:\users\dev\appdata\local\wslsquad\current");

        removed.Should().Be(@"C:\Windows\System32;C:\Tools");
        UserPathRegistration.RemoveDirectory(@"C:\Users\dev\AppData\Local\WslSquad\current", @"C:\Users\dev\AppData\Local\WslSquad\current")
            .Should().BeEmpty();
    }
}
