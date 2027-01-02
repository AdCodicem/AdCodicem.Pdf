using System.Globalization;
using AdCodicem.Pdf.Html.Tests;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds where the HTML engine puts boxes to what Chromium's <c>getBoundingClientRect()</c> says under print emulation.</summary>
[Collection(ChromiumRefereeCollection.Name)]
public class ChromiumLayoutRefereeTests(ChromiumRefereeContainer referee, RefereeOutput output)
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

    /// <summary>So is each of the documents that web-platform-tests has of blocks, of collapsing margins, of floats and of positioned boxes.</summary>
    [Fact]
    public async Task Blocks_of_web_platform_tests_are_where_chromium_puts_them()
    {
        var pages = WebPlatformTests.Alone().ToList();
        pages.Should().HaveCountGreaterThan(500);

        (await DifferencesAsync(pages)).Should().BeEmpty();
    }

    private async Task HoldAsync(string set)
    {
        var fixtures = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Referees", "chromium", set), TestContext.Current.CancellationToken)).TrimEnd('\n').Split('\n');

        (await DifferencesAsync([.. fixtures.Select(fixture => (fixture, LayoutBench.Start + fixture))])).Should().BeEmpty();
    }

    /// <summary>The cells, the captions and what is in them are where Chromium has them, in tables written for it and in others drawn at random, where <c>MeasuredTablesTests</c> has them too.</summary>
    /// <remarks>The rows and their groups are left out: a border that two of them share is a part of them in Chromium. So are the tables that differ for what that class says.</remarks>
    [Fact]
    public async Task Tables_lay_out_as_chromium_does() =>
        (await DifferencesInTablesAsync([.. MeasuredTables.Read().Select(static one => (one.Body, LayoutBench.Start + one.Body))])).Should().BeEmpty();

    /// <summary>So are those of web-platform-tests.</summary>
    [Fact]
    public async Task Tables_of_web_platform_tests_lay_out_as_chromium_does()
    {
        var pages = WebPlatformTests.Tables().ToList();
        pages.Should().HaveCountGreaterThan(200);

        (await DifferencesInTablesAsync(pages)).Should().BeEmpty();
    }

    /// <summary>Gives, for each page whose cells are not where Chromium has them, where each puts them. The pages of the referee break no line, which these do, and it says nothing of an image in a line.</summary>
    private async Task<List<string>> DifferencesInTablesAsync(IReadOnlyList<(string Name, string Html)> pages)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answers = await new ChromiumReferee(referee, output).LayOutAsync([.. pages.Select(static page => $"{page.Html}<style>html {{ white-space: normal !important }}</style>")]);
        using var lines = new LineBench();

        return [.. pages.Zip(answers)
            .Select(pair => (pair.First.Name, Theirs: pair.Second.Select(static box => new MeasuredTables.Place(box.Name, [.. box.Box])).Where(MeasuredTables.IsCompared).Where(IsTold).ToList(), Ours: MeasuredTables.PlacesIn(pair.First.Html, lines.Lines).Where(IsTold).ToList()))
            .Where(static one => !MeasuredTables.AreSame(one.Ours, one.Theirs))
            .Select(static one => $"{one.Name}\n  {string.Join(", ", one.Ours)} here\n  {string.Join(", ", one.Theirs)} in Chromium")];

        static bool IsTold(MeasuredTables.Place place) => place.Name != "img";
    }

    /// <summary>Gives, for each page that the engine and Chromium differ on, where each puts the boxes.</summary>
    private async Task<List<string>> DifferencesAsync(IReadOnlyList<(string Name, string Html)> pages)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answers = await new ChromiumReferee(referee, output).LayOutAsync([.. pages.Select(page => page.Html)]);

        return [.. pages.Zip(answers)
            .Select(pair => (pair.First.Name, Theirs: pair.Second, Ours: new LayoutBench().PlacesIn(pair.First.Html)))
            .Where(one => one.Theirs.Count == 0 || one.Theirs.Count != one.Ours.Count || !one.Theirs.Zip(one.Ours).All(pair => IsSame(pair.First, pair.Second)))
            .Select(one => $"{one.Name}\n  {string.Join(", ", one.Ours)} here\n  {string.Join(", ", one.Theirs.Select(Say))} in Chromium")];
    }

    private static bool IsSame(ChromiumBox theirs, BoxPlace ours) =>
        theirs.Name == ours.Name && theirs.Box.Zip((double[])[ours.Left, ours.Top, ours.Width, ours.Height]).All(pair => Math.Abs(pair.First - pair.Second) <= Tolerance);

    private static string Say(ChromiumBox box) => string.Join(' ', [box.Name, .. box.Box.Select(number => number.ToString("0.##", CultureInfo.InvariantCulture))]);
}
