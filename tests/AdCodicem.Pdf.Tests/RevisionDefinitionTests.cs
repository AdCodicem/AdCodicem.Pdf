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
    public void A_signed_revision_whose_table_breaks_off_keeps_the_rows_it_gave_before()
    {
        // The signed revision's table declares one row more than it writes: the rows it gave stand, as the chain keeps them.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var subsection = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal)) + 1;
        var count = text[subsection..text.IndexOf('\n', subsection)];
        var broken = Encoding.Latin1.GetBytes(text[..subsection] + count.Replace(" ", " 9", StringComparison.Ordinal) + text[(subsection + count.Length)..]);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(broken, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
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

    [Fact]
    public void Usage_rights_written_direct_in_a_catalog_a_later_revision_writes_again_cover_the_revision_they_signed()
    {
        // LiveCycle writes /UR3 direct in /Perms; an incremental save writes the catalog again, unchanged.
        var bytes = SignedFiles.Builder($"/AcroForm << /Fields [] >> /Perms << /UR3 {SignedFiles.Dictionary()} >>").BuildClassic(1);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(1, ObjectBody(signed, 1))]);
        using var document = PdfDocument.Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signed_revision_whose_table_cannot_be_read_reaches_no_older_definition()
    {
        // Revision 0 writes object 5 as another dictionary, whose /Contents lies where the signed range's gap would; revision
        // 1 writes the signature, signed over it, under a table that declares a row more than it writes; revision 2 writes
        // the signature again. The unread table settles object 5: revision 0's definition is not lexed.
        var older = SignedFiles.Builder().WithObject(5, "<< /Contents <00> >>").BuildClassic(1);
        var signature = SignedFiles.Dictionary();
        var withSignature = TestPdfBuilder.AppendIncrementalUpdate(older, 1, [(5, signature)]);
        var text = Encoding.Latin1.GetString(withSignature);
        var table = text.LastIndexOf("\nxref", StringComparison.Ordinal) + 1;
        var subsection = text.IndexOf('\n', table) + 1;
        var line = text[subsection..text.IndexOf('\n', subsection)];
        var parts = line.Split(' ');
        var broken = Encoding.Latin1.GetBytes(text[..subsection] + $"{parts[0]} {int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) + 1}" + text[(subsection + line.Length)..]);
        var signed = SignedFiles.Cover(broken, broken.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().NotBe(ContentsOf(older), "revision 0's /Contents is not the signature's");
    }

    [Fact]
    public void Two_signatures_rewritten_later_are_each_placed_in_the_revision_they_signed()
    {
        // Signature 5 signs revision 0; signature 6, added in revision 1, signs it; revision 2 writes both again.
        var first = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 7 0 R] >>").WithObject(5, SignedFiles.Dictionary()).WithObject(7, "<< /FT /Sig /T (Second) >>").BuildClassic(1);
        var signedOnce = SignedFiles.Cover(first, first.Length);
        var second = TestPdfBuilder.AppendIncrementalUpdate(
            signedOnce, 1, [(6, SignedFiles.Dictionary("<3082EFEF>")), (7, "<< /FT /Sig /T (Second) /V 6 0 R >>")]);
        var text = Encoding.Latin1.GetString(second);
        var slot = text.LastIndexOf("/ByteRange [", StringComparison.Ordinal);
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var end = text.IndexOf('>', start) + 1;
        var values = System.FormattableString.Invariant($"[{0:D10} {start:D10} {end:D10} {second.Length - end:D10}]");
        var signedTwice = Encoding.Latin1.GetBytes(text[..(slot + "/ByteRange ".Length)] + values + text[(slot + "/ByteRange ".Length + values.Length)..]);
        var bodies = Encoding.Latin1.GetString(signedTwice);
        var five = BodyOf(signedTwice);
        var six = bodies[bodies.LastIndexOf("<< /Type /Sig", StringComparison.Ordinal)..(bodies.IndexOf(">>", bodies.LastIndexOf("/Contents", StringComparison.Ordinal), StringComparison.Ordinal) + 2)];
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signedTwice, 1, [(5, five), (6, six)]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Select(item => (item.Coverage, item.Revision)).Should().BeEquivalentTo(
            [(PdfSignatureCoverage.WholeRevision, (int?)0), (PdfSignatureCoverage.WholeRevision, (int?)1)]);
    }

    [Fact]
    public void A_signed_revisions_row_a_few_bytes_off_leaves_the_newest_definitions_description()
    {
        // The signed revision's row for object 5 is two bytes late: its definition cannot be lexed there, and the newest
        // definition's contents stand, as before the revision was looked up.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var offset = long.Parse(text.AsSpan(row, 10), System.Globalization.CultureInfo.InvariantCulture);
        var late = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes((offset + 2).ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).CopyTo(late, row);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(late, 1, [(5, BodyOf(signed))]);
        using var document = PdfDocument.Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().NotBeNull();
    }

    [Fact]
    public void A_streams_rows_its_data_lacks_are_lost_whole()
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Index [5 3 9 2]"), [1, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().BeTrue();

        sink.Rows.Keys.Should().Equal(5);
        sink.LostRanges.Should().Equal((6L, 2L), (9L, 2L));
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

    /// <summary>The body of object <paramref name="number"/> as <paramref name="bytes"/> first write it.</summary>
    private static string ObjectBody(byte[] bytes, int number)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var header = $"{number} 0 obj\n";
        var start = text.IndexOf(header, StringComparison.Ordinal) + header.Length;
        return text[start..text.IndexOf("\nendobj", start, StringComparison.Ordinal)];
    }

    /// <summary>Where the first <c>/Contents</c> string of <paramref name="bytes"/> lies.</summary>
    private static PdfFileRange ContentsOf(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf('<', text.IndexOf("/Contents", StringComparison.Ordinal));
        return new PdfFileRange(start, text.IndexOf('>', start) + 1 - start);
    }

    /// <summary>A sink that keeps the first row each number is given.</summary>
    private sealed class CollectingSink : RevisionDefinitions.RowSink
    {
        public Dictionary<int, XRefEntry> Rows { get; } = [];

        public List<(long First, long Count)> LostRanges { get; } = [];

        public override void Offer(int number, XRefEntry entry) => Rows.TryAdd(number, entry);

        public override void Lost(long first, long count) => LostRanges.Add((first, count));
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
