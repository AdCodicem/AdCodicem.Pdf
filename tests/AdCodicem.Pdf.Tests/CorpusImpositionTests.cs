using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M09's twelfth slice on the corpus: real documents laid on sheets, two by two, four by four and as a booklet, each sheet drawing its
/// pages in order.
/// </summary>
/// <remarks>What independent tools say of the sheets — pdftotext, pdf.js, qpdf, veraPDF — is the integration suite's <c>ImpositionRefereeTests</c>.</remarks>
public sealed class CorpusImpositionTests
{
    private const string Report = "documents/report/chromium-report-fr.pdf";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The documents whose pages are listed, encrypted ones excepted until M16.</summary>
    public static TheoryData<string> Paged => [.. Corpus.PathsWhere(document =>
        document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted)];

    [Theory]
    [InlineData(Report, "two", 2)]
    [InlineData("vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf", "four", 14)]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "booklet", 12)]
    public void Sheets_hold_their_pages_in_order(string file, string layout, int sheets)
    {
        using var document = Open(file);
        var (output, report, plan) = Impose(document, layout switch
        {
            "two" => options => options.AsGrid(2, 1),
            "four" => options => options.AsGrid(2, 2).OnSheets(PdfPageSize.A4),
            _ => options => options.AsBooklet(),
        });

        using var written = new PdfReader().Open(output);
        written.Diagnostics.Should().BeEmpty();
        written.Pages.Count.Should().Be(sheets).And.Be(plan.Sheets.Count);
        SheetsDraw(document, plan, written);
        var cells = ImposedDocument.Cells(plan);

        if (layout == "booklet")
        {
            cells[0].Should().Equal(-1, 0);
            cells[1].Should().Equal(1, -1);
            cells[^1].Should().Equal(11, 12);
            cells.SelectMany(sheet => sheet).Count(page => page < 0).Should().Be(3);
            report.Count(PdfOperationCode.BookletPadded).Should().Be(1);
            report.Count(PdfOperationCode.ImposedStructureDropped).Should().Be(1);
            report.Count(PdfOperationCode.ConformanceClaimRemoved).Should().Be(1, "a chapter without its structure is not PDF/UA any more");
            written.Catalog!.ContainsKey(PdfName.Get("StructTreeRoot")).Should().BeFalse();
        }
        else
        {
            cells.SelectMany(sheet => sheet).Should().Equal(Enumerable.Range(0, document.Pages.Count));
        }
    }

    [Fact]
    public void The_reports_links_land_on_the_sheet_of_the_page_they_led_to()
    {
        using var document = Open(Report);
        var (output, report, plan) = Impose(document, options => options.AsGrid(2, 1));
        using var written = new PdfReader().Open(output);

        report.Count(PdfOperationCode.ImposedAnnotationsDropped).Should().Be(0);
        var before = Links(document, document.Pages);
        var after = Links(written, written.Pages);
        before.Should().NotBeEmpty();
        after.Should().HaveCount(before.Count);

        foreach (var ((on, area, to), (sheet, placed, landed)) in before.Zip(after))
        {
            sheet.Should().Be(on / 2);
            landed.Should().Be(to / 2);
            var cell = (PdfImposedPage)plan.Sheets[sheet].Cells[on % 2];
            placed.Left.Should().BeApproximately(cell.Bounds.Left + area.Left, 0.001);
            placed.Bottom.Should().BeApproximately(cell.Bounds.Bottom + area.Bottom, 0.001);
        }
    }

    [Theory]
    [MemberData(nameof(Paged))]
    public void Every_document_is_imposed_and_its_sheets_read_back(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_document_is_imposed_and_its_sheets_read_back)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = Open(file);
        var clock = Stopwatch.StartNew();

        var (output, report, plan) = Impose(document, options => options.AsBooklet().DrawBorders().SaveWith(save => save.AllowInvalidatingSignatures()));

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "the corpus's budget for one operation on a document (#193)");
        using var written = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output);
        written.Pages.Count.Should().Be(plan.Sheets.Count).And.Be((document.Pages.Count + 3) / 4 * 2);
        SheetsDraw(document, plan, written);
        var links = document.Pages.Sum(page => Annotations(page).Count(annotation => Subtype(annotation) == "Link"));
        written.Pages.Sum(page => Annotations(page).Count()).Should().BeLessThanOrEqualTo(links);
        written.Pages.SelectMany(Annotations).Should().OnlyContain(annotation => Subtype(annotation) == "Link");
        report.Entries.Where(item => item.Code == PdfOperationCode.ImposedAnnotationsDropped).Select(item => item.PageIndex).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [MemberData(nameof(CorpusAssemblyTests.Certified), MemberType = typeof(CorpusAssemblyTests))]
    public void A_certified_document_is_refused_unless_the_caller_insists(string file)
    {
        using var document = Open(file);

        FluentActions.Invoking(() => new PdfImposer().Analyze(document, cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);

        // Analyzed by an imposer that takes it, written by one that does not.
        var insisting = new PdfImposer(options => options.SaveWith(save => save.AllowInvalidatingSignatures()));
        var plan = insisting.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();
        FluentActions.Invoking(() => new PdfImposer().Write(plan, output, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>();
        output.Length.Should().Be(0, "a refusal writes nothing");

        insisting.Write(plan, output, cancellationToken: Token).Count(PdfOperationCode.CertificationVoided).Should().Be(1);
    }

    private static PdfDocument Open(string file) =>
        new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file)) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

    private static (byte[] Output, PdfOperationReport Report, IPdfImpositionPlan Plan) Impose(PdfDocument document, Action<PdfImpositionOptionsBuilder> configure)
    {
        var imposer = new PdfImposer(configure);
        var plan = imposer.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();
        var report = imposer.Write(plan, output, cancellationToken: Token);
        return (output.ToArray(), report, plan);
    }

    /// <summary>Holds each sheet to draw, in the order of its cells, forms whose content is their page's.</summary>
    private static void SheetsDraw(PdfDocument document, IPdfImpositionPlan plan, PdfDocument written)
    {
        for (var sheet = 0; sheet < plan.Sheets.Count; sheet++)
        {
            var page = written.Pages[(PdfPageIndex)sheet];
            var forms = page.Resources.GetDictionary(PdfName.XObject);
            var drawn = ImposedDocument.PageContent(page).Split('\n').Where(line => line.EndsWith(" Do Q", StringComparison.Ordinal))
                .Select(line => (PdfStream)forms!.Get(PdfName.Get(line.Split(' ')[^3][1..]))!).ToArray();
            var expected = plan.Sheets[sheet].Cells.OfType<PdfImposedPage>().Select(cell => document.Pages[cell.Page]).Where(Draws).ToArray();
            drawn.Should().HaveSameCount(expected);

            foreach (var (form, source) in drawn.Zip(expected))
            {
                // What the page draws, between what balances it.
                var content = Encoding.Latin1.GetString(form.Decode().Span);
                var at = 0;

                foreach (var stream in Contents(source))
                {
                    var piece = Encoding.Latin1.GetString(stream.Decode().Span);
                    at = content.IndexOf(piece, at, StringComparison.Ordinal);
                    at.Should().BeGreaterThanOrEqualTo(0, $"page {source.Index.Value} is drawn on sheet {sheet}, whole");
                    at += piece.Length;
                }
            }
        }
    }

    private static bool Draws(PdfPage page) => Contents(page).Any();

    private static IEnumerable<PdfStream> Contents(PdfPage page) => page.Dictionary.Get(PdfName.Contents) switch
    {
        PdfStream one => [one],
        PdfArray several => several.Select(item => item.Resolve()).OfType<PdfStream>(),
        _ => [],
    };

    private static IEnumerable<PdfDictionary> Annotations(PdfPage page) =>
        page.Dictionary.Get(PdfName.Annots) is PdfArray annotations ? annotations.Select(item => item.Resolve()).OfType<PdfDictionary>() : [];

    private static string? Subtype(PdfDictionary annotation) => (annotation.Get(PdfName.Subtype) as PdfName)?.Value;

    /// <summary>Gives the links of <paramref name="pages"/> that lead to a page: the page they are on, where, and the page they lead to.</summary>
    private static List<(int On, PdfRectangle Area, int To)> Links(PdfDocument document, IPdfPageCollection pages)
    {
        var names = document.Catalog!.Entry("Dests")?.AsDictionary();
        var tree = document.Catalog!.Entry("Names")?.AsDictionary()?.Entry("Dests")?.AsDictionary()?.Entry("Names") as PdfArray;
        var links = new List<(int, PdfRectangle, int)>();

        foreach (var page in pages)
        {
            foreach (var link in Annotations(page))
            {
                var destination = link.Entry("Dest") ?? link.Entry("A")?.AsDictionary()?.Entry("D");
                destination = destination is PdfName name ? names?.Get(name) : destination;
                destination = destination is PdfString text && tree is not null ? tree.Resolved(tree.Index().First(item => item.Item is PdfString key && key.ToText() == text.ToText()).Index + 1) : destination;
                destination = destination is PdfDictionary held ? held.Entry("D") : destination;

                if (destination is PdfArray array && pages.SingleOrDefault(other => ReferenceEquals(other.Dictionary, array[0].Resolve())) is { } to)
                {
                    var sides = ImposedDocument.Numbers(link.Entry("Rect"));
                    links.Add((page.Index.Value, new PdfRectangle(sides[0], sides[1], sides[2], sides[3]), to.Index.Value));
                }
            }
        }

        return links;
    }
}
