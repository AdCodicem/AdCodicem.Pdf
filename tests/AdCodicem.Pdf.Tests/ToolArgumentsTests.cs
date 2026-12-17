using AdCodicem.Pdf.Cli;

namespace AdCodicem.Pdf.Tests;

/// <summary>The tool's own argument parser (M06, slice 12): what a verb's command line reads as, and what it refuses.</summary>
public class ToolArgumentsTests
{
    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The output.");
    private static readonly ToolOption Flag = new("--flag", null, null, "A flag.");
    private static readonly ToolOption[] Accepted = [Output, Flag, ToolOption.Json];

    [Fact]
    public void Positionals_flags_and_values_are_read_in_every_spelling()
    {
        var parsed = ToolArguments.Parse(["in.pdf", "-o", "out.pdf", "--flag", "second"], Accepted);

        parsed.Positionals.Should().Equal("in.pdf", "second");
        parsed.Value("--output").Should().Be("out.pdf");
        parsed.Has("--flag").Should().BeTrue();
        parsed.Has("--json").Should().BeFalse();
        parsed.Value("--json").Should().BeNull();
        parsed.HelpRequested.Should().BeFalse();

        ToolArguments.Parse(["--output=a=b.pdf"], Accepted).Value("--output").Should().Be("a=b.pdf");
        ToolArguments.Parse(["--output", "--flag"], Accepted).Value("--output").Should().Be("--flag", "a value is taken whatever it looks like");
    }

    [Fact]
    public void A_double_dash_ends_the_options_and_a_lone_dash_is_an_argument()
    {
        var parsed = ToolArguments.Parse(["-", "--", "--flag", "-o"], Accepted);

        parsed.Positionals.Should().Equal("-", "--flag", "-o");
        parsed.Has("--flag").Should().BeFalse();
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public void Help_is_seen_anywhere_among_the_options(string help)
    {
        ToolArguments.Parse(["in.pdf", help, "--flag"], Accepted)
            .HelpRequested.Should().BeTrue();
    }

    [Theory]
    [InlineData("Unknown option '--nope'.", "--nope")]
    [InlineData("Unknown option '-x'.", "-x")]
    [InlineData("Option '--flag' is given twice.", "--flag", "--flag")]
    [InlineData("Option '--output' is given twice.", "-o", "a", "--output", "b")]
    [InlineData("Option '--flag' takes no value.", "--flag=yes")]
    [InlineData("Option '--output' needs a value: OUT.", "-o")]
    [InlineData("Unknown option '-o=x'.", "-o=x")]
    [InlineData("An empty argument names nothing.", "in.pdf", "")]
    [InlineData("An empty argument names nothing.", "--", "")]
    [InlineData("Option '--output' is given empty: OUT names nothing.", "-o", "")]
    [InlineData("Option '--output' is given empty: OUT names nothing.", "--output=")]
    public void A_command_line_the_verb_cannot_read_is_refused_with_its_reason(string message, params string[] arguments)
    {
        var parse = () => ToolArguments.Parse(arguments, Accepted);

        parse.Should().Throw<ToolUsageException>().WithMessage(message);
    }

    [Fact]
    public void An_option_of_free_text_takes_an_empty_value()
    {
        var text = new ToolOption("--text", null, "TEXT", "Free text.") { TakesEmpty = true };

        ToolArguments.Parse(["--text", ""], [text]).Value("--text").Should().BeEmpty();
        ToolArguments.Parse(["--text="], [text]).Value("--text").Should().BeEmpty();
        Output.TakesEmpty.Should().BeFalse();
    }

    [Fact]
    public void An_option_names_itself_by_its_name_or_its_alias_only()
    {
        Output.Matches("--output").Should().BeTrue();
        Output.Matches("-o").Should().BeTrue();
        Output.Matches("-O").Should().BeFalse();
        Flag.Matches("-f").Should().BeFalse();
        Output.TakesValue.Should().BeTrue();
        Flag.TakesValue.Should().BeFalse();
    }
}
