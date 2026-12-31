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
/// through another, which <c>pdffonts</c> does not follow, one whose language pack it lacks, and those of pages it does not find
/// in a file cut short. An encrypted document is left out, which the library decrypts from M16.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class ToolFontsRefereeTests(RefereeContainer referee)
{
    /// <summary>The fonts <c>pdffonts</c> does not list, by the document's name.</summary>
    private static readonly Dictionary<string, int[]> NotListed = new(StringComparer.Ordinal)
    {
        ["distiller10-truncated-lost-catalog-pdfbox3949.pdf"] = [6364, 6376, 6387],
        ["distiller3-irs-ss4-1995-form.pdf"] = [35],
        ["handwritten-type3-recursion.pdf"] = [9, 11],
        ["indesign-acrobat-hmcts-n208-form.pdf"] = [61, 63, 65],
        ["livecycle-irs-1040-2022-xfa-ur3.pdf"] = [1567],
        ["omniform-usda-rd1924-5-hidden-widgets.pdf"] = [357],
        ["pdfmaker-acrobat-cerfa-12156-form.pdf"] = [546, 2615],
        ["quartz-powerpoint-jpl-usc-ionosphere-poster.pdf"] = [46],
        ["word365-acrobat-opm-of306-form.pdf"] = [133],
    };

    /// <summary>
    /// The documents whose free text has no appearance: poppler draws one, and <c>pdffonts</c> lists the font it chose, which the file does not hold.
    /// </summary>
    private static readonly HashSet<string> DrawnByPoppler = new(StringComparer.Ordinal)
    {
        "acrobat22-arabic-free-text-without-appearance.pdf",
        "pypdf-contract-fr-annotated-without-appearances.pdf",
    };

    /// <summary>The fonts whose name is a subset's tag and nothing after it, which <c>pdffonts</c> takes for no tag, by the document's name.</summary>
    private static readonly Dictionary<string, int[]> TagAlone = new(StringComparer.Ordinal)
    {
        ["abledocs-pdfua1-tagged-textbook-scan.pdf"] = [253],
    };

    /// <summary>
    /// The document with programs neither can read, of which <c>pdffonts</c> takes the type from the entry that names each, where
    /// <c>adpdf</c> takes the font's.
    /// </summary>
    private const string Unread = "illustrator-distiller601-mac-nida-scholastic-heads-up.pdf";

    /// <summary>The document whose zeroed block leaves the library's reconstruction no font, where poppler's finds some.</summary>
    private const string Zeroed = "pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf";

    public static TheoryData<string> AllDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.Password is null && !document.Features.Contains("encrypted"))];

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public async Task Fonts_matches_pdffonts(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (exitCode, stdout, stderr) = await referee.RunAsync("pdffonts", RefereeContainer.PathInContainer(file));
        Assert.SkipWhen(exitCode != 0, $"pdffonts cannot read {file}");

        var theirs = Theirs(stdout);
        var name = Path.GetFileName(file);
        var (ours, json) = Ours(file, name == Unread ? theirs : []);
        var said = $"pdffonts says of {file}:\n{stdout}{stderr}\nand adpdf:\n{json}";

        if (name == Zeroed)
        {
            ours.Should().BeEmpty();
            theirs.Should().NotBeEmpty("{0}", said);
            return;
        }

        var others = NotListed.GetValueOrDefault(name, []);
        var tagged = TagAlone.GetValueOrDefault(name, []);

        if (DrawnByPoppler.Contains(name))
        {
            theirs.RemoveAll(font => font.Number == 0).Should().Be(1, "{0}", said);
        }

        var listed = ours.Where(font => !others.Contains(font.Number)).Select(font => tagged.Contains(font.Number) ? font with { Subset = !font.Subset } : font).ToList();
        Less(listed, theirs).Select(font => $"adpdf alone: {font}").Concat(Less(theirs, listed).Select(font => $"pdffonts alone: {font}")).Should().BeEmpty("{0}", said);
        others.Except(ours.Select(font => font.Number)).Should().BeEmpty($"the fonts pdffonts leaves out of {file} are listed");
    }

    /// <summary>Gives the fonts <paramref name="others"/> does not have, each as many times as it lacks it.</summary>
    private static List<Font> Less(List<Font> fonts, List<Font> others)
    {
        var left = others.ToList();
        return fonts.FindAll(font => !left.Remove(font));
    }

    /// <summary>
    /// What the tool lists; a font written in a resource dictionary, which <c>pdffonts</c> gives no object, under number 0, and one whose program it
    /// cannot read of the type it has in <paramref name="typed"/>.
    /// </summary>
    private static (List<Font> Fonts, string Json) Ours(string file, List<Font> typed)
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();

        using (var console = new ToolConsole(output, error))
        {
            ToolApplication.CreateDefault().Run(["fonts", Corpus.PathOf(file), "--json"], console, TestContext.Current.CancellationToken)
                .Should().Be(ToolExitCode.Success, file);
        }

        using var json = JsonDocument.Parse(output.ToArray());
        var fonts = new List<Font>();

        foreach (var entry in json.RootElement.GetProperty("fonts").EnumerateArray())
        {
            var font = new Font(
                entry.TryGetProperty("key", out _) ? 0 : entry.GetProperty("object").GetProperty("number").GetInt32(),
                entry.GetProperty("type").GetString()!,
                entry.GetProperty("embedded").GetBoolean(),
                entry.GetProperty("subset").GetBoolean(),
                entry.GetProperty("toUnicode").GetBoolean());
            var isUnread = entry.TryGetProperty("program", out var program) && program.GetProperty("format").GetString() == "unknown";
            fonts.Add(isUnread && typed.Find(other => other.Number == font.Number) is { } same ? font with { Type = same.Type } : font);
        }

        return (fonts, json.RootElement.GetRawText());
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
