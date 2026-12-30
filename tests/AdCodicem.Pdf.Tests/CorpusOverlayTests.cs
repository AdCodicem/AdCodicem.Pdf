using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's sixth slice on the corpus: the pages of real documents drawn on those of another.</summary>
public sealed class CorpusOverlayTests
{
    private const string Invoice = "documents/invoice/libreoffice-invoice-fr.pdf";

    /// <summary>The documents whose pages are listed, encrypted ones excepted until M16.</summary>
    public static TheoryData<string> Paged => CorpusImpositionTests.Paged;

    [Theory]
    [MemberData(nameof(Paged))]
    public void The_first_page_of_every_document_is_drawn_whole_on_an_invoice(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(The_first_page_of_every_document_is_drawn_whole_on_an_invoice)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = Open(Invoice);
        using var source = Open(file);
        var page = source.Pages[(PdfPageIndex)0];
        var clock = Stopwatch.StartNew();

        var form = PageOverlay.Bring(document, source, 0);

        if (form.Target is null)
        {
            Contents(page).Should().BeEmpty();
            return;
        }

        OverlaidDocument.Draw(document, 0, form);

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            var (written, _) = OverlaidDocument.Save(document, mode);

            using (written)
            {
                written.Diagnostics.Should().BeEmpty();
                var drawn = OverlaidDocument.Form(written);
                var content = Encoding.Latin1.GetString(drawn.Decode().Span);
                var at = 0;

                foreach (var stream in Contents(page))
                {
                    // What the page draws, between what balances it.
                    var piece = Encoding.Latin1.GetString(stream.Decode().Span);
                    at = content.IndexOf(piece, at, StringComparison.Ordinal);
                    at.Should().BeGreaterThanOrEqualTo(0, "the page is drawn whole");
                    at += piece.Length;
                }

                drawn.Dictionary.ContainsKey(PdfName.Get("StructParents")).Should().BeFalse();
            }
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "the corpus's budget for one operation on a document (#193)");
    }

    /// <summary>The documents that have layers.</summary>
    public static TheoryData<string> Layered => [.. Paged.Select(static row => row.Data).Where(static file =>
    {
        using var document = Open(file);
        return LayersOf(document) > 0;
    })];

    [Theory]
    [MemberData(nameof(Layered))]
    public void The_layers_of_a_letterhead_leave_with_it(string file)
    {
        var stamper = new PdfStamper();
        using var source = Open(file);
        var stamp = PdfStamp.CreateBuilder().Page(source).KnownAs("letterhead").Build();

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Invoice);
            stamper.Stamp(document, stamp);
            using var once = OverlaidDocument.Save(document, mode).Written;
            stamper.Stamp(once, stamp);
            using var twice = OverlaidDocument.Save(once, mode).Written;
            LayersOf(twice).Should().BeInRange(1, LayersOf(source), "those of the letterhead before are gone");

            stamper.Remove(twice, stamp.Id).Should().Be(document.Pages.Count);
            using var plain = OverlaidDocument.Save(twice, mode).Written;
            plain.Catalog!.ContainsKey(PdfName.Get("OCProperties")).Should().BeFalse();
        }
    }

    private static int LayersOf(PdfDocument document) => document.Catalog?.GetDictionary(PdfName.Get("OCProperties"))?.GetArray(PdfName.Get("OCGs"))?.Count ?? 0;

    private static PdfDocument Open(string file) =>
        new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file)) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

    private static IEnumerable<PdfStream> Contents(PdfPage page) => page.Dictionary.Get(PdfName.Contents) switch
    {
        PdfStream one => [one],
        PdfArray several => several.Select(item => item.Resolve()).OfType<PdfStream>(),
        _ => [],
    };
}
