using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M08's third slice: every page of every committed document whose content pikepdf's parser reads, the library's reader reads as
/// the same operations, with the same operands, and its balance analysis finds left open what a walk of pikepdf's does.
/// </summary>
/// <remarks>
/// <para>
/// The operations are held through a digest of them; where one differs, the first that does is asked for, and said.
/// </para>
/// <para>
/// A damaged stream does not decode to the same bytes in every reader — how far past the damage each goes is its own —: where the
/// library reports one, its content reader is given what qpdf decoded. Decoding is held by the filters' own tests.
/// </para>
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class CorpusContentTests(PythonRefereeContainer referee)
{
    private const string Stray = "a delimiter that closes nothing is passed over, and reported, where qpdf makes it a null operand";
    private const string Unclosed = "an array an operator comes inside ends there, and the content goes on, where pikepdf drops what follows it";
    private const string Number = "a number with two signs reads as one, as in the file's objects, where qpdf makes it an operator";

    /// <summary>
    /// The pages whose damage leaves content no producer wrote, which the two read differently, and why; by the first operation
    /// they do at. What is left open is the same all the same.
    /// </summary>
    private static readonly Dictionary<(string File, int Page), (int At, string Reason)> Disagreements = new()
    {
        [("vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf", 11)] = (393, Stray),
        [("vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf", 10)] = (108, Stray),
        [("vendor/opf-format-corpus/distiller405-gpo-house-committee-markup.pdf", 21)] = (93, Unclosed),
        [("vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf", 16)] = (3185, Stray),
        [("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 3)] = (2506, Stray),
        [("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 11)] = (817, Stray),
        [("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 31)] = (2272, Stray),
        [("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 4)] = (523, Stray),
        [("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 18)] = (99, Stray),
        [("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 71)] = (176, Number),
        [("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 80)] = (327, Unclosed),
    };

    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Content_reads_as_pikepdf_reads_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var files = Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted);
        var readings = await _pikepdf.ContentAsync(files);
        var (compared, endingInText, differences) = (0, new HashSet<string>(StringComparer.Ordinal), new List<string>());

        for (var i = 0; i < files.Count; i++)
        {
            if (readings[i] is not { } pages)
            {
                continue;
            }

            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(files[i]))).Open(Corpus.PathOf(files[i]), cancellationToken: TestContext.Current.CancellationToken);

            for (var page = 0; page < Math.Min(pages.Count, document.Pages.Count); page++)
            {
                if (pages[page].Refused is not null)
                {
                    continue;
                }

                compared++;

                if (await Compare(document, files[i], page, pages[page]) is { } difference)
                {
                    differences.Add(string.Create(CultureInfo.InvariantCulture, $"{files[i]}, page {page}: {difference}"));
                }

                if (pages[page].Balance[2] == 1)
                {
                    endingInText.Add(files[i]);
                }
            }
        }

        string.Join('\n', differences).Should().BeEmpty();
        compared.Should().BeGreaterThan(1500, "the corpus's pages were compared");
        endingInText.Should().Contain("vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf")
            .And.Contain("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf");
    }

    /// <summary>Gives what the library reads otherwise than pikepdf in a page, or null.</summary>
    private async Task<string?> Compare(PdfDocument document, string file, int page, PikepdfContent expected)
    {
        var diagnostics = new PdfDiagnostics();
        var content = PdfContentSequence.Join(document.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Contents) ?? PdfNull.Instance, document.Reader.Guard, document.Reader, diagnostics);
        var lines = ContentLines.Of(content, new PdfDiagnostics());

        if (ContentLines.Digest(lines) != expected.Digest)
        {
            var (theirs, decoded) = await _pikepdf.ContentLinesAsync(file, page);

            if (diagnostics.Any(diagnostic => diagnostic.Code.Value.StartsWith("filter.", StringComparison.Ordinal)))
            {
                content = decoded;
                lines = ContentLines.Of(content, new PdfDiagnostics());
            }

            var at = lines.Zip(theirs).TakeWhile(pair => pair.First == pair.Second).Count();
            var expectedAt = Disagreements.TryGetValue((file, page), out var disagreement) ? disagreement.At : Math.Max(lines.Count, theirs.Count);

            if (at != expectedAt)
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"operation {at} of {lines.Count} and {theirs.Count}: {Cut(lines.ElementAtOrDefault(at))} here, {Cut(theirs.ElementAtOrDefault(at))} in pikepdf");
            }
        }

        var balance = PdfContentBalance.Of(content, new PdfDiagnostics());
        int[] open =
        [
            balance.UnansweredRestores, balance.OpenSaves, balance.EndsInText ? 1 : 0, balance.UnansweredMarkEnds, balance.OpenMarkedContent,
            balance.TransformsOutsideSaves ? 1 : 0,
        ];

        return open.SequenceEqual(expected.Balance) ? null : $"leaves [{string.Join(' ', open)}] open, and [{string.Join(' ', expected.Balance)}] in pikepdf";
    }

    private static string Cut(string? line) => line is null ? "none" : line[..Math.Min(line.Length, 200)];
}
