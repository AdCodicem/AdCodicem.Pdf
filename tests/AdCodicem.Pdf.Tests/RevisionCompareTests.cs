using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Comparing two revisions (M04 slice 4): the objects added, changed, rewritten unchanged and freed between them, each
/// redefined object compared in depth, a stream by its dictionary and bytes, then by its decoded bytes.
/// </summary>
public sealed class RevisionCompareTests
{
    [Fact]
    public void Each_outcome_is_listed_by_identifier()
    {
        // Object 4 is redefined identical, 5 changed, 6 removed, 7 added; the catalog and the page tree stay where they were.
        var file = new RevisionFile();
        file.Raw("4 0 obj\n<< /A [1 2.5 (x) /N true null 3 0 R] >>\nendobj\n5 0 obj\n(before)\nendobj\n6 0 obj\n42\nendobj\n");
        var original = file.Table("/Size 7 /Root 1 0 R");
        var four = file.Position;
        file.Raw("4 0 obj\n<< /A [1 2.5 (x) /N true null 3 0 R] /Gone null >>\nendobj\n");
        var five = file.Position;
        file.Raw("5 0 obj\n(after)\nendobj\n");
        var seven = file.Position;
        file.Raw("7 0 obj\n(new)\nendobj\n");
        file.Table($"/Size 8 /Root 1 0 R /Prev {original}", rows: [(4, four), (5, five), (7, seven)], subsections: null);
        var bytes = FreeSix(file.Bytes);

        using var document = new PdfReader().Open(bytes);
        var history = document.GetRevisions();
        var reports = new List<PdfProgress>();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1], new SynchronousProgress(reports.Add));

        diff.Added.Should().Equal(new PdfObjectId(7, 0));
        diff.Changed.Should().Equal(new PdfObjectId(5, 0));
        diff.RewrittenUnchanged.Should().Equal(new PdfObjectId(4, 0));
        diff.Freed.Should().Equal(new PdfObjectId(6, 0));
        diff.IsEmpty.Should().BeFalse();

        // Each view's opening starts its indexing; the three redefined objects and the one freed are a unit each.
        reports.Count(report => report.Stage == PdfProgressStage.Indexing && report.Completed == 0).Should().Be(2);
        reports.Where(report => report.Stage == PdfProgressStage.Comparing).Should().Equal(
            new PdfProgress(PdfProgressStage.Comparing, 0, 4),
            new PdfProgress(PdfProgressStage.Comparing, 1, 4),
            new PdfProgress(PdfProgressStage.Comparing, 2, 4),
            new PdfProgress(PdfProgressStage.Comparing, 3, 4),
            new PdfProgress(PdfProgressStage.Comparing, 4, 4));
    }

    [Theory]
    [InlineData("stream data", "stream data", "/Filter /FlateDecode", CompressionLevel.Fastest, CompressionLevel.Fastest, "unchanged")]
    [InlineData("stream data stream data stream data", "stream data stream data stream data", "/Filter /FlateDecode", CompressionLevel.NoCompression, CompressionLevel.SmallestSize, "unchanged")]
    [InlineData("stream data", "other data", "/Filter /FlateDecode", CompressionLevel.Fastest, CompressionLevel.Fastest, "changed")]
    [InlineData("stream data", "stream data", "", CompressionLevel.NoCompression, CompressionLevel.NoCompression, "unchanged")]
    [InlineData("stream data", "stream datA", "", CompressionLevel.NoCompression, CompressionLevel.NoCompression, "changed")]
    public void A_stream_is_compared_by_its_bytes_then_by_what_they_decode_to(
        string before, string after, string filter, CompressionLevel first, CompressionLevel second, string outcome)
    {
        var file = new RevisionFile();
        file.Raw(StreamObject(4, before, filter, first));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamObject(4, after, filter, second));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        (outcome == "changed" ? diff.Changed : diff.RewrittenUnchanged).Should().Equal(new PdfObjectId(4, 0));
    }

    [Theory]
    [InlineData("<< /Length {length} /Filter /FlateDecode >>", "<< /Length {length} >>")]
    [InlineData("<< /Length {length} /Extra 1 >>", "<< /Length {length} >>")]
    [InlineData("<< /Length {length} >>", "<< /Length {length} /Extra 1 >>")]
    public void A_stream_whose_dictionary_changed_is_changed(string before, string after)
    {
        var file = new RevisionFile();
        file.Raw(StreamWith(4, before, "data"));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, after, "data"));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
    }

    [Theory]
    [InlineData("<< /A 1 >>", "<< /A 1.0 >>")]
    [InlineData("<< /A 1 >>", "<< /A 1 /B 2 >>")]
    [InlineData("<< /A 1 /B 2 >>", "<< /A 1 >>")]
    [InlineData("[1 2]", "[1 2 3]")]
    [InlineData("[1 2]", "[2 1]")]
    [InlineData("<< /A 3 0 R >>", "<< /A 2 0 R >>")]
    [InlineData("(a)", "/a")]
    [InlineData("true", "false")]
    [InlineData("1.5", "1.25")]
    [InlineData("<< /A [<< /B (x) >>] >>", "<< /A [<< /B (y) >>] >>")]
    [InlineData("<< /Length 1 >>", "<< /Length 2 >>")]
    [InlineData("<< /A 1 >>", "<< /A 1 /Length 2 >>")]
    [InlineData("<< /A 1 /B null >>", "<< /A 1 /B 2 >>")]
    [InlineData("/a", "/b")]
    public void Direct_content_that_differs_anywhere_is_changed(string before, string after)
    {
        var file = new RevisionFile();
        file.Raw($"4 0 obj\n{before}\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw($"4 0 obj\n{after}\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Changed.Should().Equal(new PdfObjectId(4, 0));
    }

    [Theory]
    [InlineData("<< /A 123456789 >>", "<< /A 123456789 >>")]
    [InlineData("<< /A 1 /Gone null >>", "<< /A 1 >>")]
    [InlineData("<< /A 1 >>", "<< /A 1 /Gone null >>")]
    [InlineData("[true null /N 1.5 (s) 3 0 R]", "[true null /N 1.5 <73> 3 0 R]")]
    public void Direct_content_equal_in_depth_is_rewritten_unchanged(string before, string after)
    {
        CompareObjectFour(before, after).RewrittenUnchanged.Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void An_object_stream_rewritten_with_one_object_changed_is_compared_object_by_object()
    {
        // PDFMaker 10's update rewrites the pages held in one object stream: only the object that changed is listed, and
        // neither object stream nor cross-reference stream is.
        var file = new RevisionFile(objects: false);
        var first = ObjectStream(10, [(1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")]);
        file.Raw(first);
        var original = file.CompressedStream(11, "/Root 1 0 R", 10, [1, 2, 3]);
        var second = ObjectStream(12, [(1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>")]);
        file.Raw(second);
        file.CompressedStream(13, $"/Root 1 0 R /Prev {original}", 12, [1, 2, 3]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Changed.Should().Equal(new PdfObjectId(3, 0));
        diff.RewrittenUnchanged.Should().Equal(new PdfObjectId(1, 0), new PdfObjectId(2, 0));
        diff.Added.Should().BeEmpty("the object stream and the cross-reference stream are containers");
        diff.Freed.Should().BeEmpty();
    }

    [Fact]
    public void An_object_two_views_place_apart_until_they_read_it_is_no_redefinition()
    {
        // The original's rows place each object a byte past its header: the older view, opening, reads and finds the catalog,
        // which the newer view, whose /Root names a new catalog, never reads. One object at one place is not rewritten.
        var file = new RevisionFile();
        var text = Encoding.Latin1.GetString(file.Bytes);
        var original = file.Table(
            "/Size 4 /Root 1 0 R",
            rows: [(1, text.IndexOf("1 0 obj", StringComparison.Ordinal) + 1), (2, text.IndexOf("2 0 obj", StringComparison.Ordinal) + 1), (3, text.IndexOf("3 0 obj", StringComparison.Ordinal) + 1)]);
        var five = file.Position;
        file.Raw("5 0 obj\n<< /Type /Catalog /Pages 2 0 R /Lang (fr) >>\nendobj\n");
        file.Table($"/Size 6 /Root 5 0 R /Prev {original}", rows: [(5, five)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(5, 0));
        diff.RewrittenUnchanged.Should().BeEmpty();
        diff.Changed.Should().BeEmpty();

        // What the views repaired of their reading is their own.
        document.Diagnostics.Should().NotContain(d => d.Code == Diagnostics.PdfDiagnosticCodes.XRefOffsetAdjusted);
    }

    [Fact]
    public void A_guard_a_streams_decoding_reaches_is_reported_where_the_document_records_its_reading()
    {
        var file = new RevisionFile();
        file.Raw(StreamObject(4, new string('a', 400), "/Filter /FlateDecode", CompressionLevel.Fastest));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamObject(4, new string('a', 400), "/Filter /FlateDecode", CompressionLevel.NoCompression));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxDecodedStreamLength = 100 } }).Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
        document.Diagnostics.Should().Contain(d => d.Code == Diagnostics.PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Fact]
    public void A_literal_and_a_hexadecimal_string_of_the_same_bytes_are_the_same_string()
    {
        var diff = CompareObjectFour("(a)", "<61>");

        diff.RewrittenUnchanged.Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void Containers_freed_or_put_in_an_objects_place_are_never_listed_and_free_or_add_what_they_replace()
    {
        // The update frees object stream 10, puts an object stream where object 5 was, and an object where object stream 12
        // was.
        var file = new RevisionFile();
        file.Raw(ObjectStream(10, [(20, "(member)")]) + "5 0 obj\n(five)\nendobj\n" + ObjectStream(12, [(21, "(other)")]));
        var original = file.Table("/Size 22 /Root 1 0 R");
        var five = file.Position;
        file.Raw(ObjectStream(5, [(22, "(new member)")]));
        var twelve = file.Position;
        file.Raw("12 0 obj\n(twelve)\nendobj\n");
        file.Table(
            $"/Size 23 /Root 1 0 R /Prev {original}",
            rows: [],
            subsections: $"0 1\n0000000000 65535 f \n5 1\n{five:D10} 00000 n \n10 1\n0000000000 00001 f \n12 1\n{twelve:D10} 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Freed.Should().Equal(new PdfObjectId(5, 0));
        diff.Added.Should().Equal(new PdfObjectId(12, 0));
        diff.Changed.Should().BeEmpty();
    }

    [Fact]
    public void A_stream_a_guard_cut_is_changed_and_the_guard_reported()
    {
        // The two streams share the bytes the guard lets through and differ past them.
        var file = new RevisionFile();
        file.Raw(StreamWith(4, "<< /Length {length} >>", "AAAAAAAAxxxx"));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, "<< /Length {length} >>", "AAAAAAAAyyyyyy"));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 8 } }).Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Changed.Should().Equal(new PdfObjectId(4, 0));

        // Each view's guard is reported where it cut, once however often the comparison runs.
        document.Diagnostics.Where(d => d.Code == Diagnostics.PdfDiagnosticCodes.LimitStreamLength).Select(d => d.Position).Distinct().Should().HaveCount(2);
        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
        document.Diagnostics.Count(d => d.Code == Diagnostics.PdfDiagnosticCodes.LimitStreamLength).Should().Be(2);
    }

    [Theory]
    [InlineData("AAAAAAAA", "AAAAAAAAyy")]
    [InlineData("AAAAAAAAxx", "AAAAAAAA")]
    public void A_stream_a_guard_cut_in_one_revision_alone_is_changed(string before, string after)
    {
        // What the guard lets through of the one is the whole of the other.
        var file = new RevisionFile();
        file.Raw(StreamWith(4, "<< /Length {length} >>", before));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, "<< /Length {length} >>", after));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 8 } }).Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void A_stream_whose_length_only_the_newer_revision_writes_is_the_same_stream()
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n<< >>\nstream\ndata\nendstream\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, "<< /Length {length} >>", "data"));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).RewrittenUnchanged.Should().Equal(new PdfObjectId(4, 0));
    }

    [Theory]
    [InlineData(1, 2, "changed")]
    [InlineData(0, 1, "changed")]
    [InlineData(1, 0, "changed")]
    [InlineData(1, 1, "unchanged")]
    public void Streams_whose_damaged_encodings_decode_alike_are_not_vouched_the_same(int olderCut, int newerCut, string outcome)
    {
        // The same Flate data, its checksum cut short in one revision or both: decoding reports each, so none is vouched but
        // the same encoded bytes, which are not decoded.
        var data = Deflate(Encoding.Latin1.GetBytes("stream data stream data"), CompressionLevel.Fastest);
        var file = new RevisionFile();
        file.Raw(StreamWith(4, "<< /Length {length} /Filter /FlateDecode >>", Encoding.Latin1.GetString(data[..^olderCut])));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, "<< /Length {length} /Filter /FlateDecode >>", Encoding.Latin1.GetString(data[..^newerCut])));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);
        (outcome == "changed" ? diff.Changed : diff.RewrittenUnchanged).Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void An_object_redefined_in_every_one_of_48_revisions_is_changed_once_between_the_first_and_the_last()
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n0\nendobj\n");
        var previous = file.Table("/Size 5 /Root 1 0 R");

        for (var update = 1; update <= 48; update++)
        {
            var four = file.Position;
            file.Raw($"4 0 obj\n{update}\nendobj\n");
            previous = file.Table($"/Size 5 /Root 1 0 R /Prev {previous}", rows: [(4, four)]);
        }

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions.Should().HaveCount(49);
        var diff = history.Compare(history.Revisions[0], history.Revisions[^1]);
        diff.Changed.Should().Equal(new PdfObjectId(4, 0));
        diff.Added.Should().BeEmpty();
        history.Compare(history.Revisions[47], history.Revisions[48]).Changed.Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void An_object_reused_under_another_generation_is_changed()
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n(same)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw("4 1 obj\n(same)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [], subsections: $"0 1\n0000000000 65535 f \n4 1\n{four:D10} 00001 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 1));
    }

    [Fact]
    public void An_empty_update_changes_nothing()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: [], subsections: "0 0\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Revisions_out_of_order_or_of_another_history_are_refused()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        using var other = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var foreign = other.GetRevisions().Revisions[1];

        FluentActions.Invoking(() => history.Compare(history.Revisions[1], history.Revisions[0])).Should().Throw<ArgumentException>()
            .WithMessage("Revision 1 does not come before revision 0.*").WithParameterName("older");
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], history.Revisions[0])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], foreign)).Should().Throw<ArgumentException>().WithParameterName("newer");
        FluentActions.Invoking(() => history.Compare(foreign, history.Revisions[1])).Should().Throw<ArgumentException>().WithParameterName("older");
        FluentActions.Invoking(() => history.Compare(null!, history.Revisions[1])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_revision_with_no_end_cannot_be_compared()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R", tail: "");
        file.Raw("garbage\n");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Revisions[0].End.Should().BeNull();
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], history.Revisions[1])).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void An_object_written_inside_the_older_revision_that_its_view_does_not_index_is_not_added()
    {
        // Word's layout: the first save's objects in an object stream its own table does not name; the empty update's table
        // names that stream through /XRefStm.
        var file = new RevisionFile();
        file.Raw(ObjectStream(10, [(4, "(compressed)")]));
        var stream = file.CompressedStream(11, "", 10, [4], tail: "");
        var original = file.Table("/Size 12 /Root 1 0 R");
        file.Table($"/Size 12 /Root 1 0 R /Prev {original} /XRefStm {stream}", rows: [], subsections: "0 0\n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        document.GetObject(4).Should().BeOfType<PdfString>();
        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Progress_is_reported_an_object_a_unit_under_comparing_and_a_canceled_comparison_throws_at_each_check()
    {
        var file = new RevisionFile();
        file.Raw("4 0 obj\n1\nendobj\n5 0 obj\n1\nendobj\n");
        var original = file.Table("/Size 6 /Root 1 0 R");
        var four = file.Position;
        file.Raw("4 0 obj\n2\nendobj\n");
        var five = file.Position;
        file.Raw("5 0 obj\n2\nendobj\n");
        file.Table($"/Size 6 /Root 1 0 R /Prev {original}", rows: [(4, four), (5, five)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var reports = new List<PdfProgress>();
        history.Compare(history.Revisions[0], history.Revisions[1], new SynchronousProgress(reports.Add));

        // Opening the two views reports their indexing, under the comparison's token and reporter, before the comparison.
        reports.Should().Contain(report => report.Stage == PdfProgressStage.Indexing);
        reports.First(report => report.Stage == PdfProgressStage.Comparing).Should().Be(new PdfProgress(PdfProgressStage.Comparing, 0, 2));
        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Comparing, 2, 2));

        // Every check of the comparison, the views' openings' included, cancels it; one past the last does not.
        var counting = default(OperationMonitor);
        history.CompareUnder(history.Revisions[0], history.Revisions[1], ref counting);
        var checks = counting.Checks;
        checks.Should().BeGreaterThan(3, "the views' openings count their checks with the comparison's");

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            var monitor = new OperationMonitor(null, default, cancelAt);
            FluentActions.Invoking(() => history.CompareUnder(history.Revisions[0], history.Revisions[1], ref monitor))
                .Should().Throw<OperationCanceledException>($"the comparison was canceled at its check {cancelAt}");
        }

        var last = new OperationMonitor(null, default, checks + 1);
        history.CompareUnder(history.Revisions[0], history.Revisions[1], ref last).Changed.Should().HaveCount(2);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], history.Revisions[1], cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void An_update_that_points_an_object_back_to_an_earlier_definition_changes_it()
    {
        var file = new RevisionFile();
        var one = file.Position;
        file.Raw("4 0 obj\n(one)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var two = file.Position;
        file.Raw("4 0 obj\n(two)\nendobj\n");
        var second = file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, two)]);
        file.Table($"/Size 5 /Root 1 0 R /Prev {second}", rows: [(4, one)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[1], history.Revisions[2]).Changed.Should().Equal(new PdfObjectId(4, 0));
        history.Compare(history.Revisions[0], history.Revisions[2]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void An_object_glued_to_the_older_revisions_marker_whose_row_points_into_it_is_added()
    {
        // No line end after the marker: the object's header starts where the marker ends, and its row two bytes before.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R", tail: "startxref\n{at}\n%%EOF");
        var four = file.Position;
        file.Raw("4 0 obj\n(new)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four - 2)], subsections: null);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Added.Should().Equal(new PdfObjectId(4, 0));
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void An_object_an_update_adds_whose_row_is_a_few_bytes_off_is_added(int off)
    {
        // The update's first object: its row points into the older revision's %%EOF line, or into its own header. The reader
        // finds the object past the older revision's end, where the update wrote it.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var four = file.Position;
        file.Raw("4 0 obj\n(new)\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four + off)], subsections: null);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(4, 0));
        document.GetObject(4).Should().BeOfType<PdfString>();
    }

    [Fact]
    public void An_object_written_inside_the_older_revision_that_only_the_newer_table_names_is_not_added()
    {
        var file = new RevisionFile();
        file.Raw("6 0 obj\n(six)\nendobj\n");
        var original = file.Table("/Size 7 /Root 1 0 R", rows: [(1, -1), (2, -1), (3, -1)]);
        file.Table($"/Size 7 /Root 1 0 R /Prev {original}", rows: [(6, -1)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void An_object_added_in_an_object_stream_the_newer_index_frees_is_added()
    {
        // The newer cross-reference stream places object 7 in object stream 20, which its own row 20 says is free.
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.CompressedStream(25, $"/Root 1 0 R /Prev {original}", 20, [7]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(7, 0));
        diff.Changed.Should().BeEmpty();
    }

    [Fact]
    public void A_number_freed_then_reused_is_added()
    {
        var file = new RevisionFile();
        file.Raw("6 0 obj\n(six)\nendobj\n");
        var original = file.Table("/Size 7 /Root 1 0 R");
        var freed = file.Table($"/Size 7 /Root 1 0 R /Prev {original}", subsections: "0 1\n0000000006 65535 f \n6 1\n0000000000 00001 f \n");
        var six = file.Position;
        file.Raw("6 1 obj\n(again)\nendobj\n");
        file.Table($"/Size 7 /Root 1 0 R /Prev {freed}", subsections: $"0 1\n0000000000 65535 f \n6 1\n{six:D10} 00001 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[1], history.Revisions[2]);

        diff.Added.Should().Equal(new PdfObjectId(6, 1));
        diff.Changed.Should().BeEmpty();
    }

    [Fact]
    public void An_object_stream_rewritten_under_its_own_number_frees_nothing()
    {
        var file = new RevisionFile();
        file.Raw(ObjectStream(10, [(20, "(member)")]));
        var original = file.Table("/Size 21 /Root 1 0 R");
        var ten = file.Position;
        file.Raw(ObjectStream(10, [(20, "(changed)")]));
        file.Table($"/Size 21 /Root 1 0 R /Prev {original}", rows: [(10, ten)]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Objects_an_update_leaves_in_the_same_object_stream_are_not_redefined()
    {
        var file = new RevisionFile(objects: false);
        file.Raw(ObjectStream(10, [(1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")]));
        var original = file.CompressedStream(11, "/Root 1 0 R", 10, [1, 2, 3]);
        file.Raw("5 0 obj\n(five)\nendobj\n");
        file.CompressedStream(13, $"/Root 1 0 R /Prev {original}", 10, [1, 2, 3]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(5, 0));
        diff.RewrittenUnchanged.Should().BeEmpty();
        diff.Changed.Should().BeEmpty();
    }

    [Fact]
    public void An_update_that_points_an_object_to_another_index_of_the_same_object_stream_changes_it()
    {
        // Object stream 10 holds two definitions of object 4; the update's cross-reference stream names the second.
        var file = new RevisionFile(objects: false);
        file.Raw(ObjectStream(10, [(1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [] /Count 0 >>"), (4, "(first)"), (4, "(second)")]));
        var original = file.CompressedStream(11, "/Root 1 0 R", 10, [1, 2, 4]);
        file.CompressedStream(13, $"/Root 1 0 R /Prev {original}", 10, [1, 2, 99, 4]);

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
    }

    [Fact]
    public void An_update_that_names_an_object_at_its_place_under_another_generation_lists_it()
    {
        var file = new RevisionFile();
        var four = file.Position;
        file.Raw("4 0 obj\n(four)\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", subsections: $"0 1\n0000000000 65535 f \n4 1\n{four:D10} 00001 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Object_zero_is_never_listed()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var zero = file.Position;
        file.Raw("0 0 obj\n(zero)\nendobj\n");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", subsections: $"0 1\n{zero:D10} 00000 n \n");

        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_revision_of_a_longer_history_is_refused_by_name()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        var second = file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);
        using var document = new PdfReader().Open(file.Bytes);
        file.Table($"/Size 4 /Root 1 0 R /Prev {second}", rows: []);
        using var other = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        var foreign = other.GetRevisions().Revisions;

        FluentActions.Invoking(() => history.Compare(foreign[2], history.Revisions[1])).Should().Throw<ArgumentException>().WithParameterName("older");
        FluentActions.Invoking(() => history.Compare(foreign[0], history.Revisions[1])).Should().Throw<ArgumentException>().WithParameterName("older");
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], foreign[2])).Should().Throw<ArgumentException>().WithParameterName("newer");
    }

    private static PdfRevisionDiff CompareObjectFour(string before, string after)
    {
        var file = new RevisionFile();
        file.Raw($"4 0 obj\n{before}\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw($"4 0 obj\n{after}\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);
        using var document = new PdfReader().Open(file.Bytes);
        var history = document.GetRevisions();
        return history.Compare(history.Revisions[0], history.Revisions[1]);
    }

    private static string StreamObject(int number, string text, string filter, CompressionLevel level)
    {
        var data = filter.Length == 0 ? Encoding.Latin1.GetBytes(text) : Deflate(Encoding.Latin1.GetBytes(text), level);
        return StreamWith(number, $"<< /Length {{length}} {filter} >>", Encoding.Latin1.GetString(data));
    }

    private static string StreamWith(int number, string dictionary, string data) =>
        $"{number} 0 obj\n{dictionary.Replace("{length}", data.Length.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)}\nstream\n{data}\nendstream\nendobj\n";

    private static string ObjectStream(int number, (int Number, string Body)[] members)
    {
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (member, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        var data = header.ToString() + contents;
        return $"{number} 0 obj\n<< /Type /ObjStm /N {members.Length} /First {header.Length} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n";
    }

    private static byte[] Deflate(byte[] data, CompressionLevel level)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, level))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Gives the file with object 6 freed by the update: its table's row for 6 written free.</summary>
    private static byte[] FreeSix(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var last = text.LastIndexOf("xref\n0 1\n0000000000 65535 f \n", StringComparison.Ordinal) + "xref\n0 1\n0000000000 65535 f \n".Length;
        return Encoding.Latin1.GetBytes(text[..last] + "6 1\n0000000000 00001 f \n" + text[last..]);
    }

    /// <summary>A progress reporter that reports on the caller's thread.</summary>
    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
