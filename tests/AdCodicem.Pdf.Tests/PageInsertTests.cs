using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// #1038: <see cref="PdfPageCollection.Insert"/> inserts pages of another document in place, as an assembly of two parts
/// written into the document's change set, and the save writes them in either mode.
/// </summary>
public class PageInsertTests
{
    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_inserted_land_at_the_index_with_their_content(PdfSaveMode mode)
    {
        using var document = Document("A", "B");
        using var source = Document("x", "y");

        document.Pages.Insert((PdfPageIndex)1, source);

        Texts(document.Pages).Should().Equal("A", "x", "y", "B");
        using var saved = Reopen(document, mode);
        Texts(saved.Pages).Should().Equal("A", "x", "y", "B");
        saved.Diagnostics.Should().NotContain(diagnostic => diagnostic.Severity >= PdfDiagnosticSeverity.Warning);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_inserted_first_or_last_land_there(PdfSaveMode mode)
    {
        using var document = Document("A", "B");
        using var first = Document("x");
        using var last = Document("z");

        document.Pages.Insert((PdfPageIndex)0, first);
        document.Pages.Insert((PdfPageIndex)3, last);

        using var saved = Reopen(document, mode);
        Texts(saved.Pages).Should().Equal("x", "A", "B", "z");
    }

    [Fact]
    public void A_selection_of_pages_is_inserted_in_its_order()
    {
        using var document = Document("A");
        using var source = Document("x", "y", "z");

        document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)2, (PdfPageIndex)2), new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)0)] });

        Texts(document.Pages).Should().Equal("A", "z", "x");
    }

    [Fact]
    public void What_two_pages_inserted_share_is_written_once()
    {
        using var document = Document("A");
        using var source = Document("x", "y");

        document.Pages.Insert((PdfPageIndex)1, source);

        var fonts = document.Pages.Skip(1).Select(page => ((PdfDictionary)page.Values.Resources!.Resolve()!).GetDictionary(PdfName.Get("Font"))!.GetRaw(PdfName.Get("F1"))).ToList();
        fonts.Should().AllBeOfType<PdfReference>();
        ((PdfReference)fonts[0]!).Id.Should().Be(((PdfReference)fonts[1]!).Id);
    }

    [Fact]
    public void A_save_refuses_once_the_source_is_disposed()
    {
        using var document = Document("A");
        var source = Document("x");
        document.Pages.Insert((PdfPageIndex)1, source);
        source.Dispose();

        var save = () => document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);

        save.Should().Throw<ObjectDisposedException>().WithMessage("*inserted*");
    }

    [Fact]
    public void The_document_itself_is_refused_as_its_source()
    {
        using var document = Document("A");

        var insert = () => document.Pages.Insert((PdfPageIndex)0, document);

        insert.Should().Throw<ArgumentException>().WithParameterName("source");
    }

    [Fact]
    public void The_pages_per_part_label_plan_is_refused()
    {
        var options = () => new PdfPageInsertOptions { PageLabels = PdfPageLabelPlan.PerPart };

        options.Should().Throw<ArgumentException>();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_outline_of_the_pages_goes_under_their_title_after_the_documents(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< >>",
            "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>",
            "<< /Title (Cover) /Parent 5 0 R /Dest [3 0 R /Fit] >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>",
            "<< /Title (Chapter) /Parent 5 0 R /Dest [4 0 R /Fit] >>");

        document.Pages.Insert((PdfPageIndex)0, source, new PdfAssemblyPartOptions { Title = "Annex" });

        using var saved = Reopen(document, mode);
        new AssemblyNavigation(saved).Bookmarks().Should().Equal(
            new NavigationBookmark("Cover", 0, 2),
            new NavigationBookmark("Annex", 0, 0),
            new NavigationBookmark("Chapter", 1, 1));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Each_page_keeps_its_documents_label(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /D /P (A-) >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        Labels(saved).Should().Equal("i", "A-1", "A-2", "ii");
    }

    [Fact]
    public void Pages_of_an_unlabeled_document_are_numbered_where_they_land()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /R >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        Labels(document).Should().Equal("1", "I", "3");
    }

    [Fact]
    public void Continuous_labels_number_every_page_from_one()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { PageLabels = PdfPageLabelPlan.Continuous });

        Labels(document).Should().Equal("1", "2");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_named_destination_that_collides_is_renamed_and_its_link_follows(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (intro) >>",
            "<< /Names [(intro) [3 0 R /Fit]] >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 6 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (intro) >>",
            "<< /Names [(intro) [4 0 R /Fit]] >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.DestinationRenamed).Which.Part.Should().Be(1);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        var navigation = new AssemblyNavigation(saved);
        navigation.Links(0).Should().ContainSingle().Which.Page.Should().Be(0, "the document's link keeps its destination");
        navigation.Links(1).Should().ContainSingle().Which.Page.Should().Be(2, "the page inserted links to the renamed one");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_catalog_dests_the_documents_links_name_stays(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /intro [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest /intro >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)0, source);

        using var saved = Reopen(document, mode);
        new AssemblyNavigation(saved).Links(1).Should().ContainSingle().Which.Page.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_under_a_node_giving_a_crop_box_and_a_rotation_keeps_its_own(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 600 800] /CropBox [10 10 20 20] /Rotate 90 >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        var page = saved.Pages[(PdfPageIndex)1];
        page.Rotate.Should().Be(PdfPageRotation.None);
        page.CropBox.Should().Be(new PdfRectangle(0, 0, 200, 200));
        saved.Pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_kid_the_source_lacks_is_written_blank_and_reported_where_it_lands(PdfSaveMode mode)
    {
        using var document = Document("A", "B");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.BlankPageWritten).Which;
        entry.PageIndex.Should().Be((PdfPageIndex)2);
        entry.Part.Should().Be(1);
        entry.Message.Should().Contain("page 2 was written blank");
    }

    [Fact]
    public void A_reference_to_a_page_not_inserted_is_written_as_nothing_and_reported()
    {
        using var document = Document("A");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /P 4 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)0)] });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PageReferenceDropped).Which.Part.Should().Be(1);
        var annotation = (PdfDictionary)((PdfArray)document.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Annots)!.Resolve()!)[0].Resolve()!;
        annotation.ContainsKey(PdfName.Get("P")).Should().BeFalse();
    }

    [Fact]
    public void A_source_in_object_streams_is_copied()
    {
        using var document = Document("A");
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        builder.Stream(4, string.Empty, "BT (z) Tj ET");
        using var source = new PdfReader().Open(builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [1, 2, 3]), cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Texts(saved.Pages).Should().Equal("A", "z");
    }

    [Fact]
    public void A_tagged_source_is_refused_and_leaves_the_document_as_it_was()
    {
        using var document = Document("A");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot >>");
        var version = document.ChangeVersion;

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<NotSupportedException>().WithMessage("*tagged*");
        document.ChangeVersion.Should().Be(version);
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_source_whose_form_has_fields_is_refused()
    {
        using var document = Document("A");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [0 0 10 10] /P 3 0 R >>");

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<NotSupportedException>().WithMessage("*form*");
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void The_documents_form_and_structure_stay_and_the_untagged_pages_are_reported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Lang (fr) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /Type /StructTreeRoot >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Lang (en) /AcroForm << /Fields [] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Select(entry => entry.Code).Should().Contain([PdfOperationCode.UntaggedPart, PdfOperationCode.CatalogEntryDropped]);
        var catalog = document.Catalog!;
        catalog.GetRaw(PdfName.Get("AcroForm")).Should().BeOfType<PdfDictionary>().Which.GetArray(PdfName.Get("Fields"))!.Count.Should().Be(1);
        ((PdfReference)catalog.GetRaw(PdfName.StructTreeRoot)!).Id.Number.Should().Be(5);
        catalog.GetText(PdfName.Lang).Should().Be("fr");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_signed_documents_signature_survives_an_incremental_save(PdfSaveMode mode)
    {
        var token = TestContext.Current.CancellationToken;
        var original = Corpus.Read("documents/signed/pyhanko-contract-fr-signed.pdf");
        using var document = new PdfReader().Open(original, cancellationToken: token);
        using var source = Document("x");
        var pages = document.Pages.Count;

        document.Pages.Insert((PdfPageIndex)pages, source);

        using var output = new MemoryStream();

        if (mode == PdfSaveMode.FullRewrite)
        {
            var refused = () => document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: token);
            refused.Should().Throw<PdfSignatureInvalidationException>("a full rewrite breaks the signature unless the caller allows it");
            return;
        }

        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: token);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UntaggedPart);
        output.ToArray().AsSpan(0, original.Length).SequenceEqual(original).Should().BeTrue("an update appends");
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: token);
        saved.Pages.Count.Should().Be(pages + 1);
        Texts([saved.Pages[(PdfPageIndex)pages]]).Should().Equal("x");
        saved.GetSignatures(cancellationToken: token).Should().ContainSingle();
    }

    [Fact]
    public void Signed_pages_are_carried_unsigned_and_reported()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = Document("A");
        using var source = new PdfReader().Open(Corpus.Read("documents/signed/pyhanko-contract-fr-signed.pdf"), cancellationToken: token);
        var refused = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { SignedParts = PdfSignedPartPolicy.Refuse });

        refused.Should().Throw<PdfSignatureInvalidationException>();
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void An_encrypted_source_is_refused()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = Document("A");
        using var source = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.Read("documents/secured/qpdf-invoice-aes256.pdf"), cancellationToken: token);

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);
        var into = () => source.Pages.Insert((PdfPageIndex)0, document);

        insert.Should().Throw<PdfEncryptedException>();
        into.Should().Throw<PdfEncryptedException>();
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_later_version_the_pages_need_raises_the_documents()
    {
        using var document = Document("A");
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var source = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, version: "2.0"), cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        result.Version.Should().Be(PdfVersion.Pdf20);
    }

    [Fact]
    public void The_same_insertion_writes_the_same_bytes()
    {
        static byte[] Run()
        {
            using var document = Document("A", "B");
            using var source = Document("x", "y");
            document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Title = "x" });
            using var output = new MemoryStream();
            _ = document.Save(output, cancellationToken: TestContext.Current.CancellationToken);
            return output.ToArray();
        }

        Run().Should().Equal(Run());
    }

    [Fact]
    public void An_edit_before_the_insertion_stays()
    {
        using var document = Document("A", "B");
        using var source = Document("x");
        document.Pages.Rotate((PdfPageIndex)1, PdfPageRotation.Clockwise90);

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Texts(saved.Pages).Should().Equal("A", "x", "B");
        saved.Pages[(PdfPageIndex)2].Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Fact]
    public void A_save_to_the_sources_file_is_refused()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var path = Path.Combine(directory.FullName, "source.pdf");
            using (var built = Document("x"))
            {
                _ = built.Save(path, cancellationToken: token);
            }

            using var document = Document("A");
            using var source = new PdfReader().Open(path, cancellationToken: token);
            document.Pages.Insert((PdfPageIndex)1, source);

            var save = () => document.Save(path, cancellationToken: token);

            save.Should().Throw<ArgumentException>().WithMessage("*inserted*");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Opens a file of <paramref name="bodies"/>, numbered from 1, the first the catalog.</summary>
    internal static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static string[] Labels(PdfDocument document) =>
        [.. Enumerable.Range(0, document.Pages.Count).Select(index => document.Pages.Labels.GetLabel((PdfPageIndex)index))];

    /// <summary>Opens a document of one page per text, each page's content drawing its text in font F1.</summary>
    internal static PdfDocument Document(params string[] texts)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var i = 0; i < texts.Length; i++)
        {
            kids.Append(4 + (2 * i)).Append(" 0 R ");
        }

        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {texts.Length} /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var i = 0; i < texts.Length; i++)
        {
            var page = 4 + (2 * i);
            builder.WithObject(page, $"<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 3 0 R >> >> /Contents {page + 1} 0 R >>");
            builder.Stream(page + 1, string.Empty, $"BT /F1 12 Tf ({texts[i]}) Tj ET");
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>Gives the text each page draws, read from its content stream.</summary>
    internal static string[] Texts(IEnumerable<PdfPage> pages) =>
    [
        .. pages.Select(page =>
        {
            var contents = (PdfStream)page.Dictionary.GetRaw(PdfName.Contents)!.Resolve()!;
            var text = Encoding.Latin1.GetString(contents.Data.GetBytes().Span);
            var start = text.IndexOf('(', StringComparison.Ordinal) + 1;
            return text[start..text.IndexOf(')', start)];
        }),
    ];

    internal static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }
}
