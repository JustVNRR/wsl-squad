using FluentAssertions;

using WslSquad.UI.Cli.Interaction;

namespace WslSquad.UI.Cli.Tests;

[Collection("Console state")]
public sealed class ConsoleHostTests
{
    [Theory]
    [InlineData(null, null, false, false)]
    [InlineData("1", null, false, true)]
    [InlineData(null, "dumb", false, true)]
    [InlineData(null, "DUMB", false, true)]
    [InlineData(null, "xterm-256color", true, true)]
    [InlineData("", "xterm-256color", false, false)]
    public void IsPlainOutput_respects_no_color_dumb_term_and_redirection(
        string? noColor,
        string? term,
        bool redirected,
        bool expected)
    {
        ConsoleHost.IsPlainOutput(noColor, term, redirected).Should().Be(expected);
    }

    [Fact]
    public void Line_writes_to_redirected_output_and_ReadLine_reads_redirected_input()
    {
        ConsoleHost host = new(new ConsoleTheme());
        TextWriter originalOut = Console.Out;
        TextReader originalIn = Console.In;

        try
        {
            using StringWriter output = new();
            using StringReader input = new("ubuntu-dev\n");
            Console.SetOut(output);
            Console.SetIn(input);

            host.Line("Ready", ConsoleTone.Success);
            string? read = host.ReadLine("Instance");

            output.ToString().Should().Contain("Ready");
            output.ToString().Should().Contain("Instance: ");
            read.Should().Be("ubuntu-dev");
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetIn(originalIn);
        }
    }
}
