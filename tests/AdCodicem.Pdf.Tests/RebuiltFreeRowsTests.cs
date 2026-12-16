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

    [Theory]
    [InlineData("")]
    [InlineData("junk before the header\n")]
    public void A_rebuild_after_the_chain_was_read_frees_what_a_later_stream_named_past_a_comment_deleted(string prefix)
    {
        // The update's stream is named where a comment before its header starts; its row for object 5, far from its header,
        // rebuilds the index. The chain's sections are where it read them, whatever precedes the header.
        var file = new RevisionFile(prefix);
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(6, "/Root 1 0 R");
        file.Raw(Padding + "5 0 obj\n(five)\nendobj\n");
        var named = file.Position;
        file.Raw("% the update\n");
        file.Raw(XRefStream(7, $"/Prev {original}", "[4 2]", Rows((4, 0, 0, 1), (5, 1, 1, 0)), "startxref\n{at}\n%%EOF\n", named));

        using var document = new PdfReader().Open(file.Bytes);
        Text(document.Reader.GetObject(new PdfObjectId(5, 0))).Should().Be("five");

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the rebuild honors the free row of the table the chain read whole");
    }

    [Fact]
    public void A_hybrid_tables_free_row_keeps_the_definition()
    {
        using var document = new PdfReader().Open(LateRebuildFile(hybrid: true));
        _ = document.Reader.GetObject(new PdfObjectId(5, 0));

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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
        var reports = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).ToList();

        if (bound < 3)
        {
            // The newest stream the guard leaves out, the original's where two are read, the freeing one's where one is.
            var report = reports.Should().ContainSingle().Subject;
            report.Position.Should().Be(bound == 1 ? freeing : original);
            report.Message.Should().Be(
                $"The rebuild's scan found more than {(bound == 1 ? "1 cross-reference section" : "2 cross-reference sections")}; what the older ones free was not applied. Raise PdfReaderLimits.MaxXRefSectionCount to read past it.");
        }
        else
        {
            reports.Should().BeEmpty("every stream the scan found was read");
        }

        var open = () => new PdfReader(options with { ThrowOnLimit = true }).Open(file.Bytes);

        if (bound < 3)
        {
            open.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitXRefSectionCount);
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
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitXRefSectionCount).Should().BeFalse();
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
        document.Reader.FreeingIncomplete.Should().Be(hybrid, "the stream's deletion is withheld in a hybrid file");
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
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitXRefSectionCount).Should().Be(!hybrid);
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
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).Which.Position.Should().Be(0);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefRebuilt);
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

    [Fact]
    public void A_rebuild_after_a_wrong_startxref_frees_what_a_later_table_deleted()
    {
        // The scan records where each table starts, and the rebuild reads the update's again (#815).
        var (file, update) = TableFile("4 1\n0000000000 00001 f \n");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ChainIndex.Should().BeNull();
        document.Reader.ScannedTables.Should().HaveCount(2).And.EndWith(update);
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the update deleted object 4 under its next generation");
        document.Reader.Index.TryGet(4, out var entry).Should().BeTrue();
        entry.Kind.Should().Be(XRefEntryKind.Free);
        document.Reader.FreeingIncomplete.Should().BeFalse();
        document.Reader.GetObject(new PdfObjectId(1, 0)).Should().BeOfType<PdfDictionary>("what no later section frees stays in use");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rebuild_decides_a_number_far_past_the_others_as_it_decides_theirs(bool kept)
    {
        // Object 900,000 lies far past what the rebuilt index finds in a slot: the newest table frees it, or keeps it in use
        // before an older table that frees it.
        var file = new RevisionFile();
        file.Raw("900000 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 900001 /Root 1 0 R");
        var freeing = file.Table($"/Size 900001 /Root 1 0 R /Prev {original}", subsections: "900000 1\n0000000000 00001 f \n", tail: "startxref\n999999\n%%EOF\n");

        if (kept)
        {
            file.Table($"/Size 900001 /Root 1 0 R /Prev {freeing}", subsections: "900000 1\n0000000009 00000 n \n", tail: "startxref\n999999\n%%EOF\n");
        }

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(new PdfObjectId(900_000, 0))).Should().Be(kept ? "old" : null);
        document.Reader.FreeingIncomplete.Should().BeFalse();
    }

    [Theory]
    [InlineData("4 1\n0000000000 00001 f\n", false)]
    [InlineData("4 1\n000000000 00001 f \n", false)]
    [InlineData("4 1\n0000000000 0001 f \n", false)]
    [InlineData("4 1\n0000000000  00001 f\n", false)]
    [InlineData("4 2\n0000000000 00001 f \r\n0000000001 00000 n \n", false)]
    [InlineData("4 1\n0000000000 00001 f \r\n", true)]
    [InlineData("4 2\n0000000000 00001 f \n0000000009 65536 n \n", false)]
    [InlineData("4 2\n0000000000 00001 f \n0000000009 65535 n \n", true)]
    [InlineData("5 1\n0000000009 65536 n \n4 1\n0000000000 00001 f \n", false)]
    public void A_table_the_scan_found_frees_nothing_where_a_row_is_out_of_its_20_bytes_or_one_the_chain_refuses(string subsections, bool frees)
    {
        // The update's free row for object 4 is written in 19 bytes, a short offset or generation, two spaces, or three bytes of
        // end of line a row of its subsection follows — which the last row of a subsection may end with —; or the update
        // gives object 5 a row in use past generation 65,535. The chain would mark the table so; the rebuild withholds what
        // it deletes, and says so.
        var (file, _) = TableFile(subsections);

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(frees ? null : "old");
        document.Reader.FreeingIncomplete.Should().Be(!frees, "a deletion withheld leaves what the updates deleted unknown");
    }

    [Theory]
    [InlineData("trailer\n(no dictionary)\n", false)]
    [InlineData("trailer\n<< /Size 5 /Root 1 0 R >>\n", true)]
    [InlineData("trailer\n<< /Size 5 /Root 1 0 R\n", true)]
    public void A_table_the_scan_found_frees_nothing_where_its_trailer_keyword_is_followed_by_no_dictionary(string trailer, bool frees)
    {
        // The update's trailer keyword, at the end of the file, is followed by a string, or by a dictionary the end of the file
        // leaves unclosed, as the chain takes one; the original's startxref names no section.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw("xref\n4 1\n0000000000 00001 f \n" + trailer);

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(frees ? null : "old");
        document.Reader.FreeingIncomplete.Should().Be(!frees);
    }

    [Theory]
    [InlineData(true, "old")]
    [InlineData(false, null)]
    public void A_table_the_scan_found_whose_trailer_names_a_stream_past_what_the_rebuild_merged_frees_nothing(bool hybrid, string? expected)
    {
        // The update's trailer runs past the 64 KB the rebuild merges of it, under a raised MaxTrailerLength, before /XRefStm:
        // the merged trailer does not make the file a hybrid one, but the table's own does, read in a window of its own.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Raw(
            $"xref\n4 1\n0000000000 00001 f \ntrailer\n<< /Size 5 /Root 1 0 R /Pad ({new string('x', 70_000)})"
            + (hybrid ? $" /XRefStm {original}" : string.Empty) + " >>\nstartxref\n999999\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = 128 * 1024 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.GetRaw(PdfName.XRefStm).Should().BeNull("the merge never reached the key");
        Text(document.Reader.GetObject(Four)).Should().Be(expected);
        document.Reader.FreeingIncomplete.Should().Be(hybrid);
    }

    [Theory]
    [InlineData(1024, 2_000)]
    [InlineData(128 * 1024, 200_000)]
    public void A_table_the_scan_found_whose_trailer_runs_past_the_guard_frees_nothing_and_the_guard_reports_it(int bound, int pad)
    {
        // The update's trailer runs past MaxTrailerLength: within the bytes the table's window holds, or past a window of its own.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R");
        var update = file.Position;
        file.Raw($"xref\n4 1\n0000000000 00001 f \ntrailer\n<< /Size 5 /Root 1 0 R /Pad ({new string('x', pad)}) >>\nstartxref\n999999\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = bound } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue();
        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitTrailer).Subject;
        report.Position.Should().Be(update + "xref\n4 1\n0000000000 00001 f \n".Length);
        report.Message.Should().StartWith($"The trailer of the cross-reference table the rebuild's scan found at offset {update} runs past ");
        report.Message.Should().EndWith("what the table and the older sections free was not applied. Raise PdfReaderLimits.MaxTrailerLength to read past it.");

        var open = () => new PdfReader(options with { ThrowOnLimit = true }).Open(file.Bytes);
        open.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitTrailer);
    }

    [Fact]
    public void A_table_the_scan_found_that_runs_past_the_guard_frees_nothing_and_the_guard_reports_it()
    {
        var (file, update) = TableFile("4 2\n0000000000 00001 f \n0000000001 00000 n \n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionLength = 40 } };

        using var document = new PdfReader(options).Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue();
        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitXRefSectionLength).Subject;
        report.Position.Should().Be(update);
        report.Message.Should().Be(
            "The cross-reference table the rebuild's scan found runs past 40 bytes; what it and the older sections free was not applied. Raise PdfReaderLimits.MaxXRefSectionLength to read past it.");

        var open = () => new PdfReader(options with { ThrowOnLimit = true }).Open(file);
        open.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitXRefSectionLength);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("", 600)]
    [InlineData("junk before the header\n", 600)]
    public void A_table_the_chain_read_and_a_guard_cut_is_reported_once_where_the_rebuild_reads_it_again(string prefix, int spaces)
    {
        // Startxref names a table the guard cuts before its first row, or white space before it: the chain reports it where it
        // was named and gives no index; the rebuild, reading the table again, reaches the same guard from the same keyword,
        // whatever precedes the header.
        var file = new RevisionFile(prefix);
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var named = file.Position;
        file.Raw(new string(' ', spaces));
        file.Table("/Size 5 /Root 1 0 R", tail: $"startxref\n{named}\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionLength = 8 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.FreeingIncomplete.Should().BeFalse("no update follows a single revision");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitXRefSectionLength);
    }

    [Theory]
    [InlineData("4 1\n0000000000 00001 x \n")]
    [InlineData("4 2\n0000000000 00001 f \n")]
    public void A_newer_table_the_scan_found_that_does_not_read_whole_leaves_the_older_sections_undecided(string subsections)
    {
        // The older update, a stream, frees object 4; the newer one, a table, breaks off its rows.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        var freeing = file.Position;
        file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
        file.Table($"/Size 7 /Root 1 0 R /Prev {freeing}", subsections: subsections, tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old", "what the newer update gives object 4 is not known");
        document.Reader.FreeingIncomplete.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tables_and_streams_the_scan_found_are_read_newest_first_in_the_order_of_the_file(bool tableLast)
    {
        // An update frees object 4, and a later one, of the other kind, gives it back where the original wrote it.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var old = Encoding.Latin1.GetString(file.Bytes).IndexOf("4 0 obj", StringComparison.Ordinal);
        var freeing = file.Position;
        var giving = $"4 1\n{old:D10} 00000 n \n";

        if (tableLast)
        {
            file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
            file.Table($"/Size 7 /Root 1 0 R /Prev {freeing}", subsections: giving, tail: "startxref\n999999\n%%EOF\n");
        }
        else
        {
            file.Table($"/Size 5 /Root 1 0 R /Prev {original}", subsections: "4 1\n0000000000 00001 f \n");
            file.Raw(XRefStream(6, $"/Prev {freeing}", "[4 1]", Rows((4, 1, old, 0)), "startxref\n999999\n%%EOF\n", file.Position));
        }

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old", "the newest section gives object 4 back");
        document.Reader.FreeingIncomplete.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, true, true)]
    public void The_section_count_bounds_the_tables_and_streams_the_scan_found_together(int bound, bool tableLeftOut, bool freed)
    {
        // An update frees object 4 — a table, or a stream —, and a later one of the other kind gives it no row; with a stream
        // as the original, the bound of 3 reads every section.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = tableLeftOut ? file.Stream(5, "/Root 1 0 R") : file.Table("/Size 5 /Root 1 0 R");
        var freeing = file.Position;

        if (tableLeftOut)
        {
            file.Table($"/Size 6 /Root 1 0 R /Prev {original}", subsections: "4 1\n0000000000 00001 f \n");
            file.Raw(XRefStream(7, $"/Prev {freeing}", "[0 1]", Rows((0, 0, 0, 255)), "startxref\n999999\n%%EOF\n", file.Position));
        }
        else
        {
            file.Raw(XRefStream(6, $"/Prev {original}", "[4 1]", Rows((4, 0, 0, 1)), "startxref\n{at}\n%%EOF\n", freeing));
            file.Table($"/Size 7 /Root 1 0 R /Prev {freeing}", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = bound } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(freed ? null : "old");
        var reports = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).ToList();

        if (bound == 1)
        {
            reports.Should().ContainSingle().Which.Position.Should().Be(freeing, "the newest section left out is the freeing one");
            document.Reader.FreeingIncomplete.Should().BeTrue();
        }
        else if (bound == 2)
        {
            reports.Should().ContainSingle().Which.Position.Should().Be(original);
        }
        else
        {
            reports.Should().BeEmpty();
            document.Reader.FreeingIncomplete.Should().BeFalse();
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void The_scan_keeps_the_newest_tables_the_section_count_reads_and_the_one_it_leaves_out(int bound)
    {
        // Twelve tables, each an update: the scan keeps between bound + 1 and twice that many, the newest.
        var file = new RevisionFile();
        var tables = new List<long> { file.Table("/Size 4 /Root 1 0 R") };

        for (var update = 1; update < 12; update++)
        {
            tables.Add(file.Table($"/Size 4 /Root 1 0 R /Prev {tables[^1]}", subsections: "0 1\n0000000000 65535 f \n", tail: update == 11 ? "startxref\n999999\n%%EOF\n" : "startxref\n{at}\n%%EOF\n"));
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = bound } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        var kept = document.Reader.ScannedTables;
        kept.Count.Should().BeInRange(bound + 1, 2 * (bound + 1));
        kept.Should().Equal(tables[^kept.Count..]);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).Which.Position.Should().Be(tables[^(bound + 1)]);
    }

    [Fact]
    public void A_table_at_the_file_s_first_byte_is_one_the_scan_found()
    {
        // A table before the header, then the document and its table, which startxref does not name: the rebuild reads both,
        // of two revisions, and frees nothing; the page nothing lists is judged.
        var file = new RevisionFile("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 1 >>\n");
        file.Raw("4 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(2).And.StartWith(0L);
        document.Reader.FreeingIncomplete.Should().BeFalse();
        new Validation.PdfValidator().Validate(document).Contains(Validation.PdfValidationRuleId.PageTreePageOrphaned).Should().BeTrue();
    }

    [Fact]
    public void Scanned_trailers_let_the_older_half_go_once_they_hold_twice_what_they_keep()
    {
        // At a bound of 3 they keep 4 at least, 8 at most: the ninth table lets the four oldest go.
        var trailers = new ScannedTrailers(3);

        for (var position = 0L; position < 8; position++)
        {
            trailers.AddTable(position);
        }

        trailers.Tables.Should().Equal(0L, 1L, 2L, 3L, 4L, 5L, 6L, 7L);
        trailers.AddTable(8);
        trailers.Tables.Should().Equal(4L, 5L, 6L, 7L, 8L);
    }

    [Fact]
    public void A_rebuild_from_the_scan_s_memo_keeps_the_newest_tables_the_section_count_reads_and_the_one_it_leaves_out()
    {
        // Twelve tables, the newest giving object 3 an offset far from its header: the scan's memo, built while the chain's
        // index serves the document, keeps the newest tables as a rebuild's scan does, and the rebuild object 3 sets off
        // takes them from it.
        var file = new RevisionFile();
        var tables = new List<long> { file.Table("/Size 4 /Root 1 0 R") };

        for (var update = 1; update < 12; update++)
        {
            tables.Add(file.Table($"/Size 4 /Root 1 0 R /Prev {tables[^1]}", subsections: "0 1\n0000000000 65535 f \n" + (update == 11 ? "3 1\n0000005000 00000 n \n" : "")));
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 3 } };

        using var document = new PdfReader(options).Open(file.Bytes);
        var memo = document.Reader.GetScanMemo();

        document.WasRepaired.Should().BeFalse();
        memo.Trailers.Should().NotBeNull();
        memo.Trailers!.Tables.Count.Should().BeInRange(4, 8);
        document.Reader.GetObject(new PdfObjectId(3, 0)).Should().BeOfType<PdfDictionary>();
        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().Equal(tables[^memo.Trailers.Tables.Count..]);
    }

    [Fact]
    public void The_tables_of_a_file_attached_cut_before_its_startxref_whose_length_a_rebuild_cannot_confirm_are_its_own()
    {
        // As below, but the attached file lost what follows its table's trailer: the scan reads into its data, up to its first
        // endstream, and takes its table for none of the document's.
        var attached = new HandWrittenFile(version: "1.5");
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        attached.Table(3, objects, "/Size 3 /Root 1 0 R");
        var data = Encoding.Latin1.GetString(attached.Bytes);
        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Type /EmbeddedFile /Length 5 >>\nstream\n" + data[..data.LastIndexOf("startxref", StringComparison.Ordinal)] + "endstream"),
        };
        var table = file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n"));

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().Equal(table);
    }

    [Fact]
    public void Scanned_trailers_keep_every_table_where_the_section_count_is_unbounded()
    {
        var trailers = new ScannedTrailers(int.MaxValue);

        for (var position = 0L; position < 10; position++)
        {
            trailers.AddTable(position);
        }

        trailers.Tables.Should().Equal(0L, 1L, 2L, 3L, 4L, 5L, 6L, 7L, 8L, 9L);
    }

    [Theory]
    [InlineData("% xref\n", 1)]
    [InlineData("(xref)\n", 1)]
    [InlineData("startxref\n", 1)]
    [InlineData("/xref\n", 1)]
    [InlineData("xrefs\n", 1)]
    [InlineData("%%EOFxref\n0 0\ntrailer\n<< >>\n", 2)]
    public void The_scan_takes_an_xref_keyword_for_a_table_only_where_a_load_lexes_it(string between, int tables)
    {
        // Between object 4 and the update's table: a comment, a string, the end of startxref, a name, a longer word, or the
        // keyword glued to an end-of-file marker.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n" + between);
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(tables);
    }

    [Fact]
    public void The_tables_of_a_file_attached_whole_whose_length_a_rebuild_cannot_confirm_are_its_own()
    {
        // Stream 3 holds a PDF whose trailer is a classic table, under a direct length too short, and startxref names no
        // section: the scan takes the attached file's table for none of the document's, as its trailer (#354).
        var attached = new HandWrittenFile(version: "1.5");
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        attached.Table(3, objects, "/Size 3 /Root 1 0 R");
        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Type /EmbeddedFile /Length 5 >>\nstream\n" + Encoding.Latin1.GetString(attached.Bytes) + "endstream"),
        };
        var table = file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n"));

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().Equal(table);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_trailer_keyword_no_table_the_scan_found_ends_at_leaves_the_deletions_unknown_past_one_revision(bool update, bool incomplete)
    {
        // A file whose trailer keyword follows no table, and, with an update, one whose table's xref keyword is damaged.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\ntrailer\n<< /Size 5 /Root 1 0 R >>\n");

        if (update)
        {
            file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        }

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(update ? 1 : 0);
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Fact]
    public void A_table_and_a_stream_the_scan_found_of_one_revision_leave_the_deletions_known_where_the_table_ends_at_the_trailer_keyword()
    {
        // One trailer keyword, one stream: past one revision, every trailer keyword ends a table read whole.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Stream(5, "/Root 1 0 R");
        file.Table($"/Size 6 /Root 1 0 R /Prev {original}", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.FreeingIncomplete.Should().BeFalse();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
    }

    [Theory]
    [InlineData("0 2\n0000000000 65535 f \ntrailer\n<< /Size 5 /Root 1 0 R >>\n", false, false)]
    [InlineData("0 1\n0000000000 65535 f \n", false, false)]
    [InlineData("0 2\n0000000000 65535 f \ntrailer\n<< /Size 5 /Root 1 0 R >>\n", true, true)]
    [InlineData("0 1\n0000000000 65535 f \n", true, true)]
    public void A_table_the_scan_found_that_does_not_read_whole_leaves_the_deletions_unknown_past_one_revision(string rest, bool update, bool incomplete)
    {
        // The newest table declares a row it lacks, or the file ends before its trailer; with or without an older revision.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");

        if (update)
        {
            file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        }

        file.Raw("xref\n" + rest);

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().Be(incomplete, "no update follows a single revision");
    }

    [Fact]
    public void A_document_read_through_its_chain_notes_no_table_the_scan_found()
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeFalse();
        document.Reader.ScannedTables.Should().BeEmpty();
    }

    [Theory]
    [InlineData("4 1\n0000000000 00001 f \n4 1\n0000000009 00000 n \n", null)]
    [InlineData("4 1\n0000000009 00000 n \n4 1\n0000000000 00001 f \n", "old")]
    public void A_table_the_scan_found_that_gives_a_number_twice_is_decided_by_its_first_row(string subsections, string? expected)
    {
        var (file, _) = TableFile(subsections);

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be(expected);
    }

    [Theory]
    [InlineData("9 0 obj\n<< /Linearized 1 /L 2000 /H [0 0] /O 3 /E 0 /N 1 /T 0 >>\nendobj\n", false)]
    [InlineData("9 0 obj\n<</H[0 0]/O 3/Linearized 1.0/L 2000>>\nendobj\n", false)]
    [InlineData("9 0 obj\n<< /H [/Linearized 1] /L 2000 >>\nendobj\n", true)]
    [InlineData("9 0 obj\n<< /Type /Example /Name /Linearized >>\nendobj\n", true)]
    [InlineData("9 0 obj\n(Linearized 1)\nendobj\n", true)]
    [InlineData("8 0 obj\n(before)\nendobj\n9 0 obj\n<< /Linearized 1 >>\nendobj\n", true)]
    [InlineData("", true)]
    [InlineData("9 0 obj\n[/Linearized 1]\nendobj\n", true)]
    [InlineData("9 0 obj\n<< /A 1 >>\n<< /Linearized 1 >>\nendobj\n", true)]
    [InlineData("9 0 obj\n<< /X /Linearized [/Linearized 1] >>\nendobj\n", true)]
    [InlineData("9 0 obj\n<< /X /Linearized >>\nendobj\n/Linearized 1\n", true)]
    public void A_linearized_file_s_first_page_section_and_its_main_one_are_one_revision(string first, bool incomplete)
    {
        // The first object, then the first-page table and its trailer, the document's objects, and the main table, cut among its
        // rows: a linearized file is one revision, whatever key its dictionary gives first; any other file, two — one whose
        // table no object precedes, or whose first object gives /Linearized no number among its own keys. Object 5 takes the
        // file past a kilobyte.
        var file = new RevisionFile(objects: false);
        file.Raw(first);
        file.Table("/Size 10 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw(RevisionFile.Objects + $"4 0 obj\n(old)\nendobj\n5 0 obj\n({new string('x', 2048)})\nendobj\n");
        file.Raw("xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ChainIndex.Should().BeNull();
        document.Reader.ScannedTables.Should().HaveCount(2);
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Theory]
    [InlineData(994, false)]
    [InlineData(995, true)]
    public void A_linearization_dictionary_is_looked_for_within_a_kilobyte_of_its_header(int pad, bool incomplete)
    {
        // As above, the number /Linearized gives the 1,024th byte from the first object's header, or the 1,025th.
        var file = new RevisionFile(objects: false);
        file.Raw($"9 0 obj\n<< /P ({new string('x', pad)}) /Linearized 1 >>\nendobj\n");
        file.Table("/Size 10 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw(RevisionFile.Objects + "4 0 obj\n(old)\nendobj\n");
        file.Raw("xref\n0 5\n0000000000 65535 f \n0000000009 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Theory]
    [InlineData("9 0 obj\n<< /Linearized 1 /L 2000 >>\nendobj\n", false)]
    [InlineData("9 0 obj\n<< /Type /Example >>\nendobj\n", true)]
    public void A_linearized_file_s_first_page_stream_and_its_main_one_are_one_revision(string first, bool incomplete)
    {
        // As above with cross-reference streams, the first-page stream indexing the first object and itself, and an object
        // stream among the document's objects; the main stream's widths do not read.
        var file = new RevisionFile(objects: false);
        file.Raw(first);
        file.Stream(10, "/Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw(RevisionFile.Objects + "4 0 obj\n(old)\nendobj\n5 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 9 >>\nstream\n6 0 (six)\nendstream\nendobj\n");
        file.Raw("11 0 obj\n<< /Type /XRef /W [1 2] /Index [4 1] /Size 12 /Root 1 0 R /Length 4 >>\nstream\n\u0000\u0000\u0000\u0001\nendstream\nendobj\n"
            + "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedCrossReferenceStreams.Should().HaveCount(2);
        document.Reader.Index.TryGet(6, out var six).Should().BeTrue();
        six.Kind.Should().Be(XRefEntryKind.Compressed);
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Fact]
    public void A_linearized_file_of_the_corpus_cut_in_its_main_table_leaves_the_deletions_known()
    {
        // Distiller 6 writes /H before /Linearized; the file is cut halfway from its main table's xref keyword to its trailer.
        var bytes = File.ReadAllBytes(Corpus.PathOf("vendor/us-federal/distiller6-cdc-west-nile-chinese-traditional.pdf"));
        var text = Encoding.Latin1.GetString(bytes);
        var xref = text.LastIndexOf("xref", text.LastIndexOf("trailer", StringComparison.Ordinal), StringComparison.Ordinal);
        var cut = (xref + text.IndexOf("trailer", xref, StringComparison.Ordinal)) / 2;

        using var document = new PdfReader().Open(bytes.AsSpan(..cut).ToArray());

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(2);
        document.Reader.FreeingIncomplete.Should().BeFalse("the first-page section and the main one are one revision");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_hybrid_file_s_table_and_its_stream_are_one_revision(bool hybrid, bool incomplete)
    {
        // A cross-reference stream, then a table whose rows break off, whose trailer names the stream or not.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var stream = file.Stream(5, "/Root 1 0 R", tail: "");
        file.Table(
            "/Size 6 /Root 1 0 R" + (hybrid ? $" /XRefStm {stream}" : ""),
            subsections: "0 2\n0000000000 65535 f \n",
            tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Fact]
    public void A_table_the_scan_found_whose_trailer_runs_into_the_newer_section_frees_nothing()
    {
        // The update that frees object 4 leaves its trailer's dictionary open up to a newer update's table.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw("xref\n4 1\n0000000000 00001 f \ntrailer\n<< /Size 5 /Root 1 0 R\n");
        file.Table("/Size 5 /Root 1 0 R", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(3);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue("a deletion withheld leaves what the updates deleted unknown");
    }

    [Fact]
    public void A_table_the_scan_found_whose_trailer_its_window_cuts_and_runs_into_the_newer_section_frees_nothing()
    {
        // The update that frees object 4 has rows enough that its window ends inside its trailer's dictionary, which runs open,
        // past a long comment, up to a newer update's table: read again from its keyword, it is still open there.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        var rows = new StringBuilder("4 1\n0000000000 00001 f \n10 3200\n").Insert(0, "xref\n");
        rows.Insert(rows.Length, "0000000000 00000 f \n", 3200);
        rows.Append("trailer\n<< /Size 3210 /Root 1 0 R\n%").Append('x', 2048).Append('\n');
        file.Raw(rows.ToString());
        file.Table("/Size 5 /Root 1 0 R", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue("a deletion withheld leaves what the updates deleted unknown");
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitTrailer);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void A_table_the_scan_found_whose_trailer_the_newer_section_closes_off_at_the_guard_s_bound_frees_nothing_unreported(int past, bool reported)
    {
        // The update that frees object 4 leaves its trailer's dictionary open for MaxTrailerLength bytes from its keyword, or
        // one more, up to a newer update's table: what runs into the newer section at the bound is no guard's to report.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        const string open = "\n<< /Size 5 /Root 1 0 R\n%";
        file.Raw("xref\n4 1\n0000000000 00001 f \ntrailer" + open + new string('x', 1024 + past - open.Length - 1) + "\n");
        file.Table("/Size 5 /Root 1 0 R", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = 1024 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue();
        document.Diagnostics.Any(d => d.Code == PdfDiagnosticCode.LimitTrailer).Should().Be(reported);
    }

    [Fact]
    public void A_hybrid_file_s_table_whose_trailer_runs_past_the_guard_is_read_no_further_than_its_rows()
    {
        // The update's trailer names the stream, then runs past MaxTrailerLength: in a hybrid file the table frees nothing,
        // and its trailer is not read again, so the guard is not reached.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var stream = file.Stream(5, "/Root 1 0 R", tail: "");
        file.Raw($"xref\n4 1\n0000000000 00001 f \ntrailer\n<< /Size 6 /Root 1 0 R /XRefStm {stream} /Pad ({new string('x', 2000)}) >>\nstartxref\n999999\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = 1024 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitTrailer);
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(60, true)]
    public void A_table_the_chain_read_and_a_guard_cut_leaves_the_deletions_unknown_in_a_rebuild_whatever_the_scan_found(int bound, bool incomplete)
    {
        // The one table marks object 4 free under its own generation, which deletes nothing, and gives object 3 an offset far
        // from its header, which rebuilds the index once read; a guard cuts the table past those two rows, or not. The chain's
        // sections are what the rebuild reads again, and what a cut one deletes is unknown, though the scan found one revision.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", subsections: "4 1\n0000000000 00000 f \n3 1\n0000005000 00000 n \n0 1\n0000000000 65535 f \n1 2\n0000000009 00000 n \n0000000009 00000 n \n");
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionLength = bound } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Reader.GetObject(new PdfObjectId(3, 0)).Should().BeOfType<PdfDictionary>();
        document.WasRepaired.Should().BeTrue();
        document.Reader.ChainIndex.Should().NotBeNull();
        document.Reader.ScannedTables.Should().ContainSingle();
        document.Reader.FreeingIncomplete.Should().Be(incomplete);
    }

    [Fact]
    public void A_table_the_scan_found_whose_rows_run_into_the_newer_section_frees_nothing_unreported()
    {
        // The update that frees object 4 writes no trailer: its rows run up to a newer update's table, where its reading ends.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        file.Raw("xref\n4 1\n0000000000 00001 f \n");
        file.Table("/Size 5 /Root 1 0 R", subsections: "0 1\n0000000000 65535 f \n", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(3);
        Text(document.Reader.GetObject(Four)).Should().Be("old");
        document.Reader.FreeingIncomplete.Should().BeTrue();
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitXRefSectionLength);
    }

    [Fact]
    public void An_xref_keyword_no_subsection_follows_in_data_whose_length_a_rebuild_cannot_confirm_ends_no_reading()
    {
        // Past the update that frees object 4, a stream whose length is too short holds the word xref, which the scan takes for
        // a table's keyword: it gives nothing, and the reading goes on to the update.
        var file = StreamFile(
            update: Rows((0, 0, 0, 255), (4, 0, 0, 1)),
            index: "[0 1 4 1]",
            after: "9 0 obj\n<< /Length 1 >>\nstream\nBT (see) Tj xref ET\nendstream\nendobj\n");

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().ContainSingle();
        document.Reader.GetObject(Four).Should().Be(PdfNull.Instance, "the update deleted object 4 under its next generation");
        document.Reader.FreeingIncomplete.Should().BeFalse();
    }

    /// <summary>
    /// Writes object 4, the original table, and an update's table of <paramref name="subsections"/>, whose tail names no section;
    /// gives the file and where the update's table starts.
    /// </summary>
    private static (byte[] File, long Update) TableFile(string subsections)
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(old)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var update = file.Table($"/Size 6 /Root 1 0 R /Prev {original}", subsections: subsections, tail: "startxref\n999999\n%%EOF\n");
        return (file.Bytes, update);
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
