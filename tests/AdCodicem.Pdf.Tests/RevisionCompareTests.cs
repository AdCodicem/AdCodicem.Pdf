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

        using var document = PdfDocument.Open(bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(7, 0));
        diff.Changed.Should().Equal(new PdfObjectId(5, 0));
        diff.RewrittenUnchanged.Should().Equal(new PdfObjectId(4, 0));
        diff.Freed.Should().Equal(new PdfObjectId(6, 0));
        diff.IsEmpty.Should().BeFalse();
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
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
    public void Direct_content_that_differs_anywhere_is_changed(string before, string after)
    {
        var file = new RevisionFile();
        file.Raw($"4 0 obj\n{before}\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw($"4 0 obj\n{after}\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Changed.Should().Equal(new PdfObjectId(4, 0));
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Added.Should().Equal(new PdfObjectId(5, 0));
        diff.RewrittenUnchanged.Should().BeEmpty();
        diff.Changed.Should().BeEmpty();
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 8 } });
        var history = document.GetRevisions();
        var diff = history.Compare(history.Revisions[0], history.Revisions[1]);

        diff.Changed.Should().Equal(new PdfObjectId(4, 0));
        document.Diagnostics.Should().Contain(d => d.Code == Diagnostics.PdfDiagnosticCodes.LimitStreamLength);
    }

    [Fact]
    public void Streams_whose_damaged_encodings_decode_alike_are_not_vouched_the_same()
    {
        // The same Flate data, its checksum cut short by one byte and by two: decoding reports each, so neither is vouched.
        var data = Deflate(Encoding.Latin1.GetBytes("stream data stream data"), CompressionLevel.Fastest);
        var file = new RevisionFile();
        file.Raw(StreamWith(4, "<< /Length {length} /Filter /FlateDecode >>", Encoding.Latin1.GetString(data[..^1])));
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw(StreamWith(4, "<< /Length {length} /Filter /FlateDecode >>", Encoding.Latin1.GetString(data[..^2])));
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 0));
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).Changed.Should().Equal(new PdfObjectId(4, 1));
    }

    [Fact]
    public void An_empty_update_changes_nothing()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: [], subsections: "0 0\n");

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();

        history.Compare(history.Revisions[0], history.Revisions[1]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Revisions_out_of_order_or_of_another_history_are_refused()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);

        using var document = PdfDocument.Open(file.Bytes);
        using var other = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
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

        using var document = PdfDocument.Open(file.Bytes);
        var history = document.GetRevisions();
        var reports = new List<PdfProgress>();
        history.Compare(history.Revisions[0], history.Revisions[1], new SynchronousProgress(reports.Add));

        // Opening the two views reports their indexing, under the comparison's token and reporter, before the comparison.
        reports.Should().Contain(report => report.Stage == PdfProgressStage.Indexing);
        reports.First(report => report.Stage == PdfProgressStage.Comparing).Should().Be(new PdfProgress(PdfProgressStage.Comparing, 0, 2));
        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Comparing, 2, 2));

        for (var cancelAt = 1L; cancelAt <= 3; cancelAt++)
        {
            var monitor = new OperationMonitor(null, default, cancelAt);
            FluentActions.Invoking(() => history.CompareUnder(history.Revisions[0], history.Revisions[1], ref monitor))
                .Should().Throw<OperationCanceledException>();
        }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], history.Revisions[1], cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();
    }

    private static PdfRevisionDiff CompareObjectFour(string before, string after)
    {
        var file = new RevisionFile();
        file.Raw($"4 0 obj\n{before}\nendobj\n");
        var original = file.Table("/Size 5 /Root 1 0 R");
        var four = file.Position;
        file.Raw($"4 0 obj\n{after}\nendobj\n");
        file.Table($"/Size 5 /Root 1 0 R /Prev {original}", rows: [(4, four)]);
        using var document = PdfDocument.Open(file.Bytes);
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
