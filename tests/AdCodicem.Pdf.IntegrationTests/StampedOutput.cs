using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes corpus documents with a line of text stamped on every page, for the referees to read beside the original.</summary>
internal static class StampedOutput
{
    /// <summary>Puts every mark: a claim one breaks is taken out, which <see cref="VeraPdfStampRefereeTests"/> holds.</summary>
    private static readonly PdfStamper Stamper = new(static options => options.RemoveBrokenClaims());

    /// <summary>The line stamped.</summary>
    public const string Said = "MARKED 42";

    /// <summary>
    /// The committed documents every page of which can be stamped. Damaged files none or a part of whose pages is an object, and
    /// encrypted ones, are the unit suite's (<c>CorpusStampTests</c>).
    /// </summary>
    public static TheoryData<string> Documents =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost)];

    /// <summary>The documents of <see cref="Documents"/> the manifest says have text.</summary>
    public static TheoryData<string> DocumentsWithText =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost && document.Expect.HasExtractableText == true)];

    /// <summary>The words <see cref="WritePlaced"/> puts in the corners: the top left, the top right, the bottom left, the bottom right.</summary>
    public static readonly string[] Corners = ["ZQTL", "ZQTR", "ZQBL", "ZQBR"];

    /// <summary>
    /// The documents of <see cref="Documents"/> with a page shown turned or lying, whose crop box starts away from the origin, or of a
    /// <c>/UserUnit</c> of its own: those a mark placed without care would be misplaced on. With them, documents whose content leaves
    /// coordinates turned over, states saved, or its data damaged.
    /// </summary>
    public static TheoryData<string> DocumentsHardToPlaceOn => [.. Documents.Select(row => row.Data).Where(static file =>
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        return document.Pages.Any(static page => page.Rotate != PdfPageRotation.None || page.UserUnit != 1 || page.CropBox.Left != 0 || page.CropBox.Bottom != 0 || page.CropBox.Width > page.CropBox.Height);
    }).Union(
    [
        "documents/invoice/chromium-invoice-fr.pdf",
        "documents/report/chromium-report-fr.pdf",
        "vendor/pdf-association/handwritten-inline-image-abbreviations.pdf",
        "vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf",
        "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf",
        "vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
    ])];

    /// <summary>
    /// Stamps every page of <paramref name="file"/> with a word in each corner, 24 points from both edges, and in its middle a white
    /// square of 40 points whose lower left quarter is magenta.
    /// </summary>
    /// <returns>
    /// The path written, the pages whose content the save could not read whole, as <see cref="Write"/> gives them, and those it put the
    /// marks under the content of, which may hide them.
    /// </returns>
    public static (string Path, HashSet<int> Unverified, HashSet<int> Under) WritePlaced(RefereeOutput output, string file)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file));
        PdfStampBuilder[] corners =
        [
            PdfStamp.CreateBuilder().AtTopLeft(), PdfStamp.CreateBuilder().AtTopRight(), PdfStamp.CreateBuilder().AtBottomLeft(), PdfStamp.CreateBuilder().AtBottomRight(),
        ];

        foreach (var (word, stamp) in Corners.Zip(corners))
        {
            StampEveryPage(document, entry, stamp.Line(word).KnownAs(word).Build());
        }

        StampEveryPage(document, entry, PdfStamp.CreateBuilder().Drawing(40, 40, static canvas => canvas.Content
            .SetFillColor(PdfColor.White).Rectangle(0, 0, 40, 40).Fill()
            .SetFillColor(new PdfRgbColor(1, 0, 1)).Rectangle(0, 0, 20, 20).Fill()).Build());

        var path = output.PathOf($"stamp-placed-{file.Replace('/', '_')}");
        var result = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return (path, PagesOf(result, PdfOperationCode.ContentUnverified), PagesOf(result, PdfOperationCode.MarkPlacedUnder));
    }

    /// <summary>The committed documents with a page whose content's data is damaged, where viewers stop (<c>CorpusStampTests</c> names the pages).</summary>
    public static TheoryData<string> DamagedDocuments =>
    [
        "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf",
        "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf",
        "vendor/opf-format-corpus/distiller405-gpo-house-committee-markup.pdf",
        "vendor/opf-format-corpus/distiller7-pscript5-census-housing-units-2005.pdf",
        "vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf",
    ];

    /// <summary>
    /// How much of the square of <see cref="WriteSquared"/> a viewer shows at least on a damaged page. MuPDF draws what it takes the
    /// damaged data to say, over part of the square on two pages of the corpus.
    /// </summary>
    public const double ShownAtLeast = 0.25;

    /// <summary>Stamps every page of <paramref name="file"/> with a magenta square of 40 points in its lower left corner, asked over the page.</summary>
    /// <returns>The path written, and the pages the save put it under the content of.</returns>
    public static (string Path, int[] Under) WriteSquared(RefereeOutput output, string file, string prefix)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().AtBottomLeft(0, 0)
            .Drawing(40, 40, static canvas => canvas.Content.SetFillColor(new PdfRgbColor(1, 0, 1)).Rectangle(0, 0, 40, 40).Fill()).Build());
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        var result = document.Save(path);
        int[] under = [.. result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.MarkPlacedUnder).Select(entry => entry.PageIndex!.Value.Value)];
        under.Should().NotBeEmpty($"{file} has damaged pages");
        return (path, under);
    }

    /// <summary>Puts a footer that says each page's label, number and count on every page of <paramref name="file"/>, and gives the path written.</summary>
    public static string WriteFooter(RefereeOutput output, string file)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        new PdfStamper().Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{label} — {page}/{pages}")).Build());
        var path = output.PathOf($"footer-{file.Replace('/', '_')}");
        _ = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }

    /// <summary>Stamps every page of <paramref name="file"/> and saves it under a name that starts with <paramref name="prefix"/>.</summary>
    /// <returns>
    /// The path written, and the pages whose content the save could not read whole: a viewer may stop at the damage there, and
    /// show nothing of what follows it, the page's own content or the mark.
    /// </returns>
    public static (string Path, HashSet<int> Unverified) Write(RefereeOutput output, string file, string prefix, PdfSaveMode mode)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file));
        StampEveryPage(document, entry, PdfStamp.CreateBuilder().Line(Said).Build());
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        var result = document.Save(path, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return (path, PagesOf(result, PdfOperationCode.ContentUnverified));
    }

    /// <summary>Skips a document a page of which is no object of its own: the unit suite marks its others (<c>CorpusStampTests</c>).</summary>
    private static void StampEveryPage(PdfDocument document, CorpusDocument entry, PdfStamp stamp)
    {
        try
        {
            Stamper.Stamp(document, stamp);
        }
        catch (InvalidOperationException refused) when (refused.Message.Contains("no page object of its own", StringComparison.Ordinal))
        {
            Assert.Skip($"{entry.Name}: {refused.Message}");
        }
    }

    /// <summary>
    /// Documents with marks another program put: Acrobat's watermark in a layer, Word's pagination artifacts; pages shown turned, and one whose
    /// content leaves the page flipped.
    /// </summary>
    public static TheoryData<string> DocumentsToUpdate =>
    [
        "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf",
        "documents/invoice/word-invoice-fr.pdf",
        "documents/invoice/chromium-invoice-fr.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf",
    ];

    /// <summary>
    /// Stamps every page of <paramref name="file"/> with <see cref="Said"/> and with a drawing under the page, saves it, then opens the file saved and has
    /// the line say <paramref name="other"/>, or, where that is null, both marks removed.
    /// </summary>
    /// <returns>The path of the second file written.</returns>
    public static string WriteUpdated(RefereeOutput output, string file, string prefix, string? other, PdfSaveMode mode)
    {
        var stamper = new PdfStamper();
        var options = new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
        using var first = new MemoryStream();

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file)))
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Line(Said).Build());
            stamper.Stamp(document, PdfStamp.CreateBuilder().KnownAs("under").Under().AtTopLeft()
                .Drawing(40, 40, static canvas => canvas.Content.SetFillColor(new PdfRgbColor(1, 0, 1)).Rectangle(0, 0, 40, 40).Fill()).Build());
            _ = document.Save(first, options);
        }

        using var stamped = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(first.ToArray());

        if (other is null)
        {
            foreach (var mark in stamper.Find(stamped))
            {
                stamper.Remove(stamped, mark.Id).Should().Be(stamped.Pages.Count);
            }
        }
        else
        {
            stamper.Stamp(stamped, PdfStamp.CreateBuilder().Line(other).Build());
        }

        var path = output.PathOf($"{prefix}-{mode}-{file.Replace('/', '_')}");
        _ = stamped.Save(path, options);
        return path;
    }

    /// <summary>Rewrites <paramref name="file"/> without a mark, where its cross-reference table had to be rebuilt.</summary>
    /// <returns>The path written, or null for a document whose own table was read.</returns>
    public static string? RewriteRepaired(RefereeOutput output, string file)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));

        if (!document.WasRepaired)
        {
            return null;
        }

        var path = output.PathOf($"rebuilt-{file.Replace('/', '_')}");
        _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }

    private static HashSet<int> PagesOf(PdfSaveResult result, PdfOperationCode code) =>
        [.. result.Report.Entries.Where(entry => entry.Code == code).Select(entry => entry.PageIndex!.Value.Value)];

    /// <summary>
    /// Holds each page's words after the stamp to its words before it and the stamp's, whatever their order; on a page of
    /// <paramref name="unverified"/>, to its words before it, with the stamp or without.
    /// </summary>
    public static void ShouldSayTheirWordsAndTheStamp(string file, IReadOnlyList<string[]> before, IReadOnlyList<string[]> after, HashSet<int> unverified)
    {
        Assert.SkipWhen(before.Count == 0, $"the referee finds no page in {file} before it is stamped, and {after.Count} after");
        after.Count.Should().Be(before.Count, $"{file} keeps its pages");

        for (var page = 0; page < before.Count; page++)
        {
            string[] expected = [.. before[page], .. Said.Split(' ')];
            var said = after[page].Order(StringComparer.Ordinal).ToArray();

            if (unverified.Contains(page) && said.SequenceEqual(before[page].Order(StringComparer.Ordinal)))
            {
                TestContext.Current.SendDiagnosticMessage($"{file}: page {page} stops before the stamp");
                continue;
            }

            said.Should().Equal(expected.Order(StringComparer.Ordinal), $"page {page} of {file} says what it said, and the stamp");
        }
    }
}
