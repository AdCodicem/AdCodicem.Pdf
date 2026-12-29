using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every committed document, a text mark put on every page (M09): what a save adds to it, beside what it leaves as it was.
/// </summary>
public sealed class CorpusStampTests
{
    private const string Said = "MARKED 42";

    private static readonly PdfStamp Mark = PdfStamp.CreateBuilder().Line(Said).Build();
    private static readonly PdfStamper Stamper = new();

    public static TheoryData<string> Documents => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    public static TheoryData<string> EncryptedDocuments => [.. Corpus.PathsWhere(document => document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void Stamping_changes_only_the_stamped_pages(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Stamping_changes_only_the_stamped_pages)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var pages = Stamp(document, entry);
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, AllowInvalidatingSignatures = true });
        var bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is a byte-identical prefix of its update");

        if (pages.Count == 0)
        {
            bytes.Length.Should().Be(input.Length);
            return;
        }

        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(bytes);
        var expected = pages.Select(id => id.Number).ToHashSet();

        if (result.Diagnostics.Contains(PdfDiagnosticCode.WriteVersionRaised))
        {
            // The catalog, which declares the version the file already needed.
            _ = expected.Add(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id.Number);
        }

        // Offsets count from the header.
        var header = input.AsSpan().IndexOf("%PDF-"u8);

        // The objects the document had that the revision writes, by where the index of the file written finds them.
        stamped.Reader.Index
            .Where(row => row.Value.Kind == IO.XRef.XRefEntryKind.Regular && row.Value.Offset >= input.Length - Math.Max(header, 0) && document.Reader.Index.TryGet(row.Key, out _))
            .Select(row => row.Key).Order().Should().Equal(expected.Order(), $"the update of {entry.Name} redefines the pages marked and nothing else");

        var revisions = stamped.GetRevisions(cancellationToken: TestContext.Current.CancellationToken).Revisions;

        // A document whose index was rebuilt has no revision to compare with.
        if (!document.WasRepaired)
        {
            var difference = stamped.GetRevisions(cancellationToken: TestContext.Current.CancellationToken).Compare(revisions[^2], revisions[^1], cancellationToken: TestContext.Current.CancellationToken);
            difference.Changed.Select(id => id.Number).Order().Should().Equal(expected.Order(), $"M04's comparison of {entry.Name} finds the same");
            difference.Freed.Should().BeEmpty();
        }

        stamped.Pages.Count.Should().Be(document.Pages.Count);
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void A_rewritten_stamped_document_keeps_every_other_object(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_rewritten_stamped_document_keeps_every_other_object)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var marked = new Dictionary<PdfObjectId, PdfObject?>();

        foreach (var id in Stamp(original, entry))
        {
            marked[id] = original.Pages.First(page => page.Id == id).Values.Resources;
        }

        var output = new MemoryStream();
        var result = original.Save(output, new PdfSaveOptions { AllowInvalidatingSignatures = true });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        stamped.WasRepaired.Should().BeFalse();
        PdfGraphComparer.Compare(
            original,
            stamped,
            result.Diagnostics.Contains(PdfDiagnosticCode.WriteCatalogVersionDropped),
            CorpusRoundTripTests.RewritesMetadata(result),
            marked).Should().BeNull($"{entry.Name} marked holds everything it held");
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Extraction_finds_the_page_and_the_stamp_and_nothing_else(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Extraction_finds_the_page_and_the_stamp_and_nothing_else)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var marked = Stamp(original, entry).ToHashSet();
        var output = new MemoryStream();
        _ = original.Save(output, new PdfSaveOptions { AllowInvalidatingSignatures = true });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

        for (var i = 0; i < original.Pages.Count; i++)
        {
            var before = original.Pages[(PdfPageIndex)i];

            if (before.Id is not { } id || !marked.Contains(id))
            {
                continue;
            }

            var page = StampedPage.Of(stamped, i);
            var shown = ShownText.Of(page.Suffix[page.Suffix.IndexOf("/Artifact", StringComparison.Ordinal)..], page.Resources);
            shown.Select(line => line.Text).Should().Equal([Said], $"page {i} of {entry.Name} says what the mark does after its content");
            page.Prefix.Replace("q\n", "", StringComparison.Ordinal).Should().BeEmpty();

            var center = shown[0];
            ((center.X + center.End) / 2).Should().BeApproximately((before.CropBox.Left + before.CropBox.Right) / 2, 0.01);
            center.Y.Should().BeInRange(before.CropBox.Bottom, before.CropBox.Top);
        }
    }

    [Theory]
    [InlineData("documents/invoice/chromium-invoice-fr.pdf", "")]
    [InlineData("documents/report/chromium-report-fr.pdf", "")]
    [InlineData("vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf", "stamp.content-balanced")]
    [InlineData("vendor/pdf-association/handwritten-inline-image-abbreviations.pdf", "stamp.content-balanced")]
    [InlineData("vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf", "stamp.content-unverified")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", "stamp.content-unverified")]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", "stamp.content-unverified stamp.content-closed")]
    [InlineData("vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf", "")]
    public void A_stamp_survives_whatever_the_page_leaves_behind(string file, string code)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        _ = Stamp(document, entry);
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { AllowInvalidatingSignatures = true });
        string.Join(' ', result.Report.Entries.Select(reported => reported.Code.Value).Distinct()).Should().Be(code);
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());

        for (var i = 0; i < stamped.Pages.Count; i++)
        {
            // Read as a viewer does, from the first operator to the last: the mark is drawn at the depth the page starts with.
            var diagnostics = new PdfDiagnostics();
            var page = StampedPage.Of(stamped, i);
            var contents = stamped.Pages[(PdfPageIndex)i].Dictionary.Get(PdfName.Contents)!;
            var whole = Content.PdfContentBalance.Of(Content.PdfContentSequence.Join(contents, stamped.Reader.Guard, stamped.Reader, diagnostics), diagnostics);
            whole.Should().Be(default(Content.PdfContentBalance) with { UnansweredMarkEnds = whole.UnansweredMarkEnds }, $"page {i} of {entry.Name} leaves nothing open");
            page.Suffix.Should().Contain("/Artifact");
        }
    }

    [Theory]
    [MemberData(nameof(EncryptedDocuments))]
    public void Encrypted_documents_are_refused_until_m16(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Encrypted_documents_are_refused_until_m16)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        FluentActions.Invoking(() => Stamper.Stamp(document, Mark)).Should().Throw<PdfEncryptedException>();
    }

    /// <summary>Marks every page of the document that is an object of its own, and gives them.</summary>
    private static List<PdfObjectId> Stamp(PdfDocument document, CorpusDocument entry)
    {
        var own = Enumerable.Range(0, document.Pages.Count).Where(page => document.Pages[(PdfPageIndex)page].Id is { } id && document.GetObject(id) is PdfDictionary).ToArray();

        if (own.Length == document.Pages.Count)
        {
            Stamper.Stamp(document, Mark);
        }
        else
        {
            FluentActions.Invoking(() => Stamper.Stamp(document, Mark)).Should().Throw<InvalidOperationException>().WithMessage("*no page object of its own*");

            if (own.Length == 0)
            {
                return [];
            }

            Stamper.Stamp(document, Mark with { Pages = PdfPageSelection.Create([.. own.Select(page => (PdfPageSelectionItem)page)]) });
            TestContext.Current.SendDiagnosticMessage($"{entry.Name}: {document.Pages.Count - own.Length} pages are no object");
        }

        return [.. own.Select(page => document.Pages[(PdfPageIndex)page].Id!.Value)];
    }
}
