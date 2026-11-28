using System.IO;
using System.Windows.Media;

using FluentAssertions;

using WslSquad.UI.Wpf.Services;

namespace WslSquad.UI.Wpf.Tests;

public sealed class FontFaceResolverTests
{
    [Fact]
    public void Resolve_falls_back_to_segoe_ui_for_null_or_whitespace()
    {
        FontFaceResolver.Resolve(null).Source.Should().Be("Segoe UI");
        FontFaceResolver.Resolve("   ").Source.Should().Be("Segoe UI");
    }

    [Fact]
    public void Resolve_returns_requested_system_font_when_unregistered()
    {
        FontFamily resolved = FontFaceResolver.Resolve("Consolas");

        resolved.Source.Should().Be("Consolas");
    }

    [Fact]
    public void Register_makes_custom_font_resolvable_by_family_name()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wsl-squad-font-{Guid.NewGuid():N}");
        string fontPath = Path.Combine(tempDir, "custom.ttf");
        string familyName = $"CustomTestFont-{Guid.NewGuid():N}";

        FontFaceResolver.Register(fontPath, familyName);
        FontFamily resolved = FontFaceResolver.Resolve(familyName);

        resolved.Source.Should().Contain(familyName);
        FontFaceResolver.CatalogNames.Should().Contain(familyName);
    }
}
