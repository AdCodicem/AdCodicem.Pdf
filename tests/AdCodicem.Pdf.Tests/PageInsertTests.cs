using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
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
    public void A_catalog_dests_stays_as_it_is_and_takes_its_names_from_the_pages_inserted(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /intro [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest /intro >>");
        using var plain = Document("x");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (intro) >>",
            "<< /Names [(intro) [3 0 R /Fit]] >>");

        document.Pages.Insert((PdfPageIndex)1, plain);
        document.Pages.Insert((PdfPageIndex)2, plain);
        document.Pages.Insert((PdfPageIndex)3, source);

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.DestinationRenamed).Which.Part.Should().Be(1);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Catalog!.GetDictionary(PdfName.Dests)!.Count.Should().Be(1);
        var tree = saved.Catalog.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Names)!;
        tree.Count.Should().Be(2, "the tree holds the inserted page's destination alone, renamed, never the document's /Dests again");
        var navigation = new AssemblyNavigation(saved);
        navigation.Links(0).Should().ContainSingle().Which.Page.Should().Be(0);
        navigation.Links(3).Should().ContainSingle().Which.Page.Should().Be(3);
    }

    [Fact]
    public void Insertion_after_insertion_holds_what_the_document_reaches_alone()
    {
        using var document = Document("A");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R /Names << /Dests 7 0 R >> /PageLabels << /Nums [0 << /S /r >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 6 0 R /Count 2 >>",
            "<< /Title (One) /Parent 4 0 R /Next 6 0 R /Dest [3 0 R /Fit] >>",
            "<< /Title (Two) /Parent 4 0 R /Prev 5 0 R /Dest (here) >>",
            "<< /Names [(here) [3 0 R /Fit] (there) [3 0 R /FitH 10]] >>");
        var counts = new int[9];

        for (var i = 1; i <= 8; i++)
        {
            document.Pages.Insert((PdfPageIndex)i, source, new PdfAssemblyPartOptions { Title = $"Exhibit {i}" });
            counts[i] = document.Changes!.Count;
        }

        (counts[8] - counts[7]).Should().Be(counts[2] - counts[1], "each insertion adds what its page brings, whatever came before");
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Pages.Count.Should().Be(9);
        new AssemblyNavigation(saved).Bookmarks().Select(bookmark => bookmark.Title).Should().HaveCount(24);
        saved.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.Should().NotBeNull();
    }

    [Fact]
    public void A_save_refuses_once_the_source_of_a_source_is_disposed()
    {
        using var document = Document("A");
        using var middle = Document("B");
        var source = Document("x");
        middle.Pages.Insert((PdfPageIndex)1, source);
        document.Pages.Insert((PdfPageIndex)1, middle);

        source.Dispose();

        var save = () => document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        save.Should().Throw<ObjectDisposedException>().WithMessage("*inserted*");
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
    public void The_documents_form_and_structure_stay_and_the_untagged_pages_are_reported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Lang (fr) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /Type /StructTreeRoot >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Lang (en) /AcroForm << /Fields [] >> /MarkInfo << /Marked false >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Changes!.TryGet(5, out _).Should().BeFalse("the document's structure root is not written again");
        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Select(entry => entry.Code).Should().Contain([PdfOperationCode.UntaggedPart, PdfOperationCode.CatalogEntryDropped]);
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.CatalogEntryDropped).Select(entry => entry.Message)
            .Should().ContainSingle().Which.Should().Contain("/Lang", "an untagged part's /MarkInfo is not reported in a tagged document, as an assembly reports none");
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
    public void A_signed_source_is_refused_when_signed_parts_are()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = Document("A");
        using var source = new PdfReader().Open(Corpus.Read("documents/signed/pyhanko-contract-fr-signed.pdf"), cancellationToken: token);
        var refused = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { SignedParts = PdfSignedPartPolicy.Refuse });

        refused.Should().Throw<PdfSignatureInvalidationException>().WithMessage("The pages to insert are signed*");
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
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised)
            .Which.Message.Should().Be("The version written was raised from 1.7 to 2.0: in the document the pages inserted come from, the version the document declares, 2.0, needs it.");
    }

    [Fact]
    public void Pages_inserted_into_a_PDF_2_0_document_leave_its_information_to_its_save()
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(4, "<< /Title (Rapport) >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, trailerEntries: "/Info 4 0 R", version: "2.0"), cancellationToken: TestContext.Current.CancellationToken);
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse("the insertion writes no packet: the save settles the two forms");
        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp)
            .Which.Message.Should().Be("PDF 2.0 deprecates /Title in /Info: it was carried into the XMP metadata, and removed from /Info.");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_portfolio_keeps_its_members(PdfSaveMode mode)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Collection << /Type /Collection >> /Names << /EmbeddedFiles << /Names [(member) 4 0 R] >> >> >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(4, "<< /Type /Filespec /F (member.pdf) /UF (member.pdf) /EF << /F 5 0 R >> >>");
        builder.Stream(5, "/Type /EmbeddedFile", "member");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        saved.Pages.Count.Should().Be(2);
        saved.Catalog!.ContainsKey(PdfName.Get("Collection")).Should().BeTrue();
        saved.Attachments.Select(file => file.Key).Should().Equal("member");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Keys_into_a_parent_tree_the_pages_kept_are_left_out_of_a_tagged_document(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /ParentTree << /Nums [0 []] >> /ParentTreeNextKey 1 >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /StructParent 1 >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetInteger(PdfName.Get("StructParents")).Should().Be(0);
        var page = saved.Pages[(PdfPageIndex)1].Dictionary;
        page.ContainsKey(PdfName.Get("StructParents")).Should().BeFalse();
        var annotation = (PdfDictionary)((PdfArray)page.GetRaw(PdfName.Annots)!.Resolve()!)[0].Resolve()!;
        annotation.ContainsKey(PdfName.Get("StructParent")).Should().BeFalse();
    }

    [Fact]
    public void The_documents_scripts_stay_unreported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /JavaScript << /Names [(own) << /S /JavaScript /JS (app.alert(1)) >>] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ActiveContentCarried);
        var names = document.Catalog!.GetDictionary(PdfName.Get("Names"))!;
        names.GetDictionary(PdfName.Get("JavaScript")).Should().NotBeNull();
    }

    [Fact]
    public void A_link_left_out_is_reported_on_the_page_it_lands_on()
    {
        using var document = Document("A", "B");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest [4 0 R /Fit] >>");

        document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)0)] });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkRemoved).Which;
        entry.PageIndex.Should().Be((PdfPageIndex)1);
        entry.Part.Should().Be(1);
        entry.Message.Should().Contain("on page 1 ");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_signed_widget_no_form_holds_attaches_its_documents_original_to_its_first_page(PdfSaveMode mode)
    {
        using var document = Document("A");
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [0 0 10 10] /P 3 0 R /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>")
            .BuildClassic(rootNumber: 1);
        using var source = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { SignedParts = PdfSignedPartPolicy.AttachOriginal });

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.Part.Should().Be(1);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Pages.Count.Should().Be(2);
        saved.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Annots).Should().NotBeNull("the widget stays, its value left out");
        saved.Attachments.Select(file => file.FileName).Should().Equal("part-1.pdf", "part-1.pdf");
        var original = saved.Attachments.Should().ContainSingle(file => file.Page != null, "the tree and the page name the same file").Which;
        original.Page.Should().Be((PdfPageIndex)1);
        original.Description.Should().Be("The original file of the pages inserted, whose signatures cover its bytes.");
        using var data = original.OpenRead();
        using var copy = new MemoryStream();
        data.CopyTo(copy);
        copy.ToArray().Should().Equal(bytes);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_inserted_into_a_document_with_none_become_its_pages(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 >>");
        using var source = Document("x", "y");

        document.Pages.Insert((PdfPageIndex)0, source);

        using var saved = Reopen(document, mode);
        Texts(saved.Pages).Should().Equal("x", "y");
    }

    [Fact]
    public void A_catalog_edited_before_the_insertion_keeps_its_edit()
    {
        using var document = Document("A");
        using var source = Document("x");
        var root = (PdfReference)document.Trailer.GetRaw(PdfName.Root)!;
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Lang, PdfString.FromText("fr"));
        document.SetObject(root.Id, catalog);

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Texts(saved.Pages).Should().Equal("A", "x");
        saved.Catalog.GetText(PdfName.Lang).Should().Be("fr");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_edit_made_while_the_insertion_reads_refuses_it_but_before_it_lists_the_pages(bool settled)
    {
        var token = TestContext.Current.CancellationToken;
        using var document = Document("A");
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        builder.Stream(4, string.Empty, "BT (z) Tj ET");
        using var file = new CallbackSource(builder.BuildClassic(rootNumber: 1));
        using var source = new PdfReader().Open(file, ownsSource: false, cancellationToken: token);
        _ = source.Pages.Count;

        // An index not settled yet is before anything else, the pages the insertion goes into not listed.
        if (settled)
        {
            source.Reader.SettleIndex();
        }

        file.OnNextRead = () => document.SetObject(new PdfObjectId(3), PdfString.FromText("edited"));

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        if (settled)
        {
            insert.Should().Throw<InvalidOperationException>().WithMessage("*callback*");
        }
        else
        {
            insert.Should().NotThrow();
        }

        file.OnNextRead.Should().BeNull("the insertion read the source");
        document.Pages.Count.Should().Be(settled ? 1 : 2);
        document.GetObject(3).Should().BeOfType<PdfString>();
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

    [Fact]
    public void The_insert_options_refuse_a_policy_they_do_not_name()
    {
        FluentActions.Invoking(() => new PdfPageInsertOptions { CertifiedParts = (PdfCertifiedPartPolicy)99 })
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfPageInsertOptions.CertifiedParts));
        FluentActions.Invoking(() => new PdfPageInsertOptions { SignedParts = (PdfSignedPartPolicy)99 })
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfPageInsertOptions.SignedParts));
        FluentActions.Invoking(() => new PdfPageInsertOptions { FieldCollisions = (PdfFieldCollisionPolicy)99 })
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfPageInsertOptions.FieldCollisions));
    }

    [Fact]
    public void A_document_whose_trailer_holds_its_catalog_is_refused()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "null")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(
            builder.BuildClassic(rootNumber: 1, trailerEntries: "/Root << /Type /Catalog /Pages 2 0 R >>"),
            cancellationToken: TestContext.Current.CancellationToken);
        using var source = Document("x");

        FluentActions.Invoking(() => document.Pages.Insert((PdfPageIndex)1, source)).Should().Throw<InvalidOperationException>();
        document.Pages.Count.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_documents_articles_stay_on_its_pages(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Threads [4 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /B [5 0 R] >>",
            "<< /Type /Thread /F 5 0 R >>",
            "<< /Type /Bead /T 4 0 R /N 5 0 R /V 5 0 R /P 3 0 R /R [0 0 10 10] >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)0, source);

        using var saved = Reopen(document, mode);
        var threads = saved.Catalog!.GetArray(PdfName.Get("Threads"))!;
        threads.Count.Should().Be(1);
        var bead = (PdfDictionary)((PdfDictionary)threads.Resolved(0)).GetRaw(PdfName.Get("F"))!.Resolve()!;
        ((PdfReference)bead.GetRaw(PdfName.Get("P"))!).Id.Should().Be(saved.Pages[(PdfPageIndex)1].Id);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_name_tree_no_merge_writes_stays_in_the_document(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Templates 4 0 R /Custom 6 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Names [(t) 5 0 R] >>",
            "<< /Kind (template) >>",
            "<< /Names [(c) 5 0 R] >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        var names = saved.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("Templates"))!.GetArray(PdfName.Names)!;
        names[0].Should().BeOfType<PdfString>().Which.ToText().Should().Be("t");
        ((PdfDictionary)names.Resolved(1)).GetText(PdfName.Get("Kind")).Should().Be("template");
        var custom = saved.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("Custom"))!.GetArray(PdfName.Names)!;
        custom[0].Should().BeOfType<PdfString>().Which.ToText().Should().Be("c");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_outline_item_naming_a_catalog_dests_entry_keeps_its_name(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /intro [3 0 R /Fit] >> /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>",
            "<< /Title (Intro) /Parent 4 0 R /Dest /intro >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)0, source);

        using var saved = Reopen(document, mode);
        new AssemblyNavigation(saved).Bookmarks().Should().Equal(new NavigationBookmark("Intro", 0, 1));
        var outline = saved.Catalog!.GetDictionary(PdfName.Get("Outlines"))!;
        outline.GetDictionary(PdfName.Get("First"))!.GetRaw(PdfName.Get("Dest")).Should().Be(PdfName.Get("intro"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_name_of_the_documents_tree_going_nowhere_is_given_to_none_of_the_pages(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(gone) [9 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (gone) >>",
            "<< /Names [(gone) [3 0 R /Fit]] >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved).Which.Part.Should().Be(0);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.DestinationRenamed).Which.Part.Should().Be(1);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        new AssemblyNavigation(saved).Links(1).Should().ContainSingle().Which.Page.Should().Be(1);
        var tree = saved.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Names)!;
        tree.Count.Should().Be(2);
        tree[0].Should().BeOfType<PdfString>().Which.ToText().Should().NotBe("gone");
    }

    [Fact]
    public void The_documents_info_set_before_the_insertion_stays()
    {
        using var document = Document("A");
        using var source = Document("x");
        var info = new PdfDictionary(1);
        info.Set(PdfName.Get("Title"), PdfString.FromText("Case file"));
        document.SetInfo(info);

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Info.GetText(PdfName.Get("Title")).Should().Be("Case file");
        Texts(saved.Pages).Should().Equal("A", "x");
    }

    [Fact]
    public void The_documents_info_removed_before_the_insertion_stays_removed()
    {
        using var document = Document("A");
        using var source = Document("x");
        var info = new PdfDictionary(1);
        info.Set(PdfName.Get("Title"), PdfString.FromText("Case file"));
        document.SetInfo(info);
        using var titled = Reopen(document, PdfSaveMode.FullRewrite);
        titled.RemoveInfo();

        titled.Pages.Insert((PdfPageIndex)1, source);

        titled.Info.Should().BeNull();
        using var saved = Reopen(titled, PdfSaveMode.FullRewrite);
        saved.Info.Should().BeNull();
        Texts(saved.Pages).Should().Equal("A", "x");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_file_attached_after_the_insertion_is_written_with_the_pages(PdfSaveMode mode)
    {
        using var document = Document("A");
        using var source = Document("x");
        document.Pages.Insert((PdfPageIndex)1, source);

        _ = document.Attachments.Add(new PdfAttachmentSpec("after.txt", () => new MemoryStream(Encoding.UTF8.GetBytes("after"))));

        using var saved = Reopen(document, mode);
        saved.Attachments.Select(file => file.FileName).Should().Equal("after.txt");
        Texts(saved.Pages).Should().Equal("A", "x");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_value_of_the_callers_that_holds_itself_ends_the_insertion(bool dictionary)
    {
        using var document = Document("A");
        using var source = Document("x");
        PdfObject looped;

        if (dictionary)
        {
            var holder = new PdfDictionary(2);
            holder.Set(PdfName.Get("A"), holder);
            holder.Set(PdfName.Get("B"), holder);
            looped = holder;
        }
        else
        {
            var holder = new PdfArray();
            holder.Add(holder);
            holder.Add(holder);
            looped = holder;
        }

        var added = document.AddObject(looped);

        var insertion = Task.Run(() => document.Pages.Insert((PdfPageIndex)1, source), TestContext.Current.CancellationToken);

        var first = await Task.WhenAny(insertion, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        first.Should().BeSameAs(insertion, "each container is walked once");
        await insertion;
        document.Pages.Count.Should().Be(2);
        document.GetObject(added.Id).Should().BeSameAs(looped);
    }

    [Fact]
    public void The_version_the_pages_need_is_the_highest_and_its_first_cause()
    {
        var token = TestContext.Current.CancellationToken;
        static TestPdfBuilder Plain(string catalog) => new TestPdfBuilder()
            .WithObject(1, catalog)
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(Plain("<< /Type /Catalog /Pages 2 0 R >>").BuildClassic(rootNumber: 1, version: "1.1"), cancellationToken: token);
        using var declared = new PdfReader().Open(Plain("<< /Type /Catalog /Pages 2 0 R >>").BuildClassic(rootNumber: 1, version: "1.2"), cancellationToken: token);
        using var named = new PdfReader().Open(Plain("<< /Type /Catalog /Pages 2 0 R /Dests << /here [3 0 R /Fit] >> >>").BuildClassic(rootNumber: 1, version: "1.0"), cancellationToken: token);
        using var older = new PdfReader().Open(Plain("<< /Type /Catalog /Pages 2 0 R >>").BuildClassic(rootNumber: 1, version: "1.0"), cancellationToken: token);

        document.Pages.Insert((PdfPageIndex)1, declared);
        document.Pages.Insert((PdfPageIndex)2, named);
        document.Pages.Insert((PdfPageIndex)3, older);

        var result = document.Save(new MemoryStream(), cancellationToken: token);
        result.Version.Should().Be(PdfVersion.Pdf12);
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised)
            .Which.Message.Should().Be("The version written was raised from 1.1 to 1.2: in the document the pages inserted come from, the version the document declares, 1.2, needs it.");
    }

    [Fact]
    public void The_page_label_plan_refuses_none()
    {
        var set = () => new PdfPageInsertOptions { PageLabels = null! };

        set.Should().Throw<ArgumentNullException>().WithParameterName(nameof(PdfPageInsertOptions.PageLabels));
    }

    [Fact]
    public void A_disposed_source_is_refused()
    {
        using var document = Document("A");
        var source = Document("x");
        source.Dispose();

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<ObjectDisposedException>();
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void Objects_of_the_source_that_name_each_other_end_the_insertion()
    {
        using var document = Document("A");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Ring 4 0 R >>",
            "<< /Next 5 0 R >>",
            "<< /Next 4 0 R /Again 4 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        var ring = saved.Pages[(PdfPageIndex)1].Dictionary.GetDictionary(PdfName.Get("Ring"))!;
        ring.GetDictionary(PdfName.Get("Next"))!.GetDictionary(PdfName.Get("Next")).Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Objects_of_the_source_whose_values_are_references_end_the_insertion(bool pair)
    {
        // An object whose value is a reference, which only an invalid file writes (ISO 32000-1, 7.3.10), is copied as it is:
        // what the change set holds then names itself, or its pair.
        using var document = Document("A");
        string[] bodies = pair
            ? ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>", "<< /Type /Page /Parent 2 0 R /Ring 4 0 R >>", "5 0 R", "4 0 R"]
            : ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>", "<< /Type /Page /Parent 2 0 R /Ring 4 0 R >>", "4 0 R"];
        using var source = Open(bodies);

        var insertion = Task.Run(() => document.Pages.Insert((PdfPageIndex)1, source), TestContext.Current.CancellationToken);

        var first = await Task.WhenAny(insertion, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        first.Should().BeSameAs(insertion, "each object an insertion added is followed once");
        await insertion;
        document.Pages.Count.Should().Be(2);
        document.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Get("Ring")).Should().BeOfType<PdfReference>();
    }

    [Fact]
    public void A_source_inserted_from_again_is_held_once()
    {
        using var document = Document("A");
        using var middle = Document("B");
        using var source = Document("x");
        middle.Pages.Insert((PdfPageIndex)1, source);

        document.Pages.Insert((PdfPageIndex)1, middle);
        document.Pages.Insert((PdfPageIndex)3, middle);

        document.Changes!.Sources().Should().Equal(middle, source);
        Texts(document.Pages).Should().Equal("A", "B", "x", "B", "x");
    }

    [Fact]
    public void A_source_whose_pages_the_insertions_walk_lists_again_and_cuts_is_refused()
    {
        // The source lists one page, read whole, when the insertion takes its count. The document's file, read next, edits the
        // source's tree to list eight pages lying in turn in two object streams of 17 MB, which the walk of one pass the
        // insertion begins lists again, and cuts: a page read as null could have held a signature, and nothing is inserted.
        var token = TestContext.Current.CancellationToken;
        var limits = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var source = new PdfReader(limits).Open(
            HostileInputTests.AlternatingPages(8, 17 * 1024 * 1024, "<< /Type /Page /Parent 2 0 R >>"), cancellationToken: token);
        var eight = (PdfDictionary)source.GetObject(2);
        var one = new PdfDictionary(eight.Count);

        foreach (var (key, value) in eight)
        {
            one.Set(key, value);
        }

        one.Set(PdfName.Kids, new PdfArray { new PdfReference(new PdfObjectId(20)) });
        one.Set(PdfName.Count, PdfInteger.Create(1));
        source.SetObject(new PdfObjectId(2), one);
        source.Pages.Count.Should().Be(1);
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var file = new CallbackSource(builder.BuildClassic(rootNumber: 1));
        using var document = new PdfReader().Open(file, ownsSource: false, cancellationToken: token);
        file.OnNextRead = () => source.SetObject(new PdfObjectId(2), eight);

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        file.OnNextRead.Should().BeNull("the document's file was read after the source's count was taken");
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_signature_value_the_documents_own_values_hold_stays()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /JavaScript << /Names [(own) << /S /JavaScript /JS (x) /FT /Sig /V (kept) >>] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        var tree = document.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("JavaScript"))!.GetArray(PdfName.Names)!;
        ((PdfDictionary)tree[1].Resolve()!).GetText(PdfName.Get("V")).Should().Be("kept");
    }

    [Theory]
    [InlineData(int.MaxValue, true)]
    [InlineData(int.MaxValue + 1L, false)]
    public void The_original_of_a_signed_source_is_carried_up_to_two_gigabytes(long length, bool carried)
    {
        using var document = Document("A");
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [0 0 10 10] /P 3 0 R /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>")
            .BuildClassic(rootNumber: 1);
        using var file = new SparseSource(bytes, length);
        using var source = new PdfReader().Open(file, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { SignedParts = PdfSignedPartPolicy.AttachOriginal });

        if (carried)
        {
            insert();
            document.Pages.Count.Should().Be(2);
        }
        else
        {
            insert.Should().Throw<PdfWriteException>().WithMessage("*2147483647 bytes*");
            document.Pages.Count.Should().Be(1);
        }
    }

    [Fact]
    public void Forgetting_what_no_insertion_added_changes_nothing()
    {
        using var document = Document("A");
        document.ForgetUnreached();
        document.ChangeVersion.Should().Be(0);

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        var held = document.Changes!.Changes();
        document.ForgetUnreached();

        document.Changes!.Changes().Should().Equal(held);
    }

    [Fact]
    public void A_catalog_dests_entry_going_nowhere_stays_unreported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /Gone [9 0 R /Fit] /Here [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved);
        document.Catalog!.GetDictionary(PdfName.Dests)!.ContainsKey(PdfName.Get("Gone")).Should().BeTrue();
    }

    [Fact]
    public void A_blank_page_under_a_node_giving_a_crop_box_and_a_rotation_keeps_its_own()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 600 800] /CropBox [10 10 20 20] /Rotate 90 >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        var blank = saved.Pages[(PdfPageIndex)2];
        blank.Rotate.Should().Be(PdfPageRotation.None);
        blank.CropBox.Should().Be(new PdfRectangle(0, 0, 612, 792));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_action_the_documents_outline_names_stays_where_it_is(PdfSaveMode mode)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>",
            "<< /Title (Site) /Parent 4 0 R /A << /S /URI /URI (https://example.com) /Next 6 0 R >> >>",
            "<< /S /URI /URI (https://example.org) >>");
        using var source = Document("x");

        document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Title = "Annex" });

        using var saved = Reopen(document, mode);
        var outlines = saved.Catalog!.GetDictionary(PdfName.Get("Outlines"))!;
        var first = (PdfDictionary)outlines.GetRaw(PdfName.Get("First"))!.Resolve()!;
        first.GetText(PdfName.Get("Title")).Should().Be("Site");
        var action = (PdfDictionary)first.GetRaw(PdfName.Get("A"))!.Resolve()!;
        action.GetText(PdfName.Get("URI")).Should().Be("https://example.com");
        ((PdfDictionary)action.GetRaw(PdfName.Get("Next"))!.Resolve()!).GetText(PdfName.Get("URI")).Should().Be("https://example.org");
    }

    [Fact]
    public void An_object_added_before_the_insertion_keeps_its_number_and_the_next_follows_the_pages()
    {
        using var document = Document("A");
        var added = document.AddObject(PdfInteger.Create(7));
        using var source = Document("x", "y");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.GetObject(added.Id).Should().Be(PdfInteger.Create(7));
        var inserted = document.Pages.Skip(1).Select(page => page.Id!.Value.Number).ToArray();
        inserted.Should().OnlyContain(number => number > added.Id.Number);
        document.AddObject(PdfNull.Instance).Id.Number.Should().BeGreaterThan(inserted.Max());
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Files_attached_before_the_insertion_are_written_with_the_pages(PdfSaveMode mode)
    {
        using var document = Document("A");
        using var source = Document("x");
        _ = document.Attachments.Add(Attached("own.txt", "own"));
        _ = source.Attachments.Add(Attached("whole.txt", "whole file"));
        _ = source.Attachments.Add((PdfPageIndex)0, Attached("page.txt", "on the page"));

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, mode);
        saved.Attachments.Select(file => (file.FileName, Read(file))).Should().BeEquivalentTo(
            [("own.txt", "own"), ("whole.txt", "whole file"), ("page.txt", "on the page")]);
        saved.Attachments.Single(file => file.FileName == "page.txt").Page.Should().Be((PdfPageIndex)1);

        static PdfAttachmentSpec Attached(string name, string text) => new(name, () => new MemoryStream(Encoding.UTF8.GetBytes(text)));

        static string Read(PdfAttachment file)
        {
            using var stream = file.OpenRead();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }

    [Fact]
    public void The_page_tree_a_copy_writes_lists_its_pages_in_their_order()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var tree = BalancedPageTree.Reserve(writer, 40);

        tree.Position(33).Should().Be(33);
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

    /// <summary>
    /// A file of <c>length</c> bytes that holds a small one: its body at the start, its <c>startxref</c> at the end, white
    /// space between, which nothing reads into memory.
    /// </summary>
    private sealed class SparseSource : PdfFileSource
    {
        private readonly byte[] _body;
        private readonly byte[] _tail;

        public SparseSource(byte[] file, long length)
        {
            var text = Encoding.Latin1.GetString(file);
            var at = text.LastIndexOf("startxref", StringComparison.Ordinal);
            _body = file[..at];
            _tail = file[at..];
            Length = length;
        }

        public override long Length { get; }

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - offset));

            for (var i = 0; i < count; i++)
            {
                var at = offset + i;
                var fromEnd = Length - at;
                buffer[i] = at < _body.Length ? _body[at] : fromEnd <= _tail.Length ? _tail[_tail.Length - fromEnd] : (byte)' ';
            }

            return count;
        }
    }

    internal static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }
}
