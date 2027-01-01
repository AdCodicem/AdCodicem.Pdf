using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>
/// The colors of Simon Sapin's css-parsing-tests (CC0), at the commit its <c>SOURCE</c> names, in the syntax the declared level has. The suite leaves the
/// channels of <c>hsl()</c> as they are worked out; they are rounded here, as a PDF and every browser have them.
/// </summary>
public partial class CssColorConformanceTests
{
    [Theory]
    [InlineData("color_hexadecimal_3.json")]
    [InlineData("color_hexadecimal_4.json")]
    [InlineData("color_hsl_3.json")]
    [InlineData("color_hsl_4.json")]
    [InlineData("color_keywords_3.json")]
    [InlineData("color_keywords_4.json")]
    public void Css_parsing_tests_of_colors_pass_whole(string file)
    {
        var cases = JsonSerializer.Deserialize<string?[]>(File.ReadAllText(Path.Combine(Corpus.Root, "sources", "third-party", "css-parsing-tests", file)))!;
        List<string> differing = [];

        for (var index = 0; index < cases.Length; index += 2)
        {
            var (text, expected) = (cases[index]!, cases[index + 1]);
            var read = new StyleBench().Read($"background-color: {text}");
            var color = read is [PropertyDeclaration { Value: StyleValue value }] ? value : null;

            if (!(expected is null ? color is null : color is ColorValue one && Is(one, expected)))
            {
                differing.Add($"{text}: {color?.ToString() ?? "none"} instead of {expected ?? "none"}");
            }
        }

        cases.Should().NotBeEmpty();
        differing.Should().BeEmpty();
    }

    private static bool Is(ColorValue color, string expected)
    {
        var numbers = Number().Matches(expected).Select(number => double.Parse(number.Value, CultureInfo.InvariantCulture)).ToArray();

        return Math.Abs(color.Red - numbers[0]) <= 0.501
            && Math.Abs(color.Green - numbers[1]) <= 0.501
            && Math.Abs(color.Blue - numbers[2]) <= 0.501
            && Math.Abs(color.Alpha - (numbers.Length == 4 ? numbers[3] : 1)) < 0.003;
    }

    [GeneratedRegex(@"-?[\d.]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Number();
}
