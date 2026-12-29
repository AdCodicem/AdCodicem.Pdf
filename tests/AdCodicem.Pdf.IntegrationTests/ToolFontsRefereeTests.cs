using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Cli;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Checks <c>adpdf fonts</c> against poppler's <c>pdffonts</c>, running in a container: the same fonts, by object number, of
/// the same type, embedded, a subset or mapped to Unicode alike.
/// </summary>
/// <remarks>
/// <c>pdffonts</c> reads of an annotation the appearance it shows, where <c>adpdf</c> reads them all: the fonts that only
/// another names, a check box's tick while it is not ticked, are listed below, by document, with those a Type 3 font reaches
/// through another, which <c>pdffonts</c> does not follow. An encrypted document is left out, which the library decrypts from M16.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class ToolFontsRefereeTests(RefereeContainer referee)
{
    /// <summary>The fonts <c>pdffonts</c> does not list, by the document's name.</summary>
    private static readonly Dictionary<string, int[]> NotListed = new(StringComparer.Ordinal)
    {
        ["distiller3-irs-ss4-1995-form.pdf"] = [35],
        ["handwritten-type3-recursion.pdf"] = [9, 11],
        ["indesign-acrobat-hmcts-n208-form.pdf"] = [61, 63, 65],
        ["livecycle-irs-1040-2022-xfa-ur3.pdf"] = [1567],
        ["omniform-usda-rd1924-5-hidden-widgets.pdf"] = [357],
        ["pdfmaker-acrobat-cerfa-12156-form.pdf"] = [546, 2615],
    };

    /// <summary>The document whose zeroed block leaves the library's reconstruction no font, where poppler's finds some.</summary>
    private const string Zeroed = "pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf";

    public static TheoryData<string> AllDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.Password is null && !document.Features.Contains("encrypted"))];

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public async Task Fonts_matches_pdffonts(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (exitCode, stdout, _) = await referee.RunAsync("pdffonts", RefereeContainer.PathInContainer(file));
        Assert.SkipWhen(exitCode != 0, $"pdffonts cannot read {file}");

        var ours = Ours(file);
        var theirs = Theirs(stdout);
        var name = Path.GetFileName(file);

        if (name == Zeroed)
        {
            ours.Should().BeEmpty();
            theirs.Should().NotBeEmpty();
            return;
        }

        var others = NotListed.GetValueOrDefault(name, []);
        ours.Where(font => !others.Contains(font.Number)).Should().BeEquivalentTo(theirs, $"pdffonts says of {file}:\n{stdout}");
        others.Except(ours.Select(font => font.Number)).Should().BeEmpty($"the fonts pdffonts leaves out of {file} are listed");
    }

    /// <summary>What the tool lists; a font written in a resource dictionary, which <c>pdffonts</c> gives no object, under number 0.</summary>
    private static List<Font> Ours(string file)
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();

        using (var console = new ToolConsole(output, error))
        {
            ToolApplication.CreateDefault().Run(["fonts", Corpus.PathOf(file), "--json"], console, TestContext.Current.CancellationToken)
                .Should().Be(ToolExitCode.Success, file);
        }

        using var json = JsonDocument.Parse(output.ToArray());
        return [.. json.RootElement.GetProperty("fonts").EnumerateArray().Select(font => new Font(
            font.TryGetProperty("key", out _) ? 0 : font.GetProperty("object").GetProperty("number").GetInt32(),
            font.GetProperty("type").GetString()!,
            font.GetProperty("embedded").GetBoolean(),
            font.GetProperty("subset").GetBoolean(),
            font.GetProperty("toUnicode").GetBoolean()))];
    }

    /// <summary>
    /// Reads <c>pdffonts</c>' table: the type is found by its words, and the columns after the encoding are counted from
    /// the end. A font without an object of its own has <c>[none]</c> there, or a generation past 100000.
    /// </summary>
    private static List<Font> Theirs(string table)
    {
        var lines = table.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var fonts = new List<Font>();

        foreach (var line in lines.Skip(2))
        {
            var columns = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var written = columns[^1] == "[none]";
            var flags = columns.Length - (written ? 4 : 5);
            var number = !written && int.Parse(columns[^1], CultureInfo.InvariantCulture) < 100_000 ? int.Parse(columns[^2], CultureInfo.InvariantCulture) : 0;
            fonts.Add(new Font(number, TypeOf(line), columns[flags] == "yes", columns[flags + 1] == "yes", columns[flags + 2] == "yes"));
        }

        return fonts;
    }

    /// <summary>The type, wherever the name before it ends, which may hold spaces and be longer than its column.</summary>
    private static string TypeOf(string line) => Types.First(type => line.Contains($" {type} ", StringComparison.Ordinal));

    /// <summary>The types <c>pdffonts</c> writes, each before those it holds.</summary>
    private static readonly string[] Types =
        ["CID Type 0C (OT)", "CID Type 0C", "CID Type 0", "CID TrueType (OT)", "CID TrueType", "Type 1C (OT)", "Type 1C", "Type 1", "Type 3", "TrueType (OT)", "TrueType", "unknown"];

    private sealed record Font(int Number, string Type, bool Embedded, bool Subset, bool Unicode);
}
