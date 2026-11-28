using System.Windows.Media;

using FluentAssertions;

using WslSquad.UI.Wpf.Views.Instance;

namespace WslSquad.UI.Wpf.Tests;

public sealed class AppearanceColorParserTests
{
    private static readonly Color _fallback = Color.FromRgb(0xAA, 0xBB, 0xCC);

    [Fact]
    public void ParseColor_parses_short_hex_full_hex_rgb_and_named_colors()
    {
        AppearanceWindow.ParseColor("#0F8", _fallback).Should().Be(Color.FromRgb(0x00, 0xFF, 0x88));
        AppearanceWindow.ParseColor(" #112233 ", _fallback).Should().Be(Color.FromRgb(0x11, 0x22, 0x33));
        AppearanceWindow.ParseColor("rgb(10, 20, 30)", _fallback).Should().Be(Color.FromRgb(10, 20, 30));
        AppearanceWindow.ParseColor("Red", _fallback).Should().Be(Colors.Red);
    }

    [Fact]
    public void ParseColor_returns_fallback_for_invalid_inputs()
    {
        AppearanceWindow.ParseColor(null, _fallback).Should().Be(_fallback);
        AppearanceWindow.ParseColor("   ", _fallback).Should().Be(_fallback);
        AppearanceWindow.ParseColor("rgb(300, 0, 0)", _fallback).Should().Be(_fallback);
        AppearanceWindow.ParseColor("rgb(10, 20)", _fallback).Should().Be(_fallback);
        AppearanceWindow.ParseColor("not-a-color", _fallback).Should().Be(_fallback);
    }
}
