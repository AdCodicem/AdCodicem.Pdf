using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A chain of classic tables whose free rows stand for objects an object stream holds — the view a hybrid file gives readers
/// older than PDF 1.5, read alone where the newest section, or its <c>/XRefStm</c>, was lost — is not served as it is: the
/// index is rebuilt, and the objects read from what the rebuild finds (#635).
/// </summary>
public sealed class HybridViewTests
{
    private const string WordInvoice = "documents/invoice/word-invoice-fr.pdf";

    /// <summary>Objects 6 to 8, which no row places.</summary>
    private const string Unindexed = "6 0 obj\n(six)\nendobj\n7 0 obj\n(seven)\nendobj\n8 0 obj\n(eight)\nendobj\n";

    /// <summary>
    /// The catalog, the page tree, an object stream that holds the page, object 3, and a cross-reference stream, read
    /// through a classic table that marks the page and the object stream free, as Word's hybrid table does, and indexes the
    /// cross-reference stream; nothing names that stream. <paramref name="unindexed"/>, objects no row places, comes before
    /// the object stream.
    /// </summary>
    internal static string HiddenPage(string streamType = "/XRef", string unindexed = "")
    {
        const string Member = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>";
        var members = "3 0 " + Member + "\n";
        const string Rows = "0000FF 010000 010000 020400 010000 010000>";
        return $"""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [3 0 R] /Count 1 >>
            endobj
            {unindexed}4 0 obj
            << /Type /ObjStm /N 1 /First 4 /Length {members.Length} >>
            stream
            {members}endstream
            endobj
            5 0 obj
            << /Type {streamType} /Size 6 /W [1 1 1] /Root 1 0 R /Filter /ASCIIHexDecode /Length {Rows.Length} >>
            stream
            {Rows}
            endstream
            endobj
            xref
            0 6
            {"{free}"}
            {"{row:1}"}
            {"{row:2}"}
            {"{free}"}
            {"{free}"}
            {"{row:5}"}
            trailer
            << /Size 6 /Root 1 0 R >>
            startxref
            {"{xref:1}"}
            %%EOF

            """;
    }

    /// <summary>The Word invoice with its last <paramref name="cut"/> bytes removed.</summary>
    private static byte[] WordInvoiceCut(int cut)
    {
        var bytes = Corpus.Read(WordInvoice);
        return bytes.AsSpan(0, bytes.Length - cut).ToArray();
    }

    /// <summary>The Word invoice whose last <c>startxref</c>, which names its empty update, is removed with its offset.</summary>
    private static byte[] WordInvoiceWithoutLastStartXRef()
    {
        var bytes = Corpus.Read(WordInvoice);
        var text = Encoding.Latin1.GetString(bytes);
        var last = text.LastIndexOf("startxref", StringComparison.Ordinal);
        var eof = text.IndexOf("%%EOF", last, StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(text[..last] + text[eof..]);
    }

    private static List<int> NullNumbers(PdfDocument document, int size)
    {
        var numbers = new List<int>();

        for (var number = 1; number < size; number++)
        {
            if (document.GetObject(number) is PdfNull)
            {
                numbers.Add(number);
            }
        }

        return numbers;
    }

    [Theory]
    [InlineData(180)]
    [InlineData(0)]
    public void A_cut_hybrid_file_reads_every_object_its_object_streams_hold(int cut)
    {
        using var whole = PdfDocument.Open(Corpus.Read(WordInvoice));
        using var document = PdfDocument.Open(cut > 0 ? WordInvoiceCut(cut) : WordInvoiceWithoutLastStartXRef());

        NullNumbers(document, 163).Should().Equal(NullNumbers(whole, 163), "every object the whole file holds is read");
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached)
            .Which.Position.Should().Be(85099, "the report is placed at the cross-reference stream the chain did not reach");
        PageTreeWalk.Run(document).PageCount.Should().Be(1);
    }

    [Fact]
    public void The_report_counts_the_free_rows_no_header_gives_and_names_the_table_and_the_stream()
    {
        using var document = PdfDocument.Open(WordInvoiceCut(180));

        _ = document.GetObject(30);

        // Rows 24 to 151 are free: all but that of the object stream, 35, whose header the file holds, name a member.
        document.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached).Message.Should().Be(
            "The cross-reference tables the chain reads from offset 85663 mark free 127 objects no object header in the file gives, and the file holds the cross-reference stream at offset 85099, which the chain does not reach: the tables are the view a hybrid file gives readers older than PDF 1.5, whose objects in object streams they mark free (ISO 32000-1, 7.5.8.4). The index is rebuilt by scanning the file.");
    }

    [Fact]
    public void Opening_a_cut_hybrid_file_rebuilds_nothing_until_a_free_row_is_read()
    {
        using var document = PdfDocument.Open(WordInvoiceCut(180));

        document.WasRepaired.Should().BeFalse("the document opens through regular rows alone");
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);

        document.GetObject(30).Should().NotBeOfType<PdfNull>("object 30, which row 30 marks free, is in the object stream");
        document.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void Settling_the_index_of_a_cut_hybrid_file_rebuilds_it_before_any_free_row_is_read()
    {
        // The validator settles the index before its first rule (ADR 50).
        using var document = PdfDocument.Open(WordInvoiceCut(180));

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_prev_written_as_a_reference_to_a_free_row_is_judged_before_the_free_rows_are_asked_about()
    {
        // The chain resolves the /Prev through the rows it read, object 3's free: the free rows are asked about once the
        // chain is read, not while it is.
        var template = HiddenPage().Replace(
            "trailer\n<< /Size 6 /Root 1 0 R >>",
            "trailer\n<< /Size 6 /Root 1 0 R /Prev 3 0 R >>",
            StringComparison.Ordinal);
        using var document = PdfDocument.Open(PdfTemplate.Build(template));

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
        document.GetObject(3).Should().BeOfType<PdfDictionary>();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_length_the_chain_reads_through_a_free_row_leaves_the_free_rows_to_the_chain_it_reads()
    {
        // The table names the stream through /Prev, and the stream's /Length is object 3, which the table marks free: the
        // chain reads the stream all the same, and its rows stand for the free ones.
        var template = HiddenPage()
            .Replace("trailer\n<< /Size 6 /Root 1 0 R >>", "trailer\n<< /Size 6 /Root 1 0 R /Prev {off:5} >>", StringComparison.Ordinal)
            .Replace("/Filter /ASCIIHexDecode /Length 42", "/Filter /ASCIIHexDecode /Length 3 0 R", StringComparison.Ordinal);
        using var document = PdfDocument.Open(PdfTemplate.Build(template));

        document.GetObject(3).Should().BeOfType<PdfNull>();
        document.Reader.SettleIndex();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_whole_hybrid_file_is_read_through_its_cross_reference_stream_without_a_rebuild()
    {
        using var document = PdfDocument.Open(Corpus.Read(WordInvoice));

        NullNumbers(document, 163).Should().BeEmpty();
        new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_free_row_hiding_an_object_stream_member_is_read_through_a_rebuild()
    {
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage()));

        document.GetObject(3).Should().BeOfType<PdfDictionary>().Which.IsOfType(PdfName.Get("Page")).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_free_row_of_a_file_that_holds_no_cross_reference_stream_reads_as_null()
    {
        // The stream is of another type: no cross-reference stream may index the object stream's members.
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage(streamType: "/Other")));

        document.GetObject(3).Should().BeOfType<PdfNull>();
        new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_free_row_for_an_object_whose_header_the_file_holds_reads_as_null()
    {
        // Object 3 is defined in the file as well as in the object stream: its row is that of an object an update deleted.
        var template = HiddenPage().Replace("4 0 obj\n", "3 0 obj\n(deleted)\nendobj\n4 0 obj\n", StringComparison.Ordinal);
        using var document = PdfDocument.Open(PdfTemplate.Build(template));

        document.GetObject(3).Should().BeOfType<PdfNull>();
        document.GetObject(4).Should().BeOfType<PdfNull>("the object stream's header is in the file too");
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void Reading_object_zero_rebuilds_nothing()
    {
        // Object 0 heads the free list, whatever the file holds.
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage()));

        document.GetObject(0).Should().BeOfType<PdfNull>();
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void A_chain_that_reads_a_cross_reference_stream_serves_its_free_rows()
    {
        // The table names the stream through /Prev: the chain reads it, and the table's free row for object 3 stands.
        var template = HiddenPage().Replace(
            "trailer\n<< /Size 6 /Root 1 0 R >>",
            "trailer\n<< /Size 6 /Root 1 0 R /Prev {off:5} >>",
            StringComparison.Ordinal);
        using var document = PdfDocument.Open(PdfTemplate.Build(template));

        document.GetObject(3).Should().BeOfType<PdfNull>();
        new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_chain_a_guard_cut_leaves_its_free_rows_to_the_guard()
    {
        // The table is cut within row 4: rows 0 to 3 are read, the page's free row among them.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionLength = 95 } };
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage()), options);

        document.GetObject(3).Should().BeOfType<PdfNull>();
        new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitXRefSectionLength);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_scan_the_index_bound_keeps_from_recording_every_header_reports_the_bound_and_rebuilds_nothing()
    {
        // Six rows fit; the scan's eight headers do not.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 6 } };
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage(unindexed: Unindexed)), options);

        // Settling meets the bound first, and reports it; a read of the free row reports it no more.
        document.Reader.SettleIndex();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitIndexEntries);
        document.GetObject(3).Should().BeOfType<PdfNull>();
        new PdfValidator().Validate(document, cancellationToken: TestContext.Current.CancellationToken);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitIndexEntries);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefHybridStreamUnreached);
    }

    [Fact]
    public void A_document_opened_to_throw_on_a_guard_throws_at_each_free_row_the_scan_bound_keeps_unanswered()
    {
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 6 }, ThrowOnLimit = true };
        using var document = PdfDocument.Open(PdfTemplate.Build(HiddenPage(unindexed: Unindexed)), options);

        document.Reader.SettleIndex();
        document.WasRepaired.Should().BeFalse("settling leaves the guard to a load");

        var read = () => document.GetObject(3);

        read.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxIndexEntries));
        read.Should().Throw<PdfLimitExceededException>("the guard is thrown again at each read");
    }
}
