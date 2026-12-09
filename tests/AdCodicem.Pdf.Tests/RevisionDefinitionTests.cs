using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A signature dictionary a later revision wrote again is lexed where the revision its range ends with placed it (#713):
/// found in that revision's own cross-reference sections, or an older one's, without opening its view.
/// </summary>
public sealed class RevisionDefinitionTests
{
    [Fact]
    public void A_signature_a_later_revision_writes_again_unchanged_covers_the_revision_it_signed()
    {
        var signed = SignedFiles.WholeFile();
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_written_again_twice_is_found_in_the_revision_it_signed_past_a_later_one()
    {
        var signed = SignedFiles.WholeFile();
        var body = BodyOf(signed);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, body)]);
        updated = TestPdfBuilder.AppendIncrementalUpdate(updated, 1, [(5, body)]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_a_later_revision_frees_then_writes_again_falls_back_to_its_newest_definition()
    {
        // The signed revision's sections name object 5 free: no definition there to lex, the newest one is lexed.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var freed = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes("0000000000 65535 f\r\n").CopyTo(freed, row);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(freed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_signature_whose_signed_revision_is_a_cross_reference_stream_is_found_in_its_rows(bool compressed)
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressXRefStream: compressed);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_the_signed_revision_keeps_in_an_object_stream_is_malformed_as_before()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressedObjects: [5]);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_signed_revision_whose_table_cannot_be_read_keeps_the_newest_definition()
    {
        // The signed revision's table declares one row more than it writes: unread, it settles nothing older can override.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var subsection = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal)) + 1;
        var count = text[subsection..text.IndexOf('\n', subsection)];
        var broken = Encoding.Latin1.GetBytes(text[..subsection] + count.Replace(" ", " 9", StringComparison.Ordinal) + text[(subsection + count.Length)..]);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(broken, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().NotBe(PdfSignatureCoverage.WholeRevision);
    }

    [Fact]
    public void A_signature_rewritten_under_another_generation_keeps_the_newest_definition()
    {
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var other = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes("00001").CopyTo(other, row + 11);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(other, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_signed_revisions_table_larger_than_the_first_window_is_read_whole()
    {
        var builder = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary());

        for (var number = 10; number < 3_800; number++)
        {
            builder.WithObject(number, "0");
        }

        var bytes = builder.BuildClassic(1);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
    }

    [Theory]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n \ntrailer", "Whole", 2)]
    [InlineData("xref\n0 1\n0000000000 65535 f\r\n3 1\n0000000099 00002 n\r\ntrailer", "Whole", 2)]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n", "Unreadable", 0)]
    [InlineData("xref\n0 2\n0000000000 65535 f \n00000000", "Unreadable", 0)]
    [InlineData("trailer", "Unreadable", 0)]
    [InlineData("xref\n-1 2\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n0000000000 65535 x\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n-5 0 n\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n5 /G n\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n2147483647 2\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 /N\ntrailer", "Unreadable", 0)]
    public void A_table_is_lexed_row_by_row_up_to_its_trailer(string table, string expected, int rows)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);
        var read = RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset: 0, sink, ref monitor);

        read.ToString().Should().Be(expected);
        (read == RevisionDefinitions.TableRead.Whole ? sink.Rows.Count : 0).Should().Be(rows);
    }

    [Theory]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n")]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000")]
    [InlineData("xref\n0")]
    public void A_table_the_windows_edge_cuts_asks_for_a_larger_window(string table)
    {
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: true, headerOffset: 0, new CollectingSink(), ref monitor)
            .Should().Be(RevisionDefinitions.TableRead.Cut);
    }

    [Fact]
    public void A_tables_rows_are_counted_from_the_header_and_the_first_row_a_number_has_is_its_own()
    {
        var table = "xref\n4 1\n0000000010 00000 n\r\n4 1\n0000000020 00000 n\r\ntrailer"u8;

        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(table, cut: false, headerOffset: 7, sink, ref monitor).Should().Be(RevisionDefinitions.TableRead.Whole);

        sink.Rows[4].Should().Be(XRefEntry.Regular(17, 0));
    }

    [Theory]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 0, 0, 0, 0, 1, 0, 17, 0, 2, 0, 9, 3 }, true, 3)]
    [InlineData("/W [0 2 1] /Index [5 1]", new byte[] { 0, 17, 0 }, true, 1)]
    [InlineData("/W [1 2 1] /Index [5 1 7 1]", new byte[] { 1, 0, 17, 0, 1, 0, 30, 0 }, true, 2)]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 1, 0, 17 }, true, 0)]
    [InlineData("/W [1 2 1] /Index [-1 1]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 /N]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 1 7]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 1 2147483647 1]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    public void A_streams_rows_are_read_as_far_as_its_data_holds_when_its_numbering_reads(string entries, byte[] data, bool read, int rows)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary(entries), data, headerOffset: 0, sink, ref monitor).Should().Be(read);
        sink.Rows.Count.Should().Be(rows);
    }

    [Theory]
    [InlineData("/Size 1")]
    [InlineData("/W [1 2]")]
    [InlineData("/W [1 9 1]")]
    [InlineData("/W [1 -1 1]")]
    [InlineData("/W [0 0 0]")]
    [InlineData("/W [1 /X 1]")]
    public void A_stream_whose_widths_cannot_be_read_gives_no_rows(string entries)
    {
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary(entries), [1, 0, 17, 0], headerOffset: 0, new CollectingSink(), ref monitor).Should().BeFalse();
    }

    [Fact]
    public void A_streams_rows_of_each_type_are_read_as_their_type_says()
    {
        byte[] data = [0, 0, 0, 0, 1, 0, 17, 2, 2, 0, 9, 3, 7, 0, 1, 0];
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);
        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Size 4"), data, headerOffset: 3, sink, ref monitor);
        var rows = sink.Rows;

        rows[0].Kind.Should().Be(XRefEntryKind.Free);
        rows[1].Should().Be(XRefEntry.Regular(20, 2));
        rows[2].Should().Be(XRefEntry.Compressed(9, 3));
        rows[3].Kind.Should().Be(XRefEntryKind.Free, "a type the specification does not define frees nothing it names");
    }

    /// <summary>A sink that keeps the first row each number is given.</summary>
    private sealed class CollectingSink : RevisionDefinitions.RowSink
    {
        public Dictionary<int, XRefEntry> Rows { get; } = [];

        public override void Offer(int number, XRefEntry entry) => Rows.TryAdd(number, entry);
    }

    private static PdfDictionary Dictionary(string entries)
    {
        using var document = PdfDocument.Open(SignedFiles.Builder().WithObject(9, $"<< {entries} >>").BuildClassic(1));
        return (PdfDictionary)document.GetObject(9);
    }

    /// <summary>The signature dictionary as <paramref name="bytes"/> write it, its range patched.</summary>
    private static string BodyOf(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var dictionary = text.IndexOf("<< /Type /Sig", StringComparison.Ordinal);
        var end = text.IndexOf(">>", text.IndexOf("/Contents", dictionary, StringComparison.Ordinal), StringComparison.Ordinal) + 2;
        return text[dictionary..end];
    }
}
