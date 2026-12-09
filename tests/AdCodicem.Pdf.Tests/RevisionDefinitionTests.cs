using System.Text;
using AdCodicem.Pdf.Documents;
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
        var read = RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset: 0, out var entries);

        read.ToString().Should().Be(expected);
        (entries?.Count ?? 0).Should().Be(rows);
    }

    [Theory]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n")]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000")]
    [InlineData("xref\n0")]
    public void A_table_the_windows_edge_cuts_asks_for_a_larger_window(string table)
    {
        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: true, headerOffset: 0, out _).Should().Be(RevisionDefinitions.TableRead.Cut);
    }

    [Fact]
    public void A_tables_rows_are_counted_from_the_header_and_the_first_row_a_number_has_is_its_own()
    {
        var table = "xref\n4 1\n0000000010 00000 n\r\n4 1\n0000000020 00000 n\r\ntrailer"u8;

        RevisionDefinitions.ParseTable(table, cut: false, headerOffset: 7, out var rows).Should().Be(RevisionDefinitions.TableRead.Whole);

        rows![4].Should().Be(XRefEntry.Regular(17, 0));
    }

    [Theory]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 0, 0, 0, 0, 1, 0, 17, 0, 2, 0, 9, 3 }, 3)]
    [InlineData("/W [0 2 1] /Index [5 1]", new byte[] { 0, 17, 0 }, 1)]
    [InlineData("/W [1 2 1] /Index [5 1 7 1]", new byte[] { 1, 0, 17, 0, 1, 0, 30, 0 }, 2)]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 1, 0, 17 }, 0)]
    [InlineData("/W [1 2 1] /Index [-1 1]", new byte[] { 1, 0, 17, 0 }, 0)]
    [InlineData("/W [1 2 1] /Index [5 /N]", new byte[] { 1, 0, 17, 0 }, 0)]
    public void A_streams_rows_are_read_as_far_as_its_data_holds(string entries, byte[] data, int rows)
    {
        RevisionDefinitions.ParseStream(Dictionary(entries), data, headerOffset: 0)!.Count.Should().Be(rows);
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
        RevisionDefinitions.ParseStream(Dictionary(entries), [1, 0, 17, 0], headerOffset: 0).Should().BeNull();
    }

    [Fact]
    public void A_streams_rows_of_each_type_are_read_as_their_type_says()
    {
        byte[] data = [0, 0, 0, 0, 1, 0, 17, 2, 2, 0, 9, 3, 7, 0, 1, 0];
        var rows = RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Size 4"), data, headerOffset: 3)!;

        rows[0].Kind.Should().Be(XRefEntryKind.Free);
        rows[1].Should().Be(XRefEntry.Regular(20, 2));
        rows[2].Should().Be(XRefEntry.Compressed(9, 3));
        rows[3].Kind.Should().Be(XRefEntryKind.Free, "a type the specification does not define frees nothing it names");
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
