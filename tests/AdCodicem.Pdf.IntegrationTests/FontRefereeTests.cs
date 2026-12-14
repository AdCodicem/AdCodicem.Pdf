using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Checks the font rules' two information findings against poppler's <c>pdffonts</c>, running in a container: which fonts
/// embed no program, and which have no <c>/ToUnicode</c>.
/// </summary>
/// <remarks>
/// <c>pdffonts</c> lists the fonts of the pages, their forms and their Type 3 fonts, each with its object number, whether
/// it is embedded and whether it has a <c>/ToUnicode</c> map. A font the validator reports not embedded that it lists, it
/// lists not embedded; a font it lists not embedded, no Type 3 font and not named exactly as one of the standard 14, the
/// validator reports; and a font the validator reports unmapped that it lists has no <c>/ToUnicode</c> by its reading
/// either — poppler counts a font embedded where <c>/FontFile</c> is a reference, even to nothing, which only a
/// damaged file writes, and the test reads files read as written. The validator's census reaches more — annotations' appearances, the interactive form's resources —, which
/// <c>pdffonts</c> does not list, and is not held to it there. An encrypted document is left out: its object streams wait
/// for decryption (M16), and <c>pdffonts</c> decrypts them.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class FontRefereeTests(RefereeContainer referee)
{
    private static readonly HashSet<string> Standard14 = new(StringComparer.Ordinal)
    {
        "Times-Roman", "Times-Bold", "Times-Italic", "Times-BoldItalic", "Helvetica", "Helvetica-Bold", "Helvetica-Oblique",
        "Helvetica-BoldOblique", "Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique", "Symbol", "ZapfDingbats",
    };

    public static TheoryData<string> AllDocuments
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Expect.Password is null && !document.Features.Contains("encrypted")))
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public async Task The_fonts_reported_unembedded_or_unmapped_are_those_pdffonts_lists_so(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var entry = Corpus.Get(file);
        var (exitCode, stdout, _) = await referee.RunAsync("pdffonts", RefereeContainer.PathInContainer(entry.File));
        Assert.SkipWhen(exitCode != 0, $"pdffonts cannot read {file}");

        var listed = Parse(stdout);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.Read(entry.File), cancellationToken: TestContext.Current.CancellationToken);
        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = int.MaxValue, IncludeContentRules = false })
            .Validate(document, cancellationToken: TestContext.Current.CancellationToken);

        // A rebuilt index serves what pdffonts may read otherwise: the comparison holds on files read as written.
        Assert.SkipWhen(document.WasRepaired, $"{file} was rebuilt as it opened");

        var unembedded = Objects(report, PdfValidationRuleIds.FontNotEmbedded);
        var unmapped = Objects(report, PdfValidationRuleIds.FontUnicodeUnmapped);

        foreach (var number in unembedded.Where(listed.ContainsKey))
        {
            listed[number].Embedded.Should().BeFalse($"the validator reports font {number} of {file} not embedded, and pdffonts says:\n{stdout}");
        }

        foreach (var number in unmapped.Where(listed.ContainsKey))
        {
            listed[number].Unicode.Should().BeFalse($"the validator reports font {number} of {file} unmapped, and pdffonts says:\n{stdout}");
        }

        foreach (var (number, font) in listed)
        {
            if (!font.Embedded && !font.Type3 && !Standard14.Contains(font.Name))
            {
                unembedded.Should().Contain(number, $"pdffonts lists font {number} of {file}, {font.Name}, not embedded:\n{stdout}");
            }
        }
    }

    /// <summary>The fonts' object numbers a rule's findings give, those written in a resource dictionary left out.</summary>
    private static HashSet<int> Objects(PdfValidationReport report, string ruleId) =>
        [.. report.Findings
            .Where(finding => finding.RuleId.Value == ruleId && finding.Message.StartsWith("The font in object ", StringComparison.Ordinal))
            .Select(finding => finding.Location.Object!.Value.Number)];

    /// <summary>
    /// Reads <c>pdffonts</c>' table: a name, a type of one or more words, an encoding, then <c>emb</c>, <c>sub</c>, <c>uni</c>,
    /// the object number and its generation, the columns counted from the end since a type has spaces.
    /// </summary>
    private static Dictionary<int, (string Name, bool Embedded, bool Unicode, bool Type3)> Parse(string table)
    {
        var fonts = new Dictionary<int, (string, bool, bool, bool)>();

        foreach (var line in table.Split('\n').Skip(2))
        {
            var columns = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // A font written in a resource dictionary has no object of its own: poppler gives it a generation past 100000.
            if (columns.Length < 7 || !int.TryParse(columns[^2], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
                !int.TryParse(columns[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var generation) || generation >= 100_000)
            {
                continue;
            }

            fonts[number] = (columns[0], columns[^5] == "yes", columns[^3] == "yes", line.Contains("Type 3", StringComparison.Ordinal));
        }

        return fonts;
    }
}
