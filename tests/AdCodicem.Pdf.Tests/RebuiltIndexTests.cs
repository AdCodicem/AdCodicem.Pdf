using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a damaged file's document gives once its index is rebuilt, which a read may set off after its pages, its labels or its
/// outline were read: what the file holds, never what the index lacked (#1232).
/// </summary>
public class RebuiltIndexTests
{
    /// <summary>An object nothing refers to.</summary>
    private const int Unread = 14;

    /// <summary>What an XMP packet says of a claim of PDF/A-1b.</summary>
    private const string Claim =
        "<?xpacket begin='' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
        "<rdf:Description rdf:about='' xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='1' pdfaid:conformance='B'/></rdf:RDF></x:xmpmeta><?xpacket end='w'?>";

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(15, false)]
    [InlineData(15, true)]
    public void Pages_only_a_rebuilt_index_finds_are_assembled_and_not_written_blank(int hidden, bool listed)
    {
        using var document = Open(Damaged(hidden));

        if (listed)
        {
            document.Pages[(PdfPageIndex)1].IsStandIn.Should().BeTrue("the index lists no object for it yet");
        }

        using var output = new MemoryStream();
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(document)], cancellationToken: Token);
        var report = assembler.Write(plan, output, cancellationToken: Token);

        using var written = Open(output.ToArray());
        Widths(written).Should().Equal(801, 802, 803);
        report.Contains(PdfOperationCode.BlankPageWritten).Should().BeFalse();
        Widths(document).Should().Equal([801, 802, 803], "the pages are listed again from the index rebuilt");
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(15, false)]
    [InlineData(15, true)]
    public void Pages_only_a_rebuilt_index_finds_are_split_and_not_written_blank(int hidden, bool listed)
    {
        using var document = Open(Damaged(hidden));

        if (listed)
        {
            document.Pages[(PdfPageIndex)1].IsStandIn.Should().BeTrue("the index lists no object for it yet");
        }

        var splitter = new PdfSplitter(options => options.SplitByPageCount(1));
        var plan = splitter.Analyze(document, cancellationToken: Token);
        var files = new List<MemoryStream>();
        var result = splitter.Write(
            plan,
            PdfSplitOutput.To(_ =>
            {
                files.Add(new MemoryStream());
                return files[^1];
            }),
            cancellationToken: Token);

        files.Select(file => Widths(Open(file.ToArray())).Single()).Should().Equal(801, 802, 803);
        result.Parts.Should().OnlyContain(part => !part.Report.Contains(PdfOperationCode.BlankPageWritten));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(15)]
    public void Parts_opened_again_to_be_written_have_the_pages_the_plan_counted(int hidden)
    {
        var file = Damaged(hidden);
        var portfolio = new PortfolioFile { Covers = [] }.Stored("a.pdf", file);
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "a.pdf");
        File.WriteAllBytes(path, file);
        using var assembled = new MemoryStream();
        using var unpacked = new MemoryStream();

        var assembler = new PdfAssembler();
        _ = assembler.Write(
            assembler.Analyze([PdfAssemblyPart.FromFile(path), PdfAssemblyPart.FromStream(() => new MemoryStream(file))], cancellationToken: Token), assembled, cancellationToken: Token);
        using var document = Open(portfolio.Build());
        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);
        _ = new PdfUnpacker().Write(plan, unpacked, cancellationToken: Token);

        using var written = Open(assembled.ToArray());
        using var volume = Open(unpacked.ToArray());
        Widths(written).Should().Equal(801, 802, 803, 801, 802, 803);
        Widths(volume).Should().Equal(801, 802, 803);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(15, true)]
    public void Pages_inserted_where_the_edit_has_the_index_rebuilt_are_in_the_document(int hidden, bool listed)
    {
        using var document = Open(Damaged(hidden));
        using var source = Open(PortfolioFile.Pages(100, 101));
        _ = listed ? document.Pages.Count : 0;

        document.Pages.Insert((PdfPageIndex)1, source);

        Widths(document).Should().Equal(801, 100, 101, 802, 803);
        Widths(Saved(document)).Should().Equal(801, 100, 101, 802, 803);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(15)]
    public void A_page_added_last_or_made_of_an_image_is_where_it_was_asked(int hidden)
    {
        using var added = Open(Damaged(hidden));
        using var image = Open(Damaged(hidden));

        added.Pages.AddBlank(new PdfRectangle(0, 0, 100, 100));
        image.Pages.InsertImage((PdfPageIndex)3, PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(96, 96, 3))));

        Widths(added).Should().Equal(801, 802, 803, 100);
        Widths(Saved(added)).Should().Equal(801, 802, 803, 100);
        Widths(image)[..3].Should().Equal(801, 802, 803);
        Widths(Saved(image)).Should().Equal(Widths(image)).And.HaveCount(4);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(15)]
    public void A_page_only_a_rebuilt_index_finds_is_turned(int hidden)
    {
        using var document = Open(Damaged(hidden));

        document.Pages.Rotate((PdfPageIndex)1, PdfPageRotation.Clockwise90);

        using var saved = Saved(document);
        Widths(saved).Should().Equal(801, 802, 803);
        saved.Pages.Select(page => page.Rotate).Should().Equal(PdfPageRotation.None, PdfPageRotation.Clockwise90, PdfPageRotation.None);
    }

    [Fact]
    public void A_page_turned_is_the_one_a_rebuilt_index_leads_to()
    {
        // The table leads to an older page 4 than the file's last.
        using var document = Open([.. Damaged(), .. "\n4 0 obj\n<< /Type /Page /Parent 15 0 R /MediaBox [0 0 812 9] >>\nendobj\n"u8]);
        Widths(document).Should().Equal(801, 802, 803);

        document.Pages.Rotate((PdfPageIndex)1, PdfPageRotation.Clockwise90);

        Widths(Saved(document)).Should().Equal(801, 812, 803);
    }

    [Fact]
    public void Every_page_of_a_document_inserted_is_listed_once_its_index_is_rebuilt()
    {
        using var document = Open(PortfolioFile.Pages(100));
        using var source = Open(Damaged(hidden: 15));
        _ = source.Pages.Count;

        document.Pages.Insert((PdfPageIndex)1, source);

        Widths(document).Should().Equal(100, 801, 802, 803);
        Widths(Saved(document)).Should().Equal(100, 801, 802, 803);
    }

    [Fact]
    public void Pages_only_a_rebuilt_index_finds_are_moved_and_removed()
    {
        using var moved = Open(Damaged(hidden: 15));
        using var removed = Open(Damaged(hidden: 15));

        moved.Pages.Move((PdfPageIndex)2, (PdfPageIndex)0);
        removed.Pages.RemoveAt((PdfPageIndex)1);

        Widths(moved).Should().Equal(803, 801, 802);
        Widths(Saved(moved)).Should().Equal(803, 801, 802);
        Widths(removed).Should().Equal(801, 803);
        Widths(Saved(removed)).Should().Equal(801, 803);
    }

    [Fact]
    public void A_page_whose_content_a_rebuilt_index_replaces_is_no_separator()
    {
        // The table leads to a content that paints nothing; the file's last object of that number paints.
        var file = Damaged(contents: "q Q");
        using var document = Open([.. file, .. "\n10 0 obj\n<< /Length 12 >>\nstream\n0 0 1 1 re f\nendstream\nendobj\n"u8]);

        var plan = new PdfSplitter(options => options.SplitBySeparator()).Analyze(document, cancellationToken: Token);

        plan.Parts.Should().ContainSingle().Which.Pages.Should().HaveCount(3);
        plan.Report.Contains(PdfOperationCode.SplitPagesLeftOut).Should().BeFalse();
    }

    [Theory]
    [InlineData(17)]
    [InlineData(19)]
    public void A_file_attached_joins_those_only_a_rebuilt_index_finds(int hidden)
    {
        using var document = Open(Damaged(hidden));

        _ = document.Attachments.Add(Attached("c.txt"));

        Files(document).Should().Equal("a.txt", "b.txt", "c.txt");
        Files(Saved(document)).Should().Equal("a.txt", "b.txt", "c.txt");
    }

    [Fact]
    public void A_file_replaced_or_removed_leaves_those_only_a_rebuilt_index_finds()
    {
        using var removed = Open(Damaged(hidden: 17));
        using var replaced = Open(Damaged(hidden: 17));

        removed.Attachments.Remove(removed.Attachments.First());
        _ = replaced.Attachments.Replace(replaced.Attachments.First(), Attached("c.txt"));

        Files(removed).Should().Equal("b.txt");
        Files(Saved(removed)).Should().Equal("b.txt");
        Files(replaced).Should().BeEquivalentTo("b.txt", "c.txt");
        Files(Saved(replaced)).Should().BeEquivalentTo("b.txt", "c.txt");
    }

    [Fact]
    public void A_file_a_rebuilt_index_no_longer_finds_is_neither_replaced_nor_removed()
    {
        // The table leads to an older node of the tree than the file's last, which lists no a.txt.
        using var document = Open([.. Damaged(), .. "\n16 0 obj\n<< /Limits [(z) (z)] /Names [(z) 19 0 R] >>\nendobj\n"u8]);
        using var other = Open([.. Damaged(), .. "\n16 0 obj\n<< /Limits [(z) (z)] /Names [(z) 19 0 R] >>\nendobj\n"u8]);
        var (listed, removed) = (document.Attachments.First(), other.Attachments.First());

        document.Invoking(open => open.Attachments.Replace(listed, Attached("c.txt"))).Should().Throw<ArgumentException>().WithMessage("*no longer lists*");
        other.Invoking(open => open.Attachments.Remove(removed)).Should().Throw<ArgumentException>().WithMessage("*no longer lists*");

        Files(document).Should().Equal(Files(other)).And.Equal("b.txt", "b.txt");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(15)]
    public void A_file_is_attached_to_a_page_or_an_annotation_only_a_rebuilt_index_finds(int hidden)
    {
        using var paged = Open(Damaged(hidden));
        using var pinned = Open(Damaged(hidden));
        using var annotated = Open(Damaged(hidden));

        _ = paged.Attachments.Add((PdfPageIndex)1, Attached("c.txt"));
        _ = pinned.Attachments.Add((PdfPageIndex)1, new PdfRectangle(0, 0, 9, 9), Attached("c.txt"));
        _ = annotated.Attachments.Add(new PdfObjectId(21), Attached("c.txt"));

        foreach (var document in new[] { paged, pinned, annotated })
        {
            Files(document).Should().BeEquivalentTo("a.txt", "b.txt", "c.txt");
            using var saved = Saved(document);
            Files(saved).Should().BeEquivalentTo("a.txt", "b.txt", "c.txt");
            Widths(saved).Should().Equal(801, 802, 803);
            saved.Attachments.Single(file => file.FileName == "c.txt").Page.Should().Be((PdfPageIndex)1);
        }
    }

    [Fact]
    public void A_file_attached_is_judged_by_the_claim_only_a_rebuilt_index_finds()
    {
        using var document = Open(Damaged(hidden: 22));
        using var other = Open(Damaged(hidden: 22));

        document.Invoking(open => open.Attachments.Add(Attached("c.txt"))).Should().Throw<PdfConformanceException>();
        other.Invoking(open => open.Attachments.Replace(open.Attachments.First(), Attached("c.txt"))).Should().Throw<PdfConformanceException>();
    }

    [Fact]
    public void Labels_and_an_outline_are_read_again_once_the_index_is_rebuilt()
    {
        using var labeled = Open(Damaged(hidden: 7));
        using var outlined = Open(Damaged(hidden: 9));
        labeled.Pages.Labels.GetLabel((PdfPageIndex)1).Should().NotBe("A-2");
        outlined.Outline.Should().BeSameAs(outlined.Outline);
        outlined.Outline.Items.Should().BeEmpty();

        labeled.Reader.SettleIndex();
        outlined.Reader.SettleIndex();

        labeled.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefRebuilt);
        labeled.Pages.Labels.GetLabel((PdfPageIndex)1).Should().Be("A-2");
        labeled.Pages.Labels.Should().BeSameAs(labeled.Pages.Labels);
        labeled.Pages.Listed().Should().BeSameAs(labeled.Pages.Listed(), "the tree is walked once more, not at each access");
        outlined.Outline.Items.Select(item => item.Title).Should().Equal("One", "Two");
        outlined.Outline.Should().BeSameAs(outlined.Outline);
    }

    [Fact]
    public void What_a_read_that_has_the_index_rebuilt_half_way_missed_is_read_again()
    {
        // In each, what the index lacks is met before what it misplaces.
        using var paged = Open(Damaged(hidden: 4, misplaced: 5));
        using var labeled = Open(Damaged(hidden: 7, misplaced: 11));
        using var outlined = Open(Damaged(hidden: 12, misplaced: 13));

        paged.Pages.Count.Should().Be(3);
        paged.Pages[(PdfPageIndex)1].MediaBox.Width.Should().Be(802);
        _ = labeled.Pages.Labels;
        labeled.Pages.Labels.GetLabel((PdfPageIndex)1).Should().Be("A-2");
        _ = outlined.Outline;
        outlined.Outline.Items.Select(item => item.Title).Should().Equal("One", "Two");
        outlined.Outline.Items[0].Children.Should().ContainSingle().Which.Title.Should().Be("Within");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static PdfDocument Saved(PdfDocument document)
    {
        using var output = new MemoryStream();
        _ = document.Save(output);
        return Open(output.ToArray());
    }

    private static PdfAttachmentSpec Attached(string name) => new(name, () => new MemoryStream([1]));

    private static List<string?> Files(PdfDocument document) => [.. document.Attachments.Select(file => file.FileName)];

    private static List<int> Widths(PdfDocument document) => [.. document.Pages.Select(page => (int)page.MediaBox.Width)];

    /// <summary>
    /// Three pages, 801 to 803 wide, the last two under a node of their own, labeled A-1, A-2 and B-1, under an outline of two
    /// items, the first with one within, and two files attached, a.txt and b.txt, each under a node of its own. Its table leads out of the file for <paramref name="misplaced"/>, which has the index
    /// rebuilt once read, and marks <paramref name="hidden"/> free though the file holds it. Hiding its metadata, 22, alone
    /// has it claim PDF/A-1.
    /// </summary>
    private static byte[] Damaged(int hidden = 0, int misplaced = Unread, string contents = "0 0 1 1 re f")
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Kids [7 0 R 11 0 R] >> /Outlines 8 0 R /Names << /EmbeddedFiles << /Kids [16 0 R 17 0 R] >> >> /Metadata 22 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 3 /Kids [3 0 R 15 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 801 9] /Contents 6 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 15 0 R /MediaBox [0 0 802 9] /Contents 10 0 R /Annots [21 0 R] >>")
            .WithObject(5, "<< /Type /Page /Parent 15 0 R /MediaBox [0 0 803 9] /Contents 6 0 R >>")
            .Stream(6, "", "0 0 1 1 re f")
            .WithObject(7, "<< /Limits [0 0] /Nums [0 << /S /D /P (A-) >>] >>")
            .WithObject(8, "<< /First 9 0 R /Last 13 0 R /Count 3 >>")
            .WithObject(9, "<< /Title (One) /Parent 8 0 R /First 12 0 R /Last 12 0 R /Count 1 /Next 13 0 R /Dest [3 0 R /Fit] >>")
            .Stream(10, "", contents)
            .WithObject(11, "<< /Limits [2 2] /Nums [2 << /S /D /P (B-) >>] >>")
            .WithObject(12, "<< /Title (Within) /Parent 9 0 R /Dest [3 0 R /Fit] >>")
            .WithObject(13, "<< /Title (Two) /Parent 8 0 R /Prev 9 0 R /Dest [5 0 R /Fit] >>")
            .WithObject(Unread, "<< >>")
            .WithObject(15, "<< /Type /Pages /Parent 2 0 R /Count 2 /Kids [4 0 R 5 0 R] >>")
            .WithObject(16, "<< /Limits [(a) (a)] /Names [(a) 18 0 R] >>")
            .WithObject(17, "<< /Limits [(b) (b)] /Names [(b) 19 0 R] >>")
            .WithObject(18, "<< /Type /Filespec /F (a.txt) /EF << /F 20 0 R >> >>")
            .WithObject(19, "<< /Type /Filespec /F (b.txt) /EF << /F 20 0 R >> >>")
            .Stream(20, "/Type /EmbeddedFile", "file")
            .WithObject(21, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Border [0 0 0] >>")
            .Stream(22, "/Type /Metadata /Subtype /XML", hidden == 22 ? Claim : "<x/>")
            .BuildClassic(1);
        var text = Encoding.Latin1.GetString(file);
        var rows = text.IndexOf("0000000000 65535 f", text.LastIndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal);
        file[rows + (misplaced * 20) + 5] = (byte)'9';

        if (hidden > 0)
        {
            file[rows + (hidden * 20) + 17] = (byte)'f';
        }

        return file;
    }
}
