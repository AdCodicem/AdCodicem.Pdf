using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A rebuilt index frees what a later update deleted (#813): the newest section past the definition the scan found that
/// gives the object a row decides, and frees it only where the row frees it under the next generation, its section read
/// whole and soundly.
/// </summary>
public sealed class RebuiltFreeRowsTests
{
    /// <summary>Object stream 8, holding object 4.</summary>
    private const string ObjectStream = "8 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 10 >>\nstream\n4 0 (held)\nendstream\nendobj\n";

    private static readonly PdfObjectId Four = new(4, 0);

    /// <summary>A comment long enough that a search near a row before it finds no header past it.</summary>
    private static readonly string Padding = "%" + new string('x', 2048) + "\n";

    [Fact]
    public void A_rebuild_after_a_wrong_startxref_frees_what_a_later_stream_deleted()
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]");

        using var document = PdfDocument.Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the update deleted object 4 under its next generation");
        document.Reader.Index.TryGet(4, out var entry).Should().BeTrue();
        entry.Kind.Should().Be(XRefEntryKind.Free);
        document.Reader.GetObject(new PdfObjectId(1, 0)).Should().BeOfType<PdfDictionary>("what no later section frees stays in use");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(255)]
    public void A_free_row_under_any_other_generation_keeps_the_definition(int generation)
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, generation)), index: "[0 1 4 1]");

        using var document = PdfDocument.Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_stream_whose_data_lacks_rows_it_declares_frees_nothing()
    {
        // The update declares rows for objects 4 and 5, and holds the first alone: it does not read whole.
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 2]");

        using var document = PdfDocument.Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_definition_written_past_the_section_that_freed_the_object_stands()
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]", after: "4 1 obj\n(again)\nendobj\n");

        using var document = PdfDocument.Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(new PdfObjectId(4, 1))).Should().Be("again");
    }

    [Fact]
    public void A_newer_section_that_gives_the_object_back_keeps_it_in_use()
    {
        // The second update places object 4 where the original wrote it again, past the update that freed it.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var old = Encoding.Latin1.GetString(file.Bytes).IndexOf("4 0 obj", StringComparison.Ordinal);
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[0 1 4 1]", Rows((0, 0, 0, 255), (4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        var giving = file.Position;
        file.Raw(XRefStream(7, $"/Prev {freeing}", "[4 1]", Rows((4, 1, old, 0)), "startxref\n999999\n%%EOF\n", giving));

        using var document = PdfDocument.Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_rebuild_after_the_chain_was_read_frees_what_a_later_table_deleted()
    {
        // The chain is read whole; object 5's row names bytes far from its header, and its load rebuilds the index.
        using var document = PdfDocument.Open(LateRebuildFile(hybrid: false));
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");

        Text(document.Reader.GetObject(new PdfObjectId(5, 0))).Should().Be("five");

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the rebuild honors the free row of the table the chain read whole");
    }

    [Fact]
    public void A_hybrid_tables_free_row_keeps_the_definition()
    {
        using var document = PdfDocument.Open(LateRebuildFile(hybrid: true));
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old", "a hybrid table's free rows stand for what its stream holds");
    }

    [Fact]
    public void A_table_does_not_free_what_an_object_stream_holds()
    {
        // Object 4 lives in object stream 8; the update is a classic table the chain reads whole that frees it, and object
        // 5's row, far from its header, rebuilds the index.
        var file = new RevisionFile();
        file.Raw(ObjectStream);
        var original = file.CompressedStream(9, "/Root 1 0 R", 8, [4]);
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table($"/Size 10 /Root 1 0 R /Prev {original}", subsections: "4 2\n0000000000 00001 f \n0000000001 00000 n \n");

        using var document = PdfDocument.Open(file.Bytes);
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("held", "a writer of classic tables writes no object stream");
    }

    [Fact]
    public void A_stream_frees_what_an_object_stream_holds()
    {
        var file = new RevisionFile();
        file.Raw(ObjectStream);
        var original = file.CompressedStream(9, "/Root 1 0 R", 8, [4]);
        file.Raw(XRefStream(10, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n999999\n%%EOF\n", file.Position));

        using var document = PdfDocument.Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance);
    }

    [Fact]
    public void A_guard_reached_reading_a_section_is_thrown_once_the_index_is_whole()
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]");
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxStreamLength = 4 } };

        var open = () => PdfDocument.Open(file, options);

        open.Should().Throw<PdfLimitExceededException>();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Only_the_newest_streams_the_section_count_allows_are_read(int bound, bool freed)
    {
        // The older update frees object 4; the newer one gives it no row.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Raw(XRefStream(7, $"/Prev {freeing}", "[0 1]", Rows((0, 0, 0, 255)), "startxref\n999999\n%%EOF\n", file.Position));
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = bound } };

        using var document = PdfDocument.Open(file.Bytes, options);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(freed ? null : "old");
    }

    /// <summary>Gives the text of a string object, or null for anything else.</summary>
    private static string? Text(PdfObject value) => (value as PdfString)?.ToText();

    /// <summary>
    /// Writes the catalog, object 4 and cross-reference stream 5 indexing them, then cross-reference stream 6, whose
    /// <c>/W [1 2 1]</c> rows are <paramref name="update"/>, under <paramref name="index"/>, after which <paramref name="after"/>
    /// is written and the tail names no section.
    /// </summary>
    private static byte[] StreamFile(string update, string index, string after = "")
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        file.Raw(XRefStream(6, $"/Prev {original}", index, update, after + "startxref\n999999\n%%EOF\n", file.Position));
        return file.Bytes;
    }

    /// <summary>
    /// Writes object 4, a table, object 5 past a long comment, and an update's table — hybrid or not — that frees object 4 and
    /// places object 5 at offset 1, far from its header.
    /// </summary>
    private static byte[] LateRebuildFile(bool hybrid)
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table(
            $"/Size 6 /Root 1 0 R /Prev {original}" + (hybrid ? $" /XRefStm {original}" : ""),
            subsections: "0 1\n0000000004 65535 f \n4 2\n0000000000 00001 f \n0000000001 00000 n \n");
        return file.Bytes;
    }

    /// <summary>Writes cross-reference stream <paramref name="number"/>, <c>/W [1 2 1]</c>, its rows <paramref name="rows"/>.</summary>
    private static string XRefStream(int number, string entries, string index, string rows, string tail, long at) =>
        $"{number} 0 obj\n<< /Type /XRef /W [1 2 1] /Index {index} /Size {number + 1} /Root 1 0 R {entries} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"
        + tail.Replace("{at}", at.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Gives the bytes of <c>/W [1 2 1]</c> rows: a type, a two-byte field and a one-byte field each.</summary>
    private static string Rows(params (int Number, int Type, long Second, int Third)[] rows)
    {
        var text = new StringBuilder();

        foreach (var (_, type, second, third) in rows)
        {
            text.Append((char)type).Append((char)((second >> 8) & 0xFF)).Append((char)(second & 0xFF)).Append((char)third);
        }

        return text.ToString();
    }
}
