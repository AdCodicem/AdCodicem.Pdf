using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds where the HTML engine puts boxes to what Chromium's <c>getBoundingClientRect()</c> says under print emulation.</summary>
[Collection(ChromiumRefereeCollection.Name)]
public partial class ChromiumLayoutRefereeTests(ChromiumRefereeContainer referee, RefereeOutput output)
{
    /// <summary>How far two boxes may be from each other, in CSS pixels.</summary>
    private const double Tolerance = 0.5;

    /// <summary>Each block of the set is where Chromium has it, and is as large.</summary>
    /// <remarks>
    /// Left out is where Chromium 153 is not what the specifications say, which the engine follows and <c>BlockLayoutTests</c> holds: it does not have
    /// <c>fit-content()</c> as a size, and where a width and margins do not come to the width of the block around, it goes by the direction of the inline box
    /// that a block is in, not by that of the block around. What comes after blocks that an inline box holds is never above where the first of them starts there,
    /// even where a negative margin has the last of them end above: it is where the inline box is not there. And it has a box that fits its content be as wide as
    /// the marker that stands outside of it, which the engine leaves out of what the content is; a marker higher than its line move the block of that line down even
    /// where there is room above it, when the engine uses that room; the margins of an empty block count again under a marker with no line to stand on, and its
    /// padding be a part of the height such a marker needs; and a marker that says nothing make a line.
    /// </remarks>
    [Fact]
    public Task Blocks_are_where_chromium_puts_them() => HoldAsync("blocks.txt");

    /// <summary>So is each float, and each block and line beside one.</summary>
    [Fact]
    public Task Floats_are_where_chromium_puts_them() => HoldAsync("floats.txt");

    /// <summary>So is each positioned box.</summary>
    [Fact]
    public Task Positioned_boxes_are_where_chromium_puts_them() => HoldAsync("positions.txt");

    /// <summary>So is each flexible box, and each of its items.</summary>
    /// <remarks>
    /// Left out is where Chromium 159 is not what CSS Flexible Box Layout 1 says, which the engine follows: a flexible box that is as wide as its content takes nothing of a <c>flex-basis</c> that is
    /// <c>content</c>, <c>min-content</c> or <c>max-content</c> (section 9.9.1); and it leaves no room for an item whose <c>visibility</c> is <c>collapse</c>, but has it there and empty.
    /// </remarks>
    [Fact]
    public Task Flex_containers_lay_out_as_chromium_does() => HoldAsync("flex.txt");

    /// <summary>The header of the invoice and its two parties, which are flexible boxes, are where Chromium has them, in the fonts of the invoice. Its tables and its footer are left out.</summary>
    [Fact]
    public async Task The_flexible_boxes_of_the_invoice_are_where_chromium_puts_them()
    {
        var invoice = await File.ReadAllTextAsync(Corpus.PathOf("sources/invoice-fr.html"), TestContext.Current.CancellationToken);
        using var lines = new LineBench();

        (await DifferencesAsync([("invoice-fr", TableOrFooter().Replace(invoice, string.Empty).Replace("</style>", "html { white-space: nowrap }</style>", StringComparison.Ordinal))], lines.Lines)).Should().BeEmpty();
    }

    /// <summary>So is each of the documents that web-platform-tests has of blocks, of collapsing margins, of floats, of positioned boxes and of flexible boxes.</summary>
    [Fact]
    public async Task Blocks_of_web_platform_tests_are_where_chromium_puts_them()
    {
        var pages = WebPlatformTests.Alone().ToList();
        pages.Should().HaveCountGreaterThan(700);

        (await DifferencesAsync(pages)).Should().BeEmpty();
    }

    private async Task HoldAsync(string set)
    {
        var fixtures = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium", set), TestContext.Current.CancellationToken)).TrimEnd('\n').Split('\n');

        (await DifferencesAsync([.. fixtures.Select(fixture => (fixture, LayoutBench.Start + fixture))])).Should().BeEmpty();
    }

    /// <summary>Gives, for each page that the engine and Chromium differ on, where each puts the boxes.</summary>
    private async Task<List<string>> DifferencesAsync(IReadOnlyList<(string Name, string Html)> pages, IInlineLayout? lines = null)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answers = await new ChromiumReferee(referee, output).LayOutAsync([.. pages.Select(page => page.Html)]);

        return [.. pages.Zip(answers)
            .Select(pair => (pair.First.Name, Theirs: pair.Second, Ours: new LayoutBench().PlacesIn(pair.First.Html, lines)))
            .Where(one => one.Theirs.Count == 0 || one.Theirs.Count != one.Ours.Count || !one.Theirs.Zip(one.Ours).All(pair => IsSame(pair.First, pair.Second)))
            .Select(one => $"{one.Name}\n  {string.Join(", ", one.Ours)} here\n  {string.Join(", ", one.Theirs.Select(Say))} in Chromium")];
    }

    private static bool IsSame(ChromiumBox theirs, BoxPlace ours) =>
        theirs.Name == ours.Name && theirs.Box.Zip((double[])[ours.Left, ours.Top, ours.Width, ours.Height]).All(pair => Math.Abs(pair.First - pair.Second) <= Tolerance);

    private static string Say(ChromiumBox box) => string.Join(' ', [box.Name, .. box.Box.Select(number => number.ToString("0.##", CultureInfo.InvariantCulture))]);

    [GeneratedRegex("<(table|footer)\\b.*?</\\1>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TableOrFooter();
}
