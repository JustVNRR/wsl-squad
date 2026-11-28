using System.Globalization;
using System.Windows;

using FluentAssertions;

using WslSquad.UI.Wpf.Converters;

namespace WslSquad.UI.Wpf.Tests;

public sealed class StringVisibilityConverterTests
{
    private readonly StringVisibilityConverter _converter = new();

    [Fact]
    public void Convert_returns_collapsed_for_null_empty_or_non_string()
    {
        _converter.Convert(null, typeof(Visibility), null, CultureInfo.InvariantCulture)
            .Should().Be(Visibility.Collapsed);
        _converter.Convert(string.Empty, typeof(Visibility), null, CultureInfo.InvariantCulture)
            .Should().Be(Visibility.Collapsed);
        _converter.Convert(42, typeof(Visibility), null, CultureInfo.InvariantCulture)
            .Should().Be(Visibility.Collapsed);
    }

    [Fact]
    public void Convert_returns_visible_for_non_empty_string()
    {
        _converter.Convert("Error message", typeof(Visibility), null, CultureInfo.InvariantCulture)
            .Should().Be(Visibility.Visible);
    }

    [Fact]
    public void ConvertBack_throws_NotSupportedException()
    {
        Action act = () => _converter.ConvertBack(Visibility.Visible, typeof(string), null, CultureInfo.InvariantCulture);
        act.Should().Throw<NotSupportedException>();
    }
}
