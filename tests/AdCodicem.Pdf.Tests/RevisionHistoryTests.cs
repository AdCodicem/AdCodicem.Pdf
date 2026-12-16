using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The revision history (M04 slice 2): the sections the chain recorded grouped into revisions — hybrid pairs, linearized
/// pairs, empty updates —, each revision's end found past its last-written section, the bytes past the newest, and the
/// unreliable history of a rebuilt index.
/// </summary>
public sealed class RevisionHistoryTests
{
    private const string Objects = RevisionFile.Objects;

    [Fact]
    public void A_file_saved_once_is_one_revision_that_ends_with_the_file()
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeTrue();
        history.TrailingBytes.Should().Be(0);
        var revision = history.Revisions.Should().ContainSingle().Subject;
        revision.Index.Should().Be(0);
        revision.End.Should().Be(file.Bytes.Length);
        revision.StartXRef.Should().Be(table);
        revision.Sections.Should().Equal(new PdfXRefSection(table, PdfXRefSectionKind.Table));
        revision.Trailer!.GetRaw(PdfName.Size).Should().Be(PdfInteger.Create(4));
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n")]
    [InlineData("")]
    public void A_revision_ends_past_its_marker_and_the_line_end_after_it(string lineEnd)
    {
        // With no line end, the update is glued to the marker, as update-glued-to-eof-marker writes it.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R", tail: $"startxref\n{{at}}\n%%EOF{lineEnd}");
        var end = file.Position;
        file.Raw("4 0 obj\n(update)\nendobj\n");
        var second = file.Table("/Size 5 /Root 1 0 R /Prev " + first, rows: [(4, end)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Select(revision => revision.End).Should().Equal(end, file.Bytes.Length);
        history.Revisions.Select(revision => revision.Sections[0].Offset).Should().Equal(first, second);
        history.Revisions.Select(revision => revision.Index).Should().Equal(0, 1);
        history.IsReliable.Should().BeTrue();
    }

    [Fact]
    public void Cross_reference_streams_end_their_revisions_past_their_data()
    {
        // The stream's data holds bytes that spell %%EOF: the search starts past the data, never inside it.
        var file = new RevisionFile();
        var first = file.Stream(5, "/Root 1 0 R", junk: "%%EOF");
        var end = file.Position;
        var second = file.Stream(6, "/Root 1 0 R /Prev " + first);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(2);
        history.Revisions[0].End.Should().Be(end);
        history.Revisions[1].End.Should().Be(file.Bytes.Length);
        history.Revisions[1].Sections.Should().Equal(new PdfXRefSection(second, PdfXRefSectionKind.Stream));
        history.Revisions[1].StartXRef.Should().Be(second);
    }

    [Fact]
    public void A_hybrid_table_and_its_stream_are_one_section()
    {
        var file = new RevisionFile();
        var stream = file.Stream(5, "", tail: "");
        var table = file.Table("/Size 6 /Root 1 0 R /XRefStm " + stream);

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions.Should().ContainSingle().Subject;

        revision.Sections.Should().Equal(new PdfXRefSection(table, PdfXRefSectionKind.HybridTable, stream));
        revision.End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void A_stream_two_tables_name_belongs_to_the_older_ones_revision()
    {
        // A writer that copies /XRefStm into the next trailer names the older revision's stream again. Both tables name it;
        // the stream lies before the newer table, which ends its own revision.
        var file = new RevisionFile();
        var stream = file.Stream(5, "", tail: "");
        var first = file.Table("/Size 6 /Root 1 0 R /XRefStm " + stream);
        var end = file.Position;
        var second = file.Table($"/Size 6 /Root 1 0 R /Prev {first} /XRefStm {stream}", rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(2);
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(first, PdfXRefSectionKind.HybridTable, stream));
        history.Revisions[1].Sections.Should().Equal(new PdfXRefSection(second, PdfXRefSectionKind.HybridTable, stream));
        history.Revisions.Select(revision => revision.End).Should().Equal(end, file.Bytes.Length);
    }

    [Fact]
    public void A_linearized_files_two_sections_are_one_revision_and_an_update_after_them_another()
    {
        // The first-page section at the head names through /Prev the main section written past it, as a linearized file
        // writes them: one save. Its startxref 0 and marker end nothing. The update names the first-page section.
        var file = new RevisionFile(objects: false);
        var main = 0L;
        var firstPage = file.Table("/Size 4 /Root 1 0 R /Prev MAINOFFSET", rows: [], tail: "startxref\n0\n%%EOF\n");
        file.Raw(Objects);
        main = file.Table("/Size 4", rows: [(1, -1), (2, -1), (3, -1)]);
        var end = file.Position;
        file.Patch("MAINOFFSET", main.ToString("D10", CultureInfo.InvariantCulture));
        var update = file.Table("/Size 4 /Root 1 0 R /Prev " + firstPage, rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        var reports = new List<PdfProgress>();
        var history = document.GetRevisions(new SynchronousProgress(reports.Add));

        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Enumerating, 3, 3), "a unit is a section, not a revision");
        history.Revisions.Should().HaveCount(2);
        history.Revisions[0].Sections.Should().Equal(
            new PdfXRefSection(firstPage, PdfXRefSectionKind.Table), new PdfXRefSection(main, PdfXRefSectionKind.Table));
        history.Revisions[0].End.Should().Be(end);
        history.Revisions[0].Trailer!.ContainsKey(PdfName.Root).Should().BeTrue("the newest section's trailer, the first page's");
        history.Revisions[1].Sections.Should().Equal(new PdfXRefSection(update, PdfXRefSectionKind.Table));
        history.IsReliable.Should().BeTrue();
    }

    [Fact]
    public void An_empty_update_written_right_after_another_table_is_a_revision_and_ends_the_one_before_where_it_starts()
    {
        // Word writes an update's table, then an empty table that names it, one marker after both.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var objectAt = file.Position;
        file.Raw("4 0 obj\n(update)\nendobj\n");
        var update = file.Table("/Size 5 /Root 1 0 R /Prev " + original, rows: [(4, objectAt)], tail: "");
        var empty = file.Table("/Size 5 /Root 1 0 R /Prev " + update, rows: [], subsections: "0 0\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Select(revision => revision.Sections[0].Offset).Should().Equal(original, update, empty);
        history.Revisions.Select(revision => revision.End).Should().Equal(objectAt, empty, file.Bytes.Length);
        history.Revisions[1].StartXRef.Should().BeNull("no startxref stands between the two tables");

        var glued = new RevisionFile();
        var first = glued.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n");
        var next = glued.Position;
        glued.Raw("4 0 obj\n(update)\nendobj\n");
        glued.Table("/Size 5 /Root 1 0 R /Prev " + first, rows: [(4, next)]);
        using var other = new PdfReader().Open(glued.Bytes);
        other.GetRevisions().Revisions[0].Should().Match<PdfRevision>(revision => revision.End == next && revision.StartXRef == first);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Bytes_past_the_newest_revision_are_counted_and_reported()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        var end = file.Position;
        file.Raw("junk after the marker\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.TrailingBytes.Should().Be(file.Bytes.Length - end);
        history.Revisions[0].End.Should().Be(end);
        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionTrailingBytes).Subject;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Information);
        report.Position.Should().Be(end);
        report.Message.Should().Be("22 bytes past the end of the newest revision belong to none.");
    }

    [Fact]
    public void A_section_the_chain_leaves_out_lies_past_the_newest_revisions_end()
    {
        // handwritten-dual-startxref's shape: a second table after the first's trailer, which startxref does not reach.
        var file = new RevisionFile();
        var reached = file.Table("/Size 4 /Root 1 0 R", tail: "");
        var leftOut = file.Position;
        file.Table("/Size 4 /Root 1 0 R", tail: $"startxref\n{reached}\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.End.Should().Be(leftOut);
        history.TrailingBytes.Should().Be(file.Bytes.Length - leftOut);
    }

    [Theory]
    [InlineData("startxref\n{at}\n(not a marker)\n%%EOF\n")]
    [InlineData("startxref\n{at}\n")]
    [InlineData("")]
    [InlineData("5 x\n%%EOF\n")]
    [InlineData("startxref 1.5 2.5\n%%EOF\n")]
    [InlineData("startxref\n{at}\n%%")]
    [InlineData("startxref\n{at} 0 obj\n%%EOF\n")]
    [InlineData("endobj 0 obj\n%%EOF\n")]
    [InlineData("/endobj\n%%EOF\n")]
    [InlineData("5 x obj\n%%EOF\n")]
    public void A_revision_whose_marker_is_not_right_after_its_section_has_no_end(string tail)
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R", tail: tail);
        var trailer = Encoding.Latin1.GetString(file.Bytes).IndexOf("trailer", StringComparison.Ordinal);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.End.Should().BeNull();
        history.Revisions[0].StartXRef.Should().BeNull("no end follows the startxref");
        history.TrailingBytes.Should().Be(0);
        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound).Subject;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(trailer);
        report.Message.Should().Be($"Revision 0 has no end: no %%EOF marker follows its last cross-reference section, read from offset {trailer}.");
        _ = table;
    }

    [Theory]
    [InlineData(1100, "")]
    [InlineData(0, "% a comment of 1,500 bytes ")]
    [InlineData(3 * RevisionHistoryReader.TailWindow, "% ")]
    public void A_marker_past_any_amount_of_white_space_and_comments_ends_the_revision(int spaces, string comment)
    {
        // ISO 32000 allows comments wherever white space is: between startxref's offset and the marker, any amount of either.
        var file = new RevisionFile();
        var lines = comment.Length == 0 ? string.Empty : comment + new string('c', 1500 - comment.Length) + "\n";
        var table = file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n" + new string(' ', spaces) + lines + lines + "%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions[0];

        revision.End.Should().Be(file.Bytes.Length);
        revision.StartXRef.Should().Be(table);
        document.Diagnostics.Should().NotContain(report => report.Code == PdfDiagnosticCode.RevisionEndNotFound);
    }


    [Fact]
    public void A_marker_inside_the_trailers_strings_or_a_comment_is_not_taken_for_the_end()
    {
        // The trailer is long enough to be read again in a larger window; its strings and a comment before the marker hold
        // what a byte search would take for the end.
        var file = new RevisionFile();
        var padding = new string('x', 9000);
        file.Table($"/Size 4 /Root 1 0 R /Junk (%%EOF) /Long ({padding}) /Nested << /Deeper << /A 1 >> >>", tail: "startxref\n{at}\n% %%EOF? no\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void A_startxref_a_byte_early_still_ends_the_revision_and_is_kept_as_written()
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{early}\n%%EOF\n");
        file.Patch("{early}", (table - 1).ToString(CultureInfo.InvariantCulture));

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions.Should().ContainSingle().Subject;

        revision.StartXRef.Should().Be(table - 1);
        revision.Sections.Should().Equal(new PdfXRefSection(table, PdfXRefSectionKind.Table));
        revision.End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void Positions_count_the_bytes_before_the_header()
    {
        var file = new RevisionFile(prefix: "junk\n");
        var table = file.Table("/Size 4 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions[0];

        revision.Sections[0].Offset.Should().Be(table + 5);
        revision.StartXRef.Should().Be(table, "as written, counted from the header");
        revision.End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void A_prev_that_names_nothing_leaves_a_missing_section_and_an_unreliable_history()
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R /Prev 999999");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions.Should().HaveCount(2);
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(999999, PdfXRefSectionKind.Missing));
        history.Revisions[0].End.Should().BeNull();
        history.Revisions[0].Trailer.Should().BeNull();
        history.Revisions[1].Sections[0].Offset.Should().Be(table);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound, "a missing section has nothing to search from");
    }

    [Fact]
    public void A_prev_that_is_no_offset_leaves_a_missing_section_with_no_offset()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R /Prev /Name");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(-1, PdfXRefSectionKind.Missing));
    }

    [Fact]
    public void A_loop_in_the_chain_makes_the_history_unreliable()
    {
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R /Prev SECONDOFFS");
        var second = file.Table("/Size 4 /Root 1 0 R /Prev " + first, rows: []);
        file.Patch("SECONDOFFS", second.ToString("D10", CultureInfo.InvariantCulture));

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions.Should().HaveCount(2);
    }

    [Fact]
    public void A_chain_longer_than_the_section_count_guard_makes_the_history_unreliable()
    {
        var file = new RevisionFile();
        var previous = file.Table("/Size 4 /Root 1 0 R");

        for (var update = 0; update < 3; update++)
        {
            previous = file.Table("/Size 4 /Root 1 0 R /Prev " + previous, rows: []);
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 2 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions.Should().HaveCount(2);
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount);
    }

    [Fact]
    public void A_rebuilt_index_gives_a_history_reconstructed_from_the_trailers_its_scan_found()
    {
        // The startxref names nothing: the index is rebuilt as the document opens, and each trailer and cross-reference
        // stream the scan meets is a revision of its own, in the order of the file.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "");
        var end = file.Position;
        var stream = file.Stream(5, "/Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeTrue();
        history.IsReliable.Should().BeFalse();
        history.Revisions.Should().HaveCount(2);
        var trailer = Encoding.Latin1.GetString(file.Bytes).IndexOf("trailer", StringComparison.Ordinal);
        history.Revisions[0].Sections.Should().Equal([new PdfXRefSection(trailer, PdfXRefSectionKind.Table)], "the trailer keyword is all the scan records of a table");
        history.Revisions[0].End.Should().Be(end, "the stream's header is the next save's first bytes");
        history.Revisions[0].Trailer.Should().BeNull();
        history.Revisions[1].Sections.Should().Equal(new PdfXRefSection(stream, PdfXRefSectionKind.Stream));
        history.Revisions[1].End.Should().Be(file.Bytes.Length, "the stream the scan found is read where it lies, and its marker follows its data");
    }

    [Fact]
    public void A_rebuilt_history_ends_each_stream_indexed_revision_past_the_marker_after_its_data()
    {
        // Both revisions are indexed by cross-reference streams, and the newest startxref names nothing (#812): each revision
        // ends past the %%EOF its stream's data is followed by, as a table-indexed one ends past the marker its trailer is.
        var file = new RevisionFile();
        var original = file.Stream(4, "/Root 1 0 R");
        var end = file.Position;
        file.Raw("5 0 obj\n(update)\nendobj\n");
        file.Stream(6, $"/Root 1 0 R /Prev {original}", tail: "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeTrue();
        history.IsReliable.Should().BeFalse();
        history.Revisions.Select(revision => revision.End).Should().Equal(end, file.Bytes.Length);
        history.Revisions.Select(revision => revision.StartXRef).Should().Equal(original, 999_999);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(0L)]
    public void No_stream_is_read_at_a_place_outside_the_file(long pastEnd)
    {
        var file = new RevisionFile();
        file.Stream(4, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var at = pastEnd < 0 ? pastEnd : document.Reader.Source.Length + pastEnd;

        RevisionDefinitions.StreamAt(document.Reader, at).Should().BeNull();
    }

    [Fact]
    public void A_rebuilt_history_holds_at_most_the_newest_sections_the_section_count_guard_allows()
    {
        var file = new RevisionFile();

        for (var save = 0; save < 4; save++)
        {
            file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 3 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(3);
        history.Revisions[^1].End.Should().Be(file.Bytes.Length);
    }

    [Theory]
    [InlineData("TTTT", 3, 0)]
    [InlineData("TSTT", 2, 1)]
    [InlineData("STTT", 2, 1)]
    [InlineData("STT", 2, 0)]
    [InlineData("TSS", 2, 0)]
    public void A_rebuilt_history_cut_by_the_section_count_guard_reports_it_at_the_newest_section_left_out(string layout, int bound, int leftOut)
    {
        // T a table and S a cross-reference stream, each its own save, after which startxref names nothing: the history is
        // reconstructed from what the rebuild's scan found, and the guard reports where the newest it leaves out starts —
        // a table's trailer keyword, or a stream's header —, whichever kind remains older than it (#835).
        var (bytes, starts) = Saves(layout);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = bound } };
        using var document = new PdfReader(options).Open(bytes);
        var before = document.Diagnostics.Count(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount);
        var limits = document.Diagnostics.LimitsReached;

        var history = document.GetRevisions();
        document.GetRevisions();

        history.Revisions.Should().HaveCount(bound);
        history.IsReliable.Should().BeFalse();
        var reported = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).Skip(before).ToList();
        reported.Should().ContainSingle("the history is read once, and kept");
        reported[0].Position.Should().Be(starts[leftOut]);
        reported[0].Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        reported[0].Message.Should().Contain("PdfReaderLimits.MaxXRefSectionCount");
        document.Diagnostics.LimitsReached.Should().Be(limits + 1, "the history's report is a guard's, counted as one");
    }

    [Theory]
    [InlineData("TTT")]
    [InlineData("TST")]
    public void A_rebuilt_history_the_section_count_guard_holds_whole_reports_nothing(string layout)
    {
        var (bytes, _) = Saves(layout);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = layout.Length } };
        using var document = new PdfReader(options).Open(bytes);
        var before = document.Diagnostics.Count(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount);

        document.GetRevisions().Revisions.Should().HaveCount(layout.Length);

        document.Diagnostics.Count(d => d.Code == PdfDiagnosticCode.LimitXRefSectionCount).Should().Be(before);
    }

    [Fact]
    public void A_rebuilt_history_cut_by_the_section_count_guard_throws_when_the_document_asks_and_keeps_nothing()
    {
        // The newest table's subsection declares a row more than it gives, the same number of bytes written: the rebuild's
        // reading of the tables for what they free ends there, short of the guard (#815), and only the history reaches it.
        var (bytes, starts) = Saves("TTTT");
        var newest = Encoding.Latin1.GetString(bytes).LastIndexOf("xref\n0 1\n", StringComparison.Ordinal) + "xref\n0 ".Length;
        bytes[newest] = (byte)'2';
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 3 }, ThrowOnLimit = true };
        using var document = new PdfReader(options).Open(bytes);
        document.Reader.FreeingIncomplete.Should().BeTrue();
        var reports = document.Diagnostics.Count;

        var read = () => document.GetRevisions();

        var thrown = read.Should().Throw<PdfLimitExceededException>().Which;
        thrown.Code.Should().Be(PdfDiagnosticCode.LimitXRefSectionCount);
        thrown.Position.Should().Be(starts[0]);
        read.Should().Throw<PdfLimitExceededException>("nothing was kept, and the next call reads the history again");
        document.Diagnostics.Count.Should().Be(reports, "a call that throws reports nothing");
    }

    /// <summary>
    /// Writes one save for each letter of <paramref name="layout"/> — <c>T</c> a classic table, <c>S</c> a cross-reference
    /// stream —, each followed by a <c>startxref</c> that names nothing, and gives where each starts as the rebuilt history
    /// records it: a table's trailer keyword, a stream's header.
    /// </summary>
    private static (byte[] Bytes, long[] Starts) Saves(string layout)
    {
        var file = new RevisionFile();
        var starts = new long[layout.Length];
        const string Tail = "startxref\n999999\n%%EOF\n";

        for (var save = 0; save < layout.Length; save++)
        {
            if (layout[save] == 'S')
            {
                starts[save] = file.Stream(4 + save, "/Root 1 0 R", tail: Tail);
            }
            else
            {
                var at = file.Table("/Size 4 /Root 1 0 R", rows: [], tail: Tail);
                starts[save] = Encoding.Latin1.GetString(file.Bytes).IndexOf("trailer", (int)at, StringComparison.Ordinal);
            }
        }

        return (file.Bytes, starts);
    }

    [Fact]
    public void A_rebuilt_history_builds_only_the_newest_sections_whatever_the_scan_met()
    {
        // A hundred thousand trailer keywords after a startxref that names nothing: the history holds the newest eight, and
        // what reading it allocates follows them, not the file.
        var text = new StringBuilder("%PDF-1.7\n").Append(Objects);

        for (var keyword = 0; keyword < 100_000; keyword++)
        {
            text.Append("trailer\n");
        }

        text.Append("trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        var bytes = Encoding.Latin1.GetBytes(text.ToString());
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 8 } };

        var allocated = Allocations.Least(
            () => new PdfReader(options).Open(bytes),
            document =>
            {
                using (document)
                {
                    return document!.GetRevisions();
                }
            },
            out _,
            out var history);

        history.Should().NotBeNull();
        history!.Revisions.Should().HaveCount(8);
        history.Revisions[^1].End.Should().Be(bytes.Length);
        allocated.Should().BeLessThan(64 * 1024);
    }

    [Fact]
    public void An_offset_no_long_holds_after_startxref_still_stands_before_the_marker()
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R /Prev 999999", tail: "startxref\n99999999999999999999999999\n%%EOF\n");
        var previous = file.Table($"/Size 4 /Root 1 0 R /Prev {table}", rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        var revision = history.Revisions.Single(each => each.Sections[0].Offset == table);
        revision.End.Should().Be(previous);
        revision.StartXRef.Should().BeNull();
    }

    [Fact]
    public void A_stream_two_tables_name_written_past_the_older_table_ends_the_older_revision()
    {
        // The older table names a stream written past it, which the newer table names again: the stream is the older
        // revision's, whose end then lies past it, where the newer table starts.
        var file = new RevisionFile();
        var first = file.Table("/Size 6 /Root 1 0 R /XRefStm STREAMOFFS");
        var stream = file.Stream(5, "", tail: "");
        file.Patch("STREAMOFFS", stream.ToString("D10", CultureInfo.InvariantCulture));
        var second = file.Table($"/Size 6 /Root 1 0 R /Prev {first} /XRefStm {stream}", rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Select(revision => revision.End).Should().Equal(second, file.Bytes.Length);
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(first, PdfXRefSectionKind.HybridTable, stream));
    }

    [Fact]
    public void A_hybrid_table_whose_stream_is_not_found_names_none()
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R /XRefStm 99999");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.Sections.Should().Equal(new PdfXRefSection(table, PdfXRefSectionKind.HybridTable));
        history.IsReliable.Should().BeTrue("the revisions the /Prev chain names are all there");
    }

    [Fact]
    public void A_limit_that_ends_the_chain_makes_the_history_unreliable_and_its_cut_trailer_reports_no_missing_end()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var middle = file.Table($"/Size 4 /Root 1 0 R /Prev {original} /Padding ({new string('x', 200)})", rows: []);
        file.Table("/Size 4 /Root 1 0 R /Prev " + middle, rows: []);

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = 128 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.LimitTrailer);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound, "the limit's report says why");
    }

    [Fact]
    public void A_table_read_without_its_trailer_makes_the_history_unreliable()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R", tail: "");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var cut = text[..text.LastIndexOf("<<", StringComparison.Ordinal)] + "startxref\n" + original + "\n%%EOF\n";
        var update = Encoding.Latin1.GetByteCount(cut);
        var bytes = Encoding.Latin1.GetBytes(cut + $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 4 /Root 1 0 R /Prev {original} >>\nstartxref\n{update}\n%%EOF\n");

        using var document = new PdfReader().Open(bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions[0].End.Should().BeNull();
        history.Revisions[^1].End.Should().Be(bytes.Length);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound, "a table read without its trailer has nothing to search from");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void A_marker_at_the_windows_edge_ends_the_revision_with_its_line_end(int beyond)
    {
        // The marker starts at the window's last bytes, or at its very last one, and its line end past it.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "");
        var trailerEnd = file.Position - 1;
        var padding = RevisionHistoryReader.TailWindow - beyond - 2;
        file.Raw(new string(' ', padding) + "%%EOF\r\n");

        using var document = new PdfReader(new PdfReaderOptions()).Open(file.Bytes);
        var revision = document.GetRevisions().Revisions[0];

        revision.End.Should().Be(file.Bytes.Length, $"the trailer ends at {trailerEnd}");
    }

    [Fact]
    public void A_token_the_tail_window_cuts_leaves_the_end_unknown()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n/" + new string('a', RevisionHistoryReader.TailWindow) + "\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().BeNull();
    }

    [Theory]
    [InlineData("<< /Size 4 /Root 1 0 R /Open (", "")]
    [InlineData("<< /Size 4 /Root 1 0 R /Open << /A 1", "")]
    public void A_rebuilt_table_whose_trailer_never_closes_has_no_end(string trailer, string tail)
    {
        // The trailer runs to the end of the file, past windows read again larger: no end, and nothing thrown.
        var text = "%PDF-1.7\n" + Objects + "trailer\n<< /Size 4 /Root 1 0 R >>\n" + new string(' ', 5000) + "trailer\n" + trailer + new string('x', 9000) + tail;
        var bytes = Encoding.Latin1.GetBytes(text);

        using var document = new PdfReader().Open(bytes);
        var history = document.GetRevisions();

        history.IsReliable.Should().BeFalse();
        history.Revisions[^1].End.Should().BeNull();
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound);
    }

    [Fact]
    public void A_rebuilt_trailer_that_ends_the_file_has_no_end()
    {
        var bytes = Encoding.Latin1.GetBytes("%PDF-1.7\n" + Objects + "trailer\n<< /Size 4 /Root 1 0 R >>");

        using var document = new PdfReader().Open(bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.End.Should().BeNull();
    }

    [Theory]
    [InlineData(128, 1, 0, true)]
    [InlineData(128, 1, 1, false)]
    [InlineData(128, 60, 0, true)]
    [InlineData(128, 60, 1, false)]
    [InlineData(5000, 1, 0, true)]
    [InlineData(5000, 1, 1, false)]
    public void A_rebuilt_trailer_is_read_again_within_the_trailer_guard_its_keyword_and_their_lead(int guard, int lead, int past, bool ends)
    {
        // The scan bounds no trailer: one is read again in the trailer guard's bytes, plus its keyword's and the 64 of white
        // space allowed before its dictionary, in windows that double up to that bound. A trailer that ends at the bound ends
        // its revision; one a byte longer does not, though the file goes on.
        var bound = guard + "trailer".Length + 64;
        var prefix = "<< /Size 4 /Root 1 0 R /P (";
        var dictionary = prefix + new string('x', bound + past - "trailer".Length - lead - prefix.Length - ") >>".Length) + ") >>";
        var text = "%PDF-1.7\n" + Objects + "trailer\n<< /Size 4 /Root 1 0 R >>\n" + "trailer" + new string(' ', lead) + dictionary + "\nstartxref\n999999\n%%EOF\n";
        var bytes = Encoding.Latin1.GetBytes(text);

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxTrailerLength = guard } }).Open(bytes);
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeTrue();
        history.Revisions[^1].End.Should().Be(ends ? bytes.Length : null);
    }

    [Fact]
    public void A_trailer_a_source_cuts_short_after_opening_leaves_the_revision_without_an_end()
    {
        // The source gives fewer bytes than the file's length promises: the trailer is not read again in larger windows.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        var trailer = Encoding.Latin1.GetString(file.Bytes).IndexOf("trailer", StringComparison.Ordinal);
        using var source = new CutShortSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        source.CutAt(trailer + 20);

        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.End.Should().BeNull();
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound && d.Position == trailer);
    }

    [Theory]
    [InlineData(4086, 0)]
    [InlineData(4087, 0)]
    [InlineData(5000, 0)]
    [InlineData(0, 5000)]
    public void A_trailer_whose_white_space_runs_past_the_first_window_is_read_again_in_a_larger_one(int lead, int inside)
    {
        // White space before the dictionary, or inside it, ends the first window: the lexer meets the window's end between
        // tokens, and the trailer is read again. A dictionary whose << takes the first window's last two bytes is read in it; one whose << the window's edge parts
        // is read again.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R" + new string(' ', inside));
        file.Patch("trailer\n<< ", "trailer" + new string(' ', lead + 1) + "<< ");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().ContainSingle().Which.End.Should().Be(file.Bytes.Length);
    }

    [Theory]
    [InlineData(16, true)]
    [InlineData(17, false)]
    public void A_tail_ends_its_revision_within_its_token_count(int keywords, bool ends)
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: string.Concat(Enumerable.Repeat("endobj\n", keywords)) + "%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().Be(ends ? file.Bytes.Length : null);
    }

    [Theory]
    [InlineData("%%EOF")]
    [InlineData("%%EOF\r")]
    public void A_marker_that_ends_the_file_ends_the_revision_with_what_line_end_it_has(string marker)
    {
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n" + marker);

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions[0];

        revision.End.Should().Be(file.Bytes.Length);
        revision.StartXRef.Should().Be(table);
    }

    [Theory]
    [InlineData(-6)]
    [InlineData(-5)]
    [InlineData(-4)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void A_marker_a_windows_edge_parts_ends_the_revision(int beyond)
    {
        // The marker starts a few bytes before a window's last byte, at it, or past it: it is read whole in the next window.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "");
        file.Raw(new string(' ', RevisionHistoryReader.TailWindow + beyond) + "%%EOF\r\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().Be(file.Bytes.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("junk")]
    public void Padding_after_the_last_marker_is_the_revisions_and_what_follows_it_trails(string after)
    {
        // NUL bytes are white space: a writer padding the file after its last marker leaves nothing past the revision's end.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        var padded = file.Position + 3000;
        file.Raw(new string('\0', 3000) + after);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions[0].End.Should().Be(padded);
        history.TrailingBytes.Should().Be(after.Length);
    }


    [Theory]
    [InlineData(-6)]
    [InlineData(-5)]
    [InlineData(-3)]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void An_object_header_a_windows_edge_parts_ends_the_revision_where_it_starts(int beyond)
    {
        // An object's header whose obj keyword reaches a window's end, which may be objX cut, or whose generation the edge
        // parts, is read again whole in the next window, and ends the revision where it starts.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "");
        const string Header = "1111 0 obj";
        var padding = RevisionHistoryReader.TailWindow + "%%EOF\r\n".Length - Header.Length - 1 + beyond;
        var header = file.Position + padding;
        file.Raw(new string(' ', padding) + Header + "\n(next)\nendobj\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().Be(header);
    }

    [Fact]
    public void An_update_a_stale_prev_skips_is_reported_as_no_revisions()
    {
        // A third save whose /Prev names the first's table: the second save's update lies between two revisions, in neither.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var skipped = file.Position;
        file.Raw("4 0 obj\n(skipped)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {first}", rows: [(4, skipped)]);
        var third = file.Position;
        file.Raw("5 0 obj\n(third)\nendobj\n");
        file.Table($"/Size 6 /Root 1 0 R /Prev {first}", rows: [(5, third)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(2);
        history.IsReliable.Should().BeTrue("each revision's end stands");
        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Subject;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(skipped);
        report.Message.Should().Be(
            $"{third - skipped} bytes between the end of revision 0 and the first byte revision 1 wrote belong to no revision: no section of the history indexes the first of them, as for an update the cross-reference chain skips.");
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(8)]
    public void An_update_whose_first_row_is_a_few_bytes_off_leaves_no_byte_unattributed(int off)
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var four = file.Position;
        file.Raw("4 0 obj\n(new)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four + off)]);

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(2);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    public void A_row_that_names_the_white_space_before_an_updates_first_header_leaves_no_byte_unattributed(int early)
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Raw(new string(' ', early));
        var four = file.Position;
        file.Raw("4 0 obj\n(new)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four - early)]);

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(2);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Fact]
    public void An_update_written_as_a_cross_reference_stream_leaves_no_byte_unattributed()
    {
        var file = new RevisionFile();
        var original = file.Stream(4, "/Root 1 0 R");
        file.Raw("5 0 obj\n(update)\nendobj\n");
        file.Stream(6, $"/Root 1 0 R /Prev {original}");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(2);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stream_every_table_names_is_read_a_bounded_number_of_times(bool first)
    {
        // Every hybrid table names one padded cross-reference stream, the first revision's or the last's, and each update
        // leaves an orphan before its own object: the stream is read twice at most, never once a revision.
        const int Saves = 60;
        const int Padding = 20_000;
        var file = new RevisionFile();
        var named = first ? file.Stream(5, "", tail: "", junk: new string('\0', Padding)).ToString("D8", CultureInfo.InvariantCulture) : "SSSSSSSS";
        var previous = file.Table($"/Size 6 /Root 1 0 R /XRefStm {named}");

        for (var save = 0; save < Saves; save++)
        {
            file.Raw($"{10 + save} 0 obj\n(orphan)\nendobj\n");
            var own = file.Position;
            file.Raw($"4 0 obj\n({save})\nendobj\n");
            previous = file.Table($"/Size {11 + save} /Root 1 0 R /Prev {previous} /XRefStm {named}", rows: [(4, own)]);
        }

        if (!first)
        {
            var stream = file.Stream(5, $"/Prev {previous}", junk: new string('\0', Padding));
            file.Patch("SSSSSSSS", stream.ToString("D8", CultureInfo.InvariantCulture));
        }

        using var source = new RecordingSource(IO.PdfFileSource.FromMemory(file.Bytes));
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        source.Reset();

        _ = document.GetRevisions();

        source.BytesRead.Should().BeLessThan(((Saves + 2) * 8_192L) + (4L * Padding), "the stream is read twice at most, not once a revision");
    }

    [Fact]
    public void A_stream_revisions_whose_ends_run_out_of_order_all_hold_is_read_for_its_first_byte_once()
    {
        // A revision whose /Prev names a section past the newer one's spans much of the file: ends alternate low and high, and
        // every high revision's bytes hold the one stream its table names, read for the first byte once all the same.
        const int Padding = 20_000;
        var file = new RevisionFile();
        var stream = file.Stream(5, "", tail: "", junk: new string('\0', Padding));
        var table = file.Table($"/Size 6 /Root 1 0 R /XRefStm {stream}");
        var length = file.Bytes.Length;
        using var source = new RecordingSource(IO.PdfFileSource.FromMemory(file.Bytes));
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        const int Revisions = 40;
        var ends = new long[Revisions];
        var sections = new IReadOnlyList<PdfXRefSection>[Revisions];

        for (var i = 0; i < Revisions; i++)
        {
            ends[i] = i % 2 == 0 ? 1 : length;
            sections[i] = [new PdfXRefSection(table, PdfXRefSectionKind.HybridTable, stream)];
        }

        var definitions = new RevisionDefinitions(document.Reader, new RevisionBoundaries(ends, true, ends, sections));
        source.Reset();

        for (var i = 1; i < Revisions; i++)
        {
            _ = definitions.FirstPlacedFrom(i, ends[i - 1], ends[i]);
        }

        source.BytesRead.Should().BeLessThan(3L * Padding, "the stream and the table are read once, not once a revision");
    }

    [Fact]
    public void The_gaps_read_no_more_than_their_budget_and_a_spent_budget_finds_nothing()
    {
        // Gaps that overlap, from revisions whose ends run out of file order, are read up to the file's length in all.
        using var source = IO.PdfFileSource.FromMemory(Encoding.ASCII.GetBytes(new string(' ', 100) + "% comment\n" + new string(' ', 100) + "x"));
        var budget = 1_000L;

        RevisionHistoryReader.FirstWritten(source, 0, 211, ref budget).Should().Be(210, "the first byte past white space and comments");
        budget.Should().Be(790);

        budget = 50;
        RevisionHistoryReader.FirstWritten(source, 0, 211, ref budget).Should().Be(211, "a gap the budget stops before its first byte finds none");
        budget.Should().Be(0);

        RevisionHistoryReader.FirstWritten(source, 0, 211, ref budget).Should().Be(211, "nothing is read once the budget is spent");
        budget.Should().Be(0);
    }

    [Fact]
    public void Gaps_given_out_of_order_and_overlapping_are_each_named_by_the_first_span_that_reaches_a_row()
    {
        // Revisions whose ends run out of file order give gaps out of order; one spans the others.
        var file = new RevisionFile();
        var four = file.Position;
        file.Raw("4 0 obj\n(four)\nendobj\n");
        var table = file.Table("/Size 5 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var sections = new IReadOnlyList<PdfXRefSection>[] { [], [new PdfXRefSection(table, PdfXRefSectionKind.Table)] };
        var definitions = new RevisionDefinitions(document.Reader, new RevisionBoundaries([table - 1, file.Bytes.Length], true, null, sections));

        var named = definitions.NamedNear([(table, 0, 1), (four, four - 5, 1), (four + 100, four + 50, 1)], 8);

        named.Should().Equal(false, true, false);
    }

    [Fact]
    public void A_keyword_a_windows_edge_parts_is_read_again_in_the_next()
    {
        // startxref starts at a window's last bytes: read again whole, it stands where it may, and the marker after ends the revision.
        var file = new RevisionFile();
        var table = file.Table("/Size 4 /Root 1 0 R", tail: new string(' ', RevisionHistoryReader.TailWindow - 4) + "startxref\n{at}\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);
        var revision = document.GetRevisions().Revisions[0];

        revision.End.Should().Be(file.Bytes.Length);
        revision.StartXRef.Should().Be(table);
    }

    [Fact]
    public void The_tails_read_no_more_than_their_budget_and_a_spent_budget_finds_no_end()
    {
        // Tails that overlap, of sections a chain names inside another's tail, are read up to the file's length in all.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "");
        var from = file.Position;
        file.Raw("startxref\n9\n" + new string(' ', 3 * RevisionHistoryReader.TailWindow) + "%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);
        var budget = (long)file.Bytes.Length;

        RevisionHistoryReader.FindMarker(document.Reader, from, ref budget, out var startXRef, out _).Should().Be(file.Bytes.Length);
        startXRef.Should().Be(9);
        budget.Should().Be(from);

        budget = RevisionHistoryReader.TailWindow + 100;
        RevisionHistoryReader.FindMarker(document.Reader, from, ref budget, out _, out _).Should().BeNull("the budget runs out in the white space");
        budget.Should().Be(0);

        RevisionHistoryReader.FindMarker(document.Reader, from, ref budget, out _, out _).Should().BeNull("nothing is read once the budget is spent");
        budget.Should().Be(0);

        // A marker past the budget but within the window that reaches it is not read either.
        var near = new RevisionFile();
        near.Table("/Size 4 /Root 1 0 R", tail: "");
        var start = near.Position;
        near.Raw("startxref\n9\n" + new string(' ', 200) + "%%EOF\n");
        using var nearby = new PdfReader().Open(near.Bytes);
        budget = 100;
        RevisionHistoryReader.FindMarker(nearby.Reader, start, ref budget, out _, out _).Should().BeNull("the marker lies past the budget");
    }

    [Fact]
    public void A_comment_a_carriage_return_ends_in_a_gap_leaves_what_follows_it_unattributed()
    {
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        file.Raw("% a comment\r");
        var junk = file.Position;
        file.Raw("junk past a row's reach\n");
        var four = file.Position;
        file.Raw("4 0 obj\n(update)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {first}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        _ = document.GetRevisions();

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Which.Position.Should().Be(junk);
    }

    [Fact]
    public void A_row_a_revision_gives_an_older_object_neither_starts_it_nor_names_its_gap()
    {
        // The skipped update's gap, and the third save's table naming object 3 where the first save wrote it: that row lies
        // before the gap, and names neither the gap nor the third save's first byte.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var three = Encoding.Latin1.GetString(file.Bytes).IndexOf("3 0 obj", StringComparison.Ordinal);
        var skipped = file.Position;
        file.Raw("4 0 obj\n(skipped)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {first}", rows: [(4, skipped)]);
        var third = file.Position;
        file.Raw("5 0 obj\n(third)\nendobj\n");
        file.Table($"/Size 6 /Root 1 0 R /Prev {first}", rows: [(3, three), (5, third)]);

        using var document = new PdfReader().Open(file.Bytes);
        _ = document.GetRevisions();

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Which.Position.Should().Be(skipped);
    }

    [Fact]
    public void A_gap_that_starts_where_a_later_revisions_stream_does_is_no_skipped_update()
    {
        // Word's layout: before the second save's own object, the stream only the third save's /XRefStm names, which indexes an
        // object elsewhere and not itself.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var stream = file.Position;
        const string Rows = "\u0001\u0000\u0009";
        file.Raw($"9 0 obj\n<< /Type /XRef /W [1 2 0] /Index [7 1] /Size 10 /Length {Rows.Length} >>\nstream\n{Rows}\nendstream\nendobj\n");
        var four = file.Position;
        file.Raw("4 0 obj\n(second)\nendobj\n");
        var second = file.Table($"/Size 5 /Root 1 0 R /Prev {first}", rows: [(4, four)]);
        file.Table($"/Size 10 /Root 1 0 R /Prev {second} /XRefStm {stream}", rows: [], subsections: "0 0\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(3);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Fact]
    public void A_row_an_earlier_revision_gives_names_no_later_revisions_gap()
    {
        // The third save's table names object 11 where the fourth save's skipped bytes later stand: a row of an earlier
        // revision than the gap's names nothing in it, and both skipped updates are reported.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var orphan = file.Position;
        file.Raw("10 0 obj\n(orphan)\nendobj\n");
        var four = file.Position;
        file.Raw("4 0 obj\n(second)\nendobj\n");
        var second = file.Table($"/Size 11 /Root 1 0 R /Prev {first}", rows: [(4, four)]);
        var five = file.Position;
        file.Raw("5 0 obj\n(third)\nendobj\n");
        var third = file.Table($"/Size 12 /Root 1 0 R /Prev {second}", rows: [(5, five), (11, 999_999_999)]);
        var forward = file.Position;
        file.Raw("11 0 obj\n(named by the third save)\nendobj\n");
        var six = file.Position;
        file.Raw("6 0 obj\n(fourth)\nendobj\n");
        file.Table($"/Size 12 /Root 1 0 R /Prev {third}", rows: [(6, six)]);
        file.Patch("0999999999 00000 n", forward.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n");

        using var document = new PdfReader().Open(file.Bytes);
        _ = document.GetRevisions();

        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Select(d => d.Position).Should().Equal(orphan, forward);
    }

    [Fact]
    public void A_table_past_its_revisions_end_gives_nothing_however_far_past_it_lies()
    {
        // A table more than 2 GiB past the end it is read against: the distance does not wrap into a window that reads it.
        var small = new RevisionFile();
        small.Table("/Size 4 /Root 1 0 R");
        var far = (long)int.MaxValue + 4096;
        var table = Encoding.ASCII.GetBytes("xref\n0 2\n0000000000 65535 f \n0000000050 00000 n \ntrailer\n<< /Size 2 >>\n");
        using var source = new FarSource(small.Bytes, far, table);
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        IReadOnlyList<PdfXRefSection>[] sections = [[], [new PdfXRefSection(far, PdfXRefSectionKind.Table)]];
        var definitions = new RevisionDefinitions(document.Reader, new RevisionBoundaries([100, far + 200], true, null, sections));

        definitions.FirstPlacedFrom(1, 0, 100).Should().Be(far, "the table lies past the end it is read against: only where it starts counts");
    }

    /// <summary>A file of a small document, white space, and a table <c>far</c> into it, then the document's tail again.</summary>
    private sealed class FarSource(byte[] start, long far, byte[] table) : IO.PdfFileSource
    {
        private readonly byte[] _tail = start[Encoding.Latin1.GetString(start).LastIndexOf("startxref", StringComparison.Ordinal)..];

        public override long Length => far + table.Length + _tail.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            for (var i = 0; i < buffer.Length; i++)
            {
                var at = offset + i;
                buffer[i] = at < start.Length ? start[at]
                    : at >= far && at < far + table.Length ? table[at - far]
                    : at >= far + table.Length && at < Length ? _tail[at - far - table.Length]
                    : (byte)' ';
            }

            return (int)Math.Max(0, Math.Min(buffer.Length, Length - offset));
        }
    }

    [Fact]
    public void A_gap_a_source_cuts_short_finds_nothing_written()
    {
        // The source gives no byte past its first ten, though it claims more: the scan stops there, nothing found.
        using var source = new ShortSource(Encoding.ASCII.GetBytes("          "), 100);
        var budget = 1_000L;

        RevisionHistoryReader.FirstWritten(source, 0, 100, ref budget).Should().Be(100);
    }

    [Fact]
    public void Two_integers_and_another_keyword_in_a_tail_leave_the_end_unknown()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "12 0 R\nstartxref\n{at}\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().BeNull();
    }

    [Fact]
    public void A_skipped_update_before_a_revision_with_no_end_is_reported_all_the_same()
    {
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var skipped = file.Position;
        file.Raw("4 0 obj\n(skipped)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {first}", rows: [(4, skipped)]);
        var third = file.Position;
        file.Raw("5 0 obj\n(third)\nendobj\n");
        file.Table($"/Size 6 /Root 1 0 R /Prev {first}", rows: [(5, third)], tail: "startxref\n{at}\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions[^1].End.Should().BeNull();
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Which.Position.Should().Be(skipped);
    }

    /// <summary>A source that claims <c>length</c> bytes and gives those of <c>data</c> alone.</summary>
    private sealed class ShortSource(byte[] data, long length) : IO.PdfFileSource
    {
        public override long Length => length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (offset >= data.Length)
            {
                return 0;
            }

            var count = (int)Math.Min(buffer.Length, data.Length - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }

    [Fact]
    public void A_gap_only_a_later_revision_indexes_is_no_skipped_update()
    {
        // PDFMaker's layout: before the second save's own objects, an object only the third save's table names.
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var seven = file.Position;
        file.Raw("7 0 obj\n(named later)\nendobj\n");
        var four = file.Position;
        file.Raw("4 0 obj\n(second)\nendobj\n");
        var second = file.Table($"/Size 8 /Root 1 0 R /Prev {first}", rows: [(4, four)]);
        file.Table($"/Size 8 /Root 1 0 R /Prev {second}", rows: [(7, seven)]);

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(3);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Fact]
    public void A_history_of_many_skipped_updates_reads_each_section_twice_at_most()
    {
        // 400 saves, each glued to a stale /Prev's gap: every gap is reported, and the sections are read twice at most each,
        // never once a gap.
        var file = new RevisionFile();
        var previous = file.Table("/Size 4 /Root 1 0 R");
        const int Saves = 400;

        for (var save = 0; save < Saves; save++)
        {
            file.Raw($"{10 + save} 0 obj\n(orphan)\nendobj\n");
            var own = file.Position;
            file.Raw($"4 0 obj\n({save})\nendobj\n");
            previous = file.Table($"/Size {11 + save} /Root 1 0 R /Prev {previous}", rows: [(4, own)]);
        }

        using var source = new RecordingSource(IO.PdfFileSource.FromMemory(file.Bytes));
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);
        source.Reset();

        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(Saves + 1);
        document.Diagnostics.Count(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes).Should().Be(Saves);
        // A few kilobytes a revision — its trailer and tail read again, its section twice —, where reading every section once a
        // gap would read about 8 MB.
        source.BytesRead.Should().BeLessThan((Saves + 1) * 8_192L, "each section is read a bounded number of times, not once a gap");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n% a comment between two saves\r\n  \0\n")]
    public void White_space_and_comments_between_two_revisions_are_no_skipped_update(string between)
    {
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        file.Raw(between);
        file.Raw("4 0 obj\n(update)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {first}");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().HaveCount(2);
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.RevisionUnattributedBytes);
    }

    [Fact]
    public void A_comment_a_carriage_return_ends_is_skipped_to_the_marker_on_the_next_line()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "startxref\r{at}\r% written by hand\r%%EOF\r");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions[0].End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void A_revision_followed_by_more_than_a_window_of_bytes_still_ends_past_its_marker()
    {
        var file = new RevisionFile();
        var first = file.Table("/Size 4 /Root 1 0 R");
        var end = file.Position;
        file.Raw($"4 0 obj\n({new string('x', 2 * RevisionHistoryReader.TailWindow)})\nendobj\n");
        file.Table("/Size 5 /Root 1 0 R /Prev " + first, rows: [(4, end)]);

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Select(revision => revision.End).Should().Equal(end, file.Bytes.Length);
    }

    [Fact]
    public void An_update_cut_after_its_xref_keyword_ends_the_revision_before_it()
    {
        // The keyword is the file's last token, read whole where the window reaches the end of the file.
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n");
        var update = file.Position;
        file.Raw("xref");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().ContainSingle().Which.End.Should().Be(update);
        history.TrailingBytes.Should().Be(4);
    }

    [Fact]
    public void A_rebuilt_trailer_at_the_files_first_byte_reports_its_missing_end_there()
    {
        var bytes = Encoding.Latin1.GetBytes("trailer\n<< /Size 4 /Root 1 0 R >>\njunk\n" + Objects + "startxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(bytes);
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeTrue();
        history.Revisions[0].End.Should().BeNull();
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.RevisionEndNotFound && d.Position == 0);
    }

    [Fact]
    public void A_rebuilt_history_orders_a_stream_written_before_a_trailer_first()
    {
        // The scan's streams and trailer keywords are merged by position, the oldest first, whichever list runs out first.
        var file = new RevisionFile();
        var stream = file.Stream(5, "/Root 1 0 R", tail: "");
        file.Table("/Size 6 /Root 1 0 R", tail: "startxref\n999999\n%%EOF\n");
        var trailer = Encoding.Latin1.GetString(file.Bytes).LastIndexOf("trailer", StringComparison.Ordinal);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeTrue();
        history.Revisions.Select(revision => revision.Sections.Single()).Should().Equal(
            new PdfXRefSection(stream, PdfXRefSectionKind.Stream), new PdfXRefSection(trailer, PdfXRefSectionKind.Table));
        history.Revisions[1].End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void A_loop_back_to_a_section_at_the_files_first_byte_makes_the_history_unreliable()
    {
        // A file with no header whose only table, at byte 0, names itself through /Prev: the loop is at position 0.
        var text = "xref\n0 4\n0000000000 65535 f \n#########1 00000 n \n#########2 00000 n \n#########3 00000 n \ntrailer\n<< /Size 4 /Root 1 0 R /Prev 0 >>\n" + Objects + "startxref\n0\n%%EOF\n";

        for (var number = 1; number <= 3; number++)
        {
            var at = text.IndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1;
            text = text.Replace("#########" + number.ToString(CultureInfo.InvariantCulture), at.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        var history = document.GetRevisions();

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.XRefChainCycle);
        history.IsReliable.Should().BeFalse();
    }

    [Fact]
    public void A_rebuilt_trailer_left_open_at_the_end_of_the_file_has_no_end()
    {
        var bytes = Encoding.Latin1.GetBytes("%PDF-1.7\n" + Objects + "trailer\n<< /Size 4 /Root 1 0 R   \n");

        using var document = new PdfReader().Open(bytes);

        document.GetRevisions().Revisions.Should().ContainSingle().Which.End.Should().BeNull();
    }

    [Fact]
    public void An_xrefstm_that_names_what_the_prev_names_or_a_table_leaves_the_table_hybrid_with_no_stream()
    {
        // The /XRefStm names the older table itself, which its /Prev names too; in the second file, a table the chain does not
        // otherwise read, whose rows are read in the stream's place.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var update = file.Table($"/Size 4 /Root 1 0 R /Prev {original} /XRefStm {original}", rows: []);

        using (var document = new PdfReader().Open(file.Bytes))
        {
            var history = document.GetRevisions();
            history.Revisions.Should().HaveCount(2);
            history.Revisions[1].Sections.Should().Equal(new PdfXRefSection(update, PdfXRefSectionKind.HybridTable));
        }

        var other = new RevisionFile();
        var stray = other.Table("/Size 4 /Root 1 0 R", tail: "");
        var table = other.Table($"/Size 4 /Root 1 0 R /XRefStm {stray}", rows: []);

        using var second = new PdfReader().Open(other.Bytes);
        second.GetRevisions().Revisions.Should().ContainSingle().Which.Sections.Should().Equal(new PdfXRefSection(table, PdfXRefSectionKind.HybridTable));
    }

    [Fact]
    public void An_older_table_read_in_part_to_its_trailer_is_a_revision_of_its_own()
    {
        // A row of the original table is no row: its trailer is read past it, its /Prev and its revision kept.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R", subsections: "0 2\n0000000000 65535 f \nnot a row at all!!\n");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(2);
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(original, PdfXRefSectionKind.Table));
        history.Revisions[0].Trailer.Should().NotBeNull();
    }

    [Fact]
    public void A_cross_reference_streams_xrefstm_names_no_stream_of_a_revision()
    {
        var file = new RevisionFile();
        var stream = file.Stream(5, "/Root 1 0 R /XRefStm 9");

        using var document = new PdfReader().Open(file.Bytes);

        document.GetRevisions().Revisions.Should().ContainSingle().Which.Sections.Should().Equal(new PdfXRefSection(stream, PdfXRefSectionKind.Stream));
    }

    [Theory]
    [InlineData("%%EOF \n", 5)]
    [InlineData("%%EOF\n\n", 5)]
    [InlineData("%%EOF\r\n\0\0", 5)]
    public void The_white_space_after_the_marker_is_the_revisions(string marker, int markerLength)
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n" + marker);
        var markerAt = Encoding.Latin1.GetString(file.Bytes).LastIndexOf("%%EOF", StringComparison.Ordinal);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.TrailingBytes.Should().Be(0);
        history.Revisions[0].End.Should().Be(file.Bytes.Length);
        history.Revisions[0].MarkerEnd.Should().Be(markerAt + markerLength);
    }

    [Fact]
    public void A_completed_call_is_kept_and_reports_once()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        file.Raw("junk");

        using var document = new PdfReader().Open(file.Bytes);
        var first = document.GetRevisions();

        document.GetRevisions().Should().BeSameAs(first);
        document.Diagnostics.Count(d => d.Code == PdfDiagnosticCode.RevisionTrailingBytes).Should().Be(1);
    }

    [Fact]
    public void A_call_canceled_at_each_of_its_checks_keeps_and_reports_nothing()
    {
        var file = new RevisionFile();
        var previous = file.Table("/Size 4 /Root 1 0 R");
        file.Table("/Size 4 /Root 1 0 R /Prev " + previous, rows: []);
        file.Raw("junk");
        long checks;

        using (var document = new PdfReader().Open(file.Bytes))
        {
            document.GetRevisions();
            checks = document.Reader.LastOperationChecks;
        }

        checks.Should().BeGreaterThan(2);

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = new PdfReader().Open(file.Bytes);
            var before = document.Diagnostics.Count;

            FluentActions.Invoking(() => document.GetRevisionsUnder(new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>();
            document.Diagnostics.Count.Should().Be(before, "a canceled call reports nothing");
            document.GetRevisions().Revisions.Should().HaveCount(2, "the next call reads the history again");
        }
    }

    [Fact]
    public void Progress_is_reported_a_section_a_unit_under_enumerating()
    {
        var file = new RevisionFile();
        var previous = file.Table("/Size 4 /Root 1 0 R");
        file.Table("/Size 4 /Root 1 0 R /Prev " + previous, rows: []);
        var reports = new List<PdfProgress>();

        using var document = new PdfReader().Open(file.Bytes);
        document.GetRevisions(new SynchronousProgress(reports.Add));

        reports.Should().Equal(new PdfProgress(PdfProgressStage.Enumerating, 0, -1), new PdfProgress(PdfProgressStage.Enumerating, 2, 2));
    }

    [Fact]
    public void A_canceled_token_throws_before_anything_is_read()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        using var document = new PdfReader().Open(file.Bytes);

        FluentActions.Invoking(() => document.GetRevisions(cancellationToken: cancellation.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_call_from_its_own_progress_reporter_or_a_validations_is_refused()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        Exception? inner = null;

        document.GetRevisions(new SynchronousProgress(_ => inner ??= Catch(() => document.GetRevisions())));
        inner.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Be("A reading of the revision history cannot start while the revision history is being read — the call came from its progress reporter or the caller's source —: start it once that has returned.");

        using var other = new PdfReader().Open(file.Bytes);
        inner = null;
        new Validation.PdfValidator().Validate(other, new SynchronousProgress(_ => inner ??= Catch(() => other.GetRevisions())));
        inner.Should().BeOfType<InvalidOperationException>();

        using var third = new PdfReader().Open(file.Bytes);
        inner = null;
        third.GetRevisions(new SynchronousProgress(_ => inner ??= Catch(() => third.SetObject(new PdfObjectId(1, 0), PdfNull.Instance))));
        inner.Should().BeOfType<InvalidOperationException>("a change made meanwhile is refused too");
    }

    [Fact]
    public void A_disposed_document_refuses_the_call()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        var document = new PdfReader().Open(file.Bytes);
        document.Dispose();

        FluentActions.Invoking(() => document.GetRevisions()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void The_history_is_the_files_whatever_the_change_set_holds()
    {
        var file = new RevisionFile();
        file.Table("/Size 4 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.AddObject(new PdfString("edit"u8.ToArray()));

        document.GetRevisions().Revisions.Should().ContainSingle();
    }

    [Fact]
    public void An_encrypted_documents_revisions_need_no_key()
    {
        var file = new RevisionFile();
        file.Raw("9 0 obj\n<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>\nendobj\n");
        file.Table("/Size 10 /Root 1 0 R /Encrypt 9 0 R /ID [<01> <01>]", rows: [(1, -1), (2, -1), (3, -1), (9, -1)]);

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes);

        document.IsEncrypted.Should().BeTrue();
        document.GetRevisions().Revisions.Should().ContainSingle().Which.End.Should().Be(file.Bytes.Length);
    }

    [Fact]
    public void Opening_records_where_a_cross_reference_streams_data_ends()
    {
        // Slice 1: what the chain read of each section is kept — its place, its kind, its trailer with its /Prev — and, for
        // a stream, where its data ends, which the history searches past.
        var file = new RevisionFile();
        var first = file.Stream(5, "/Root 1 0 R");
        var second = file.Stream(6, "/Root 1 0 R /Prev " + first);
        var text = Encoding.Latin1.GetString(file.Bytes);

        using var document = new PdfReader().Open(file.Bytes);
        var sections = document.Reader.Structure.Sections;

        sections.Select(section => section.Offset).Should().Equal(second, first);
        sections.Select(section => section.DataEnd).Should().Equal(
            text.LastIndexOf("\nendstream", StringComparison.Ordinal), text.IndexOf("\nendstream", StringComparison.Ordinal));
        sections[0].Trailer!.GetRaw(PdfName.Prev).Should().Be(PdfInteger.Create(first));
    }

    [Fact]
    public void A_relocated_stream_keeps_where_its_data_ends()
    {
        var file = new RevisionFile();
        var stream = file.Stream(5, "/Root 1 0 R");
        var table = file.Table($"/Size 6 /Root 1 0 R /Prev {stream + 4}", rows: []);
        var text = Encoding.Latin1.GetString(file.Bytes);

        using var document = new PdfReader().Open(file.Bytes);
        var section = document.Reader.Structure.Sections[1];

        section.WasRelocated.Should().BeTrue();
        section.DataEnd.Should().Be(text.IndexOf("\nendstream", StringComparison.Ordinal));
        var history = document.GetRevisions();
        history.Revisions[0].Sections.Should().Equal(new PdfXRefSection(stream, PdfXRefSectionKind.Stream));
        history.Revisions[0].End.Should().Be(table);
    }

    private static InvalidOperationException? Catch(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    /// <summary>A progress reporter that reports on the caller's thread, as <see cref="Progress{T}"/> does not.</summary>
    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
