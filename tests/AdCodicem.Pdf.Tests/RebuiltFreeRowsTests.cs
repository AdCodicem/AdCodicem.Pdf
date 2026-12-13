using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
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

        using var document = new PdfReader().Open(file);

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

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_stream_whose_data_lacks_rows_it_declares_frees_nothing()
    {
        // The update declares rows for objects 4 and 5, and holds the first alone: it does not read whole.
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 2]");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_definition_written_past_the_section_that_freed_the_object_stands(int generation)
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]", after: $"4 {generation} obj\n(again)\nendobj\n");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(new PdfObjectId(4, generation))).Should().Be("again");
    }

    [Fact]
    public void A_section_frees_no_object_defined_where_it_lies()
    {
        // Cross-reference stream 6 gives itself a free row under its next generation.
        var file = StreamFile(update: Rows((6, 0, 0, 1)), index: "[6 1]");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetObject(new PdfObjectId(6, 0)).Should().BeOfType<PdfStream>();
    }

    [Theory]
    [InlineData("/W [1 2 1]", "")]
    [InlineData("/W [1 2]", "\u0000\u0000\u0000\u0001")]
    public void A_newer_stream_that_does_not_read_whole_leaves_the_older_sections_undecided(string widths, string rows)
    {
        // The older update frees object 4; the newer one lacks the row it declares for it, or its widths do not read.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Raw(
            $"7 0 obj\n<< /Type /XRef {widths} /Index [4 1] /Size 8 /Root 1 0 R /Prev {freeing} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"
            + "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old", "what the newer update gives object 4 is not known");
    }

    [Fact]
    public void A_rebuild_after_the_chain_was_read_frees_what_a_later_stream_named_past_a_comment_deleted()
    {
        // The update's stream is named where a comment before its header starts; its row for object 5, far from its header,
        // rebuilds the index.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(6, "/Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var named = file.Position;
        file.Raw("% the update\n");
        file.Raw(XRefStream(7, $"/Prev {original}", "[4 2]", Rows((4, 0, 0, 1), (5, 1, 1, 0)), "startxref\n{at}\n%%EOF\n", named));

        using var document = new PdfReader().Open(file.Bytes);
        Text(document.Reader.GetObject(new PdfObjectId(5, 0))).Should().Be("five");

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance);
    }

    [Theory]
    [InlineData(true, "old")]
    [InlineData(false, null)]
    public void A_section_the_chain_found_a_few_bytes_from_where_it_was_named_decides_but_frees_nothing(bool frees, string? expected)
    {
        // The update's table is named two bytes late, by the newest table's /Prev, whose row for object 5, far from its header,
        // rebuilds the index; the table before the update frees object 4.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var freeing = file.Table($"/Size 5 /Root 1 0 R /Prev {original}", subsections: "4 1\n0000000000 00001 f \n");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var relocated = file.Table($"/Size 6 /Root 1 0 R /Prev {freeing}", subsections: frees ? "4 1\n0000000000 00001 f \n" : "0 1\n0000000000 65535 f \n");
        file.Table($"/Size 6 /Root 1 0 R /Prev {relocated + 2}", subsections: "5 1\n0000000001 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.Structure.Sections[1].State.Should().Be(XRefSectionState.Relocated);
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be(expected);
    }

    [Theory]
    [InlineData("4 2\n0000000000 00001 f\n0000000001 00000 n \n")]
    [InlineData("4 3\n0000000000 00001 f \n0000000001 00000 n \n0000000009 65536 n \n")]
    public void A_table_the_chain_had_to_correct_frees_nothing(string subsections)
    {
        // The update's free row for object 4 is written in 19 bytes, or the update refuses a row of object 6.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table($"/Size 7 /Root 1 0 R /Prev {original}", subsections: subsections);

        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_stream_whose_row_is_of_a_reserved_type_frees_nothing()
    {
        // The update's stream frees object 4 and gives object 8 a row of type 3; its row for object 5 rebuilds the index.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(6, "/Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var update = file.Position;
        file.Raw(XRefStream(7, $"/Prev {original}", "[4 2 8 1]", Rows((4, 0, 0, 1), (5, 1, 1, 0), (8, 3, 0, 0)), "startxref\n{at}\n%%EOF\n", update));

        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_hybrid_stream_s_free_row_keeps_the_definition()
    {
        // The newest table's /XRefStm frees object 4, which the table gives no row.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var stream = file.Position;
        file.Raw(XRefStream(6, string.Empty, "[4 1]", Rows((4, 0, 0, 1)), string.Empty, stream));
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table($"/Size 7 /Root 1 0 R /Prev {original} /XRefStm {stream}", subsections: "5 1\n0000000001 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_section_the_chain_reads_after_a_newer_one_frees_nothing_the_newer_one_keeps_in_use(bool another)
    {
        // The newest table, early in the file, places object 4 where it is written past it; the table the chain reads after
        // it, later in the file, frees object 4 and, with another, object 7. Object 5's row, far from its header, rebuilds.
        var file = new RevisionFile();

        if (another)
        {
            file.Raw("7 0 obj\n(seven)\nendobj\n");
        }

        var newest = file.Table("/Size 8 /Root 1 0 R /Prev ##########", subsections: "4 2\n@@@@@@@@@@ 00000 n \n0000000001 00000 n \n", tail: string.Empty);
        file.Raw(Padding + "4 0 obj\n(new)\nendobj\n5 0 obj\n(five)\nendobj\n");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var rows = new StringBuilder("0 6\n0000000000 65535 f \n");

        foreach (var number in (int[])[1, 2, 3])
        {
            rows.Append(CultureInfo.InvariantCulture, $"{At(text, number):D10} 00000 n \n");
        }

        rows.Append(CultureInfo.InvariantCulture, $"0000000000 00001 f \n{At(text, 5):D10} 00000 n \n").Append(another ? "7 1\n0000000000 00001 f \n" : string.Empty);
        var older = file.Table("/Size 8 /Root 1 0 R", subsections: rows.ToString(), tail: $"startxref\n{newest}\n%%EOF\n");
        file.Patch("##########", older.ToString("D10", CultureInfo.InvariantCulture));
        file.Patch("@@@@@@@@@@", At(text, 4).ToString("D10", CultureInfo.InvariantCulture));

        using var document = new PdfReader().Open(file.Bytes);
        Text(document.Reader.GetObject(new PdfObjectId(5, 0))).Should().Be("five");

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("new", "the chain keeps object 4 in use");

        if (another)
        {
            document.Reader.GetObject(new PdfObjectId(7, 0)).Should().Be(PdfNull.Instance, "nothing newer gives object 7 a row");
        }
    }

    /// <summary>Gives where the header of object <paramref name="number"/> lies in <paramref name="text"/>.</summary>
    private static long At(string text, int number) => text.IndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1;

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

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4000)]
    public void A_rebuild_after_the_chain_was_read_frees_what_a_later_table_deleted(int freeRows)
    {
        // The chain is read whole; object 5's row names bytes far from its header, and its load rebuilds the index. With
        // thousands of free rows more, the table outgrows the first window it is lexed in, and is lexed again in a larger one.
        using var document = new PdfReader().Open(LateRebuildFile(hybrid: false, freeRows));
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");

        Text(document.Reader.GetObject(new PdfObjectId(5, 0))).Should().Be("five");

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the rebuild honors the free row of the table the chain read whole");
    }

    [Fact]
    public void A_hybrid_tables_free_row_keeps_the_definition()
    {
        using var document = new PdfReader().Open(LateRebuildFile(hybrid: true));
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

        using var document = new PdfReader().Open(file.Bytes);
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

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance);
    }

    [Fact]
    public void A_guard_reached_reading_a_section_is_thrown_once_the_index_is_whole()
    {
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]");
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxStreamLength = 4 } };

        var open = () => new PdfReader(options).Open(file);

        open.Should().Throw<PdfLimitExceededException>();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void Only_the_newest_streams_the_section_count_allows_are_read_and_the_guard_reports_the_cut(int bound, bool freed)
    {
        // The older update frees object 4; the newer one gives it no row.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Raw(XRefStream(7, $"/Prev {freeing}", "[0 1]", Rows((0, 0, 0, 255)), "startxref\n999999\n%%EOF\n", file.Position));
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = bound } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(freed ? null : "old");
        var reports = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.LimitXRefSectionCount).ToList();

        if (bound < 3)
        {
            // The newest stream the guard leaves out, the original's where two are read, the freeing one's where one is.
            var report = reports.Should().ContainSingle().Subject;
            report.Position.Should().Be(bound == 1 ? freeing : original);
            report.Message.Should().Be(
                $"The rebuild's scan found more than {(bound == 1 ? "1 cross-reference stream" : "2 cross-reference streams")}; what the older ones free was not applied. Raise PdfReaderLimits.MaxXRefSectionCount to read past it.");
        }
        else
        {
            reports.Should().BeEmpty("every stream the scan found was read");
        }

        var open = () => new PdfReader(options with { ThrowOnLimit = true }).Open(file.Bytes);

        if (bound < 3)
        {
            open.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCodes.LimitXRefSectionCount);
        }
        else
        {
            open.Should().NotThrow();
        }
    }

    [Fact]
    public void A_scanned_stream_that_does_not_read_whole_ends_the_reading_and_the_guard_reports_nothing()
    {
        // The newest stream's data lacks its rows: the reading ends there, and what the guard leaves out older is not what
        // ended it.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Raw(XRefStream(7, $"/Prev {freeing}", "[0 2]", Rows((0, 0, 0, 255)), "startxref\n999999\n%%EOF\n", file.Position));
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 1 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Diagnostics.Contains(PdfDiagnosticCodes.LimitXRefSectionCount).Should().BeFalse();
    }

    [Theory]
    [InlineData(1UL, 0UL, 65_535UL, true)]
    [InlineData(1UL, 0UL, 65_536UL, false)]
    [InlineData(1UL, 0x8000_0000_0000_0000UL, 0UL, false)]
    [InlineData(1UL, 0UL, 0x8000_0000_0000_0000UL, false)]
    [InlineData(2UL, 1UL, 0UL, true)]
    [InlineData(2UL, 0UL, 0UL, false)]
    [InlineData(2UL, 0x7FFF_FFFFUL, 0UL, true)]
    [InlineData(2UL, 0x8000_0000UL, 0UL, false)]
    [InlineData(2UL, 1UL, 0x7FFF_FFFFUL, true)]
    [InlineData(2UL, 1UL, 0x8000_0000UL, false)]
    [InlineData(2UL, 1UL, 0x8000_0000_0000_0000UL, false)]
    [InlineData(0UL, 0UL, 0UL, true)]
    [InlineData(3UL, 0UL, 0UL, false)]
    [InlineData(255UL, 0UL, 0UL, false)]
    public void A_scanned_stream_frees_nothing_where_it_gives_a_row_the_chain_refuses_or_of_a_reserved_type(ulong type, ulong second, ulong third, bool frees)
    {
        // The update frees object 4, then gives object 9 a row of /W [1 8 8]; the tail names no section.
        var file = StreamFile(update: WideRows((0, 0, 1), (type, second, third)), index: "[4 1 9 1]", widths: "[1 8 8]");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(frees ? null : "old");
    }

    [Fact]
    public void A_refused_row_keeps_only_its_own_scanned_stream_from_freeing()
    {
        // The older update frees object 4; the newer one gives object 9 a row of a reserved type, and object 4 none.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Raw(XRefStream(7, $"/Prev {freeing}", "[9 1]", Rows((9, 3, 0, 0)), "startxref\n999999\n%%EOF\n", file.Position));

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the older update, which refuses no row, frees object 4");
    }

    [Theory]
    [InlineData(true, "old")]
    [InlineData(false, null)]
    public void A_scanned_stream_frees_nothing_in_a_file_whose_trailer_names_a_stream(bool hybrid, string? expected)
    {
        // The update's table, its tail naming no section, names through /XRefStm the stream before it, which frees object 4.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var stream = file.Position;
        file.Raw(XRefStream(6, string.Empty, "[4 1]", Rows((4, 0, 0, 1)), string.Empty, stream));
        file.Table(
            $"/Size 7 /Root 1 0 R /Prev {original}" + (hybrid ? $" /XRefStm {stream}" : string.Empty),
            subsections: "0 1\n0000000000 65535 f \n",
            tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_section_counts_guard_reports_the_scanned_streams_it_leaves_out_only_where_they_may_free(bool hybrid)
    {
        // Two streams before the update's table, the older one freeing object 4; the table names the newer through /XRefStm
        // in a hybrid file, where no scanned stream frees, so that the one the guard leaves out would free nothing either.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var older = file.Position;
        file.Raw(XRefStream(6, string.Empty, "[4 1]", Rows((4, 0, 0, 1)), string.Empty, older));
        var stream = file.Position;
        file.Raw(XRefStream(7, string.Empty, "[0 1]", Rows((0, 0, 0, 255)), string.Empty, stream));
        file.Table(
            $"/Size 8 /Root 1 0 R /Prev {original}" + (hybrid ? $" /XRefStm {stream}" : string.Empty),
            subsections: "0 1\n0000000000 65535 f \n",
            tail: "startxref\n999999\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 1 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Diagnostics.Contains(PdfDiagnosticCodes.LimitXRefSectionCount).Should().Be(!hybrid);
    }

    [Fact]
    public void The_section_counts_guard_reports_a_scanned_stream_left_out_at_the_files_first_byte()
    {
        // A file with no header whose first object is the older stream: the one the guard leaves out lies at position 0.
        var rest = new RevisionFile();
        rest.Raw("4 0 obj\n(old)\nendobj\n");
        rest.Raw(XRefStream(7, string.Empty, "[0 1]", Rows((0, 0, 0, 255)), "startxref\n999999\n%%EOF\n", 0));
        var file = Encoding.Latin1.GetBytes(
            XRefStream(6, string.Empty, "[4 1]", Rows((4, 0, 0, 1)), string.Empty, 0) + Encoding.Latin1.GetString(rest.Bytes)["%PDF-1.7\n".Length..]);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 1 } };

        using var document = new PdfReader(options).Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.LimitXRefSectionCount).Which.Position.Should().Be(0);
    }

    [Fact]
    public void A_scanned_stream_a_guard_cuts_frees_nothing()
    {
        // The update's data, eight bytes, is cut at four: the row for object 4 is lost.
        var file = StreamFile(update: Rows((0, 0, 0, 255), (4, 0, 0, 1)), index: "[0 1 4 1]");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 4 } };

        using var document = new PdfReader(options).Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_table_whose_trailer_a_guard_cut_frees_nothing()
    {
        // The update's trailer runs past MaxTrailerLength: what lies past the cut, an /XRefStm among it, is not known.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table(
            $"/Size 6 /Root 1 0 R /Prev {original} /Pad ({new string('x', 256)}) /XRefStm {original}",
            subsections: "4 2\n0000000000 00001 f \n0000000001 00000 n \n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = 128 } };

        using var document = new PdfReader(options).Open(file.Bytes);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Fact]
    public void A_table_whose_row_a_newer_table_refused_frees_nothing()
    {
        // The newest table refuses object 6's row, its generation past 65,535; the table before it frees object 4 and gives
        // object 6 a row, which the chain refuses.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var freeing = file.Table($"/Size 7 /Root 1 0 R /Prev {original}", subsections: "4 1\n0000000000 00001 f \n6 1\n0000000009 00000 n \n");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        file.Table($"/Size 7 /Root 1 0 R /Prev {freeing}", subsections: "5 2\n0000000001 00000 n \n0000000009 65536 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.Structure.Sections[1].RowsRefusedBefore.Should().BeTrue();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_rebuild_reads_no_section_again_once_every_number_asked_about_is_decided(bool frees)
    {
        // The newest table frees object 4, or frees nothing the rebuild defines; object 5's row, far from its header, rebuilds.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var newest = file.Table($"/Size 6 /Root 1 0 R /Prev {original}", subsections: (frees ? "4 2\n0000000000 00001 f \n" : "5 1\n") + "0000000001 00000 n \n");

        using var source = new RecordingSource(PdfFileSource.FromMemory(file.Bytes));
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        source.Reset();
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefRebuilt);
        Text(document.Reader.GetObject(Four)).Should().Be(frees ? null : "old");
        var starts = new List<long>();

        foreach (var (start, _) in source.Reads)
        {
            starts.Add(start);
        }

        starts.Should().NotContain(original, "the newest table decides object 4, the one number asked about");
        (!frees && starts.Contains(newest)).Should().BeFalse("where nothing is asked about, nothing is read again");
    }

    [Fact]
    public void A_guard_reached_reading_a_section_after_opening_ends_the_reading()
    {
        // The newest section, a stream the chain reads under MaxTrailerLength, is longer than MaxObjectLength: read again as
        // the rebuilt index serves it, it reaches the guard. The table before it frees object 4.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var freeing = file.Table($"/Size 5 /Root 1 0 R /Prev {original}", subsections: "4 1\n0000000000 00001 f \n");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var at = file.Position;
        var rows = Rows((5, 1, 1, 0));
        file.Raw(
            $"7 0 obj\n<< /Type /XRef /W [1 2 1] /Index [5 1] /Size 8 /Root 1 0 R /Prev {freeing} /Pad ({new string('x', 300)}) /Length {rows.Length} >>\n"
            + $"stream\n{rows}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n");
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxObjectLength = 200 } };

        using var document = new PdfReader(options).Open(file.Bytes);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the chain frees object 4");
        var load = () => document.Reader.GetObject(new PdfObjectId(5, 0));
        load.Should().Throw<PdfLimitExceededException>();

        Text(document.Reader.GetObject(Four)).Should().Be("old", "what the newest section gives is not known");
    }

    /// <summary>Gives the text of a string object, or null for anything else.</summary>
    private static string? Text(PdfObject value) => (value as PdfString)?.ToText();

    /// <summary>
    /// Writes the catalog, object 4 and cross-reference stream 5 indexing them, then cross-reference stream 6, whose
    /// rows of <paramref name="widths"/> are <paramref name="update"/>, under <paramref name="index"/>, after which <paramref name="after"/>
    /// is written and the tail names no section.
    /// </summary>
    private static byte[] StreamFile(string update, string index, string after = "", string widths = "[1 2 1]")
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        file.Raw(XRefStream(6, $"/Prev {original}", index, update, after + "startxref\n999999\n%%EOF\n", file.Position, widths));
        return file.Bytes;
    }

    /// <summary>
    /// Writes object 4, a table, object 5 past a long comment, and an update's table — hybrid or not — that frees object 4,
    /// places object 5 at offset 1, far from its header, and gives <paramref name="freeRows"/> free rows more from object 10 on.
    /// </summary>
    private static byte[] LateRebuildFile(bool hybrid, int freeRows = 0)
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var rows = new StringBuilder("0 1\n0000000004 65535 f \n4 2\n0000000000 00001 f \n0000000001 00000 n \n");

        if (freeRows > 0)
        {
            rows.Append(CultureInfo.InvariantCulture, $"10 {freeRows}\n").Insert(rows.Length, "0000000000 00000 f \n", freeRows);
        }

        file.Table(
            $"/Size {Math.Max(6, 10 + freeRows)} /Root 1 0 R /Prev {original}" + (hybrid ? $" /XRefStm {original}" : ""),
            subsections: rows.ToString());
        return file.Bytes;
    }

    /// <summary>Writes cross-reference stream <paramref name="number"/>, of <paramref name="widths"/>, its rows <paramref name="rows"/>.</summary>
    internal static string XRefStream(int number, string entries, string index, string rows, string tail, long at, string widths = "[1 2 1]") =>
        $"{number} 0 obj\n<< /Type /XRef /W {widths} /Index {index} /Size {number + 1} /Root 1 0 R {entries} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"
        + tail.Replace("{at}", at.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Gives the bytes of <c>/W [1 8 8]</c> rows: a type, then two eight-byte big-endian fields each.</summary>
    private static string WideRows(params (ulong Type, ulong Second, ulong Third)[] rows)
    {
        var text = new StringBuilder();

        foreach (var (type, second, third) in rows)
        {
            text.Append((char)type);

            foreach (var field in (ulong[])[second, third])
            {
                for (var shift = 56; shift >= 0; shift -= 8)
                {
                    text.Append((char)((field >> shift) & 0xFF));
                }
            }
        }

        return text.ToString();
    }

    /// <summary>Gives the bytes of <c>/W [1 2 1]</c> rows: a type, a two-byte field and a one-byte field each.</summary>
    internal static string Rows(params (int Number, int Type, long Second, int Third)[] rows)
    {
        var text = new StringBuilder();

        foreach (var (_, type, second, third) in rows)
        {
            text.Append((char)type).Append((char)((second >> 8) & 0xFF)).Append((char)(second & 0xFF)).Append((char)third);
        }

        return text.ToString();
    }
}
