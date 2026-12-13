using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A stream's <c>/Length</c> checked wherever its data ends (#55), and said as the file wrote it when it cannot be taken
/// (#120).
/// </summary>
/// <remarks>
/// The reader parses an object through an 8 KB window. A stream whose data ends inside it has its length checked
/// against the <c>endstream</c> after it; one whose data runs past it had its length taken as declared, and a wrong one
/// cut the data short or took in what followed, in silence. The file is now asked whether <c>endstream</c> follows the
/// declared length, and searched for the first one when it does not — up to the nearer of the next object the file's
/// index places, as the file wrote it or as the reader rebuilt it as the document opened, and the first object header its
/// bytes hold, or the end of the file —, once for each stream, bounded by nothing a read changes. What the reader found of
/// a stream whose length is not confirmed is recorded for the validation rules, and reported once however often the
/// stream is parsed.
/// </remarks>
public class StreamLengthTests
{
    private const int StreamNumber = 5;

    private static readonly int Window = PdfFileReader.InitialObjectWindow;

    /// <summary>More white space between two tokens than a read of the search repeats of the one before it.</summary>
    private const string Spaces = "                 ";

    /// <summary>
    /// An object header wider than a read of the search repeats of the one before it: the largest number and generation,
    /// zeros before them, white space between them.
    /// </summary>
    private const string Wide = "0002147483647" + Spaces + "00065535" + Spaces + "obj";

    [Fact]
    public void A_stream_past_the_window_whose_length_endstream_follows_is_read_as_declared_for_a_few_bytes_more()
    {
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length, data)), (6, "(after)"));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        (source.BytesRead - beforeLoading).Should().Be(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead, "the window, then the bytes after the declared length");
        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.TryGetStreamLengthFault(StreamNumber, out _).Should().BeFalse("a sound stream records nothing");
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();
    }

    [Fact]
    public void A_stream_past_the_window_whose_length_is_short_ends_at_the_endstream_the_file_holds()
    {
        // The last object: the search runs to the end of the file, and finds the endstream 40 bytes on.
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length - 40, data)));
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.GetRawBytes().Length.Should().Be(data.Length);
        var diagnostic = document.Diagnostics.Should().ContainSingle().Which;
        diagnostic.Code.Should().Be(PdfDiagnosticCodes.StreamLengthInvalid);
        diagnostic.Message.Should().Be(Invariant($"The stream declared {data.Length - 40} bytes but ended after {data.Length}."));
        diagnostic.Position.Should().Be(dataStart);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = data.Length - 40,
            Taken = data.Length,
            Found = data.Length,
            EndStream = EndStreamState.Found,
            DataStart = dataStart,
        });
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("the file was asked what follows the endstream found");
    }

    [Fact]
    public void A_stream_past_the_window_whose_length_is_long_ends_at_the_endstream_the_window_holds()
    {
        // JHOVE's Atypon article, object 49: 62,065 bytes declared, 1,647 there. The declared end lies inside the object
        // that follows, which the file can hold.
        var file = Document((StreamNumber, Stream(3 * Window, "short data")), (6, "(" + new string('p', 4 * Window) + ")"));

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("short data");
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {3 * Window} bytes but ended after 10."));
    }

    [Fact]
    public void A_stream_past_the_window_with_no_endstream_before_the_next_object_ends_at_its_object_s_endobj()
    {
        // The endstream the search would find next is object 6's: the next object bounds it. No endstream before it, the
        // object's own endobj ends the data, its end-of-line left out, rather than a declared length that runs on into
        // object 6 (#174).
        var data = Data(3 * Window);
        var file = Reachable((StreamNumber, Stream(data.Length + 100, data, end: "\n")), (6, Stream(5, "hello")));
        var dataStart = DataStartOf(file, StreamNumber);
        var next = HeaderOf(file, 6);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + 1);
        var diagnostic = document.Diagnostics.Should().ContainSingle().Which;
        diagnostic.Code.Should().Be(PdfDiagnosticCodes.StreamTruncated);
        diagnostic.Message.Should().Be(
            Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {next}: its object's endobj ends it, after {data.Length + 1} bytes."));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = data.Length + 100,
            Taken = data.Length + 1,
            EndStream = EndStreamState.MissingBeforeEndObj,
            NextObject = next,
            DataStart = dataStart,
        });

        // The object ends with its own endobj.
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.ObjectEndObjMissing).Should().BeFalse();
    }

    [Fact]
    public void A_stream_past_the_window_with_no_endstream_before_the_end_of_the_file_keeps_its_declared_length()
    {
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length, data, end: "\nendstreak")));

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the end of the file; the declared length is kept."));
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndOfFile);
        fault.NextObject.Should().BeNull();
    }

    [Fact]
    public void A_stream_past_the_window_with_no_endstream_before_an_object_the_window_holds_ends_at_its_endobj_unsearched()
    {
        // The next object starts inside the window: the part of the window before it is all the search reads, and the
        // object's endobj before it ends the data (#174).
        var file = Document((StreamNumber, Stream(3 * Window, "short data", end: string.Empty)), (6, "(" + new string('p', 4 * Window) + ")"));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;

        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be("short data".Length);

        (source.BytesRead - beforeLoading).Should().Be(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead, "the file past the window is not searched");
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {3 * Window} bytes, and no endstream follows its data before the next object, at {HeaderOf(file, 6)}: its object's endobj ends it, after 10 bytes."));
    }

    [Fact]
    public void A_stream_whose_declared_length_ends_the_file_without_endstream_keeps_it()
    {
        // The declared length runs to the last byte of the file: there is nothing after it to ask for, and nothing to find.
        var data = Data(3 * Window);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"5 0 obj\n<< /Length {data.Length} >>\nstream\n{data}"));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the end of the file; the declared length is kept."));
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("where the object ends is unknown");
    }

    [Theory]
    [InlineData("<< /Length 1 >>\nstream\nABC\nendstream", "The stream declared 1 byte but ended after 3.")]
    [InlineData("<< >>\nstream\nX\nendstream", "The stream has no /Length; its data ends after 1 byte.")]
    [InlineData("<< /Length 1 >>\nstream\nX", "The stream has no endstream: its object's endobj follows the 1 byte it declared, which is taken as its data.")]
    [InlineData("<< /Length 99 >>\nstream\nX", "The stream declared 99 bytes, and no endstream follows its data before the next object, at {0}: its object's endobj ends it, after 1 byte.")]
    [InlineData("<< /Length 1 >>\nstream\nXYZ", "The stream declared 1 byte, and no endstream follows its data before the next object, at {0}: its object's endobj ends it, after 3 bytes.")]
    public void A_length_or_data_of_one_byte_is_said_in_the_singular(string stream, string message)
    {
        // Each report a stream's length earns, with one byte declared, or taken as its data, before object 6 (#241).
        var file = Document((StreamNumber, stream), (6, "(next)"));

        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(StreamNumber));

        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            string.Format(CultureInfo.InvariantCulture, message, HeaderOf(file, 6)));
    }

    [Theory]
    [InlineData("<< /Length 1 >>\nstream\nXYZ", "The stream declared 1 byte, and no endstream follows it before the end of the file; the declared length is kept.")]
    [InlineData("<< /Length 99 >>\nstream\nX", "The stream declared 99 bytes, and no endstream follows its data before the end of the file; the 1 byte to the end of the file is taken as its data.")]
    public void A_length_or_data_of_one_byte_the_file_ends_in_is_said_in_the_singular(string stream, string message)
    {
        // The stream ends the file, its object without endobj, and the index is rebuilt: one byte declared and kept, or
        // taken up to the end of the file (#241).
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "5 0 obj\n" + stream);

        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(StreamNumber));

        document.Diagnostics.Should().ContainSingle(d => d.Position == DataStartOf(file, StreamNumber)).Which.Message.Should().Be(message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1000)]
    public void White_space_from_a_stream_s_data_to_the_file_s_end_is_read_to_its_end_and_no_further(int pastFirstRead)
    {
        // The data runs past the window, and white space follows it to the end of the file, as long as the first read after
        // the data or longer. Read on to the end, it led to no keyword, and the source was asked for the no bytes there,
        // which a source may refuse as it may any read past its end (#167).
        var data = Data(3 * Window);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"5 0 obj\n<< /Length {data.Length} >>\nstream\n{data}") + new string(' ', PdfObjectParser.EndObjLookahead + pastFirstRead));

        using var document = new PdfReader().Open(new StrictCountingSource(file), ownsSource: true);

        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the end of the file; the declared length is kept."));
    }

    [Fact]
    public void White_space_past_the_first_read_after_a_stream_s_data_once_the_searches_may_read_no_more_is_read_from_within_the_file()
    {
        // Ten streams whose data share a megabyte read as much of the file as the searches may. Stream 13's data runs past
        // the window, and white space longer than the first read after it leads to its endstream: the read on past the first
        // finds the searches spent and reads nothing, the declared length is kept unconfirmed, and the source, which refuses
        // any read outside the file, is asked for no byte before its start (#167).
        const int Streams = 10;
        var data = Data(3 * Window);
        var (file, _) = NestedStreams(
            Streams,
            100_000,
            Invariant($"{Streams + 3} 0 obj\n<< /Length {data.Length} >>\nstream\n{data}{new string(' ', PdfObjectParser.EndObjLookahead + 10)}\nendstream\nendobj\n"));
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
        var reports = document.Diagnostics.Count;
        var stream = document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Skip(reports).Select(entry => entry.Code).Should().Equal(PdfDiagnosticCodes.StreamLengthInvalid);
    }

    [Fact]
    public void The_read_for_an_endobj_past_white_space_after_a_declared_length_no_endstream_follows_counts_with_the_searches()
    {
        // Stream 5's data runs past the window, and 100,000 spaces follow its declared length, then its object's endobj, with
        // no endstream: the read for an endstream past the length, the search for one from the data's start, and the read
        // for the endobj that keeps the length each cross those spaces, and each counts with the searches, which
        // EndStreamSearchPasses bounds.
        const int Blanks = 100_000;
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length, data, end: new string(' ', Blanks))), (6, "(after)"));
        using var document = new PdfReader().Open(file);

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(3L * Blanks)
            .And.BeLessThan(PdfFileReader.EndStreamSearchPasses * file.Length, "the searches read all they were asked for");
    }

    [Fact]
    public void Data_of_no_length_is_read_from_no_source()
    {
        // A source that does not hold the file in memory was asked to read the no bytes of a stream of /Length 0, which it
        // may refuse as it may any read past its end (#167). A stream of one byte beside it is read.
        var file = Document((StreamNumber, Stream(0, string.Empty)), (6, Stream(1, "x")));
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var empty = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();
        var one = document.GetObject(new PdfObjectId(6)).AsStream().Required();
        var before = source.BytesRead;

        empty.GetRawBytes().IsEmpty.Should().BeTrue();
        source.BytesRead.Should().Be(before);
        one.GetRawBytes().ToArray().Should().Equal((byte)'x');
        source.BytesRead.Should().Be(before + 1);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("     ", false)]
    [InlineData("     ", true)]
    [InlineData("\r\n% a comment between the data and its keyword\r\n", false)]
    [InlineData("\r\n% a comment between the data and its keyword\r\n", true)]
    [InlineData("\t\f\0 \r\n ", false)]
    [InlineData("\t\f\0 \r\n ", true)]
    public void A_length_any_white_space_or_comment_separates_from_endstream_is_confirmed(string gap, bool pastWindow)
    {
        // ISO 32000-1 (7.3.8.1) only says an end-of-line should precede endstream, and 7.2.3 makes a comment white space:
        // five spaces, or a comment, after a length that was right made it a wrong one, the gap taken into the data, and
        // the file past the window searched (#174). Past the window, the bytes after the declared length are all it reads.
        var data = Data(pastWindow ? 3 * Window : 100);
        var file = Document((StreamNumber, Stream(data.Length, data, end: gap + "endstream")), (6, "(six)"));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.TryGetStreamLengthFault(StreamNumber, out _).Should().BeFalse();
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();

        if (pastWindow)
        {
            (source.BytesRead - beforeLoading).Should().BeLessThanOrEqualTo(Window + (2 * PdfObjectParser.EndObjLookahead) + 8, "the window, then the bytes after the declared length");
        }
    }

    [Theory]
    [InlineData(3 * 8192, 100)]
    [InlineData(3 * 8192, 5_000)]
    [InlineData(3 * 8192, 200_000)]
    [InlineData(8192 - 200, 300)]
    public void White_space_before_endstream_that_runs_past_the_first_read_is_read_on_and_confirms_the_length(int length, int spaces)
    {
        // White space after the data longer than the reader reads at first, past the window or across its edge: the file is
        // read on as far as it runs, and the endstream after it confirms the length (#174).
        var data = Data(length);
        var file = Document((StreamNumber, Stream(data.Length, data, end: new string(' ', spaces) + "endstream")), (6, "(six)"));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("<< /Length 3 >>", false)]
    [InlineData("<< /Length 3 >>", true)]
    [InlineData("<< /Length -1 >>", false)]
    [InlineData("<< /Length 2147483647 >>", false)]
    [InlineData("<< /Length 2147483647 >>", true)]
    [InlineData("<< /Length 20000 >>", false)]
    [InlineData("<< /Length 9 0 R >>", false)]
    [InlineData("<< >>", false)]
    [InlineData("<< >>", true)]
    public void A_stream_that_lost_its_endstream_takes_nothing_of_the_object_after_it(string dictionary, bool pastWindow)
    {
        // Object 5 lost its endstream, and object 6, a stream, follows it. The search in the window took object 5's endobj,
        // object 6's header and its data up to its endstream — 49 bytes for "hello" —, and a declared length past it was
        // kept, whatever the search found. The search stops at object 6, the next object, and object 5's own endobj ends
        // its data, its end-of-line left out, wherever its /Length points (#174).
        var data = pastWindow ? Data(3 * Window) : "hello";
        var file = Document(
            (StreamNumber, dictionary + "\nstream\n" + data),
            (6, Stream(5, "world")),
            (7, "(" + new string('p', 30_000) + ")"));

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be(data);
        var diagnostic = document.Diagnostics.Should().ContainSingle().Which;
        diagnostic.Code.Should().Be(PdfDiagnosticCodes.StreamTruncated);
        diagnostic.Message.Should().EndWith(Invariant($"before the next object, at {HeaderOf(file, 6)}: its object's endobj ends it, after {data.Length} bytes."));
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("the object ends with its own endobj");

        Encoding.ASCII.GetString(document.GetObject(new PdfObjectId(6)).AsStream().Required().GetRawBytes().Span).Should().Be("world");
        document.Diagnostics.Should().ContainSingle("object 6 is read alone, whole");
    }

    [Fact]
    public void A_stream_that_lost_its_endstream_runs_to_a_header_its_object_has_no_endobj_before_and_lacks_its_endobj()
    {
        // No endstream, no endobj: the data runs to the next object's header, which no declared length passes, and the
        // object ends without its endobj (#174).
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(5 * Window, data, end: "\n7 0 obj\n(seven)")), (6, "(six)"));
        var seven = Encoding.Latin1.GetString(file).IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length + 1);

        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {5 * Window} bytes, and no endstream follows its data before the next object, at {seven}; the {data.Length + 1} bytes up to that object are taken as its data."));
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeTrue();
    }

    [Fact]
    public void The_search_stops_where_the_zeros_a_row_of_the_index_as_written_names_end_though_a_rebuilt_index_lacks_its_object()
    {
        // PDFium's urban planning report, object 695: a block of zeros erased the end of the stream's data, its endstream
        // and the objects after it, their headers with them. The rebuilt index lacks them, and a search it bounded would run
        // on to object 7's endstream; the index as written still places object 6 in the zeros, which end inside object 7's
        // data: the search stops there, and the endstream past it is not taken (#368). The next object said is object 6's
        // row, where the index places it.
        var data = Data(3 * Window);
        var file = Document(
            (StreamNumber, Stream(data.Length, data)),
            (6, "(" + new string('p', 2000) + ")"),
            (7, Stream(50, Data(50))));
        var dataStart = (int)DataStartOf(file, StreamNumber);
        var six = HeaderOf(file, 6);
        var zerosEnd = (int)DataStartOf(file, 7) + 20;
        Array.Clear(file, dataStart + (2 * Window), zerosEnd - (dataStart + (2 * Window)));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue("object 6 is nowhere near where the index places it");
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle()
            .Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {six}; the declared length is kept."));
    }

    [Fact]
    public void The_search_stops_at_the_next_object_of_an_index_rebuilt_as_the_document_opened()
    {
        // No index was written: the one the rebuild made is the only one, and object 6's endstream is past its header. The
        // object's endobj before it ends the data (#174).
        var data = Data(3 * Window);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Stream(data.Length - 7, data, end: "\n"))
            .WithObject(6, Stream(5, "hello"))
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);
        document.WasRepaired.Should().BeTrue();
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + 1);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Should().ContainSingle()
            .Which.Message.Should().EndWith(Invariant($"before the next object, at {HeaderOf(file, 6)}: its object's endobj ends it, after {data.Length + 1} bytes."));
    }

    [Fact]
    public void The_search_stops_at_an_object_header_the_bytes_hold_before_the_next_object_the_index_as_written_places()
    {
        // Object 5 lost its endstream, and object 12's header follows it, an object no index places: the index as written
        // places object 6 next, past object 12's endstream. The header the bytes hold is the nearer, and the search stops
        // there rather than take in object 12; object 5's endobj before it ends the data (#174).
        var data = Data(3 * Window);
        var file = Document(
            (StreamNumber, Stream(data.Length + 400, data, end: "\nendstreax\nendobj\n12 0 obj\n<< /Length 5 >>\nstream\nhello\nendstream")),
            (6, "(" + new string('p', 2000) + ")"));
        var twelve = HeaderOf(file, 12);
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + "\nendstreax".Length);
        HeaderOf(file, 6).Should().BeGreaterThan(twelve);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = data.Length + 400,
            Taken = data.Length + "\nendstreax".Length,
            EndStream = EndStreamState.MissingBeforeEndObj,
            NextObject = twelve,
            DataStart = dataStart,
        });
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length + 400} bytes, and no endstream follows its data before the next object, at {twelve}: its object's endobj ends it, after {data.Length + "\nendstreax".Length} bytes."));
    }

    [Theory]
    [InlineData(0, "letters")]
    [InlineData(-40, "letters")]
    [InlineData(-40, "letters past the window")]
    [InlineData(-40, "content")]
    [InlineData(-200, "spaces")]
    public void A_declared_length_that_fits_before_the_next_object_is_kept_though_that_object_s_row_is_shifted_back_into_the_data(int shift, string kind)
    {
        // Object 5 lost its endstream and its endobj, and its declared length ends before object 6's header. A row of object
        // 6 shifted back into object 5's data names no header there, and bounds nothing, on a space between a content
        // stream's operands or in spaces longer than a read at the row too: the data reads as with the row exact (#368).
        var data = kind switch
        {
            "letters past the window" => Data(3 * Window),
            "content" => Content(1302),
            "spaces" => Data(1100) + new string(' ', 200) + Data(2),
            _ => Data(1302),
        };
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(data.Length, data, end: "\n"));
        var six = file.Object(6, "(six)");
        rows[6] = six + shift;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var bytes = file.Bytes;

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Taken.Should().Be(data.Length);
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);
        fault.NextObject.Should().Be(six);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {six}; the declared length is kept."));
    }

    [Theory]
    [InlineData(-40)]
    [InlineData(-3)]
    public void An_endstream_a_search_finds_past_a_row_shifted_back_before_its_header_ends_the_data(int shift)
    {
        // Object 5's declared length is 40 bytes short of its endstream, and object 6's row is shifted back into object 5's
        // data, or its endobj, where it names no header. The search passes it, and the endstream it finds, past the row or
        // before it, is followed by object 6's header, the row's own: it ends the data.
        var data = Data(1302);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length - 40, data)),
        };
        rows[6] = file.Object(6, "(six)") + shift;
        rows[7] = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(data.Length);

        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length - 40} bytes but ended after {data.Length}."));
    }

    [Theory]
    [InlineData("erased flash", "string")]
    [InlineData("another file", "string")]
    [InlineData("spaces", "string")]
    [InlineData("spaces", "spaces past the read")]
    [InlineData("erased flash", "stream")]
    [InlineData("another file", "stream")]
    [InlineData("erased flash", "length")]
    [InlineData("erased flash", "last stream")]
    [InlineData("erased flash", "last length")]
    [InlineData("spaces", "last length")]
    [InlineData("another file", "last length")]
    public void Bytes_other_than_zeros_written_over_an_endstream_and_the_next_header_end_the_search_at_that_object_s_row(string filler, string six)
    {
        // Damage wrote over object 5's endstream and endobj and object 6's header with bytes other than zeros: object 6's row
        // names no header, and the search that passes it stops at object 7's, another object's than the row's, finds object
        // 6's endstream, which object 7's header follows, or the table where object 6 is the last, or runs to the end of the
        // file. The row bounds the search where it points: the declared length that fits before it is kept, and with none,
        // object 6 holding it, the data ends at the row.
        var data = Data(1302);
        var file = new HandWrittenFile();
        var length = six is "length" or "last length";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, length ? "<< /Length 6 0 R >>\nstream\n" + data + "\nendstream" : Stream(data.Length, data)),
            [6] = file.Object(6, six switch
            {
                "stream" or "last stream" => Stream(50, Data(50)),
                "length" or "last length" => Invariant($"{data.Length}"),
                "spaces past the read" => new string(' ', 100) + "(six)",
                _ => "(six)",
            }),
        };

        if (six is not ("last stream" or "last length"))
        {
            rows[7] = file.Object(7, "(seven)");
        }

        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        var dataStart = DataStartOf(bytes, StreamNumber);
        var from = (int)dataStart + data.Length + 1;
        byte[] foreign = [.. "JFIF Exif II* lorem ipsum dolor sit amet "u8, 0xB5, 0xE9, 0xFF, 0xD8];

        for (var at = from; at < rows[6] + "6 0 obj".Length; at++)
        {
            bytes[at] = filler switch
            {
                "erased flash" => 0xFF,
                "spaces" => (byte)' ',
                _ => foreign[(at - from) % foreign.Length],
            };
        }

        using var document = new PdfReader().Open(bytes);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);

        if (length)
        {
            stream.RawLength.Should().Be((int)(rows[6] - dataStart));
            document.Diagnostics.Where(d => d.Position == dataStart).Should().ContainSingle().Which.ToString().Should().Be(
                Invariant($"Warning stream.length-invalid at {dataStart}: The stream's /Length names object 6 0, which could not be read, and no endstream follows its data before the next object, at {rows[6]}; the {rows[6] - dataStart} bytes up to that object are taken as its data."));
        }
        else
        {
            Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be(data);
            document.Diagnostics.Where(d => d.Position == dataStart).Should().ContainSingle().Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {rows[6]}; the declared length is kept."));
        }
    }

    [Fact]
    public void Bytes_holding_NULs_written_over_two_headers_end_the_search_at_the_first_row_they_cover()
    {
        // Another file's bytes, NULs among them, were written from inside object 5's data, whose /Length names object 6,
        // through object 7's header: object 6's row lies on a byte that begins no header, and object 7's on a NUL before a
        // letter, where the search past object 6's row stops, at no header. Object 6's row bounds the search where it points,
        // as the index as written places the next object: the data, which no declared length fits, ends there.
        var data = Data(1302);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, "<< /Length 6 0 R >>\nstream\n" + data + "\nendstream"),
            [6] = file.Object(6, Invariant($"{data.Length}")),
            [7] = file.Object(7, "(seven)"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        var dataStart = DataStartOf(bytes, StreamNumber);
        var from = (int)dataStart + 1000;
        byte[] foreign = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, .. "JFIF"u8, 0, 1, 1, 0, 0x48, 0, 0x48, 0, 0, 0xB5, 0xE9];

        for (var at = from; at < rows[7] + "7 0 obj".Length; at++)
        {
            bytes[at] = foreign[(at - from) % foreign.Length];
        }

        bytes[rows[6]] = 0xB5;
        bytes[rows[7]] = 0;
        bytes[rows[7] + 1] = (byte)'X';

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be((int)(rows[6] - dataStart));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        document.Diagnostics.Where(d => d.Position == dataStart).Should().ContainSingle().Which.ToString().Should().Be(
            Invariant($"Warning stream.length-invalid at {dataStart}: The stream's /Length names object 6 0, which could not be read, and no endstream follows its data before the next object, at {rows[6]}; the {rows[6] - dataStart} bytes up to that object are taken as its data."));
    }

    [Theory]
    [InlineData("\r\nends{0}tream\r", 3, false, false)]
    [InlineData("\r\nendam\r", 0, false, false)]
    [InlineData("\r\nends{0}tream\r", 40, false, false)]
    [InlineData("\r\nends{0}tream\r", 3, true, false)]
    [InlineData("\r\nendam\r", 0, true, false)]
    [InlineData("\r\nends{0}tream\r", 40, true, false)]
    [InlineData("\r\nends{0}tream\r", 3, false, true)]
    [InlineData("\r\nendam\r", 0, true, true)]
    [InlineData("\nends{0}tream\n", 64, false, false)]
    [InlineData("\r\nends{0}tream\r", 64, false, true)]
    [InlineData("\rendXYZeam\r", 0, false, false)]
    [InlineData("\r\nndstream\r", 0, false, false)]
    [InlineData("\r\nndstream\r", 0, true, false)]
    [InlineData("ndstream\r", 0, true, false)]
    [InlineData("\rtream\r", 0, true, false)]
    [InlineData("\r\nream\r", 0, true, false)]
    [InlineData("\r\nndstream\r", 0, true, true)]
    [InlineData("\r\nXnds{0}tream\r", 3, false, false)]
    [InlineData("ends{0}tream\r", 3, false, false)]
    [InlineData("\r\n\0\0\0\0stream\r", 0, false, false)]
    public void A_declared_length_what_is_left_of_a_damaged_endstream_parts_from_its_object_s_endobj_is_kept(
        string damaged, int spaces, bool shifted, bool pastWindow)
    {
        // A copy damaged in place inserted bytes into the stream's endstream, deleted some or wrote over them, its /Length
        // right: no search finds the keyword, and the object's endobj took what is left of it in as data. The row of the
        // next object, shifted by the same damage — into its header where bytes were deleted — or not, changes nothing; the
        // scan ends the data where a load does.
        var between = damaged.Replace("{0}", new string(' ', spaces), StringComparison.Ordinal);
        var data = pastWindow ? Data(3 * Window) : Data(1302);
        var bytes = EndObjAfterLine(data, between, shifted ? between.Length - "\r\nendstream\r".Length : 0, out var six);
        var dataStart = DataStartOf(bytes, StreamNumber);

        using var document = new PdfReader().Open(bytes);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be(data);
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {six}; the declared length is kept."));
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();
        document.Reader.ScannedDataEnd(dataStart, dataStart + data.Length, out _).Should().Be(dataStart + data.Length);
    }

    [Theory]
    [InlineData("\r\nXnds{0}treaX\r", 3, false)]
    [InlineData("\r\nen{0}m\r", 3, false)]
    [InlineData("\ne\n", 0, false)]
    [InlineData("\nends{0}tream\n", 65, false)]
    [InlineData("\r\nends{0}tream\r", 65, true)]
    [InlineData("\r\n", 0, false)]
    [InlineData("\n\n", 0, false)]
    [InlineData("\r\nends\n{0}tream\r", 3, false)]
    [InlineData("\r\nends{0}tream ", 3, false)]
    [InlineData("\r\nends{0}X\r", 65, false)]
    public void A_declared_length_a_line_parts_from_its_object_s_endobj_that_no_damaged_endstream_left_ends_no_data(
        string line, int spaces, bool pastWindow)
    {
        // A line that keeps fewer than four bytes of the keyword at its ends, one that holds more bytes than damage in place
        // leaves, between those or in all, a line that no end of line parts from the endobj, or that holds one, is taken as
        // data up to the object's endobj, as are no bytes where only white space parts the endobj from the declared length.
        var between = line.Replace("{0}", new string(' ', spaces), StringComparison.Ordinal);
        var data = pastWindow ? Data(3 * Window) : Data(1302);
        var taken = data.Length + between.TrimEnd('\r', '\n').Length;
        var file = EndObjAfterLine(data, between, 0, out _);
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(taken);

        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamTruncated);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndObj);
        document.Reader.ScannedDataEnd(dataStart, dataStart + data.Length, out _).Should().Be(dataStart + taken);
    }

    [Theory]
    [InlineData("\r\nends{0}tream\r", 3)]
    [InlineData("\r\nendam\r", 0)]
    public void What_is_left_of_a_damaged_endstream_the_source_gives_short_parts_a_declared_length_from_its_endobj_as_data(string damaged, int spaces)
    {
        // The data runs past the window, and what is left of a damaged endstream parts its declared length from its object's
        // endobj; the source gives a byte fewer than asked where the line is read. What it gives is no damaged endstream:
        // the data runs to the object's endobj, for a load as for the scan. The read counts with the searches what the source
        // gives, a byte fewer than the source that gives the line whole.
        var between = damaged.Replace("{0}", new string(' ', spaces), StringComparison.Ordinal);
        var data = Data(3 * Window);
        var taken = data.Length + between.TrimEnd('\r', '\n').Length;
        var file = EndObjAfterLine(data, between, 0, out _);
        var dataStart = DataStartOf(file, StreamNumber);
        var declaredEnd = dataStart + data.Length;
        using var source = new ShortCountSource(file, (offset, held) => offset == declaredEnd && held == between.Length ? held - 1 : held);
        long wholeSpent;

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(StreamNumber));
            wholeSpent = whole.Reader.EndStreamSearchBytes;
        }

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(taken);

        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamTruncated);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndObj);
        (wholeSpent - document.Reader.EndStreamSearchBytes).Should().Be(1);
        document.Reader.ScannedDataEnd(dataStart, declaredEnd, out _).Should().Be(dataStart + taken);
        source.ShortReads.Should().Be(2);
    }

    /// <summary>
    /// A file whose stream, object 5, declares the length of <paramref name="data"/> and has <paramref name="between"/> where
    /// its <c>endstream</c> would be, right before its <c>endobj</c>; object 6, which <paramref name="six"/> places, follows
    /// it, and its row lies <paramref name="rowShift"/> bytes before its header.
    /// </summary>
    private static byte[] EndObjAfterLine(string data, string between, int rowShift, out long six)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(data.Length, data, end: between + "endobj\n"));
        six = file.Object(6, "(six)");
        rows[6] = six - rowShift;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        return file.Bytes;
    }

    [Fact]
    public void A_stream_s_own_row_shifted_into_white_space_in_its_data_bounds_nothing_of_its_search()
    {
        // Object 5's row points into a run of white space at the start of its own data, where a load finds no header and
        // finds its own near it. The search for its lost endstream steps that row over, which would otherwise stop it where
        // the run ends: it stops at object 6, and the object's endobj, which follows the declared length, keeps it.
        var data = new string(' ', 200) + Data(300);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length, data, end: string.Empty)),
            [6] = file.Object(6, "(six)"),
        };
        var bytes = file.Bytes;
        rows[StreamNumber] = DataStartOf(bytes, StreamNumber) + 10;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which.Message.Should().Be(
            Invariant($"The stream has no endstream: its object's endobj follows the {data.Length} bytes it declared, which are taken as its data."));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-40)]
    public void Rows_in_a_block_of_zeros_stop_a_lost_endstream_s_search_where_the_zeros_end_however_far_into_them_they_point(int shift)
    {
        // As in PDFBox's damaged report, a block of zeros erased the end of object 5's data, its endstream, object 6 and the
        // start of object 7, a stream whose data and endstream survive. The rows of objects 6 and 7, shifted or not, name
        // zeros a read cannot see past: the search stops where the zeros end, before object 7's endstream, and the declared
        // length, which fits before there, is kept whatever the shift (#368). The next object said is object 6's row.
        var data = Data(1302);
        var bytes = ZerosOverObjectSix(data, shift, out var rows);

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {rows[6]}; the declared length is kept."));
    }

    [Fact]
    public void A_row_shifted_back_before_a_block_of_zeros_that_erased_its_object_s_header_bounds_the_search_where_it_points()
    {
        // As in PDFBox's damaged report, a block of zeros erased the end of object 5's data, its endstream, object 6 and the
        // start of object 7; object 6's row is shifted 400 bytes back, before the zeros, where it names no header, and object
        // 7's into them. The search past object 6's row stops where the zeros end, at no header of object 6's that would prove
        // the row shifted: the row bounds the search where it points, as the index as written places the next object, and
        // the data, which the declared length runs past, ends there.
        var data = Data(1302);
        var bytes = ZerosOverObjectSix(data, -400, out var rows);
        var dataStart = DataStartOf(bytes, StreamNumber);

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be((int)(rows[6] - dataStart));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows its data before the next object, at {rows[6]}; the {rows[6] - dataStart} bytes up to that object are taken as its data."));
    }

    [Fact]
    public void Zeros_at_a_row_that_the_source_gives_nothing_of_past_a_read_at_the_row_bound_the_search_where_the_row_points()
    {
        // The file of the theory above, object 6's row shifted 40 bytes back into the zeros, before where the declared length
        // ends; the source gives nothing where the read at the row ends. Where the zeros end cannot be read: the row bounds
        // the search, and the data, which the declared length runs past, ends there.
        var data = Data(1302);
        var bytes = ZerosOverObjectSix(data, -40, out var rows);
        var dataStart = DataStartOf(bytes, StreamNumber);
        using var source = new ShortCountSource(bytes, (offset, held) => offset == rows[6] + PdfObjectParser.EndObjLookahead ? 0 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be((int)(rows[6] - dataStart));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        source.ShortReads.Should().Be(1);
    }

    /// <summary>
    /// A file whose stream, object 5, declares the length of <paramref name="data"/>, which a block of zeros erased from its
    /// 1,000th byte on, with its endstream, object 6 and the first 20 bytes of the data of object 7, a stream; object 8
    /// follows. The rows of objects 6 and 7, which <paramref name="rows"/> holds with the others, lie
    /// <paramref name="shift"/> bytes from their headers.
    /// </summary>
    private static byte[] ZerosOverObjectSix(string data, int shift, out Dictionary<int, long> rows)
    {
        var file = new HandWrittenFile();
        rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length, data)),
        };
        rows[6] = file.Object(6, "(" + new string('p', 2000) + ")") + shift;
        rows[7] = file.Object(7, Stream(50, Data(50))) + shift;
        rows[8] = file.Object(8, "(eight)");
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var bytes = file.Bytes;
        var dataStart = DataStartOf(bytes, StreamNumber);
        var zerosEnd = DataStartOf(bytes, 7) + 20;
        Array.Clear(bytes, (int)dataStart + 1000, (int)(zerosEnd - dataStart - 1000));
        return bytes;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false, -20)]
    public void A_row_on_zeros_that_end_within_a_read_at_it_stops_a_lost_endstream_s_search_where_they_end(bool stream, bool comment, int shift = 0)
    {
        // A block of zeros erased the end of object 5's data, its endstream and endobj, and object 6's header, a comment
        // before them or not, and ends 10 bytes into object 6: a read at its row sees what is left of the object past them,
        // no header. The search stops where they end, before object 6's endobj or endstream, and the declared length, which
        // fits before there, is kept (#368), whether object 6's row names its header or lies 20 bytes back, before where the
        // length ends; the next object said is object 6's row.
        var data = Data(1302);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length, data)),
        };
        var six = file.Object(6, stream ? "<</Length 50>>\nstream\n" + Data(50) + "\nendstream" : "(" + new string('p', 2000) + ")");
        rows[6] = six + shift;
        rows[7] = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        var dataStart = DataStartOf(bytes, StreamNumber);
        var zerosEnd = six + 10;
        Array.Clear(bytes, (int)dataStart + 1000, (int)(zerosEnd - dataStart - 1000));

        if (comment)
        {
            "% erased\n"u8.CopyTo(bytes.AsSpan((int)six));
        }

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {rows[6]}; the declared length is kept."));
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(10)]
    public void Data_no_declared_length_fits_ends_at_the_row_of_an_object_zeros_erased_however_far_past_the_row_they_run(int pastRow)
    {
        // A block of zeros erased the end of object 5's data, its endstream and endobj, and object 6, which holds its length,
        // and runs on past object 6's row, beyond a read at the row or within one. No declared length is read: the data ends
        // at the row, as where no zeros lie, not where they end (#368).
        var data = Data(2000);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, "<< /Length 6 0 R >>\nstream\n" + data + "\nendstream"),
            [6] = file.Object(6, Invariant($"{data.Length}")),
            [7] = file.Object(7, "(" + new string('p', 4000) + ")"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        var dataStart = DataStartOf(bytes, StreamNumber);
        Array.Clear(bytes, (int)dataStart + 1500, (int)(rows[6] + pastRow - dataStart - 1500));

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be((int)(rows[6] - dataStart));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);
        fault.NextObject.Should().Be(rows[6]);
        document.Diagnostics.Where(d => d.Position == dataStart).Should().ContainSingle().Which.ToString().Should().Be(
            Invariant($"Warning stream.length-invalid at {dataStart}: The stream's /Length names object 6 0, which could not be read, and no endstream follows its data before the next object, at {rows[6]}; the {rows[6] - dataStart} bytes up to that object are taken as its data."));
    }

    [Fact]
    public void Spaces_in_the_data_that_rows_shifted_into_them_name_are_read_once_however_many_rows_they_hold()
    {
        // The rows of objects 6, 7 and 8 are shifted into spaces in object 5's data, longer than a read at a row, that lead to
        // no header: the first row's read goes on to where they end, and the rows after it, inside them, are passed. The
        // searches count no more than twice the spaces past the first row, and the declared length is kept.
        var data = Data(200) + new string(' ', 1100) + Data(2);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(data.Length, data, end: "\n"));
        file.Object(6, "(six)");
        file.Object(7, "(seven)");
        file.Object(8, "(eight)");
        var spaces = DataStartOf(file.Bytes, StreamNumber) + 250;
        rows[6] = spaces;
        rows[7] = spaces + 1;
        rows[8] = spaces + 2;
        file.Table(9, rows, "/Size 9 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.EndStreamSearchBytes.Should().BeLessThanOrEqualTo(2 * 1050);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(9000)]
    public void Spaces_the_searches_of_two_streams_pass_end_neither_where_another_object_follows(int before)
    {
        // Object 8, which lost its endstream, lies inside the data of object 5, which lost its own, and its row points into
        // its header, where it names none; object 6's row points into spaces inside object 8's data, past 100 or 9,000 bytes
        // of it, that lead to no header. Object 5's search passes both rows and stops at object 8's header, before them.
        // Object 8's passes object 6's row, where what ends the spaces was read once for both, from the file past either
        // window, and stops at object 7's row, another object's than the one passed: that row bounds it after all, as the
        // index as written places the next object.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        var eight = "\n8 0 obj\n<< /Length 40000 >>\nstream\n";
        file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(5000, Data(300) + eight + Data(before) + new string(' ', 200) + Data(100), end: "\n"));
        rows[7] = file.Object(7, "(seven)");
        var bytes = file.Bytes;
        var outer = DataStartOf(bytes, StreamNumber);
        var header = outer + 301;
        var inner = outer + 300 + eight.Length;
        var spacesEnd = inner + before + 200;
        rows[8] = header + 2;
        rows[6] = inner + before + 10;
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(301);
        document.GetObject(new PdfObjectId(8)).AsStream().Required().RawLength.Should().Be(before + 10);

        document.Reader.TryGetStreamLengthFault(8, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        source.Reads[rows[6] + PdfObjectParser.EndObjLookahead].Should().Be(1, "the spaces past the read at the row are read once");
        source.Reads.GetValueOrDefault(spacesEnd - 1).Should().Be(before > Window ? 1 : 0, "what ends them is read once, past both windows");
    }

    [Fact]
    public void Zeros_a_row_names_past_the_endstream_a_search_finds_are_not_read()
    {
        // Object 5's declared length is 40 bytes short of its endstream, and a block of zeros erased object 6 and runs on
        // far past its row: the search finds the endstream before the row, and where the zeros end is never read.
        var data = Data(3000);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length - 40, data)),
            [6] = file.Object(6, "(" + new string('p', 2 * PdfFileReader.EndStreamSearchChunk) + ")"),
            [7] = file.Object(7, "(seven)"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        Array.Clear(bytes, (int)rows[6], PdfFileReader.EndStreamSearchChunk);

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.EndStreamSearchBytes.Should().BeLessThan(PdfObjectParser.EndObjLookahead);
    }

    [Fact]
    public void Zeros_a_row_names_past_a_header_the_search_stops_at_are_not_read()
    {
        // Object 5 lost its endstream, and the header of an object the index lacks follows its data; a block of zeros erased
        // object 6 and runs on far past its row. The search stops at that header, before the row, and where the zeros end is
        // never read: the declared length, which fits before the header, is kept.
        var data = Data(3000);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length, data, end: "\n8 0 obj\n(eight)")),
            [6] = file.Object(6, "(" + new string('p', 2 * PdfFileReader.EndStreamSearchChunk) + ")"),
            [7] = file.Object(7, "(seven)"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;
        Array.Clear(bytes, (int)rows[6], PdfFileReader.EndStreamSearchChunk);

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.EndStreamSearchBytes.Should().BeLessThan(PdfObjectParser.EndObjLookahead);
    }

    [Fact]
    public void Zeros_a_row_names_that_end_the_file_within_a_read_at_it_bound_no_declared_length_that_ends_in_them()
    {
        // Object 6's row names zeros that end the file 20 bytes past it, within a read at the row, and object 5's declared
        // length, which no endstream follows, ends 10 bytes into them: the search runs to the end of the file, as the white
        // space at the row does, and the declared length is kept.
        var data = Data(300);
        var probe = Written(data, 0, 0);
        var row = probe.Length - 20;
        var length = row + 10 - DataStartOf(probe, StreamNumber);

        using var document = new PdfReader().Open(Written(data, row, length));
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be((int)length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(row);

        // The length is written with ten digits, and the rows are as wide whatever they place: the file is as long, whatever
        // the length and the row.
        static byte[] Written(string data, long row, long length)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [6] = row,
            };
            rows[StreamNumber] = file.Position;
            file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream((int)length, data, end: "\nx\n", width: 10));
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            file.Raw(new string('\0', 30));
            return file.Bytes;
        }
    }

    [Fact]
    public void A_row_that_names_the_end_of_the_file_bounds_no_search()
    {
        // Object 6's row names the end of the file, where no byte is: it places nothing the search for object 5's lost
        // endstream could stop at, which runs to the end of the file, and the declared length is kept.
        var data = Data(300);
        var row = Written(data, 0).Length;

        using var document = new PdfReader().Open(Written(data, row));
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        (fault.EndStream, fault.NextObject).Should().Be((EndStreamState.MissingBeforeEndOfFile, (long?)null));

        static byte[] Written(string data, long row)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [6] = row,
            };
            rows[StreamNumber] = file.Position;
            file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(data.Length, data, end: "\nx\n"));
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            return file.Bytes;
        }
    }

    [Fact]
    public void A_stream_of_no_length_whose_endobj_ends_its_data_near_the_file_s_start_reads_nothing_before_its_data()
    {
        // Object 5, the file's first, is a stream whose /Length names an object the index lacks, its endstream lost, and its
        // endobj ends its data within a damaged endstream's reach of the file's start: no length ends the data, and nothing
        // before it is read for what is left of an endstream; the endobj ends the data.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [StreamNumber] = file.Object(StreamNumber, "<< /Length 9 0 R >>\nstream\nab"),
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(2);
    }

    [Theory]
    [InlineData("X\n", 0, 2)]
    [InlineData("{0}\n", 76, 0)]
    public void The_line_between_a_declared_length_and_its_object_s_endobj_is_read_within_a_damaged_endstream_s_bounds_alone(
        string line, int run, int counted)
    {
        // The data runs past the window, no endstream follows its declared length, and a line parts that length from its
        // object's endobj: a byte and its end of line, read for what is left of a damaged endstream though they hold none, and
        // counted with the searches; or 76 bytes and its end of line, more than damage in place leaves, which are not read.
        // Either way the data runs to the endobj, and a source that gives nothing of that line counts that much fewer.
        var between = line.Replace("{0}", new string('x', run), StringComparison.Ordinal);
        var data = Data(3 * Window);
        var file = EndObjAfterLine(data, between, 0, out _);
        var declaredEnd = DataStartOf(file, StreamNumber) + data.Length;
        using var whole = new PdfReader().Open(file);
        using var none = new PdfReader().Open(
            new ShortCountSource(file, (offset, held) => offset == declaredEnd && held == between.Length ? 0 : held), ownsSource: true);

        foreach (var document in (PdfDocument[])[whole, none])
        {
            document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(data.Length + between.Length - 1);
        }

        (whole.Reader.EndStreamSearchBytes - none.Reader.EndStreamSearchBytes).Should().Be(counted);
    }

    [Fact]
    public void A_search_past_a_row_that_the_endstream_it_finds_ends_at_is_made_again_up_to_the_row()
    {
        // Object 5's data runs past the window, its declared length short of its endstream, and object 6's row points right
        // past that keyword, where it names no header: the endstream ends at the row, and proves nothing of it, whatever
        // header follows. The search is made again up to the row, and reads the data past the window once more, to the same
        // endstream.
        var data = Data(3 * Window);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(50, data)),
        };
        rows[6] = file.Object(6, "(six)") - "\nendobj\n".Length;
        rows[7] = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(data.Length);

        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(2L * (data.Length - Window));
    }

    [Fact]
    public void What_is_left_of_a_damaged_endstream_the_bytes_held_end_with_is_read_from_them()
    {
        // The end of line before the stream's endobj is the last byte the parser holds of its object, and what is left of a
        // damaged endstream comes before it: it is read from the bytes held, not asked again of the source, which would give
        // a byte fewer, and the declared length is kept.
        const string Between = "\r\nends   tream\r";
        var probe = EndObjAfterLine(Data(8000), Between, 0, out _);
        var data = Data((int)(HeaderOf(probe, StreamNumber) + Window - Between.Length - DataStartOf(probe, StreamNumber)));
        var file = EndObjAfterLine(data, Between, 0, out _);
        var declaredEnd = DataStartOf(file, StreamNumber) + data.Length;
        using var source = new ShortCountSource(file, (offset, held) => offset == declaredEnd && held == Between.Length ? held - 1 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(data.Length);

        source.ShortReads.Should().Be(0);
    }

    [Fact]
    public void White_space_at_a_row_whose_read_the_bytes_held_end_with_is_read_from_them()
    {
        // Object 6's row lies in spaces between object 5, which lost its endstream, and object 6's header, where the read at
        // the row ends with the last byte the parser holds of object 5: it is read from the bytes held, not asked again of the
        // source, which would give a byte fewer, and the spaces are read on to object 6's header.
        var probe = Written(7000, 0);
        var row5 = HeaderOf(probe, StreamNumber);
        var length = 7000 + (int)(row5 + 7900 - (HeaderOf(probe, 6) - 300));
        var place = row5 + Window - PdfObjectParser.EndObjLookahead;
        var file = Written(length, place);
        using var source = new ShortCountSource(file, (offset, held) => offset == place - 1 && held == PdfObjectParser.EndObjLookahead + 1 ? held - 1 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(length);

        source.ShortReads.Should().Be(0);

        // The rows are as wide whatever they place: the file is as long, whatever object 6's row places.
        static byte[] Written(int length, long row)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [StreamNumber] = file.Object(StreamNumber, Stream(length, Data(length), end: string.Empty)),
                [6] = row,
            };
            file.Raw(new string(' ', 300));
            file.Object(6, "(six)");
            rows[7] = file.Object(7, "(seven)");
            file.Table(8, rows, "/Size 8 /Root 1 0 R");
            return file.Bytes;
        }
    }

    [Fact]
    public void The_header_a_search_past_a_passed_row_stops_at_is_read_from_the_bytes_held_where_they_end_with_its_read()
    {
        // Object 6's row points into the data of object 5, which lost its endstream, and names no header there; the search
        // past it stops at object 7's header, where the read for the header's number ends with the last byte the parser holds
        // of object 5: it is read from the bytes held, not asked again of the source, which would give a byte fewer. Object
        // 7's header proves nothing of object 6's row, which bounds the search.
        var probe = Written(7000);
        var length = 7000 + (int)(HeaderOf(probe, StreamNumber) + Window - PdfObjectParser.EndObjLookahead - HeaderOf(probe, 7));
        var file = Written(length);
        var seven = HeaderOf(file, 7);
        using var source = new ShortCountSource(file, (offset, held) => offset == seven && held == PdfObjectParser.EndObjLookahead ? held - 1 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(50);

        source.ShortReads.Should().Be(0);

        static byte[] Written(int length)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };
            rows[StreamNumber] = file.Position;
            var head = Invariant($"{StreamNumber} 0 obj\n<< /Length 100 >>\nstream\n");
            file.Raw(head + Data(length) + "\n");
            rows[6] = rows[StreamNumber] + head.Length + 50;
            rows[7] = file.Object(7, "(seven)");
            file.Table(8, rows, "/Size 8 /Root 1 0 R");
            return file.Bytes;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_passed_row_s_own_header_whose_keyword_ends_a_read_at_it_proves_the_row_shifted_only_where_it_ends_the_file(bool endsFile)
    {
        // Object 6's row points 100 bytes into the data of object 5, which lost its endstream, and names no header there; the
        // search past it stops at object 6's header, whose obj keyword ends the read at it. Written with zeros leading its
        // number, short of the end of the file, a longer word may follow the keyword: it proves nothing of the row, which
        // bounds the search. Ending the file, past the table, it is whole, and proves the row shifted back into the data: the
        // declared length, which ends past the row and before the header, is kept.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        var head = Invariant($"{StreamNumber} 0 obj\n<< /Length 200 >>\nstream\n");
        file.Raw(head + Data(400) + "\n");
        rows[6] = rows[StreamNumber] + head.Length + 100;

        if (endsFile)
        {
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            file.Raw("6 0 obj");
        }
        else
        {
            file.Raw(new string('0', PdfObjectParser.EndObjLookahead - "6 0 obj".Length) + "6 0 obj\n(six)\nendobj\n");
            rows[7] = file.Object(7, "(seven)");
            file.Table(8, rows, "/Size 8 /Root 1 0 R");
        }

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(endsFile ? 200 : 100);
    }

    [Fact]
    public void White_space_that_ends_the_file_past_a_passed_row_s_endstream_and_endobj_is_not_read_past()
    {
        // Object 5, the file's last, past its table, declares a length its endstream does not follow, and object 6's row
        // points into its data and names no header there. The search past the row finds the endstream, whose endobj only
        // white space follows to the end of the file, past the 512 bytes the reader parses an object through: nothing there
        // proves the row shifted, and the source, which refuses any read at the end of the file, is asked for nothing there.
        // The row bounds the search, and the declared length, which fits before it, is kept.
        var data = Data(3000);
        var probe = Written(data, 0, 0);
        var five = probe.Length - Body(data).Length;
        var file = Written(data, five, five + Body(data).IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length + 100);
        using var source = new StrictCountingSource(file);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 512 } };

        using var document = new PdfReader(options).Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(50);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(five + Body(data).IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length + 100);

        static string Body(string data) => Invariant($"{StreamNumber} 0 obj\n<< /Length 50 >>\nstream\n{data}\nendstream\nendobj\n   \n");

        // The rows are as wide whatever they place: the file is as long, whatever its rows place.
        static byte[] Written(string data, long five, long six)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [StreamNumber] = five,
                [6] = six,
            };
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            file.Raw(Body(data));
            return file.Bytes;
        }
    }

    [Fact]
    public void Another_object_s_header_that_ends_spaces_at_a_row_bounds_the_search_there_though_the_source_gives_it_short()
    {
        // Object 6's row lies at the start of 9,000 spaces in the data of object 5, which lost its endstream; the header of
        // object 9, which the index lacks, ends them, past the window, where the source gives three bytes of the read at it.
        // What it gives does not tell a header there from none: the header bounds the search all the same, and the declared
        // length, which ends in the spaces, is kept.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        var head = Invariant($"{StreamNumber} 0 obj\n<< /Length 600 >>\nstream\n");
        file.Raw(head + Data(100) + new string(' ', 9000));
        var nine = file.Object(9, "(nine)");
        rows[6] = rows[StreamNumber] + head.Length + 100;
        rows[7] = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var source = new ShortCountSource(file.Bytes, (offset, held) => offset == nine - 1 && held == PdfObjectParser.EndObjLookahead + 1 ? 3 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(600);

        source.ShortReads.Should().Be(1);
    }

    [Fact]
    public void A_row_on_a_header_the_data_spells_bounds_the_search_though_the_source_gives_it_short()
    {
        // Object 6's row points past the window into the data of object 5, which declares a length its endstream does not
        // follow, at a header the data spells after a regular byte, which only a load reads; the source gives three bytes of
        // the read at the row. What it gives does not tell a header there from none: the row bounds the search, short of
        // object 5's endstream, and the declared length, which fits before it, is kept.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Object(StreamNumber, Stream(50, Data(9000) + "x6 0 obj" + Data(100)));
        file.Object(6, "(six)");
        rows[7] = file.Object(7, "(seven)");
        var spelled = Encoding.Latin1.GetString(file.Bytes).IndexOf("x6 0 obj", StringComparison.Ordinal) + 1;
        rows[6] = spelled;
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var source = new ShortCountSource(file.Bytes, (offset, held) => offset == spelled - 1 && held == PdfObjectParser.EndObjLookahead + 1 ? 3 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be(50);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(spelled);
    }

    [Fact]
    public void A_search_made_again_up_to_a_passed_row_once_the_searches_may_read_no_more_reads_the_bytes_held_alone()
    {
        // Ten streams whose data share a megabyte leave the searches a few bytes. Stream 13's data runs past the window and past
        // object 14's row, which names no header there, to object 15's header: its search reads up to it, no header of object
        // 14's, and is made again up to the row once the searches may read no more, in the bytes held alone, which do not
        // reach the row: the data up to the row is taken without a search.
        const int Streams = 10;
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams, "13 0 obj\n<< /Length 100000 >>\nstream\n" + Data(3 * Window), Data(500) + "\n", "15 0 obj\n(fifteen)\nendobj\n");
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var reports = document.Diagnostics.Count;
        document.GetObject(new PdfObjectId(Streams + 3));

        document.Diagnostics.Skip(reports).Should().ContainSingle().Which.Message.Should().EndWith(
            "without a search, the document's searches for endstream having read as much of the file as they may.");
    }

    [Fact]
    public void What_follows_an_endstream_past_a_passed_row_once_the_searches_may_read_no_more_is_asked_of_no_source_outside_the_file()
    {
        // Ten streams whose data share a megabyte leave the searches a few bytes. Stream 13's data, within its window, holds
        // object 14's row, which names no header there, then an endstream: the search finds it in the bytes held, reading
        // nothing, and the read after the data that finds the keyword spends what the searches had left. What follows the
        // keyword is not read, nor asked of the source outside the file, which refuses that: the row bounds the search, and
        // the declared length, which fits before it, is kept.
        const int Streams = 10;
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams, "13 0 obj\n<< /Length 50 >>\nstream\n" + Data(300), Data(300) + "\nendstream\nendobj\n", "15 0 obj\n(fifteen)\nendobj\n");
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().RawLength.Should().Be(50);
        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
    }

    [Fact]
    public void The_read_of_the_header_a_search_past_a_passed_row_stops_at_counts_with_the_searches()
    {
        // Ten streams whose data share a megabyte leave the searches a few bytes. Stream 13's data holds object 14's row, which
        // names no header there, and object 15's header ends it where the read for that header's number runs past the bytes
        // the parser holds: the search reads nothing, and that read spends what the searches had left. Stream 16, which lost
        // its endstream past its window, is then not searched.
        const int Streams = 10;
        const string Thirteen = "13 0 obj\n<< /Length 50 >>\nstream\n";
        var fourteen = Data(100) + "\n";
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams,
            Thirteen + Data(Window - 30 - Thirteen.Length - fourteen.Length),
            fourteen,
            "15 0 obj\n(fifteen)\nendobj\n",
            "16 0 obj\n<< /Length 50 >>\nstream\n" + Data(3 * Window) + "\nendobj\n",
            "17 0 obj\n(seventeen)\nendobj\n");
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 3; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var reports = document.Diagnostics.Count;
        document.GetObject(new PdfObjectId(Streams + 6));

        document.Diagnostics.Skip(reports).Should().ContainSingle().Which.Message.Should().EndWith(
            "without a search, the document's searches for endstream having read as much of the file as they may.");
    }

    [Fact]
    public void Spaces_at_a_row_once_the_searches_may_read_no_more_are_asked_of_no_source_outside_the_file()
    {
        // Ten streams whose data share a megabyte leave the searches a few bytes, and stream 13, which lost its endstream past
        // its window, spends them. Stream 14's data holds object 15's row at spaces longer than a read at it: they are not read
        // on, nor anything asked of the source outside the file, which refuses that. The row bounds the search, and the
        // declared length, which fits before it, is kept.
        const int Streams = 10;
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams,
            "13 0 obj\n<< /Length 50 >>\nstream\n" + Data(3 * Window) + "\nendobj\n",
            "14 0 obj\n<< /Length 100 >>\nstream\n" + Data(100),
            new string(' ', 200) + Data(50) + "\nendobj\n",
            "16 0 obj\n(sixteen)\nendobj\n");
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);

        for (var number = 3; number <= Streams + 3; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 4)).AsStream().Required().RawLength.Should().Be(100);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(1000, false)]
    [InlineData(100, true)]
    public void White_space_or_a_comment_a_row_names_past_a_read_at_it_is_read_on_with_the_searches_for_twice_its_length_at_most(int run, bool comment)
    {
        // Object 6's row names white space or a comment before its header, longer than a read at the row holds, and object 7
        // makes the file far longer than the most a search reads at once. Where they end is read on from where the read at
        // the row ended, in reads that double from a few bytes: the searches count no more than twice the run.
        var data = Data(300);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length + run + 100, data, end: string.Empty)),
        };
        rows[6] = file.Position;
        file.Raw(comment ? "%" + new string('c', run - 2) + "\n" : new string(' ', run));
        file.Object(6, "(six)");
        rows[7] = file.Object(7, "(" + new string('p', 2 * PdfFileReader.EndStreamSearchChunk) + ")");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(rows[6]);
        document.Reader.EndStreamSearchBytes.Should().BeLessThanOrEqualTo(2 * run);
    }

    [Theory]
    [InlineData(' ', 200, 100)]
    [InlineData('\0', 30, 20)]
    [InlineData('\0', 200, 100)]
    public void A_row_that_names_white_space_running_to_the_end_of_the_file_bounds_the_search_where_it_points(char blank, int run, int back)
    {
        // Object 6's row names the white space that ends the file, past its table, spaces or zeros: no object starts there,
        // and the search for object 5's lost endstream past it meets no header of object 6's to the end of the file. The row
        // bounds the search where it points, as the index as written places the next object — zeros are what erased the
        // object it places, as where they end before the file does —, and the declared length, which fits before it, is kept.
        var data = Data(300);
        var row = Written(data, 0, blank, run).Length - back;
        var bytes = Written(data, row, blank, run);

        using var document = new PdfReader().Open(bytes);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);
        fault.NextObject.Should().Be(row);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length} bytes, and no endstream follows them before the next object, at {row}; the declared length is kept."));

        // The rows are as wide whatever they place: the file is as long, whatever object 6's row places.
        static byte[] Written(string data, long row, char blank, int run)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [6] = row,
            };
            rows[StreamNumber] = file.Position;
            file.Raw(Invariant($"{StreamNumber} 0 obj\n") + Stream(data.Length, data, end: "\nx\n"));
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            file.Raw(new string(blank, run));
            return file.Bytes;
        }
    }

    [Fact]
    public void A_row_that_names_white_space_the_source_stops_giving_bounds_the_search_where_it_points()
    {
        // The file shrinks under the document in the white space object 6's row names before its header, past what a read at
        // the row holds: where the run ends cannot be read, and the row bounds the search for object 5's lost endstream where
        // it points, as a sound row does. Object 5's endobj before it ends the data.
        var data = Data(300);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [StreamNumber] = file.Object(StreamNumber, Stream(data.Length + 400, data, end: string.Empty)),
        };
        var blank = file.Position;
        rows[6] = blank;
        file.Raw(new string(' ', 300));
        file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var source = new CutShortSource(file.Bytes);

        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CutAt((int)blank + 100);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(blank);
    }

    [Theory]
    [InlineData(PdfFileReader.PlacedHeaderReads - 1, true, null)]
    [InlineData(PdfFileReader.PlacedHeaderReads, false, null)]
    [InlineData(PdfFileReader.PlacedHeaderReads, true, -1)]
    [InlineData(PdfFileReader.PlacedHeaderReads, false, 0)]
    public void The_search_for_a_lost_endstream_reads_64_places_the_index_gives_past_the_data_s_start_for_a_header_to_stop_at_and_no_more(
        int missing, bool stopsAtRow, int? atSpacesEnd)
    {
        // Object 5 lost its endstream and its endobj. Object 6's row names a header of object 10 a load reads, which the
        // bytes' rule does not take, a regular byte before it: it stops the search. Rows of objects 10 on point into the data
        // before it, and name no header: each is read, as many as the search reads, and past them no row stops the search,
        // which runs to object 10's header, where the declared length fits (#368). The first of them, object 10's, is the
        // row of the object either header is. Where 100 spaces start the data, object 10's row names them, and its read goes
        // on to where they end: object 11's row, on their last byte, is passed unread, and one where they end is read.
        var spaces = atSpacesEnd is null ? string.Empty : new string(' ', 100);
        var data = spaces + Data(5 * PdfFileReader.PlacedHeaderReads);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[StreamNumber] = file.Position;
        var head = Invariant($"{StreamNumber} 0 obj\n<< /Length {data.Length + 100} >>\nstream\n");
        file.Raw(head + data + "\nx10 0 obj\n" + Data(200) + "\n");
        var dataStart = rows[StreamNumber] + head.Length;
        var placed = dataStart + data.Length + "\nx".Length;
        rows[6] = placed;
        var ten = file.Object(10, "(ten)");

        var letters = dataStart + spaces.Length;

        for (var row = 0; row < missing; row++)
        {
            rows[10 + row] = atSpacesEnd is not { } end ? dataStart + 1 + (5 * row)
                : row == 0 ? dataStart + 1
                : row == 1 ? letters + end
                : letters + 1 + (5 * (row - 2));
        }

        file.Table(10 + missing, rows, Invariant($"/Size {10 + missing} /Root 1 0 R"));

        using var document = new PdfReader().Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(stopsAtRow ? (int)(placed - dataStart) : data.Length + 100);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle().Which.Message.Should().Be(stopsAtRow
            ? Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {placed}; the {placed - dataStart} bytes up to that object are taken as its data.")
            : Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows them before the next object, at {ten}; the declared length is kept."));
    }

    [Theory]
    [InlineData("12 0 obj", 0)]
    [InlineData("12 0 obj<< /Length 5 >>", 0)]
    [InlineData("]12 0 obj", 1)]
    [InlineData("0012 00000 obj", 0)]
    [InlineData("2147483647 65535 obj", 0)]
    [InlineData("12\t0\r\nobj%", 0)]
    [InlineData("12\0\0 0\0obj\0", 0)]
    [InlineData(Wide, 0)]
    [InlineData("12 000000 obj", 0)]
    [InlineData("01234567890 0 obj", 0)]
    [InlineData("000000000000000000000012 0 obj", 0)]
    [InlineData("12 " + Spaces + "0 obj", 0)]
    [InlineData("12 0" + Spaces + " obj", 0)]
    [InlineData("12\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\00 obj", 0)]
    [InlineData("endobj", null)]
    [InlineData("12 0 objx", null)]
    [InlineData("12 0 objects", null)]
    [InlineData("x12 0 obj", null)]
    [InlineData("1.2 0 obj", null)]
    [InlineData("12 0obj", null)]
    [InlineData("12obj", null)]
    [InlineData("0 obj", null)]
    [InlineData("0 0 obj", null)]
    [InlineData("12 +0 obj", null)]
    [InlineData("12 65536 obj", null)]
    [InlineData("12 0000065536 obj", null)]
    [InlineData("2147483648 0 obj", null)]
    [InlineData("02147483648 0 obj", null)]
    [InlineData("99999999999999999999999 0 obj", null)]
    [InlineData("12 0 %\nobj", 0)]
    [InlineData("12 %\n0 obj", 0)]
    [InlineData("12 % a comment\n0 % another\nobj", 0)]
    [InlineData("12\n% one\n% two\n0\n% three\nobj", 0)]
    [InlineData("12% right after the number\r0 obj", 0)]
    [InlineData("12 % a comment\r\n0 obj", 0)]
    [InlineData("12 % 50% done\n0 obj", 0)]
    [InlineData("12 % endstream\n0 obj", 0)]
    [InlineData("12 0 % endstream\nobj", 0)]
    [InlineData("12\n% endstream\n% endstream\n0 % endstream\nobj", 0)]
    [InlineData("(50%) 12 % a comment\n0 obj", 6)]
    [InlineData("5 12 % a comment\n0 obj", 2)]
    [InlineData("% 12 0 obj", 2)]
    [InlineData("% a note 12\n0 obj", null)]
    [InlineData("12 (x) % a comment\nobj", null)]
    [InlineData("12 +0 % a comment\nobj", null)]
    [InlineData("/A 0 % a comment\nobj", null)]
    [InlineData("12\n(x) % a comment\n0 obj", null)]
    public void Text_that_follows_a_lost_endstream_stops_the_search_when_it_is_an_object_header_and_only_then(string text, int? header)
    {
        // An object header is "N G obj" at a token boundary, as the bytes hold it: a number and a generation whose values
        // the parser takes, however many zeros lead them, and white space between its tokens, however much, and comments,
        // the line one ends read from its start as a load reads it (#261). Text that is one stops the search before the
        // endstream after it, and the data, which no declared length runs past, ends there (#174); text that only looks
        // like one — endobj, obj glued to what follows or precedes it, digits after a regular character, a number or a
        // generation out of range, a sign, digits a comment ends with, a token that is no number on a line a comment ends —
        // is read past, and the endstream after it ends the data.
        var data = Data(3 * Window);
        var file = Document(
            (StreamNumber, Stream(data.Length + 400, data, end: "\n" + text + "\nendstream")),
            (6, "(" + new string('p', 2000) + ")"));
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();

        if (header is { } at)
        {
            var start = dataStart + data.Length + 1 + at;
            stream.Data.Length.Should().Be(data.Length + 1 + at);
            fault.EndStream.Should().Be(EndStreamState.MissingBeforeNextObject);
            fault.NextObject.Should().Be(start);
            document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length + 400} bytes, and no endstream follows its data before the next object, at {start}; the {data.Length + 1 + at} bytes up to that object are taken as its data."));
        }
        else
        {
            stream.Data.Length.Should().Be(data.Length + 1 + text.Length);
            fault.EndStream.Should().Be(EndStreamState.Found);
            document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length + 400} bytes but ended after {data.Length + 1 + text.Length}."));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_start_and_the_end_of_the_search_bound_an_object_header_as_white_space_does(bool atStart)
    {
        // The data starts with a header: nothing before it is read, and the search stops where it starts. Or the data ends
        // with one, and the index as written places object 6 at the byte after its obj, where object 13's header follows:
        // the search ends there, and the header stops it where it starts, before that offset.
        var data = Data(3 * Window);
        var file = Document(
            (StreamNumber, Stream(data.Length + 400, atStart ? "12 0 obj\n" + data : data + "\n12 0 obj", end: atStart ? string.Empty : "\n13 0 obj")),
            (6, "(" + new string('p', 2000) + ")"));
        var dataStart = DataStartOf(file, StreamNumber);
        var header = atStart ? dataStart : dataStart + data.Length + 1;

        if (!atStart)
        {
            Rewrite(file, 6, header + "12 0 obj".Length);
        }

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be((int)(header - dataStart), "the data runs to the header");

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(header);
    }

    [Theory]
    [InlineData("endstream\n", false)]
    [InlineData("9 0 obj\nendobj\n", true)]
    public void A_search_for_data_that_starts_at_the_file_s_first_byte_stops_at_an_endstream_or_a_header_that_starts_there(string junk, bool header)
    {
        // The reader is asked where data that starts at the file's first byte ends, as no stream's data can, its keyword
        // before it: the bytes the parser holds run past the junk before %PDF-, short of object 1, the next object the index
        // places. The junk starts with an endstream, which ends the data where it starts, or with a header, which stops the
        // search there, its object's endobj past it no part of the data. The first byte is a place like any other: the
        // search ends there, and reads nothing of the file past the parser's bytes.
        var file = new HandWrittenFile(junk);
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Table(3, rows, "/Size 3 /Root 1 0 R");
        var bytes = file.Bytes;
        using var document = new PdfReader().Open(bytes);
        var provider = (IPdfStreamDataProvider)document.Reader;

        var search = provider.FindEndStream(
            number: 0, absoluteDataStart: 0, declaredEnd: -1, buffered: bytes.AsSpan(0, junk.Length + "%PDF-".Length), deferred: false, out _);

        search.Should().Be(header
            ? new StreamEndSearch(null, 0, EndObjState.Unknown) { HeaderStopped = true }
            : new StreamEndSearch(0, junk.Length + rows[1], EndObjState.Absent));
        document.Reader.EndStreamSearchBytes.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_header_at_the_file_s_first_byte_stops_a_search_whose_data_starts_there_as_it_does_anywhere(bool held)
    {
        // No stream's data starts at the file's first byte, its stream keyword before it, but the file searches data said to
        // start there as it searches any other: the header there stops the search where it starts, a stop the search
        // reached, with no byte searched before it — its endobj, after it, unseen —, whether the bytes the parser holds give
        // the header or the first read of the file past them does, the parser holding none of the data.
        const string Head = "12 0 obj\nendobj\n";
        byte[] file = [.. Encoding.ASCII.GetBytes(Head), .. Document()];
        using var document = new PdfReader().Open(file);
        var provider = (IPdfStreamDataProvider)document.Reader;
        ReadOnlySpan<byte> buffered = held ? file.AsSpan(0, Head.Length) : [];

        provider.FindEndStream(0, 0, -1, buffered, deferred: false, out _).Should().Be(
            new StreamEndSearch(null, 0, EndObjState.Unknown) { HeaderStopped = true });
    }

    [Theory]
    [InlineData("7 0 obj", true)]
    [InlineData(Wide, true)]
    [InlineData("x" + Wide, false)]
    [InlineData(Wide + "x", false)]
    [InlineData("2147483648" + Spaces + "0 obj", false)]
    [InlineData("7" + Spaces + "65536 obj", false)]
    [InlineData("7 % a comment longer than a read repeats\n0 obj", true)]
    [InlineData("7 0 % a comment longer than a read repeats\r\nobj", true)]
    [InlineData("7\n% a line that holds only a comment\n0\n%\nobj", true)]
    [InlineData("7 % (a parenthesis the comment holds\n0 obj", true)]
    [InlineData("% a note 7\n0 obj", false)]
    [InlineData("7 (a string % that holds a percent sign) % c\n0 obj", false)]
    [InlineData("7 <41 42> % c\n0 obj", false)]
    [InlineData("7 << % c\n0 obj", false)]
    [InlineData("7 >> % c\n0 obj", false)]
    [InlineData("7 /A % c\n0 obj", false)]
    public void A_header_the_edge_between_two_reads_of_the_search_cuts_is_decided_whole(string text, bool header)
    {
        // The search reads the window's part of the data, then the file a read at a time, each repeating the last bytes of
        // the one before and twice as large: a header, with the byte before it and the byte after its obj, is decided
        // whole wherever the edge of the window or of the reads past it cuts it — here one wider than a read repeats, and
        // the same with a regular character before or after it, or a number or a generation out of range, which are none;
        // and headers with comments between their tokens, or text that only looks like one, the lines a comment ends cut
        // anywhere (#261). What a read's start cuts of a header, the read before carries into it, the line it starts in
        // lexed so far. The start of a read is no boundary before
        // a number, nor its end one after obj, unless the search starts or ends there. A header missed, the endstream after
        // it would end the data; text taken for one, the data would end there.
        var prefix = Invariant($"{StreamNumber} 0 obj\n") + Stream(0, string.Empty, end: string.Empty, width: 7);
        var read = PdfFileReader.EndStreamSearchFirstRead(Window - prefix.Length);
        var first = Window - PdfFileReader.EndStreamSearchOverlap + read;
        int[] edges = [Window, first, first - PdfFileReader.EndStreamSearchOverlap + (2 * read)];

        foreach (var edge in edges)
        {
            for (var at = edge - text.Length - 2; at <= edge + 2; at++)
            {
                var length = at - prefix.Length - 1;
                var data = Data(length);
                var file = Document(
                    (StreamNumber, Stream(length + 400, data, end: "\n" + text + "\nendstream", width: 7)),
                    (6, "(" + new string('p', 2000) + ")"));

                using var document = new PdfReader().Open(file);
                var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

                var because = Invariant($"the text starts {at - edge} bytes from the edge at {edge}");
                document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();

                if (header)
                {
                    stream.Data.Length.Should().Be(length + 1, because);
                    fault.NextObject.Should().Be(HeaderOf(file, StreamNumber) + at, because);
                }
                else
                {
                    stream.Data.Length.Should().Be(length + 1 + text.Length, because);
                }
            }
        }
    }

    [Theory]
    [InlineData("12{0}0 obj", ' ', true)]
    [InlineData("12{0}0{0}obj", '\0', true)]
    [InlineData("12 {0} obj", '0', true)]
    [InlineData("{0}12 0 obj", '0', true)]
    [InlineData("1{0} 0 obj", '0', false)]
    [InlineData("12 1{0} obj", '0', false)]
    [InlineData("x{0}12 0 obj", '0', false)]
    [InlineData("12{0}x 0 obj", ' ', false)]
    [InlineData("12 %{0}\n0 obj", 'c', true)]
    [InlineData("12 0 %{0}\nobj", 'c', true)]
    [InlineData("12\n%{0}\n0 obj", 'c', true)]
    [InlineData("12 %{0}\n0 %{0}\nobj", '%', true)]
    [InlineData("12 % endstream{0}\n0 obj", 'c', true)]
    [InlineData("12 0 %{0} endstream{0}\nobj", 'c', true)]
    [InlineData("12\n% endstream{0}\n0\n%{0}\nobj", 'c', true)]
    [InlineData("%{0} 12\n0 obj", 'c', false)]
    [InlineData("12 ({0}%) % c\n0 obj", 'c', false)]
    [InlineData("12 ({0}) % c\n0 obj", '(', false)]
    [InlineData("12 <{0}> % c\n0 obj", '4', false)]
    [InlineData("12 /{0} % c\n0 obj", 'c', false)]
    [InlineData("12 {0} % c\n0 obj", 'c', false)]
    public void A_header_whose_runs_span_whole_reads_of_the_search_is_decided_as_its_bytes_say(string text, char fill, bool header)
    {
        // White space or digits that run on from inside the window across its edge and the whole of the first read past
        // it: each read carries into the next what it cuts of a header, however long, and the search decides it as it
        // would the bytes whole. Zeros leading a number or a generation change nothing; other digits make it too large;
        // a regular character before the number, or in place of a token, makes none. A comment line that spans whole reads
        // is carried as the state its lexing leaves, however long, and so is a string, a name or a keyword it cuts, which is
        // no number: the line is read as a load reads it (#261).
        var spread = string.Format(CultureInfo.InvariantCulture, text, new string(fill, 5 * Window));
        var data = Data(Window / 2);
        var declared = data.Length + spread.Length + 400;
        var file = Document(
            (StreamNumber, Stream(declared, data, end: "\n" + spread + "\nendstream")),
            (6, "(" + new string('p', 2000) + ")"));
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();

        if (header)
        {
            stream.Data.Length.Should().Be(data.Length + 1, "the data runs to the header");
            fault.NextObject.Should().Be(dataStart + data.Length + 1, "the header starts where its number does, its zeros with it");
        }
        else
        {
            stream.Data.Length.Should().Be(data.Length + 1 + spread.Length);
            fault.EndStream.Should().Be(EndStreamState.Found);
        }
    }

    [Theory]
    [InlineData(false, 24_576, "{0} 0 obj", null)]
    [InlineData(true, 24_576, "{0} 0 obj", null)]
    [InlineData(false, 10_000, "{0} 0 obj", null)]
    [InlineData(true, 10_000, "{0} 0 obj", null)]
    [InlineData(false, 24_576, "{0}" + Spaces + "0 obj", null)]
    [InlineData(true, 24_576, "{0}" + Spaces + "0 obj", null)]
    [InlineData(false, 24_576, "{0}\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\00 obj", null)]
    [InlineData(true, 24_576, "{0}\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\00 obj", null)]
    [InlineData(false, 24_576, "{0} 000000 obj", null)]
    [InlineData(true, 24_576, "{0} 000000 obj", null)]
    [InlineData(false, 1_500, "{0} 0 obj", 1024)]
    [InlineData(true, 1_500, "{0} 0 obj", 1024)]
    public void Streams_only_a_rebuilt_index_places_stop_at_the_next_header_and_hold_the_same_data_whatever_is_read_first(
        bool rebuiltFirst, int length, string header, int? maxObjectLength)
    {
        // The review's file C2. Objects 10 to 38 are streams that lost their endstream, and object 39's endstream follows
        // them, all after object 9's endobj, where the index as written places nothing; object 8's entry leads nowhere,
        // and asking for it rebuilds the index, which places them. Object 50, which the index as written places after them
        // all, declares 100 bytes more than its data, which its endstream follows. Bounded by the index as written alone,
        // each of 10 to 38 ran to object 39's endstream: the searches read the file over and over and spent the document's
        // budget, object 50 was searched only when read before the rebuild, and it held 30,000 bytes or 30,100 according
        // to the order. Each stream now stops at the header of the one after it, ends at its own endobj before that header
        // (#174), and holds the same data in either order,
        // however the headers are written that both the rebuild and the parser take: more white space than a read of the
        // search repeats, zeros leading the generation. The searches cannot know where that header is before they read
        // it: reading the file 64 KB at a time, or 16 KB at first whatever window the object was parsed through, the
        // searches of streams of 10,000 bytes, or of 1,500 bytes read through a window of 1 KB, would read the file more
        // than four times over, and spend the budget again; each read of a search is twice as large as the one before,
        // from twice what the parser holds of the data, and the searches read twice the file at most.
        var data = Data(length);
        var fifty = Data(30_000);
        var hidden = new StringBuilder("(nine)\nendobj\n");

        for (var number = 10; number < 39; number++)
        {
            hidden.Append(Header(header, number)).Append('\n').Append(Stream(data.Length + 100, data, end: string.Empty)).Append("\nendobj\n");
        }

        hidden.Append(Header(header, 39)).Append('\n').Append(Stream(5, "hello"));

        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(8, "(eight)")
            .WithObject(9, hidden.ToString())
            .WithObject(50, Stream(fifty.Length + 100, fifty))
            .WithObject(51, "(" + new string('q', 300) + ")")
            .BuildClassic(rootNumber: 1);

        Rewrite(file, 8, 10_000_000);

        var options = maxObjectLength is { } most
            ? PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = most } }
            : PdfReaderOptions.Default;
        using var document = new PdfReader(options).Open(file);
        int[] first = rebuiltFirst ? [8, 50] : [50, 8];

        foreach (var number in first.Concat(Enumerable.Range(10, 29)))
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(50)).AsStream().Required().Data.Length.Should().Be(fifty.Length);
        var text = Encoding.Latin1.GetString(file);

        for (var number = 10; number < 39; number++)
        {
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length.Should().Be(data.Length);
            document.Reader.TryGetStreamLengthFault(number, out var fault).Should().BeTrue();
            fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndObj, "the document's searches have read far less than they may");
            fault.NextObject.Should().Be(text.IndexOf("\n" + Header(header, number + 1) + "\n", StringComparison.Ordinal) + 1);
        }

        document.Reader.TryGetStreamLengthFault(50, out var fiftyFault).Should().BeTrue();
        fiftyFault.EndStream.Should().Be(EndStreamState.Found);

        static string Header(string format, int number) => string.Format(CultureInfo.InvariantCulture, format, number);
    }

    [Theory]
    [InlineData("\nendobj\n", false)]
    [InlineData("\r\n% a comment between the keywords\r\nendobj\n", false)]
    [InlineData("\nendobx\n", true)]
    [InlineData("\n8 0 obj\n", true)]
    [InlineData("x\nendobj\n", true)]
    public void What_follows_the_endstream_of_a_stream_past_the_window_is_seen(string afterEndStream, bool missing)
    {
        // What follows a stream longer than the window was never seen, and endobj never judged there (#55's note in the
        // validation rules): the file is asked for a few bytes more than the endstream, and says.
        var data = Data(3 * Window);
        var file = PdfTemplate.Build(Invariant($"""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            5 0 obj
            << /Length {data.Length} >>
            stream
            {data}
            endstream{afterEndStream}xref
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

            """));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().Be(missing);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.ObjectEndObjMissing).Should().Be(missing);
    }

    [Theory]
    [InlineData("\nendobj\n", false)]
    [InlineData("\n8 0 obj\n", true)]
    public void What_follows_an_endstream_the_search_found_is_seen(string afterEndStream, bool missing)
    {
        // The declared length is 40 bytes short: the search finds the endstream, and the file is asked what follows it.
        var data = Data(3 * Window);
        var file = PdfTemplate.Build(Invariant($"""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            5 0 obj
            << /Length {data.Length - 40} >>
            stream
            {data}
            endstream{afterEndStream}xref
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

            """));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.Found);
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().Be(missing);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.ObjectEndObjMissing).Should().Be(missing);
    }

    [Theory]
    [InlineData("\nendobj\n", false)]
    [InlineData("\n8 0 obj\n", true)]
    public void What_follows_the_endstream_of_a_stream_past_the_window_is_seen_however_far_white_space_runs(string next, bool missing)
    {
        // Past a few bytes of white space after endstream, what followed went unseen, and the object's endobj unjudged: the
        // file is read on as far as white space runs (#174).
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length, data, end: "\nendstream" + new string(' ', 200) + next + "(unwritten)")));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().Be(missing);
    }

    [Fact]
    public void A_stream_past_the_window_that_the_end_of_the_file_follows_lacks_its_endobj()
    {
        // No index, no endobj: the file ends after endstream, which the reader reads to its end.
        var data = Data(3 * Window);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"5 0 obj\n<< /Length {data.Length} >>\nstream\n{data}\nendstream"));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCodes.StreamLengthInvalid).Should().BeFalse();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_stream_whose_data_ends_at_the_window_edge_or_just_past_it_is_confirmed_for_a_few_bytes_more(int pastEdge)
    {
        // Up to the edge, the window holds the data and the file is asked for the endstream after it (T21); past it,
        // the file is asked for the endstream and what follows. Neither searches.
        var header = Invariant($"{StreamNumber} 0 obj\n");
        var prefix = "<< /Length 0000 >>\nstream\n";
        var length = Window + pastEdge - header.Length - prefix.Length;
        var data = Data(length);
        var file = Document((StreamNumber, Stream(length, data, width: 4)), (6, "(" + new string('p', 2 * Window) + ")"));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        (source.BytesRead - beforeLoading).Should().BeLessThanOrEqualTo(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead);
        stream.Data.Length.Should().Be(length);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(200)]
    [InlineData(24_576)]
    public void A_stream_whose_data_holds_endstream_is_confirmed_at_its_declared_end_and_never_searched(int length)
    {
        // An embedded PDF carries its own streams: the first endstream after the data's start is theirs, and the declared
        // length, which endstream follows, is what the file says — inside the window and past it.
        var embedded = "%PDF-1.4\n1 0 obj\n<< /Length 4 >>\nstream\nabcd\nendstream\nendobj\n";
        var data = embedded + Data(length - embedded.Length);
        var file = Document((StreamNumber, Stream(data.Length, data)), (6, "(" + new string('p', 4 * Window) + ")"));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        (source.BytesRead - beforeLoading).Should().BeLessThanOrEqualTo(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead);
        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-2)]
    public void A_stream_inside_the_window_whose_length_is_wrong_reads_no_more_of_the_file_than_a_sound_one(int error)
    {
        // 4 KB of data, its /Length 2 bytes off, as Distiller 3 wrote them: the endstream the window holds ends the data,
        // and what follows it the window shows. The file was read again for it, 64 bytes a stream (#296).
        var data = Data(4096);
        var sound = Document((StreamNumber, Stream(data.Length, data)), (6, "(after)"));
        var wrong = Document((StreamNumber, Stream(data.Length + error, data)), (6, "(after)"));

        var soundRead = Read(sound, out _);
        var wrongRead = Read(wrong, out var diagnostics);

        wrongRead.Should().BeLessThanOrEqualTo(soundRead);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamLengthInvalid);

        static long Read(byte[] file, out PdfDiagnostics diagnostics)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            var beforeLoading = source.BytesRead;

            document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(4096);
            diagnostics = document.Diagnostics;
            return source.BytesRead - beforeLoading;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stream_whose_length_is_wrong_is_searched_and_reported_once_however_often_the_cache_lets_it_go(bool pastWindow)
    {
        // Inside the window, a stream the cache let go was reported again each time it was parsed; past it, the search
        // would read the file again. Seventy objects read in between let it go from a cache of 64.
        var data = Data(pastWindow ? 3 * Window : 200);
        var objects = new List<(int, string)> { (StreamNumber, Stream(data.Length - 40, data)) };

        for (var number = 10; number < 80; number++)
        {
            objects.Add((number, Invariant($"({number})")));
        }

        var file = Document([.. objects]);

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        var first = document.GetObject(new PdfObjectId(StreamNumber));

        for (var number = 10; number < 80; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var beforeAgain = source.BytesRead;
        var again = document.GetObject(new PdfObjectId(StreamNumber));

        again.Should().NotBeSameAs(first, "the cache let the stream go, and it was parsed again");
        again.AsStream().Required().Data.Length.Should().Be(data.Length);
        (source.BytesRead - beforeAgain).Should().BeLessThanOrEqualTo(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead, "the file is not searched again");
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamLengthInvalid);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Found.Should().Be(data.Length);
    }

    [Fact]
    public void A_stream_whose_length_is_wrong_is_searched_and_reported_once_when_the_index_is_rebuilt()
    {
        // Object 6's entry leads nowhere near it: asking for it rebuilds the index, which lets every object go, and the
        // rebuild reads the stream again.
        var data = Data(3 * Window);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Stream(data.Length - 40, data))
            .WithObject(6, "(six)")
            .BuildClassic(rootNumber: 1);
        var row = Encoding.Latin1.GetString(file).LastIndexOf(Invariant($"{HeaderOf(file, 6):D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("0000000009").CopyTo(file, row);
        var dataStart = DataStartOf(file, StreamNumber);

        using var source = new LoggingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Forget();
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeTrue();
        var again = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        again.Data.Length.Should().Be(data.Length);
        source.Searches(dataStart, data.Length).Should().Be(1, "the file was searched once");
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle();
    }

    [Fact]
    public void A_report_the_first_reading_made_survives_that_reading_being_dropped()
    {
        // Object 7's entry places it where object 8 starts: the reader parses object 8 there — searching its stream —,
        // finds the wrong number, and drops the reading with what it reported. Object 8, read for its own sake, is
        // reported, from what the first search found.
        var data = Data(3 * Window);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(7, "(" + new string('p', 2000) + ")")
            .WithObject(8, Stream(data.Length - 40, data))
            .BuildClassic(rootNumber: 1);
        var text = Encoding.Latin1.GetString(file);
        var row = text.LastIndexOf(Invariant($"{HeaderOf(file, 7):D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(Invariant($"{HeaderOf(file, 8):D10}")).CopyTo(file, row);
        var dataStart = DataStartOf(file, 8);

        using var source = new LoggingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Forget();

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>();
        document.GetObject(new PdfObjectId(8)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().ContainSingle()
            .Which.Position.Should().Be(dataStart);
        source.Searches(dataStart, data.Length).Should().Be(1, "the file was searched once");
    }

    public static TheoryData<string, string?, string, string, string?, string?> LengthForms => new()
    {
        { string.Empty, null, "The stream has no /Length; its data ends after 5 bytes.", nameof(StreamLengthForm.Absent), null, null },
        { "/Length 5.5", null, "The stream's /Length is a real number, 5.5, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a real number", "5.5" },
        { "/Length /Five", null, "The stream's /Length is a name, /Five, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a name", "/Five" },
        { "/Length (5)", null, "The stream's /Length is a string, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a string", null },
        { "/Length [5]", null, "The stream's /Length is an array, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "an array", null },
        { "/Length true", null, "The stream's /Length is a boolean, true, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a boolean", "true" },
        { "/Length false", null, "The stream's /Length is a boolean, false, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a boolean", "false" },
        { "/Length << /N 5 >>", null, "The stream's /Length is a dictionary, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a dictionary", null },
        { "/Length -5", null, "The stream's /Length is -5, a length no stream can have; its data ends after 5 bytes.", nameof(StreamLengthForm.OutOfRange), null, null },
        { "/Length 3000000000", null, "The stream's /Length is 3000000000, more than the reader can take as a length; its data ends after 5 bytes.", nameof(StreamLengthForm.OutOfRange), null, null },
        { "/Length 9 0 R", null, "The stream's /Length names object 9 0, which the file lacks; its data ends after 5 bytes.", nameof(StreamLengthForm.ObjectMissing), null, null },
        { "/Length 0 0 R", null, "The stream's /Length names object 0 0, which the file lacks; its data ends after 5 bytes.", nameof(StreamLengthForm.ObjectMissing), null, null },
        { "/Length 5 0 R", null, "The stream's /Length names object 5 0, which could not be read; its data ends after 5 bytes.", nameof(StreamLengthForm.ObjectUnreadable), null, null },
        { "/Length 6 0 R", "5.5", "The stream's /Length names object 6 0, which holds a real number, 5.5, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a real number", "5.5" },
        { "/Length 6 0 R", "<< /N 5 >>", "The stream's /Length names object 6 0, which holds a dictionary, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a dictionary", null },
        { "/Length 6 0 R", "<< /Length 1 >>\nstream\nx\nendstream", "The stream's /Length names object 6 0, which holds a stream, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "a stream", null },
        { "/Length 6 0 R", "null", "The stream's /Length names object 6 0, which holds null, not a non-negative integer; its data ends after 5 bytes.", nameof(StreamLengthForm.NotAnInteger), "null", null },
        { "/Length 6 0 R", "-5", "The stream's /Length names object 6 0, which holds -5, a length no stream can have; its data ends after 5 bytes.", nameof(StreamLengthForm.OutOfRange), null, null },
        { "/Length 6 0 R", "3", "The stream declared 3 bytes but ended after 5.", nameof(StreamLengthForm.Integer), null, null },
    };

    [Theory]
    [MemberData(nameof(LengthForms))]
    public void A_length_that_cannot_be_taken_is_reported_as_the_file_wrote_it(
        string entry, string? named, string message, string form, string? kind, string? value)
    {
        // #120: every one of these used to say the stream "declared -1 bytes".
        var objects = new List<(int, string)> { (StreamNumber, Invariant($"<< {entry} >>\nstream\nhello\nendstream")) };

        if (named is not null)
        {
            objects.Add((6, named));
        }

        var file = Document([.. objects]);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("hello");
        var diagnostic = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which;
        diagnostic.Message.Should().Be(message);
        diagnostic.Position.Should().Be(DataStartOf(file, StreamNumber));

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Form.ToString().Should().Be(form);
        fault.Kind.Should().Be(kind);
        (fault.Value?.ToString()).Should().Be(value);
        fault.Reference.Should().Be(entry.EndsWith(" R", StringComparison.Ordinal) ? new PdfObjectId(entry[8] - '0') : null);
        fault.Declared.Should().Be(form is nameof(StreamLengthForm.Integer) or nameof(StreamLengthForm.OutOfRange)
            ? long.Parse(named ?? entry["/Length ".Length..], CultureInfo.InvariantCulture)
            : null);
        fault.Taken.Should().Be(5);
        fault.Found.Should().Be(5);
        fault.EndStream.Should().Be(EndStreamState.Found);
    }

    [Fact]
    public void A_length_written_as_a_name_holding_control_characters_is_quoted_escaped()
    {
        // A name gives itself any byte through #xx: the message writes them back that way, and holds none (#159).
        var file = Document((StreamNumber, "<< /Length /X#0Aforged#20line#1B#9B >>\nstream\nhello\nendstream"));

        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(StreamNumber));

        var diagnostic = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which;
        diagnostic.Message.Should().Be(
            "The stream's /Length is a name, /X#0Aforged#20line#1B#9B, not a non-negative integer; its data ends after 5 bytes.");
        diagnostic.ToString().Should().MatchRegex("^[ -~]*$");
    }

    [Fact]
    public void A_stream_inside_an_object_stream_has_no_length_read_nor_reported_however_often_it_is_read()
    {
        // An object stream cannot hold a stream (7.5.7): the member reads as null, and its /Length is never read, so no
        // fault of it is reported, the first time or after the cache let it go (#161).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Length /Q#0Aw#1B >>\nstream\nabc\nendstream");

        for (var number = 10; number < 90; number++)
        {
            builder.WithObject(number, "(filler)");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3]));

        for (var round = 0; round < 3; round++)
        {
            document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);

            for (var number = 10; number < 90; number++)
            {
                document.GetObject(new PdfObjectId(number));
            }
        }

        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.ObjectStreamMemberStream);
    }

    [Fact]
    public void A_length_naming_an_object_the_index_places_nowhere_could_not_be_read()
    {
        // The entry is in use and leads outside the file: the object is the index's to produce, and it could not.
        var file = Document((StreamNumber, "<< /Length 6 0 R >>\nstream\nhello\nendstream"), (6, "5"));
        var row = Encoding.Latin1.GetString(file).LastIndexOf(Invariant($"{HeaderOf(file, 6):D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("9999999999").CopyTo(file, row);
        Array.Clear(file, (int)HeaderOf(file, 6), "6 0 obj".Length);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().Be("The stream's /Length names object 6 0, which could not be read; its data ends after 5 bytes.");
    }

    [Fact]
    public void A_length_an_object_stream_holds_for_itself_could_not_be_read()
    {
        // The object stream's /Length names object 5, which the stream holds: it cannot be read before the stream is.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "0")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], objectStreamEntries: "/Pad (0123456789)");
        var text = Encoding.Latin1.GetString(file);
        var dictionary = text.IndexOf("/Pad (0123456789) /Length ", StringComparison.Ordinal);
        var end = text.IndexOf(" >>", dictionary, StringComparison.Ordinal);
        text = text[..dictionary] + "/Length 5 0 R".PadRight(end - dictionary) + text[end..];

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfStream>();

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().StartWith("The stream's /Length names object 5 0, which could not be read; its data ends after ");
        document.Reader.TryGetStreamLengthFault(7, out var fault).Should().BeTrue();
        fault.Form.Should().Be(StreamLengthForm.ObjectUnreadable);
        fault.Reference.Should().Be(new PdfObjectId(5));
    }

    [Theory]
    [InlineData("<< /Length 9 0 R >>\nstream\nhello\nendstream", "The stream's /Length names object 9 0, which could not be read; its data ends after 5 bytes.")]
    [InlineData("<< /Length 6 0 R >>\nstream\nhello\nendstream", "The stream declared 3 bytes but ended after 5.")]
    public void A_parser_alone_says_a_reference_it_cannot_resolve_could_not_be_read(string body, string message)
    {
        // Without the reader, the parser cannot tell an object the file lacks from one it could not produce.
        var source = Substitute.For<IPdfObjectSource>();
        source.GetObject(new PdfObjectId(6)).Returns(PdfInteger.Create(3));
        source.GetObject(new PdfObjectId(9)).Returns(PdfNull.Instance);
        var diagnostics = new PdfDiagnostics();

        var stream = new PdfObjectParser(Encoding.ASCII.GetBytes(body), source: source, diagnostics: diagnostics).ParseObject();

        stream.AsStream().Required().Data.Length.Should().Be(5);
        diagnostics.Should().ContainSingle().Which.Message.Should().Be(message);
    }

    [Fact]
    public void A_parser_without_diagnostics_reads_a_stream_whose_length_is_wrong_to_its_endstream()
    {
        var stream = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /Length 3 >>\nstream\nhello\nendstream")).ParseObject();

        stream.AsStream().Required().Data.Length.Should().Be(5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stream_that_endobj_follows_without_its_endstream_keeps_its_declared_length(bool pastWindow)
    {
        // iPRES's t02-05-01-014: its /Length is right, and its object's endobj follows the data without an endstream. The data
        // ran to the end of the file, through object 6, the table and the trailer; the endobj plays the endstream's part now,
        // and the declared length is kept, in the window or past it (#174).
        var data = Data(pastWindow ? 3 * Window : 68);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"5 0 obj\n<< /Length {data.Length} >>\nstream\n{data}\r\n\n\nendobj \n6 0 obj\n(six)\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"));
        var dataStart = DataStartOf(file, StreamNumber);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        var diagnostic = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which;
        diagnostic.Message.Should().Be(Invariant($"The stream has no endstream: its object's endobj follows the {data.Length} bytes it declared, which are taken as its data."));
        diagnostic.Position.Should().Be(dataStart);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndObj);
        fault.Taken.Should().Be(data.Length);
        fault.Found.Should().BeNull();
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("the object ends with its endobj");
        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stream_whose_endobj_the_trailer_follows_runs_to_the_end_of_the_file_and_leaves_its_endobj_unjudged(bool pastWindow)
    {
        // A /Length 20,000 bytes too long, an endobj after the data, then the trailer: no endstream, no object after it, and
        // the endobj does not end the file, which is where the search stops. The data runs to the end of the file, and
        // holds that endobj, which may be the object's own: whether the object ends with one is not judged (#174).
        var data = Data(pastWindow ? 3 * Window : 60);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"5 0 obj\n<< /Length {data.Length + 20000} >>\nstream\n{data}\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"));
        var dataStart = DataStartOf(file, StreamNumber);
        var rest = file.Length - dataStart;

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be((int)rest);

        var diagnostic = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which;
        diagnostic.Message.Should().Be(Invariant($"The stream declared {data.Length + 20000} bytes, and no endstream follows its data before the end of the file; the {rest} bytes to the end of the file are taken as its data."));
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndOfFile);
        fault.Taken.Should().Be((int)rest);
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("the data holds an endobj, which may be the object's own");
    }

    [Fact]
    public void A_stream_the_end_of_the_file_cuts_records_what_it_took()
    {
        var data = Data(200);
        var file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n" +
            Invariant($"5 0 obj << /Length 20000 >>\nstream\n{data}"));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated)
            .Which.Message.Should().Be("The stream declared 20000 bytes, and no endstream follows its data before the end of the file; the 200 bytes to the end of the file are taken as its data.");
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = 20000,
            Taken = data.Length,
            EndStream = EndStreamState.MissingBeforeEndOfFile,
            DataStart = DataStartOf(file, StreamNumber),
        });
    }

    [Fact]
    public void A_stream_s_data_counts_for_nothing_toward_MaxObjectLength_and_its_fault_is_the_file_s()
    {
        // A stream with no /Length, its data three windows long, under a MaxObjectLength of one window: the window grew to
        // find its endstream, reached the guard, and the guard was reported in place of the stream's fault. Stream data is
        // searched past the window now, and counts for nothing toward the object's length (#174).
        var file = Document((StreamNumber, "<< >>\nstream\n" + Data(3 * Window) + "\nendstream"));
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = Window } };

        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(3 * Window);

        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream has no /Length; its data ends after {3 * Window} bytes."));
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.Found);
        document.Reader.IsCutAtLimit(StreamNumber).Should().BeFalse();
    }

    [Fact]
    public void A_stream_whose_keyword_a_limit_cuts_records_nothing_of_its_length()
    {
        // The window MaxObjectLength allows ends inside the stream keyword: whether a stream follows the dictionary is past
        // it, the guard's, and what the parser found of the object is the limit's. A window that ends on the whole keyword
        // reads the stream as a larger one does: its data counts toward no window (#174).
        var header = Invariant($"{StreamNumber} 0 obj\n");
        var dictionary = "<< /Pad (" + new string('x', 1024 - header.Length - "<< /Pad () >>\nstream".Length) + ") >>\nstream";
        var file = Document((StreamNumber, dictionary + "\n" + Data(100) + "\nendstream"));
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 - "eam".Length } };

        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(StreamNumber));

        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.LimitObject);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out _).Should().BeFalse();
        document.Reader.IsCutAtLimit(StreamNumber).Should().BeTrue();
    }

    [Fact]
    public void A_stream_read_sound_after_the_index_is_rebuilt_clears_what_was_recorded_of_its_number()
    {
        // The chain places object 5 at a copy whose length is wrong; the rebuild, keeping the last definition, finds a
        // sound one. Object 7's entry leads nowhere near it, and asking for it rebuilds the index.
        var file = TestPdfBuilder.AppendIncrementalUpdate(
            Document((StreamNumber, "<< /Length 3 >>\nstream\nhello\nendstream"), (6, "(" + new string('p', 2000) + ")")),
            rootNumber: 1,
            [(StreamNumber, "<< /Length 5 >>\nstream\nhello\nendstream"), (7, "(seven)")]);
        var text = Encoding.Latin1.GetString(file);
        var update = text.LastIndexOf("\n5 0 obj", StringComparison.Ordinal) + 1;
        var row = text.LastIndexOf(Invariant($"{update:D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(Invariant($"{text.IndexOf("\n5 0 obj", StringComparison.Ordinal) + 1:D10}")).CopyTo(file, row);
        var seven = text.LastIndexOf(Invariant($"{text.LastIndexOf("\n7 0 obj", StringComparison.Ordinal) + 1:D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("0000000009").CopyTo(file, seven);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber));
        document.Reader.TryGetStreamLengthFault(StreamNumber, out _).Should().BeTrue("the chain places the copy whose length is wrong");

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(5);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out _).Should().BeFalse("the copy read now is sound");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_next_object_a_search_stops_at_is_placed_from_the_header_junk_precedes(bool endStreamFollowsData)
    {
        // Six hundred bytes of junk come before %PDF-, and the index counts from there. Declared 300 bytes short, the
        // stream's endstream lies past where object 6's entry would place it counted from the start of the file: it is
        // found only when the bound is placed from the header. Without an endstream, the report names where object 6
        // starts in the file, and the search stops there rather than at object 6's endstream: object 5's endobj before it
        // ends the data (#174).
        const int Junk = 600;
        var data = Data(3 * Window);
        var built = endStreamFollowsData
            ? Document((StreamNumber, Stream(data.Length - 300, data)), (6, "(" + new string('p', 2000) + ")"))
            : Document((StreamNumber, Stream(data.Length + 100, data, end: "\n")), (6, Stream(5, "hello")));
        var file = new byte[Junk + built.Length];
        file.AsSpan(0, Junk - 1).Fill((byte)'j');
        file[Junk - 1] = (byte)'\n';
        built.CopyTo(file, Junk);
        var next = HeaderOf(file, 6);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Reader.HeaderOffset.Should().Be(Junk);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        var code = endStreamFollowsData ? PdfDiagnosticCodes.StreamLengthInvalid : PdfDiagnosticCodes.StreamTruncated;
        var message = document.Diagnostics.Should().ContainSingle(d => d.Code == code).Which.Message;

        if (endStreamFollowsData)
        {
            stream.Data.Length.Should().Be(data.Length);
            fault.EndStream.Should().Be(EndStreamState.Found);
        }
        else
        {
            stream.Data.Length.Should().Be(data.Length + 1);
            fault.NextObject.Should().Be(next);
            message.Should().Be(
                Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {next}: its object's endobj ends it, after {data.Length + 1} bytes."));
        }
    }

    [Fact]
    public void An_entry_that_places_a_stream_inside_its_own_data_does_not_end_its_search()
    {
        // Object 5's entry lies 200 bytes past its header, inside its data: the reader finds the object nearby, and the
        // offset the entry gave is no next object — the endstream after the data ends it.
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length - 40, data)));
        var header = HeaderOf(file, StreamNumber);
        var row = Encoding.Latin1.GetString(file).LastIndexOf(Invariant($"{header:D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(Invariant($"{header + 200:D10}")).CopyTo(file, row);

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Diagnostics.Contains(PdfDiagnosticCodes.XRefOffsetAdjusted).Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length - 40} bytes but ended after {data.Length}."));
    }

    [Fact]
    public void A_stream_another_entry_leads_to_is_searched_once_whatever_its_own_entry_says()
    {
        // Objects 3 and 4's rows lead to the headers of streams 6 and 12, whose lengths are 40 bytes short: 6's own row is
        // free, and 12 has none. Each is searched as the reader parses it there, under its own number, and the reading,
        // of the wrong object, is dropped; the index rebuilt, each read for its own sake is what that search found.
        var data = Data(3 * Window);
        var file = PdfTemplate.Build(Invariant($"""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            6 0 obj
            << /Length {data.Length - 40} >>
            stream
            {data}
            endstream
            endobj
            12 0 obj
            << /Length {data.Length - 40} >>
            stream
            {data}
            endstream
            endobj
            xref
            0 8
            {"{free}"}
            {"{row:1}"}
            {"{row:2}"}
            {"{row:6}"}
            {"{row:12}"}
            {"{free}"}
            {"{free}"}
            {"{free}"}
            trailer
            << /Size 8 /Root 1 0 R >>
            startxref
            {"{xref:1}"}
            %%EOF

            """));

        using var source = new LoggingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Forget();

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();

        foreach (var number in new[] { 6, 12 })
        {
            var dataStart = DataStartOf(file, number);
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length.Should().Be(data.Length);
            source.Searches(dataStart, data.Length).Should().Be(1, "the file was searched once for each stream");
            document.Diagnostics.Should().ContainSingle(d => d.Position == dataStart).Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length - 40} bytes but ended after {data.Length}."));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stream_past_the_window_holds_the_same_data_whether_it_is_read_before_or_after_the_index_is_rebuilt(bool rebuiltFirst)
    {
        // Object 5 lost its endstream. Object 7, which the index as written marks free, follows it; object 8's entry
        // leads nowhere near it, and asking for it rebuilds the index, which places object 7. The index as written places
        // nothing between object 5 and object 6, but the bytes hold object 7's header: read before the rebuild or after
        // it, the search stops there, and the stream ends at its own endobj before it rather than take in object 7's header
        // and data (#174). The
        // rebuilt index is not asked, which would have bounded a stream read after the rebuild only: its data would depend
        // on what was read first.
        var data = Data(3 * Window);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Stream(data.Length + 400, data, end: string.Empty))
            .WithObject(7, Stream(5, "hello"))
            .WithObject(6, "(" + new string('p', 2000) + ")")
            .WithObject(8, "(eight)")
            .BuildClassic(rootNumber: 1);
        Rewrite(file, 7, null);
        Rewrite(file, 8, 9);
        var seven = HeaderOf(file, 7);

        using var document = new PdfReader().Open(file);

        if (rebuiltFirst)
        {
            document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>();
            document.WasRepaired.Should().BeTrue();
        }

        var first = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();
        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeTrue();
        var again = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        first.Data.Length.Should().Be(data.Length);
        again.Data.Length.Should().Be(data.Length);
        document.GetObject(new PdfObjectId(7)).AsStream().Required().Data.Length.Should().Be(5, "the rebuilt index serves object 7 in its own right");
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(seven);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length + 400} bytes, and no endstream follows its data before the next object, at {seven}: its object's endobj ends it, after {data.Length} bytes."));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_one_byte_into_the_next_header_bounds_no_search_whether_or_not_its_object_was_found_elsewhere_first(bool nextReadFirst)
    {
        // As the IBM QMF manual's entries do, object 16's points one byte into its header, at "6 0 obj": reading object 16
        // finds it a byte before, and corrects the index the reader reads with. The search for object 5's endstream, which
        // it lost, reads the row of the index as the file wrote it as a load does, which takes no header from a place that
        // cuts a number: the row bounds nothing, whether object 16 was read and found first or not, and the search stops at
        // the header the bytes hold, object 5's endobj before it ending the data (#174, #368).
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length + 100, data, end: "\n")), (16, "(" + new string('p', 200) + ")"));
        var header = HeaderOf(file, 16);
        var row = Encoding.Latin1.GetString(file).LastIndexOf(Invariant($"{header:D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(Invariant($"{header + 1:D10}")).CopyTo(file, row);

        using var document = new PdfReader().Open(file);

        if (nextReadFirst)
        {
            document.GetObject(new PdfObjectId(16)).Should().BeOfType<PdfString>();
            document.Reader.Index.TryGet(16, out var corrected).Should().BeTrue();
            corrected.Offset.Should().Be(header);
        }

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + 1);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(header, "the bytes hold object 16's header there");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {header}: its object's endobj ends it, after {data.Length + 1} bytes."));
        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse("the object ends with its own endobj");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_index_rebuilt_as_the_document_opened_bounds_the_searches_as_it_stood_once_opened_whatever_is_read_after(bool reverse)
    {
        // No index was written. The rebuild loads every object it places as it takes in the object streams, so object 5,
        // which lost its endstream, is searched as the document opens, up to object 6. Reading afterwards, in any order,
        // searches nothing and changes neither the index nor what the stream holds: the index as it stood once opened is the
        // one that bounds the searches.
        var data = Data(3 * Window);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Stream(data.Length + 100, data, end: "\n"))
            .WithObject(6, "(" + new string('p', 200) + ")")
            .WithObject(7, Stream(5, "hello"))
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var dataStart = DataStartOf(file, StreamNumber);

        using var source = new LoggingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Forget();

        document.Reader.ChainIndex.Should().BeNull("no index was written");
        var opened = document.Reader.Index.ToList();

        var numbers = document.ObjectNumbers.Order().ToList();
        foreach (var number in reverse ? Enumerable.Reverse(numbers) : numbers)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length + 1);
        document.GetObject(new PdfObjectId(7)).AsStream().Required().Data.Length.Should().Be(5);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated).Which.Message.Should().Be(
            Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {HeaderOf(file, 6)}: its object's endobj ends it, after {data.Length + 1} bytes."));
        source.Searches(dataStart, data.Length).Should().Be(0, "the stream was searched as the document opened");
        document.Reader.Index.Should().Equal(opened, "nothing read after the document opened changes an index rebuilt as it opened");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_search_past_rows_that_miss_their_headers_stops_at_the_header_the_bytes_hold_though_a_deferred_length_corrected_an_entry(bool copiedFirst)
    {
        // The newest section is a cross-reference stream past the first window whose length is 7 bytes long: searching it
        // sorts the offsets of an index still empty. The older one's /Length names object 10, whose entry lies 2 bytes
        // before its header, in the endobj of object 5: the chain does not read it there, and takes the stream's data up to
        // its endstream (#182). Once the chain is read, the /Length is read and checked: object 10 is found near its entry,
        // which is corrected behind a copy of the index as the file wrote it. Object 5 lost its endstream. That index places
        // object 10 in object 5's endobj, and object 6 one byte into its header: neither row names a header, and neither
        // bounds the search, which stops at object 10's header, whether reading object 6 corrected the index the reader reads
        // with since, or not. Object 5's endobj before it ends the data (#174, #368).
        var data = Data(3 * Window);
        var file = LengthObjectOffItsEntry(data, out var tenAt);

        using var document = new PdfReader().Open(file);
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.XRefOffsetAdjusted && d.Position == tenAt);
        document.Reader.ChainIndex.Should().NotBeSameAs(document.Reader.Index, "correcting object 10's entry copied the index first");
        document.Reader.ChainIndex!.TryGet(10, out var written).Should().BeTrue();
        written.Offset.Should().Be(tenAt - 2, "the index as the file wrote it keeps the entry it gave");

        if (copiedFirst)
        {
            document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>();
        }

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length);
        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.NextObject.Should().Be(tenAt);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamTruncated && d.Position == DataStartOf(file, StreamNumber))
            .Which.Message.Should().Be(
                Invariant($"The stream declared {data.Length + 100} bytes, and no endstream follows its data before the next object, at {tenAt}: its object's endobj ends it, after {data.Length} bytes."));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void An_endstream_the_edge_between_two_reads_of_the_search_cuts_is_found_whole(string endOfLine)
    {
        // The search reads the file past the window a read at a time, each repeating the last bytes of the one before:
        // the keyword, and the end-of-line before it that the data leaves out, are found whole wherever the edge of the
        // first read cuts them. That read starts a few bytes before the end of the window the object was parsed in.
        var prefix = Invariant($"{StreamNumber} 0 obj\n") + Stream(0, string.Empty, end: string.Empty, width: 7);
        var firstReadEnd = Window - PdfFileReader.EndStreamSearchOverlap + PdfFileReader.EndStreamSearchFirstRead(Window - prefix.Length);

        for (var keyword = firstReadEnd - 20; keyword <= firstReadEnd + 5; keyword++)
        {
            var length = keyword - prefix.Length - endOfLine.Length;
            var data = Data(length);
            var file = Document((StreamNumber, Stream(length - 100, data, end: endOfLine + "endstream", width: 7)));

            using var document = new PdfReader().Open(file);
            var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

            stream.Data.Length.Should().Be(length, Invariant($"the keyword starts {keyword - firstReadEnd} bytes from the edge"));
        }
    }

    [Fact]
    public void Streams_whose_data_share_a_stretch_read_the_file_a_bounded_number_of_times_over()
    {
        // Each stream's header lies inside the dictionary of the one before, as a string: every header comes before every
        // data start, no index entry after any, and each stream's search would read the file to its end. The searches read
        // it a few times over together; then a stream keeps its declared length without a search, and says so.
        const int Streams = 30;
        const int Declared = 100_000;
        var (file, head) = NestedStreams(Streams, Declared);

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length.Should().Be(Declared);
        }

        (source.BytesRead - opened).Should().BeLessThan((PdfFileReader.EndStreamSearchPasses + 2) * file.Length, "the searches read the file a few times over, not once for each stream");
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().HaveCount(Streams);
        document.Reader.TryGetStreamLengthFault(Streams + 2, out var last).Should().BeTrue();
        last.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = Declared,
            Taken = Declared,
            EndStream = EndStreamState.NotSearched,
            DataStart = head.IndexOf(">>stream\n", StringComparison.Ordinal) + ">>stream\n".Length,
        });
        document.Diagnostics.Should().ContainSingle(d => d.Position == last.DataStart).Which.Message.Should().Be(
            Invariant($"The stream declared {Declared} bytes, and no endstream follows them; the declared length is kept without a search, the document's searches for endstream having read as much of the file as they may."));
    }

    [Theory]
    [InlineData("in order")]
    [InlineData("the last fifth, over a row where no header starts")]
    [InlineData("in order, the last over a row where no header starts")]
    [InlineData("in order, one kept parsed again once the cache let it go")]
    [InlineData("in order, each header's obj past more white space than a first read holds")]
    public void Streams_that_hold_the_next_one_s_header_keep_their_data_until_the_lengths_taken_unread_have_kept_four_times_the_file(string reading)
    {
        // Seventy streams, each one's header a space past where the data of the one before starts, every /Length confirmed
        // by the one endstream 100 KB on. The first four are read before the reader counts; the next four keep their data
        // within what lengths taken unread may keep together; past it, each one's data ends at the next one's header, and
        // says so, white space between its tokens or not. The last holds no other header: read fifth, it counts as the
        // others do, one fewer of them keeps its data, and it keeps its own; read last, its data ends at a row the index
        // gives in it where no header starts, the first place there, or, with no such row, reads empty. A stream kept reads
        // the same parsed again (#280).
        const int Streams = 70;
        var staleRow = reading.Contains("no header", StringComparison.Ordinal);
        var readFifth = staleRow && !reading.StartsWith("in order", StringComparison.Ordinal);
        var gap = reading.Contains("white space", StringComparison.Ordinal) ? 2 * PdfObjectParser.EndObjLookahead : 1;
        var file = HostileInputTests.Overlapping(Streams, filler: 100_000, staleRow: staleRow, headerGap: gap, lead: " ");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file);
        int[] order = readFifth ? [0, 1, 2, 3, Streams - 1, .. Enumerable.Range(4, Streams - 5)] : [.. Enumerable.Range(0, Streams)];
        var streams = new PdfStream[Streams];

        foreach (var k in order)
        {
            streams[k] = document.GetObject(new PdfObjectId(3 + k)).AsStream().Required();
        }

        if (reading.Contains("again", StringComparison.Ordinal))
        {
            var again = document.GetObject(new PdfObjectId(3 + 5)).AsStream().Required();
            again.Should().NotBeSameAs(streams[5], "the cache let it go, and it was parsed again");
            streams[5] = again;
        }

        var firstCut = readFifth ? 7 : 8;

        for (var k = 0; k < Streams - 1; k++)
        {
            var declared = streams[k].Dictionary.GetInteger(PdfName.Length);
            streams[k].Data.Length.Should().Be(k < firstCut ? (int)declared! : 1, Invariant($"stream {k}"));
        }

        var last = streams[^1];
        last.Data.Length.Should().Be(readFifth ? (int)last.Dictionary.GetInteger(PdfName.Length)! : staleRow ? 50_000 : 0);
        var cut = streams[firstCut];
        var reports = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).ToList();
        reports.Should().HaveCount(Streams - firstCut - (readFifth ? 1 : 0));
        reports.Should().ContainSingle(d => d.Position == cut.Data.Position).Which.Message.Should().Be(
            Invariant($"The stream declared {cut.Dictionary.GetInteger(PdfName.Length)} bytes, which an endstream follows, but the index places an object inside the data, at {cut.Data.Position + 1}, and the 1 byte up to it is taken as the stream's data, the streams that overlap having kept as much of the file as they may."));
        document.Reader.TryGetStreamLengthFault(3 + firstCut, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = cut.Dictionary.GetInteger(PdfName.Length),
            Taken = 1,
            Found = (int)cut.Dictionary.GetInteger(PdfName.Length)!,
            EndStream = EndStreamState.PastPlacedObject,
            NextObject = cut.Data.Position + 1,
            DataStart = cut.Data.Position,
        });
        document.Reader.IsEndObjMissing(3 + firstCut, out _).Should().BeFalse("where the object ends is unknown");

        if (!staleRow)
        {
            var declared = (int)last.Dictionary.GetInteger(PdfName.Length)!;
            reports.Should().ContainSingle(d => d.Position == last.Data.Position).Which.Message.Should().Be(
                Invariant($"The stream declared {declared} bytes, which an endstream follows, but the stream's data reads empty, the streams that overlap having kept as much of the file as they may."));
            document.Reader.TryGetStreamLengthFault(3 + Streams - 1, out var empty).Should().BeTrue();
            empty.Should().Be(new StreamLengthFault
            {
                Form = StreamLengthForm.Integer,
                Declared = declared,
                Taken = 0,
                Found = declared,
                EndStream = EndStreamState.ReadEmpty,
                DataStart = last.Data.Position,
            });
        }
    }

    [Theory]
    [InlineData("white space before the header")]
    [InlineData("a comment before the header")]
    [InlineData("a comment longer than a first read before the header")]
    [InlineData("a letter before the header's digits")]
    [InlineData("a byte before the header")]
    [InlineData("inside another number, then the header")]
    [InlineData("where no header starts, then the header")]
    [InlineData("where no header starts, then a letter before the header's digits")]
    [InlineData("where no header starts, then a comment longer than a first read before the header")]
    [InlineData("where no header starts, then a header whose obj lies past a first read")]
    [InlineData("a comment as long as a first read, then a letter, then the header")]
    [InlineData("a comment a byte shorter than a first read, then a letter, then the header")]
    [InlineData("where no header starts, sixty-three times, then the header")]
    [InlineData("where no header starts, sixty-four times, then the header")]
    [InlineData("where no header starts, sixty-five times")]
    public void Streams_past_what_they_may_keep_end_at_the_first_of_64_places_the_index_gives_that_a_load_reads_a_header_at_or_else_at_the_first(string rows)
    {
        // Seventy streams, each one's header inside the data of the one before, every /Length confirmed by the one endstream
        // 100 KB on, the rows placing the headers, or other objects before them, as the row says. Once the lengths taken
        // unread have kept four times the file, each one's data ends at the first place the index gives inside it from which
        // a load reads a header — past white space and comments, a token that starts there whatever the byte before it, but
        // for a place inside a number —, of the first 64; at the first place where none of them does (#280).
        const int Streams = 70;
        var (lead, rowShift, decoys, decoyAt) = rows switch
        {
            "white space before the header" => ("  ", -2, 0, 0),
            "a comment before the header" => ("%c\n", -3, 0, 0),
            "a comment longer than a first read before the header" => ("%" + new string('c', 80) + "\n", -82, 0, 0),
            "a letter before the header's digits" => ("x", 0, 0, 0),
            "a byte before the header" => ("", -1, 0, 0),
            "inside another number, then the header" => ("98 0 obj ", 0, 1, 1),
            "where no header starts, then the header" => ("y ", 0, 1, 0),
            "where no header starts, then a letter before the header's digits" => ("y x", 0, 1, 0),
            "where no header starts, then a comment longer than a first read before the header" => ("y %" + new string('c', 80) + "\n", -82, 1, 0),
            "where no header starts, then a header whose obj lies past a first read" => ("y ", 0, 1, 0),
            "a comment as long as a first read, then a letter, then the header" => ("%" + new string('c', 62) + "\nq ", 0, 1, 0),
            "a comment a byte shorter than a first read, then a letter, then the header" => ("%" + new string('c', 61) + "\nq ", 0, 1, 0),
            "where no header starts, sixty-three times, then the header" => (new string('y', 63) + " ", 0, 63, 0),
            "where no header starts, sixty-four times, then the header" => (new string('y', 64) + " ", 0, 64, 0),
            _ => (new string('y', 65) + " ", 0, 65, 0),
        };
        var gap = rows.EndsWith("obj lies past a first read", StringComparison.Ordinal) ? 2 * PdfObjectParser.EndObjLookahead : 1;
        var file = HostileInputTests.Overlapping(Streams, filler: 100_000, headerGap: gap, lead: lead, rowShift: rowShift, decoys: decoys, decoyAt: decoyAt);
        using var document = new PdfReader().Open(file);
        var streams = Enumerable.Range(0, Streams).Select(k => document.GetObject(new PdfObjectId(3 + k)).AsStream().Required()).ToArray();

        var first = Array.FindIndex(streams, stream => stream.Data.Length != stream.Dictionary.GetInteger(PdfName.Length));
        first.Should().BePositive();
        var end = (int)(streams[first].Data.Position + streams[first].Data.Length);
        var next = 3 + first + 1;
        var expected = rows switch
        {
            "white space before the header" => Invariant($"  {next} 0 obj"),
            "a comment before the header" => Invariant($"%c\n{next} 0 obj"),
            "a comment longer than a first read before the header" or "where no header starts, then a comment longer than a first read before the header"
                or "a comment as long as a first read, then a letter, then the header" => "%ccc",
            "a byte before the header" => Invariant($"\n{next + 1} 0 obj"),
            "where no header starts, then a header whose obj lies past a first read" => Invariant($"{next} 0  "),
            "where no header starts, sixty-four times, then the header" or "where no header starts, sixty-five times" => "yyy",
            _ => Invariant($"{next} 0 obj"),
        };
        Encoding.Latin1.GetString(file, end, expected.Length).Should().Be(expected);
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid && d.Position == streams[first].Data.Position);
    }

    [Fact]
    public void Streams_ended_at_a_place_inside_their_data_keep_up_to_it_until_they_have_kept_four_times_the_file_and_read_empty_after()
    {
        // Twenty streams, each one's header in a string of the dictionary of the one before, every /Length confirmed by the
        // one endstream 100 KB on, and object 9 placed 100 bytes before it, inside every stream's data. The first four are read
        // before the reader counts, the next four keep their data whole; past it, each one's data ends at object 9, nearly
        // all of it, until what they so keep totals four times the file: four of them; the others read empty (#280).
        var file = HostileInputTests.NestedInStrings(20, 100_000, placedFromEnd: 100);
        using var document = new PdfReader().Open(file);
        var placed = file.AsSpan().IndexOf("\n9 0 obj"u8) + 1;
        var kept = new List<string>();

        for (var number = 10; number < 30; number++)
        {
            var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();
            var end = stream.Data.Position + stream.Data.Length;
            kept.Add(stream.Data.Length == stream.Dictionary.GetInteger(PdfName.Length) ? "whole" : stream.Data.Length == 0 ? "empty" : end == placed ? "placed" : "other");
        }

        kept.Should().Equal([.. Enumerable.Repeat("whole", 8), .. Enumerable.Repeat("placed", 4), .. Enumerable.Repeat("empty", 8)]);
    }

    [Fact]
    public void A_stream_ended_inside_its_data_ends_at_the_first_place_there_where_the_source_gives_nothing_at_it()
    {
        // As above, but the source is cut short as the reader first reads from the byte before object 9's place, which it
        // reads to tell whether a header starts there: it gives nothing, which tells no header, and the first stream past what
        // lengths taken unread may keep whole ends its data at that place all the same, the first the index gives inside it,
        // as where no place there holds a header (#280).
        var file = HostileInputTests.NestedInStrings(20, 100_000, placedFromEnd: 100);
        var placed = file.AsSpan().IndexOf("\n9 0 obj"u8) + 1;
        var source = new CutShortSource(file);
        using var document = new PdfReader().Open(source, ownsSource: true);

        for (var number = 10; number < 18; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        source.CutWhenReadAt(placed - 1, placed - 1);
        var stream = document.GetObject(new PdfObjectId(18)).AsStream().Required();

        (stream.Data.Position + stream.Data.Length).Should().Be(placed);
    }

    [Fact(Timeout = 60_000)]
    public async Task Streams_a_rebuild_places_end_inside_their_data_alike_whether_their_rows_lie_past_the_file_or_give_the_largest_offset()
    {
        // Twenty streams, objects 10 to 29, each one's header inside the data of the one before, every /Length an object after
        // the one endstream 100 KB on, every row placing its stream past the end of the file, or at the largest offset a long
        // holds, which is also what the index answers where it places nothing further: the first load rebuilds the index.
        // Past what lengths taken unread may keep whole, each stream's data ends at a place the rebuilt index gives inside it,
        // its own row stepped over, wherever it lies past the file (#280).
        var past = await Task.Run(() => DataLengths(HostileInputTests.OverlappingRebuilt(20, 100_000)), TestContext.Current.CancellationToken);
        var largest = await Task.Run(() => DataLengths(HostileInputTests.OverlappingRebuilt(20, 100_000, rowsAt: long.MaxValue)), TestContext.Current.CancellationToken);

        largest.Should().Equal(past);
        largest.Should().Contain(length => length == 0, "past what lengths taken unread keep whole, the data ends at the next header");
    }

    /// <summary>Reads streams 10 to 29 of <paramref name="file"/> in turn, and gives the length of each one's data.</summary>
    private static List<int> DataLengths(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        var lengths = new List<int>();

        for (var number = 10; number < 30; number++)
        {
            lengths.Add(document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length);
        }

        return lengths;
    }

    [Fact]
    public void A_stream_whose_data_holds_a_row_where_no_header_starts_keeps_its_data_however_often_it_is_parsed()
    {
        // A stream of 100 KB, its /Length confirmed, and a row a shift left stale placing object 74 in the middle of its data,
        // where no header starts; seventy objects read after it let the cache drop it, eight times. Once the streams parsed
        // total four times the file, the reader counts it, once however often it is parsed, far under what lengths taken
        // unread may keep: it keeps its data, unreported (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var head = "3 0 obj\n<< /Length 100000 >>\nstream\n";
        rows[3] = at;
        rows[74] = at + head.Length + 50_000;
        file.Raw(head + new string('x', 100_000) + "\nendstream\nendobj\n");

        for (var number = 4; number < 74; number++)
        {
            rows[number] = file.Object(number, Invariant($"({number})"));
        }

        file.Table(75, rows, "/Size 75 /Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file.Bytes);
        PdfStream? last = null;

        for (var pass = 0; pass < 8; pass++)
        {
            var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();
            stream.Should().NotBeSameAs(last, "the cache let it go, and it was parsed again");
            stream.Data.Length.Should().Be(100_000);
            last = stream;

            for (var number = 4; number < 74; number++)
            {
                document.GetObject(new PdfObjectId(number));
            }
        }

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_valid_file_s_streams_parsed_over_and_over_keep_their_data_and_report_nothing()
    {
        // Sixty streams of 2 KB, each length confirmed, read ten times over through a cache of sixteen objects, so that each
        // read parses its stream again: past four times the file parsed, the reader counts each stream once for its object
        // and the place its data starts at, and streams that lie apart total less than the file, so none is ever cut (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < 63; number++)
        {
            rows[number] = file.Object(number, "<< /Length 2048 >>\nstream\n" + new string('x', 2048) + "\nendstream");
        }

        file.Table(63, rows, "/Size 63 /Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 16 }).Open(file.Bytes);
        long parsed = 0;

        for (var pass = 0; pass < 10; pass++)
        {
            for (var number = 3; number < 63; number++)
            {
                var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();
                stream.Data.Length.Should().Be(2048);
                parsed += stream.Data.Length;
            }
        }

        parsed.Should().BeGreaterThan(PdfFileReader.UncountedUnreadPasses * file.Bytes.Length, "the reader counts past this");
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /Length 2048 >>", "\nendobj")]
    [InlineData("<< /Length 7 >>", "\nendstream\nendobj")]
    [InlineData("<< >>", "\nendstream\nendobj")]
    public void Streams_each_searched_for_its_own_number_parsed_over_and_over_keep_their_data_and_are_reported_once_each(string dictionary, string tail)
    {
        // Sixty streams of 2 KB, each one's endstream lost or its /Length wrong or absent, read twenty times over through a
        // cache of sixteen objects: each parse takes what the search made for its own number found, which read where the data ends,
        // and is weighed by no count — none is ever cut, and each is reported once, as its first reading said (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < 63; number++)
        {
            rows[number] = file.Object(number, dictionary + "\nstream\n" + new string('x', 2048) + tail);
        }

        file.Table(63, rows, "/Size 63 /Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 16 }).Open(file.Bytes);
        long parsed = 0;

        for (var pass = 0; pass < 20; pass++)
        {
            for (var number = 3; number < 63; number++)
            {
                var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();
                stream.Data.Length.Should().Be(2048);
                parsed += stream.Data.Length;
            }
        }

        parsed.Should().BeGreaterThan(
            (PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + PdfFileReader.OverlapCutPasses) * file.Bytes.Length,
            "past what lengths taken unread may total, were these counted");
        document.Diagnostics.Should().HaveCount(60).And.OnlyHaveUniqueItems(d => d.Position);
        document.Diagnostics.Should().NotContain(d => d.Message.Contains("overlap", StringComparison.Ordinal));
    }

    [Fact]
    public void A_stream_ended_at_a_place_inside_its_data_is_said_so_once_though_a_rebuild_runs_between_two_readings()
    {
        // Twenty streams, each one's header in a string of the dictionary of the one before, every /Length confirmed by the
        // one endstream 100 KB on, and object 9 placed 100 bytes before it. Streams 11 to 21, read first, keep as much as
        // lengths taken unread may keep whole, and three of them end at object 9: stream 10, read next, ends there too, and
        // says so. The table's /Prev names no
        // section, and a lookup of object 5000, which it lacks, rebuilds the index: read again through it, stream 10 ends
        // where it ended, and nothing is said again (#280).
        var file = HostileInputTests.NestedInStrings(20, 100_000, placedFromEnd: 100, entries: "/Prev 1 0 R");
        var placed = file.AsSpan().IndexOf("\n9 0 obj"u8) + 1;
        using var document = new PdfReader().Open(file);

        for (var number = 11; number < 22; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var first = document.GetObject(new PdfObjectId(10)).AsStream().Required();
        var reports = document.Diagnostics.Count(d => d.Position == first.Data.Position);
        document.GetObject(new PdfObjectId(5000)).Should().Be(PdfNull.Instance);
        var again = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        document.WasRepaired.Should().BeTrue();
        (first.Data.Position + first.Data.Length).Should().Be(placed);
        again.Data.Length.Should().Be(first.Data.Length);
        reports.Should().Be(1);
        document.Diagnostics.Count(d => d.Position == first.Data.Position).Should().Be(1);
    }

    [Fact]
    public void A_stream_whose_load_rebuilds_the_index_and_ends_at_a_place_inside_its_data_says_so_once_the_rebuild_is_finished()
    {
        // Twenty streams, each one's header in a string of the dictionary of the one before, every /Length confirmed by the
        // one endstream 100 KB on, and object 9 placed 100 bytes before it. Streams 11 to 21, read first, keep as much as
        // lengths taken unread may keep whole. Stream 10's /Length is object 99, which the file defines and the table, whose
        // /Prev names no section, lacks: read next, it rebuilds the index, reads 99 from the scan's, and its data ends at
        // object 9, which it says; the rebuild, finished once the load returns, withdraws what the load reported, and reads
        // stream 10 again, which ends there again and says so: once (#280).
        var file = NestedInStringsWithAnUnindexedLength(20, 100_000, placedFromEnd: 100);
        var placed = file.AsSpan().IndexOf("\n9 0 obj"u8) + 1;
        using var document = new PdfReader().Open(file);

        for (var number = 11; number < 22; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var stream = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        document.WasRepaired.Should().BeTrue();
        (stream.Data.Position + stream.Data.Length).Should().Be(placed);
        document.Diagnostics.Count(d => d.Position == stream.Data.Position).Should().Be(1);
    }

    /// <summary>
    /// Writes the file of <see cref="HostileInputTests.NestedInStrings"/> with <paramref name="placedFromEnd"/>, stream 10's
    /// <c>/Length</c> object 99, which the file defines after the streams and the table, whose <c>/Prev</c> names no section,
    /// does not place.
    /// </summary>
    private static byte[] NestedInStringsWithAnUnindexedLength(int streams, int filler, int placedFromEnd)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var origin = file.Position;
        var text = new StringBuilder();
        var lengthAt = new int[streams];
        var starts = new int[streams];

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 obj<</Length ");
            lengthAt[k] = text.Length;
            text.Append(k == 0 ? "99 0 R    " : "0000000000").Append(k < streams - 1 ? "/S(" : ">>stream\n");
        }

        starts[^1] = text.Length;

        for (var k = streams - 2; k >= 0; k--)
        {
            text.Append(")>>stream\n");
            starts[k] = text.Length;
        }

        const string Placed = "\n9 0 obj\n[1]\nendobj\n";
        text.Append('z', filler - placedFromEnd);
        rows[9] = origin + text.Length + 1;
        text.Append(Placed).Append('z', placedFromEnd - Placed.Length);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 1; k < streams; k++)
        {
            var digits = (end - starts[k]).ToString("D10", CultureInfo.InvariantCulture);

            for (var d = 0; d < digits.Length; d++)
            {
                text[lengthAt[k] + d] = digits[d];
            }
        }

        text.Append(CultureInfo.InvariantCulture, $"99 0 obj\n{end - starts[0]}\nendobj\n");
        file.Raw(text.ToString());
        file.Table(10 + streams, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {10 + streams} /Root 1 0 R /Prev 1 0 R"));
        return file.Bytes;
    }

    [Fact]
    public void A_stream_that_reads_empty_once_parsed_again_says_so_once_though_its_place_was_reported_before()
    {
        // Two hundred streams, each one's header in a string of the dictionary of the one before, each length one byte short
        // of the one endstream a megabyte on, read three times through a cache of four objects. Once the searches read as
        // much as they may, a length is kept without a search, which is said; one so kept before the reader counted lengths
        // taken unread counts once parsed again, past what such lengths may keep, and its data reads empty: that is said once,
        // though its place was reported before (#280). Each dictionary closes within the window its load starts with, which
        // reads it whole whatever rows it holds (#387).
        const int Streams = 200;
        var file = HostileInputTests.NestedInStrings(Streams, 1024 * 1024, shortBy: 1, lengthDigits: 7);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 4 }).Open(file);
        var first = Read();
        var again = Read();
        Read();

        var emptied = Enumerable.Range(0, Streams).Where(k => first[k].Data.Length > 0 && again[k].Data.Length == 0).DefaultIfEmpty(-1).First();
        emptied.Should().BeGreaterThanOrEqualTo(0);
        var stream = again[emptied];
        var declared = (int)stream.Dictionary.GetInteger(PdfName.Length)!;
        var reports = document.Diagnostics.Where(d => d.Position == stream.Data.Position).ToList();
        reports.Should().HaveCount(2);
        reports[0].Message.Should().Be(
            Invariant($"The stream declared {declared} bytes, and no endstream follows them; the declared length is kept without a search, the document's searches for endstream having read as much of the file as they may."));
        reports[1].Message.Should().Be(
            Invariant($"The stream declared {declared} bytes, which no endstream follows, the document's searches for endstream having read as much of the file as they may; its data reads empty without a search, the streams that overlap having kept as much of the file as they may."));

        PdfStream[] Read() => [.. Enumerable.Range(0, Streams).Select(k => document.GetObject(new PdfObjectId(10 + k)).AsStream().Required())];
    }

    [Fact]
    public void A_stream_ended_at_a_place_inside_its_data_says_so_though_another_length_of_it_was_reported_before()
    {
        // Twenty streams, each one's header in a string of the dictionary of the one before, every /Length confirmed by the
        // one endstream 100 KB on, and object 9 placed 100 bytes before it, inside every stream's data; stream 10's /Length
        // is object 3, which the table places at a definition of 7, and which the file defines again after the streams with
        // the length that endstream confirms. Read first, stream 10 is searched, keeps its 7 bytes and says so. Streams 11 to
        // 21 keep as much as lengths taken unread may keep whole, three of them ending at object 9. The table's /Prev names no
        // section, and a lookup of object 5000 rebuilds the index, which keeps the later definition of 3: read again, stream
        // 10's length is confirmed, taken unread, and its data ends at object 9, which it says, though its length was
        // reported before (#280).
        var file = NestedInStringsWithALengthRedefined(20, 100_000, placedFromEnd: 100);
        var placed = file.AsSpan().IndexOf("\n9 0 obj"u8) + 1;
        using var document = new PdfReader().Open(file);
        var first = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        for (var number = 11; number < 22; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(5000)).Should().Be(PdfNull.Instance);
        var again = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        document.WasRepaired.Should().BeTrue();
        first.Data.Length.Should().Be(7);
        again.Data.Position.Should().Be(first.Data.Position);
        (again.Data.Position + again.Data.Length).Should().Be(placed);
        var reports = document.Diagnostics.Where(d => d.Position == again.Data.Position).ToList();
        reports.Should().HaveCount(2);
        reports[0].Message.Should().Be(
            Invariant($"The stream declared 7 bytes, and no endstream follows them before the next object, at {placed}; the declared length is kept."));
        reports[1].Message.Should().Be(
            Invariant($"The stream declared 100000 bytes, which an endstream follows, but the index places an object inside the data, at {placed}, and the {again.Data.Length} bytes up to it are taken as the stream's data, the streams that overlap having kept as much of the file as they may."));
    }

    /// <summary>
    /// Writes the file of <see cref="HostileInputTests.NestedInStrings"/> with <paramref name="placedFromEnd"/>, stream 10's
    /// <c>/Length</c> object 3, which the table, whose <c>/Prev</c> names no section, places at a definition of 7, and which
    /// the file defines again after the streams with the length the one <c>endstream</c> confirms.
    /// </summary>
    private static byte[] NestedInStringsWithALengthRedefined(int streams, int filler, int placedFromEnd)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "7"),
        };
        var origin = file.Position;
        var text = new StringBuilder();
        var lengthAt = new int[streams];
        var starts = new int[streams];

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 obj<</Length ");
            lengthAt[k] = text.Length;
            text.Append(k == 0 ? "3 0 R     " : "0000000000").Append(k < streams - 1 ? "/S(" : ">>stream\n");
        }

        starts[^1] = text.Length;

        for (var k = streams - 2; k >= 0; k--)
        {
            text.Append(")>>stream\n");
            starts[k] = text.Length;
        }

        const string Placed = "\n9 0 obj\n[1]\nendobj\n";
        text.Append('z', filler - placedFromEnd);
        rows[9] = origin + text.Length + 1;
        text.Append(Placed).Append('z', placedFromEnd - Placed.Length);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 1; k < streams; k++)
        {
            WriteDigits(text, lengthAt[k], end - starts[k]);
        }

        text.Append(CultureInfo.InvariantCulture, $"3 0 obj\n{end - starts[0]}\nendobj\n");
        file.Raw(text.ToString());
        file.Table(10 + streams, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {10 + streams} /Root 1 0 R /Prev 1 0 R"));
        return file.Bytes;
    }

    /// <summary>Writes <paramref name="value"/> over the ten digits that start at <paramref name="at"/>.</summary>
    private static void WriteDigits(StringBuilder text, int at, long value)
    {
        var digits = value.ToString("D10", CultureInfo.InvariantCulture);

        for (var d = 0; d < digits.Length; d++)
        {
            text[at + d] = digits[d];
        }
    }

    [Fact]
    public void An_object_stream_read_where_the_chain_places_it_ends_at_the_first_object_past_its_own_entries_in_its_data()
    {
        // Object stream 5's /Length names object 999, written after everything else, which a rebuild's scan cannot read: the
        // scan reads 5's data up to its first endstream, then takes object 6 and a second definition of 5, which it keeps.
        // The chain's row of 5 falls on 6's header, 5's own a few bytes before it. Twenty streams follow, each one's header
        // in a string of the dictionary of the one before, every /Length confirmed by the one endstream 100 KB on, which 999
        // runs 5's data to as well. Read first, they keep as much as lengths taken unread may keep whole. A row of object 8
        // outside the file rebuilds the index as the validation starts, which then reads 5 near the chain's row: its data
        // ends at stream 10's header, the first place an index gives inside it past 5's own entries — the chain's row, and
        // the rebuilt index's definition, which follows 6's there with nothing between (#280).
        var (file, dataStart, declared, again, nested) = ObjectStreamTheChainMisplacesBeforeNestedStreams();
        using var document = new PdfReader().Open(file);

        for (var number = 11; number < 30; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(5, out var rebuilt).Should().BeTrue();
        rebuilt.Offset.Should().Be(again, "the rebuilt index keeps the definition of 5 inside the data");
        document.Diagnostics.Should().ContainSingle(d => d.Position == dataStart).Which.Message.Should().Be(
            Invariant($"The stream declared {declared} bytes, which an endstream follows, but the index places an object inside the data, at {nested}, and the {nested - dataStart} bytes up to it are taken as the stream's data, the streams that overlap having kept as much of the file as they may."));
    }

    /// <summary>
    /// Writes object stream 5, its <c>/Length</c> object 999, holding object 7, which the cross-reference stream places at
    /// index 0 of it; its data's first <c>endstream</c>, then object 6 and a second definition of 5, the row of 5 placing it
    /// at 6's header; and the streams of <see cref="HostileInputTests.NestedInStrings"/>, objects 10 to 29, whose one
    /// <c>endstream</c> 999's length ends 5's data at, 999 written after them, and a row of object 8 outside the file. Gives
    /// where 5's data starts, the length 999 gives it, 5's second definition, and stream 10's header.
    /// </summary>
    private static (byte[] File, long DataStart, long Declared, long Again, long Nested) ObjectStreamTheChainMisplacesBeforeNestedStreams()
    {
        const int Streams = 20;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (2, 5, 0),
            [8] = (1, 4_000_000_000L, 0),
        };
        var origin = file.Position;
        const string Head = "5 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 999 0 R >>\nstream\n";
        var text = new StringBuilder(Head).Append("7 0 (seven)\nendstream\nendobj\n");

        // The row of 5 falls on 6's header, the second definition further on than a search near the row reads.
        rows[5] = (1, origin + text.Length, 0);
        text.Append("6 0 obj\n(").Append('x', 2 * PdfFileReader.NearbySearchRadius).Append(")\nendobj\n");
        var again = origin + text.Length;
        text.Append("5 0 obj\n[1]\nendobj\n");
        var nested = origin + text.Length;
        var lengthAt = new int[Streams];
        var starts = new int[Streams];

        for (var k = 0; k < Streams; k++)
        {
            rows[10 + k] = (1, origin + text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 obj<</Length ");
            lengthAt[k] = text.Length;
            text.Append("0000000000").Append(k < Streams - 1 ? "/S(" : ">>stream\n");
        }

        starts[^1] = text.Length;

        for (var k = Streams - 2; k >= 0; k--)
        {
            text.Append(")>>stream\n");
            starts[k] = text.Length;
        }

        text.Append('z', 100_000);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 0; k < Streams; k++)
        {
            WriteDigits(text, lengthAt[k], end - starts[k]);
        }

        file.Raw(text.ToString());
        rows[999] = (1, file.Object(999, (end - Head.Length).ToString(CultureInfo.InvariantCulture)), 0);
        file.CrossReferenceStream(30, 1000, rows, "/Root 1 0 R");
        return (file.Bytes, origin + Head.Length, end - Head.Length, again, nested);
    }

    [Fact]
    public void Cross_reference_streams_whose_data_overlap_keep_their_rows_however_far_the_lengths_the_chain_reads_run()
    {
        // Twelve cross-reference streams, each one's header inside the data of the one before, each /Prev naming the next,
        // every /Length confirmed by the one endstream 20 KB on: the chain reads each one's data as the whole stretch, twelve
        // times the file, and the last section it reads places the catalog. While the chain is read, nothing is counted: the
        // index is being made. Counted, the lengths would have kept as much as lengths taken unread may past the eighth
        // section, and the rows of the last ones, the catalog's among them, would have read empty (#280).
        var file = OverlappingCrossReferenceStreams(12, 20_000);
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>
    /// Writes a file of <paramref name="sections"/> cross-reference streams, objects 10 and on, each one's header inside the
    /// data of the one before, after the rows that one's data starts with, each <c>/Prev</c> naming the next, every
    /// <c>/Length</c> running to the one <c>endstream</c> after <paramref name="filler"/> bytes: each places itself, and the
    /// last, which the chain reads last, the catalog and the page tree too.
    /// </summary>
    private static byte[] OverlappingCrossReferenceStreams(int sections, int filler)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var origin = file.Position;
        var text = new StringBuilder();
        var headers = new long[sections];
        var prevAt = new int[sections];
        var lengthAt = new int[sections];
        var starts = new int[sections];

        for (var k = 0; k < sections; k++)
        {
            var number = 10 + k;
            var last = k == sections - 1;
            headers[k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Type /XRef /Size {10 + sections} /W [1 4 2] /Root 1 0 R /Index [{(last ? "1 2 " : "")}{number} 1] ");

            if (!last)
            {
                text.Append("/Prev ");
                prevAt[k] = text.Length;
                text.Append("0000000000 ");
            }

            text.Append("/Length ");
            lengthAt[k] = text.Length;
            text.Append("0000000000 >>\nstream\n");
            starts[k] = text.Length;

            if (last)
            {
                AppendRow(text, catalog);
                AppendRow(text, pages);
            }

            AppendRow(text, headers[k]);
        }

        text.Append('x', filler);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 0; k < sections; k++)
        {
            WriteDigits(text, lengthAt[k], end - starts[k]);

            if (k < sections - 1)
            {
                WriteDigits(text, prevAt[k], headers[k + 1]);
            }
        }

        file.Raw(text.ToString());
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{headers[0]}\n%%EOF\n"));
        return file.Bytes;

        // A row of /W [1 4 2] placing an object written directly at the offset, generation 0.
        static void AppendRow(StringBuilder text, long offset) =>
            text.Append((char)1)
                .Append((char)((offset >> 24) & 0xFF)).Append((char)((offset >> 16) & 0xFF))
                .Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF))
                .Append((char)0).Append((char)0);
    }

    [Fact]
    public void The_number_a_search_was_made_for_keeps_its_data_once_a_rebuild_changes_the_length_one_body_s_numbers_share()
    {
        // Objects 10 to 21, which the rows place on one comment line after object 9's number, read one body whose /Length is
        // object 3, which the table places at a definition of 7: object 10, read first, searches the data, keeps the 100 KB
        // up to the endstream, and says so; every other number takes that search's answer, a length taken unread, and past
        // what such lengths may keep, 19 to 21 read empty. The table's /Prev names an older section past
        // MaxXRefSectionCount, and reading object 4, whose row leads into padding, rebuilds the index, which keeps the later
        // definition of 3, 8, and the chain's entries for 10 to 21, which the scan cannot find. The rebuild reads object 9,
        // the number the scan finds at that header, whose declared end replaces the search's: the search is still the one
        // made for object 10, which, read again, keeps its data (#280).
        var file = HeadersOnOneCommentLineWithALengthRedefined(12, 100_000);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 } };
        using var document = new PdfReader(options).Open(file);
        var read = Enumerable.Range(10, 12).Select(number => document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length).ToList();

        document.GetObject(new PdfObjectId(4));
        var again = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        document.WasRepaired.Should().BeTrue();
        read.Should().Equal([.. Enumerable.Repeat(100_000, 9), 0, 0, 0]);
        again.Data.Length.Should().Be(100_000);
    }

    /// <summary>
    /// Writes a file whose objects 10 and on, <paramref name="streams"/> of them, the rows place on one comment line after
    /// the number and generation of object 9, which no row places, each before the comment that runs to the line's end: each
    /// load reads the one <c>obj</c> on the next line, whose stream's data is <paramref name="filler"/> bytes up to the one
    /// <c>endstream</c>, its <c>/Length</c> object 3, which the table places at a definition of 7, and which the file defines
    /// again after it as 8. Object 4's row leads into the padding of object 8, and the table's <c>/Prev</c> names an older
    /// section.
    /// </summary>
    private static byte[] HeadersOnOneCommentLineWithALengthRedefined(int streams, int filler)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "7"),
        };
        var origin = file.Position;
        var text = new StringBuilder("9 0 %");

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 %");
        }

        text.Append("\nobj<</Length 3 0 R>>stream\n").Append('z', filler).Append("\nendstream\nendobj\n");
        file.Raw(text.ToString());
        file.Object(3, "8");
        rows[8] = file.Padding(8);
        rows[4] = rows[8] + 600;
        file.Object(4, "(four)");
        var older = file.Position;
        file.Raw("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 1 >>\n");
        file.Table(10 + streams, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {10 + streams} /Root 1 0 R /Prev {older}"));
        return file.Bytes;
    }

    [Fact]
    public void Data_ended_at_a_place_spends_what_it_keeps_once_however_long_a_length_comes_after_and_the_rest_reads_empty()
    {
        // Lengths taken unread past four times the file, and four times more kept whole: data that holds object 4's header,
        // object 3's ten bytes on, ends there, and keeps the bytes up to it, out of four times the file such data may keep —
        // spaces after object 4 make it a whole number of such data —; a longer length for it after spends nothing more. Data
        // that ends where object 4 starts holds no place, and reads empty. Each other number whose data starts there and runs
        // past object 4 keeps as much while it fits, the last up to four times the file exactly, and reads empty after (#280).
        var (bytes, start, placed) = Build(0);
        var kept = (int)(placed - start);
        var padding = Enumerable.Range(1000, kept).First(pad => 4L * (bytes.Length + pad) % kept == 0);
        (bytes, start, placed) = Build(padding);
        using var document = new PdfReader().Open(bytes);
        var provider = (IPdfStreamDataProvider)document.Reader;
        var fits = ((4 * bytes.Length) - kept) / kept;

        provider.TakeUnread(90, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 10, out _).Should().Be(10, "a shorter length takes nothing back of what was kept");
        provider.TakeUnread(3, start, kept + 100, out _).Should().Be(kept);
        provider.TakeUnread(3, start, kept + 500, out _).Should().Be(kept);
        provider.TakeUnread(300, start, kept, out _).Should().Be(0, "data that ends where object 4 starts holds no place");

        var taken = Enumerable.Range(200, fits + 1).Select(number => provider.TakeUnread(number, start, kept + 100, out _)).ToList();

        (4 * bytes.Length).Should().Be((fits + 1) * kept);
        taken.Should().Equal([.. Enumerable.Repeat(kept, fits), 0]);

        static (byte[] Bytes, long Start, long Placed) Build(int padding)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };
            rows[3] = file.Object(3, "(" + new string('x', 1000) + ")");
            var placed = rows[4] = file.Object(4, "null");
            file.Raw(new string(' ', padding));
            file.Table(5, rows, "/Size 5 /Root 1 0 R");
            return (file.Bytes, rows[3] + 10, placed);
        }
    }

    [Fact]
    public void Data_past_what_it_may_keep_reads_a_place_near_the_end_of_the_file_no_further_than_the_file()
    {
        // A row places object 9 ten bytes before the end of the file, in its last line. Lengths taken unread past four times
        // the file, and four times more kept whole: data that runs to the end of the file over that place ends there, where no
        // header starts, the place read up to the file's end and no further — a source that refuses a read past its end
        // serves it. Where two numbers end the file past its end of file marker, a row placing them after a place where no
        // header starts, the two numbers, read short, are no header, and the data ends at the first place (#280).
        var (bytes, placed) = Build(0);
        (bytes, placed) = Build(bytes.Length - 10);
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var provider = (IPdfStreamDataProvider)document.Reader;

        provider.TakeUnread(90, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(300, placed - 5, 15, out var end).Should().Be(5);
        end.Should().Be(placed);

        var (tail, decoy) = BuildWithTail(0);
        (tail, decoy) = BuildWithTail(tail.Length - 12);
        using var tailSource = new StrictCountingSource(tail);
        using var tailDocument = new PdfReader().Open(tailSource, ownsSource: false);
        var tailProvider = (IPdfStreamDataProvider)tailDocument.Reader;
        tailProvider.TakeUnread(90, 0, 4 * tail.Length, out _);
        tailProvider.TakeUnread(91, 0, 4 * tail.Length, out _);
        tailProvider.TakeUnread(300, decoy - 5, 17, out end).Should().Be(5);
        end.Should().Be(decoy);

        static (byte[] Bytes, long Placed) Build(long placed)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [9] = placed,
            };
            file.Table(10, rows, "/Size 10 /Root 1 0 R");
            return (file.Bytes, placed);
        }

        static (byte[] Bytes, long Decoy) BuildWithTail(long decoy)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [8] = decoy,
                [9] = decoy + 9,
            };
            file.Table(10, rows, "/Size 10 /Root 1 0 R");
            file.Raw("5 0");
            return (file.Bytes, decoy);
        }
    }

    [Fact]
    public void Data_past_what_it_may_keep_once_the_index_is_rebuilt_ends_where_either_index_places_another_object_and_not_at_its_own()
    {
        // The table places object 4 where the file defines it first; the file defines it again after it, and object 7 after
        // that, neither of which the table places, and its /Prev names no section: a lookup of object 500 rebuilds the index,
        // which places 4 at its second definition and 7. Lengths taken unread past four times the file, and four times more
        // kept whole: data of object 4 over both its definitions holds no other object's place — each index's entry of its own
        // is stepped over — and reads empty; data past both over object 7, which the rebuilt index alone places, ends there
        // (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(" + new string('x', 1000) + ")"),
        };
        var first = rows[4] = file.Object(4, "(first)");
        var second = file.Object(4, "(second)");
        var seven = file.Object(7, "(seven)");
        file.Raw(new string(' ', 1000));
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Prev 1 0 R");
        var bytes = file.Bytes;
        using var document = new PdfReader().Open(bytes);
        var provider = (IPdfStreamDataProvider)document.Reader;
        document.GetObject(new PdfObjectId(500)).Should().Be(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("second");

        provider.TakeUnread(90, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 4 * bytes.Length, out _);
        var start = rows[3] + 10;

        provider.TakeUnread(4, start, (int)(second - start) + 10, out var end).Should().Be(0, "its own entries are stepped over");
        end.Should().Be(-1);
        provider.TakeUnread(300, second + 5, (int)(seven - second) + 5, out end).Should().Be((int)(seven - second - 5));
        end.Should().Be(seven);
        first.Should().BeLessThan(second);
    }

    [Fact]
    public void Data_past_what_it_may_keep_in_a_file_after_bytes_before_its_header_reads_empty_where_nothing_is_placed_past_it()
    {
        // Eight bytes come before the file's header, so that its offsets count from past them. Lengths taken unread past four
        // times the file, and four times more kept whole: data inside object 3, the last object the table places, over which no
        // object is placed, reads empty (#280).
        var file = new HandWrittenFile(prefix: "garbage\n");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(" + new string('x', 1000) + ")"),
        };
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var provider = (IPdfStreamDataProvider)document.Reader;

        provider.TakeUnread(90, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 4 * bytes.Length, out _);

        provider.TakeUnread(300, rows[3] + "garbage\n".Length + 20, 500, out var end).Should().Be(0);
        end.Should().Be(-1);
    }

    [Fact]
    public void Data_past_what_it_may_keep_ends_at_the_first_place_inside_it_where_the_only_header_lies_at_its_end()
    {
        // A row places object 8 in the middle of object 3's string, where no header starts, and object 4 follows 3. Lengths
        // taken unread past four times the file, and four times more kept whole: data that holds object 8's place and ends
        // where object 4's header starts holds no header — object 4's lies past it — and ends at the first place (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(" + new string('x', 1000) + ")"),
        };
        var header = rows[4] = file.Object(4, "null");
        rows[8] = rows[3] + 500;
        file.Raw(new string(' ', 1000));
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var bytes = file.Bytes;
        using var document = new PdfReader().Open(bytes);
        var provider = (IPdfStreamDataProvider)document.Reader;
        var start = rows[3] + 10;

        provider.TakeUnread(90, 0, 4 * bytes.Length, out _);
        provider.TakeUnread(91, 0, 4 * bytes.Length, out _);

        provider.TakeUnread(300, start, (int)(header - start), out var end).Should().Be((int)(rows[8] - start));
        end.Should().Be(rows[8]);
    }

    [Fact]
    public void A_length_taken_unread_counts_once_at_its_longest_and_once_ended_keeps_what_was_decided_whatever_length_comes_after()
    {
        // Lengths taken unread count once four times the file were parsed, each object and data start once, at its longest:
        // a length of four times the file before the count; ten bytes of object 3's data, taken twice and counted once; and
        // what fills the rest of what may be kept whole, which is kept so. A longer length of object 3's data counts what it
        // runs past the ten — a rebuild's —, past the bound: data that holds object 4's header ends there, and keeps that end
        // however long a length is parsed after, while a shorter one keeps what it holds; data inside which nothing is placed
        // but its own object's entry — the object relocated from an entry that missed it — reads empty, whatever its length
        // after (#280).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[3] = file.Object(3, "(" + new string('x', 1000) + ")");
        var placed = rows[4] = file.Object(4, "null");
        file.Raw(new string(' ', 1000));
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var bytes = file.Bytes;
        using var document = new PdfReader().Open(bytes);
        var provider = (IPdfStreamDataProvider)document.Reader;
        var four = PdfFileReader.UncountedUnreadPasses * bytes.Length;

        var start = rows[3] + 10;
        var kept = (int)(placed - start);
        var rest = (PdfFileReader.OverlapKeptPasses * bytes.Length) - 10;
        provider.TakeUnread(90, 0, four, out _).Should().Be(four);
        provider.TakeUnread(3, start, 10, out var end).Should().Be(10);
        provider.TakeUnread(3, start, 10, out end).Should().Be(10);
        provider.TakeUnread(91, 0, rest, out end).Should().Be(rest, "the ten bytes taken twice count once");
        end.Should().Be(-1);

        provider.TakeUnread(3, start, kept + 100, out end).Should().Be(kept, "the longer length counts what it runs past the ten");
        end.Should().Be(placed);
        provider.TakeUnread(3, start, kept + 500, out end).Should().Be(kept, "the end decided stays");
        end.Should().Be(placed);
        provider.TakeUnread(3, start, 10, out end).Should().Be(10, "a shorter length ends before the end decided");
        end.Should().Be(-1);

        provider.TakeUnread(4, start, kept + 100, out end).Should().Be(0, "its own entry ends nothing");
        end.Should().Be(-1);
        provider.TakeUnread(4, start, 10, out end).Should().Be(0, "what was decided stays");
        end.Should().Be(-1);
    }

    [Fact]
    public void An_index_offset_past_the_end_of_the_file_or_before_the_data_bounds_nothing()
    {
        // Objects 8 and 9 are placed past the end of the file and inside the stream's own dictionary: the search runs to
        // the end of the file, where the endstream is.
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length - 40, data)), (8, "null"), (9, "null"));
        var text = Encoding.Latin1.GetString(file);
        var eight = text.LastIndexOf(Invariant($"{HeaderOf(file, 8):D10} 00000 n"), StringComparison.Ordinal);
        var nine = text.LastIndexOf(Invariant($"{HeaderOf(file, 9):D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("9999999999").CopyTo(file, eight);
        Encoding.ASCII.GetBytes(Invariant($"{HeaderOf(file, StreamNumber) + 3:D10}")).CopyTo(file, nine);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(data.Length);

        document.Reader.TryGetStreamLengthFault(StreamNumber, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.Found);
    }

    [Fact]
    public void Searches_through_an_index_of_a_million_entries_take_bounded_time()
    {
        // A cross-reference stream of a million rows, nearly all placing an object past the end of the file, and two
        // streams whose lengths are wrong: the index is sorted for the first search, and kept sorted for the second.
        const int Size = 1_000_000;
        var data = Data(3 * Window);
        var file = MillionEntries(Size, data);

        using var document = Measure(() => new PdfReader().Open(file));

        var (first, second) = Measure(() => (
            document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required(),
            document.GetObject(new PdfObjectId(6)).AsStream().Required()));

        first.Data.Length.Should().Be(data.Length);
        second.Data.Length.Should().Be(data.Length);
        document.Reader.Index.Count.Should().Be(Size);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid).Should().HaveCount(2);
    }

    [Fact]
    public void An_endstream_in_a_header_s_comment_is_decided_by_reading_on_once_through_the_comment_lines_after_it()
    {
        // The stream's data runs into a header whose number a comment holding endstream follows, then four megabytes of
        // comment lines, then its generation and obj (#261). The search reads on past that endstream to the header's obj,
        // which decides it, through one pooled window at a time and each byte once, as it reads data with no endstream,
        // and the data ends at the header.
        var data = Data(Window / 2);
        var comments = string.Concat(Enumerable.Repeat("% " + new string('c', 1022) + "\n", 4096));
        var text = "\n12 % endstream\n" + comments + "0 obj\n(twelve)\nendobj";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Invariant($"<< /Length {data.Length + 400} >>\nstream\n") + data + text)
            .BuildClassic(rootNumber: 1);

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var stream = Measure(() => document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required());
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        stream.Data.Length.Should().Be(data.Length + 1, "the data runs to the header, the endstream in its comment ending none of it");
        var repeated = ((comments.Length / PdfFileReader.EndStreamSearchChunk) + 2) * PdfFileReader.EndStreamSearchOverlap;
        (source.BytesRead - opened).Should().BeLessThan(text.Length + (2 * Window) + repeated, "what follows the endstream is read once");
        allocated.Should().BeLessThan(256 * 1024, "the search reads through one pooled window at a time, and allocates nothing for what it reads");
    }

    [Fact]
    public void An_endstream_in_a_header_s_comment_ends_the_data_once_the_searches_may_read_no_more()
    {
        // Ten streams whose data share a megabyte read as much of the file as the searches may. Stream 13's data runs into a
        // header whose number a comment holding endstream follows, and whose obj lies past the bytes the parser holds: the
        // search, which may read no further, cannot tell whether the header ends past the endstream, which ends the data as
        // the first endstream does, rather than leave it unsearched (#261).
        const int Streams = 10;
        var data = Data(Window / 4);
        var (file, _) = NestedStreams(
            Streams,
            100_000,
            Invariant($"{Streams + 3} 0 obj\n<< /Length {data.Length + 400} >>\nstream\n{data}\n12 % endstream {new string('c', 3 * Window)}\n0 obj\n(twelve)\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
        var stream = document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + "\n12 % ".Length);
    }

    [Fact]
    public void An_endstream_in_a_header_s_comment_that_the_bytes_read_with_the_object_decide_stops_at_the_header_once_the_searches_may_read_no_more()
    {
        // As above, but the header's obj lies in the bytes the parser holds, which decide it: the data runs to the header, as
        // where the searches may read on, rather than to the endstream (#261).
        const int Streams = 10;
        var data = Data(Window / 4);
        var (file, _) = NestedStreams(
            Streams,
            100_000,
            Invariant($"{Streams + 3} 0 obj\n<< /Length {data.Length + 400} >>\nstream\n{data}\n12 % endstream\n0 obj\n(twelve)\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
        var stream = document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + 1);
    }

    [Fact]
    public void An_endstream_in_a_header_s_comment_ends_the_data_where_the_file_was_cut_short_before_the_header_s_obj()
    {
        // As above, the searches unspent, but the file is cut short past the window once the document is open: the reads past
        // the cut give nothing, and the endstream ends the data, as the first endstream does (#261).
        var data = Data(Window / 4);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Invariant($"<< /Length {data.Length + 400} >>\nstream\n{data}\n12 % endstream {new string('c', 3 * Window)}\n0 obj\n(twelve)\nendobj"))
            .BuildClassic(rootNumber: 1);
        var source = new CutShortSource(file);
        using var document = new PdfReader().Open(source, ownsSource: true);

        source.CutAt((int)HeaderOf(file, StreamNumber) + Window + 100);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + "\n12 % ".Length);
    }

    [Fact]
    public void An_endstream_in_a_comment_ends_the_data_where_a_read_past_the_one_that_found_it_decides_it()
    {
        // The data, its /Length wrong, holds its first endstream in a comment on a line of its own, which may lie between the
        // tokens of a header, then three windows of comment lines and the object's endobj: the search reads on through them,
        // past the read that found the keyword and the one after it, and endobj, which ends no header, decides that the
        // endstream ends the data (#261).
        var data = Data(Window / 4);
        var comments = string.Concat(Enumerable.Repeat("% " + new string('c', 1022) + "\n", 3 * Window / 1024));
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(StreamNumber, Invariant($"<< /Length {data.Length + 400} >>\nstream\n{data}\n% endstream\n{comments}"))
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);

        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length + "\n% ".Length);
    }

    [Fact]
    public void A_file_of_data_with_no_endstream_is_searched_once_to_its_end()
    {
        // Sixteen megabytes of data declared, and nothing after them but the index and the end of the file: the search
        // reads them once, a window at a time, and a second reading of the stream, after the cache let it go, reads its
        // window and the bytes after its declared length. The objects that fill the cache come before it.
        const int Length = 16 * 1024 * 1024;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 10; number < 80; number++)
        {
            builder.WithObject(number, Invariant($"({number})"));
        }

        var file = builder.WithObject(StreamNumber, Invariant($"<< /Length {Length - 100} >>\nstream\n") + Data(Length)).BuildClassic(rootNumber: 1);

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var stream = Measure(() => document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required());
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        stream.Data.Length.Should().Be(Length - 100);
        var repeated = ((Length / PdfFileReader.EndStreamSearchChunk) + 1) * PdfFileReader.EndStreamSearchOverlap;
        (source.BytesRead - opened).Should().BeInRange(Length - Window, Length + Window + repeated, "the data is read once, and what each read repeats of the one before");
        allocated.Should().BeLessThan(1024 * 1024, "the search reads through one pooled window at a time, and allocates nothing for what it reads");
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().EndWith("before the end of the file; the declared length is kept.");

        for (var number = 10; number < 80; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var beforeAgain = source.BytesRead;
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().Data.Length.Should().Be(Length - 100);
        (source.BytesRead - beforeAgain).Should().BeLessThanOrEqualTo(Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead);
    }

    [Fact]
    public void A_source_that_returns_less_than_it_holds_ends_the_search()
    {
        // The file shrinks under the document after it opened: the search stops where the source stops giving bytes.
        var data = Data(3 * Window);
        var file = Document((StreamNumber, Stream(data.Length - 40, data)), (6, "(" + new string('p', 4 * Window) + ")"));
        var source = new CutShortSource(file);

        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CutAt((int)DataStartOf(file, StreamNumber) + Window + 100);
        var stream = document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        stream.Data.Length.Should().Be(data.Length - 40, "no endstream was found before the source stopped, and the declared length is kept");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void A_source_that_stops_giving_bytes_ends_the_search_with_what_the_data_read_before_held(int past)
    {
        // The file shrinks under the document a byte past the window its object was read through, or a hundred: the search
        // reads on to where the source stops giving bytes, one less each read near the end, and stops there. The data runs to
        // the next object, its length past it, and holds an endobj in the window, a token after it: the object's endobj is not
        // judged missing, as the data read up to where the source stopped holds one.
        var data = Data(Window / 2) + " endobj x " + Data(2 * Window);
        var file = Document((StreamNumber, Stream(100_000, data)), (6, "(six)"));
        var source = new CutShortSource(file);

        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CutAt((int)HeaderOf(file, StreamNumber) + Window + past);
        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required();

        document.Reader.IsEndObjMissing(StreamNumber, out _).Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().EndWith("are taken as its data.");
    }

    [Fact]
    public void A_stream_past_the_window_whose_endstream_ends_the_file_ends_there()
    {
        // The file ends on the stream's endstream, no object, table or trailer after it: the search reads to the end of the
        // file, and the keyword there ends the data.
        var data = Data(3 * Window);
        var text = "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
            "2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n5 0 obj << /Length 99999 >>\nstream\n" + data + "\nendstream";
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        document.GetObject(new PdfObjectId(5)).AsStream().Required().RawLength.Should().Be(data.Length);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().Be(Invariant($"The stream declared 99999 bytes but ended after {data.Length}."));
    }

    [Theory]
    [InlineData(10, 5501, 19954, 19952)]
    [InlineData(13, 26856, 26018, 26016)]
    [InlineData(64, 93559, 16400, 16398)]
    public void The_damaged_federal_regulation_reads_its_streams_past_the_window_to_their_endstream(
        int number, long dataStart, int declared, int length)
    {
        // GovDocs1's DEA extract, typeset by Distiller 3: its lengths run two bytes past the data, and three of its streams
        // run past the window, where the length was taken as declared.
        using var document = new PdfReader().Open(Corpus.Read("vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf"));

        var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();

        stream.Data.Position.Should().Be(dataStart);
        stream.Data.Length.Should().Be(length);
        document.Diagnostics.Should().ContainSingle(d => d.Position == dataStart).Which.Message.Should().Be(
            Invariant($"The stream declared {declared} bytes but ended after {length}."));
        document.Reader.TryGetStreamLengthFault(number, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = declared,
            Taken = length,
            Found = length,
            EndStream = EndStreamState.Found,
            DataStart = dataStart,
        });
    }

    /// <summary>
    /// The streams of the remote corpus whose length the reader found wrong past the window (#55), or could not take
    /// (#120), with what it takes and says: those fetched here join the theory.
    /// </summary>
    public static TheoryData<string, int, long, int, string> RemoteStreams
    {
        get
        {
            var data = new TheoryData<string, int, long, int, string>();

            foreach (var (file, number, dataStart, length, message) in RemoteRows)
            {
                if (Corpus.Documents.Any(document => document.File == file))
                {
                    data.Add(file, number, dataStart, length, message);
                }
            }

            return data;
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(RemoteStreams))]
    public void A_remote_document_reads_the_stream_whose_length_is_wrong_as_the_measurement_found_it(
        string file, int number, long dataStart, int length, string message)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions(entry)).Open(Corpus.Read(file));

        // Read as the acceptance tests read it: every object, so that a rebuild of the index happens where it does there.
        foreach (var each in document.ObjectNumbers.ToList())
        {
            document.GetObject(new PdfObjectId(each));
        }

        document.Reader.TryGetStreamLengthFault(number, out var fault).Should().BeTrue();
        fault.DataStart.Should().Be(dataStart);
        fault.Taken.Should().Be(length);
        document.Diagnostics.Should().ContainSingle(d => d.Position == dataStart && d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().Be(message);
    }

    [Fact]
    public void IPRES_s_stream_that_lost_its_endstream_keeps_the_length_its_endobj_follows()
    {
        // t02-05-01-014: the 68 bytes its /Length declares, which its endobj follows without an endstream. It took the 310
        // bytes to the end of the file, through object 5, the table and the trailer (#174).
        const string File = "remote/ipres2017/t02-05-01-014-endstream-keyword-missing.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var document = new PdfReader(CorpusOptions(Corpus.Get(File))).Open(Corpus.Read(File));

        foreach (var each in document.ObjectNumbers.ToList())
        {
            document.GetObject(new PdfObjectId(each));
        }

        document.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Taken.Should().Be(68);
        document.Diagnostics.Should().ContainSingle(d => d.Position == fault.DataStart).Which.ToString().Should().Be(
            "Warning stream.truncated at 315: The stream has no endstream: its object's endobj follows the 68 bytes it declared, which are taken as its data.");
    }

    private static readonly (string File, int Number, long DataStart, int Length, string Message)[] RemoteRows =
    [
        ("remote/opf-format-corpus/ibm-id-workbench-xpp-qmf-manual.pdf", 93, 89018, 115264, "The stream declared 115266 bytes but ended after 115264."),
        ("remote/opf-format-corpus/ibm-id-workbench-xpp-qmf-manual.pdf", 169, 238133, 69061, "The stream declared 69064 bytes but ended after 69061."),
        ("remote/opf-format-corpus/pdfwriter4-powerpoint-ornl-sns-ring-physics.pdf", 144, 491659, 23865, "The stream declared 23867 bytes but ended after 23865."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 27, 3278, 10191, "The stream declared 10165 bytes but ended after 10191."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 30, 13606, 13499, "The stream declared 13441 bytes but ended after 13499."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 35, 28489, 9191, "The stream declared 9158 bytes but ended after 9191."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 45, 48512, 32444, "The stream declared 32303 bytes but ended after 32444."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 50, 82353, 21088, "The stream declared 21010 bytes but ended after 21088."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 55, 104851, 8703, "The stream declared 8673 bytes but ended after 8703."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 60, 114932, 23192, "The stream declared 23106 bytes but ended after 23192."),
        ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 72, 145068, 8458, "The stream declared 8434 bytes but ended after 8458."),
        ("remote/opf-format-corpus/jhove-hul-35-atypon-pdfplus-journal-article.pdf", 49, 249330, 1647, "The stream declared 62065 bytes but ended after 1647."),
        ("remote/opf-format-corpus/jhove-hul-35-pdfium-urban-planning-report.pdf", 695, 19901349, 202154, "The stream declared 202154 bytes, and no endstream follows them before the next object, at 20103524; the declared length is kept."),
        ("remote/pdfbox/distiller6-zeroed-object-stream-pdfbox3947.pdf", 417, 1670741, 1302, "The stream declared 1302 bytes, and no endstream follows them before the next object, at 1672062; the declared length is kept."),
        ("remote/ipres2017/t02-05-01-015-invalid-stream-length-in-dictionary.pdf", 4, 316, 68, "The stream's /Length is a real number, 61.5, not a non-negative integer; its data ends after 68 bytes."),
        ("remote/ipres2017/t02-05-01-016-stream-length-missing-in-dictionary.pdf", 4, 304, 68, "The stream has no /Length; its data ends after 68 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 16, 542577, 5555, "The stream's /Length names object 18 0, which holds a stream, not a non-negative integer; its data ends after 5555 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 18, 548315, 5952, "The stream's /Length names object 20 0, which holds a stream, not a non-negative integer; its data ends after 5952 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 20, 554450, 4935, "The stream's /Length names object 22 0, which holds a stream, not a non-negative integer; its data ends after 4935 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 22, 559568, 5019, "The stream's /Length names object 24 0, which holds a stream, not a non-negative integer; its data ends after 5019 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 24, 564770, 6173, "The stream's /Length names object 26 0, which holds a stream, not a non-negative integer; its data ends after 6173 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1996-journal-article-scan.pdf", 26, 571126, 4897, "The stream's /Length names object 28 0, which holds a dictionary, not a non-negative integer; its data ends after 4897 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1998-journal-article-scan.pdf", 10, 280125, 5233, "The stream's /Length names object 12 0, which holds a stream, not a non-negative integer; its data ends after 5233 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1998-journal-article-scan.pdf", 12, 285541, 5098, "The stream's /Length names object 14 0, which holds a stream, not a non-negative integer; its data ends after 5098 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1998-journal-article-scan.pdf", 14, 290822, 4357, "The stream's /Length names object 16 0, which holds a stream, not a non-negative integer; its data ends after 4357 bytes."),
        ("remote/opf-format-corpus/jhove-hul-157-tiff2pdf-1998-journal-article-scan.pdf", 16, 295362, 1893, "The stream's /Length names object 18 0, which holds a dictionary, not a non-negative integer; its data ends after 1893 bytes."),
    ];

    /// <summary>The limits a corpus document is opened with, as the acceptance tests open it.</summary>
    private static PdfReaderOptions CorpusOptions(CorpusDocument entry) => entry.ReaderLimits is not { } raised
        ? PdfReaderOptions.Default
        : PdfReaderOptions.Default with
        {
            Limits = PdfReaderLimits.Default with
            {
                MaxDecodedStreamLength = raised.MaxDecodedStreamLength ?? PdfReaderLimits.Default.MaxDecodedStreamLength,
                MaxStreamLength = raised.MaxStreamLength ?? PdfReaderLimits.Default.MaxStreamLength,
                MaxObjectLength = raised.MaxObjectLength ?? PdfReaderLimits.Default.MaxObjectLength,
                MaxXRefSectionLength = raised.MaxXRefSectionLength ?? PdfReaderLimits.Default.MaxXRefSectionLength,
                MaxXRefSectionCount = raised.MaxXRefSectionCount ?? PdfReaderLimits.Default.MaxXRefSectionCount,
                MaxTrailerLength = raised.MaxTrailerLength ?? PdfReaderLimits.Default.MaxTrailerLength,
                MaxIndexEntries = raised.MaxIndexEntries ?? PdfReaderLimits.Default.MaxIndexEntries,
                MaxFilterChainLength = raised.MaxFilterChainLength ?? PdfReaderLimits.Default.MaxFilterChainLength,
            },
        };

    /// <summary>A stream's body: its <c>/Length</c>, <paramref name="width"/> digits wide when given, and its data.</summary>
    private static string Stream(int length, string data, string end = "\nendstream", int width = 0) =>
        "<< /Length " + length.ToString(width > 0 ? new string('0', width) : "0", CultureInfo.InvariantCulture) +
        " >>\nstream\n" + data + end;

    /// <summary>Data in which no <c>endstream</c> can be found: the alphabet over and over.</summary>
    private static string Data(int length) => string.Create(length, 0, static (span, _) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            span[i] = (char)('a' + (i % 26));
        }
    });

    /// <summary>
    /// Data as a content stream holds it, in which no <c>endstream</c> can be found: a line drawn over and over, white space
    /// between its operands.
    /// </summary>
    private static string Content(int length)
    {
        var text = new StringBuilder(length + 18);

        while (text.Length < length)
        {
            text.Append("0 0 m 100 100 l S\n");
        }

        return text.ToString(0, length);
    }

    /// <summary>A document with a classic table: its catalog and page tree, objects 1 and 2, then the objects given.</summary>
    private static byte[] Document(params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>A document as <see cref="Document"/> writes it, whose catalog names object 5 as its metadata, for the validator to reach it.</summary>
    private static byte[] Reachable(params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>
    /// Rewrites the row of object <paramref name="number"/> in a file <see cref="TestPdfBuilder"/> wrote with a classic
    /// table: to place it at <paramref name="offset"/>, or to mark it free when null.
    /// </summary>
    private static void Rewrite(byte[] file, int number, long? offset)
    {
        var row = Encoding.Latin1.GetString(file).LastIndexOf(Invariant($"{HeaderOf(file, number):D10} 00000 n"), StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(offset is { } at ? Invariant($"{at:D10} 00000 n") : "0000000000 65535 f").CopyTo(file, row);
    }

    /// <summary>Where the header of object <paramref name="number"/> starts, the first time a line starts with it.</summary>
    private static long HeaderOf(byte[] file, int number) =>
        Encoding.Latin1.GetString(file).IndexOf(Invariant($"\n{number} 0 obj"), StringComparison.Ordinal) + 1;

    /// <summary>Where the data of object <paramref name="number"/>'s stream starts.</summary>
    private static long DataStartOf(byte[] file, int number) =>
        Encoding.Latin1.GetString(file).IndexOf("stream\n", (int)HeaderOf(file, number), StringComparison.Ordinal) + "stream\n".Length;

    /// <summary>
    /// A file whose index is a Flate-compressed cross-reference stream of <paramref name="size"/> rows: objects 1 and 2,
    /// streams 5 and 6 whose lengths are 40 bytes short, and every other row an object past the end of the file.
    /// </summary>
    private static byte[] MillionEntries(int size, string data)
    {
        using var output = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        Write("%PDF-1.5\n");
        offsets[1] = output.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = output.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        foreach (var number in new[] { 5, 6 })
        {
            offsets[number] = output.Position;
            Write(Invariant($"{number} 0 obj\n{Stream(data.Length - 40, data)}\nendobj\n"));
        }

        var xref = output.Position;
        using var rows = new MemoryStream();

        for (var number = 0; number < size; number++)
        {
            var (type, offset) = number switch
            {
                0 => (0, 0L),
                _ when offsets.TryGetValue(number, out var at) => (1, at),
                _ when number == size - 1 => (1, xref),
                _ => (1, 100_000_000L + number),
            };

            rows.Write([(byte)type, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
        }

        using var compressed = new MemoryStream();

        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            rows.Position = 0;
            rows.CopyTo(zlib);
        }

        Write(Invariant($"{size - 1} 0 obj\n<< /Type /XRef /Size {size} /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {compressed.Length} >>\nstream\n"));
        output.Write(compressed.ToArray());
        Write(Invariant($"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n"));
        return output.ToArray();
    }

    /// <summary>
    /// <see cref="LengthObjectOffItsEntry(string, out long)"/> with object 5's data three windows long.
    /// </summary>
    internal static byte[] LengthObjectOffItsEntry(out long tenAt) => LengthObjectOffItsEntry(Data(3 * Window), out tenAt);

    /// <summary>
    /// A file of two cross-reference streams: the newest, past the first window, 7 bytes shorter than its /Length says; the
    /// older, whose /Length names object 10, which the newest places 2 bytes before its header. Object 5 is a stream whose
    /// endstream is lost, object 10 follows it, then object 6, whose entry points one byte into its header.
    /// </summary>
    private static byte[] LengthObjectOffItsEntry(string data, out long tenAt)
    {
        using var output = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        byte[] Rows(int size)
        {
            var rows = new byte[size * 7];

            for (var number = 1; number < size; number++)
            {
                if (offsets.TryGetValue(number, out var at))
                {
                    var offset = number switch { 10 => at - 2, 6 => at + 1, _ => at };
                    rows.AsSpan(number * 7, 7).Clear();
                    rows[number * 7] = 1;
                    rows[(number * 7) + 1] = (byte)(offset >> 24);
                    rows[(number * 7) + 2] = (byte)(offset >> 16);
                    rows[(number * 7) + 3] = (byte)(offset >> 8);
                    rows[(number * 7) + 4] = (byte)offset;
                }
            }

            return rows;
        }

        Write("%PDF-1.5\n");
        offsets[1] = output.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = output.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        offsets[StreamNumber] = output.Position;
        Write(Invariant($"{StreamNumber} 0 obj\n{Stream(data.Length + 100, data, end: "\n")}endobj\n"));
        offsets[10] = output.Position;
        Write(Invariant($"10 0 obj\n{21 * 7}\nendobj\n"));
        offsets[6] = output.Position;
        Write("6 0 obj\n(" + new string('p', 200) + ")\nendobj\n");
        offsets[20] = output.Position;
        Write("20 0 obj\n<< /Type /XRef /Size 21 /W [1 4 2] /Root 1 0 R /Length 10 0 R >>\nstream\n");
        output.Write(Rows(21));
        Write("\nendstream\nendobj\n");
        offsets[30] = output.Position;

        // Ten thousand rows of 7 bytes run past the 64 KB window the reader first reads a section through.
        const int Size = 10_000;
        Write(Invariant($"30 0 obj\n<< /Type /XRef /Size {Size} /W [1 4 2] /Root 1 0 R /Prev {offsets[20]} /Length {(Size * 7) + 7} >>\nstream\n"));
        output.Write(Rows(Size));
        Write(Invariant($"\nendstream\nendobj\nstartxref\n{offsets[30]}\n%%EOF\n"));

        tenAt = offsets[10];
        return output.ToArray();
    }

    /// <summary>Runs <paramref name="action"/>, holding the processor time it takes on this thread to 10 s (#342).</summary>
    private static T Measure<T>(Func<T> action)
    {
        var started = ThreadCpuTime.Used;
        var result = action();

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(10), "a hostile input must not be allowed to take unbounded time");
        return result;
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>A source that records where each read starts, and how much it asks for.</summary>
    private sealed class LoggingSource(byte[] data) : PdfFileSource
    {
        private readonly List<(long Offset, int Length)> _reads = [];

        public override long Length => data.Length;

        /// <summary>
        /// Counts the searches for endstream made in the data of a stream: the reads that start inside it and ask for more
        /// than the few bytes the checks at its end read, a read that carries on from the one before — starting where it
        /// ended, less what each read repeats — counted with it.
        /// </summary>
        public int Searches(long dataStart, int length)
        {
            var searches = 0;

            for (var index = 0; index < _reads.Count; index++)
            {
                var (offset, size) = _reads[index];
                var carriesOn = index > 0 &&
                    offset == _reads[index - 1].Offset + _reads[index - 1].Length - PdfFileReader.EndStreamSearchOverlap;

                if (offset > dataStart && offset < dataStart + length && size > PdfObjectParser.EndObjLookahead && !carriesOn)
                {
                    searches++;
                }
            }

            return searches;
        }

        /// <summary>Forgets the reads made so far: opening the document reads the tail of the file, where the data may be.</summary>
        public void Forget() => _reads.Clear();

        public override int Read(long offset, Span<byte> buffer)
        {
            _reads.Add((offset, buffer.Length));
            var count = (int)Math.Clamp(data.Length - offset, 0, buffer.Length);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }

    [Theory]
    [InlineData("stream")]
    [InlineData("stream\r")]
    [InlineData("stream\n")]
    [InlineData("stream\r\n")]
    public void A_file_that_ends_on_the_stream_keyword_ends_the_stream_s_data_there_and_says_so(string tail)
    {
        // A buffer that ends on the keyword, or on the carriage return of a CR LF, cannot say where the data starts, and was
        // left for a larger one, which a buffer that ends the file has none of: the stream read as no data, in silence.
        // Its data starts where the file ends, holding nothing, as with the line feed after the keyword (#174).
        var text = "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >> endobj\n" +
            "2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n5 0 obj << /Length 10 >>\n" + tail;
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text));

        document.GetObject(new PdfObjectId(5)).AsStream().Required().RawLength.Should().Be(0);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamTruncated).Which.Message.Should().Be(
            "The stream declared 10 bytes, and no endstream follows its data before the end of the file; the 0 bytes to the end of the file are taken as its data.");
        document.Reader.TryGetStreamLengthFault(5, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.MissingBeforeEndOfFile);
    }

    [Fact]
    public void A_percent_sign_where_a_short_length_ends_is_data_and_no_comment_that_confirms_the_length()
    {
        // A /Length 7 bytes short ends on the "%" of the data: the rest of the line read as a comment before the endstream,
        // which confirmed the length, and the 7 bytes were lost in silence. A comment counts only after white space.
        using var document = new PdfReader().Open(OneStream("<< /Length 3 >>\nstream\nabc%\u00e9\u00ff\u0001xyz\nendstream"));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(10);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().Be("The stream declared 3 bytes but ended after 10.");
    }

    [Theory]
    [InlineData("abc\n% a note\nendstream")]
    [InlineData("abc %a note\r\nendstream")]
    public void A_comment_after_white_space_where_the_length_ends_confirms_it(string data)
    {
        // A comment is white space between the data and its endstream (ISO 32000-1, 7.2.3), once white space comes before it.
        using var document = new PdfReader().Open(OneStream("<< /Length 3 >>\nstream\n" + data));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(3);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_percent_sign_where_a_short_length_ends_is_data_before_the_object_s_endobj_too()
    {
        // With no endstream, the endobj after the declared length kept "abc", the comment it skipped lost "%xyz": the endobj
        // after the data ends it instead.
        using var document = new PdfReader().Open(OneStream("<< /Length 3 >>\nstream\nabc%xyz"));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(7);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamTruncated)
            .Which.Message.Should().EndWith("its object's endobj ends it, after 7 bytes.");
    }

    [Theory]
    [InlineData("\nendobj\n% a note\n")]
    [InlineData("\nendobj % a note\n")]
    [InlineData("\nendobj%a note\r")]
    [InlineData("\r\nendobj\n%a\n  % b endobj x\n\n")]
    [InlineData("\nendobj\n% a note")]
    public void An_object_s_endobj_ends_data_with_no_endstream_whatever_comments_follow_it(string tail)
    {
        // A comment between the object's endobj and the next object kept the endobj from ending the data: the declared
        // length was kept, or the data took in the endobj. A comment after it is white space (ISO 32000-1, 7.2.3).
        foreach (var length in new[] { 3, 20_000 })
        {
            using var document = new PdfReader().Open(OneStream(
                "<< /Length " + length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\nhello" + tail, endObj: false));

            document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(5);
            document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamTruncated)
                .Which.Message.Should().EndWith("its object's endobj ends it, after 5 bytes.");
            document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("12 ")]
    public void An_endstream_in_a_comment_that_only_white_space_separates_from_the_next_object_ends_the_data(string before)
    {
        // The data, which no endobj follows, holds its first endstream in a comment, on a line whose tokens may begin a
        // header — none, or a number —, and nothing but an end of line between it and the next object, where the search
        // ends: the bytes the parser holds reach that object, and no header can end past the keyword, which ends the data
        // as the first endstream does (#261).
        using var document = new PdfReader().Open(OneStream("<< /Length 20000 >>\nstream\nhello\n" + before + "% endstream\n", endObj: false));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(("hello\n" + before + "% ").Length);
    }

    [Fact]
    public void A_search_whose_bytes_the_object_s_window_holds_to_the_end_of_the_file_reads_nothing_more()
    {
        // The stream is the last object the index places, and the window it was parsed through ends where the file does:
        // the bytes the parser holds are all the search may read, and they hold no endstream, nor an endobj that ends the
        // object, the table following it. The data runs to the end of the file, and the file is not read again for it.
        var file = Document((StreamNumber, Stream(20_000, "hello", end: string.Empty)));

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var beforeLoading = source.BytesRead;

        document.GetObject(new PdfObjectId(StreamNumber)).AsStream().Required().RawLength.Should().Be((int)(file.Length - DataStartOf(file, StreamNumber)));
        (source.BytesRead - beforeLoading).Should().Be(
            file.Length - HeaderOf(file, StreamNumber) + PdfFileReader.ByteBeforeRow, "the window, which reaches the end of the file, and nothing after it");
        document.Reader.EndStreamSearchBytes.Should().Be(0);
    }

    [Theory]
    [InlineData("\nendobj\n% a note\nfoo\n")]
    [InlineData("\nendobj % a note endobj\nx")]
    public void An_endobj_a_token_follows_past_its_comments_ends_no_data(string tail)
    {
        // What follows the endobj past its comments is a token: the endobj is the data's, and the data runs to the next object.
        using var document = new PdfReader().Open(OneStream("<< /Length 20000 >>\nstream\nhello" + tail, endObj: false));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().BeGreaterThan(5);
        document.Diagnostics.Should().NotContain(entry => entry.Message.EndsWith("after 5 bytes.", StringComparison.Ordinal));
    }

    /// <summary>
    /// A document whose object 4 is <paramref name="body"/>, followed by its <c>endobj</c> when <paramref name="endObj"/>, and
    /// then by object 6.
    /// </summary>
    private static byte[] OneStream(string body, bool endObj = true)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        file.Raw("4 0 obj\n" + body + (endObj ? "\nendobj\n" : string.Empty));
        rows[6] = file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A document of <paramref name="streams"/> streams, objects 3 on, each declaring <paramref name="declared"/> bytes, whose
    /// headers each lie inside the dictionary of the one before, as a string, followed by a megabyte of data no endstream
    /// ends, then by <paramref name="after"/>, objects numbered on from the last stream; and the text before that megabyte.
    /// </summary>
    private static (byte[] File, string Head) NestedStreams(int streams, int declared, params string[] after)
    {
        var nested = Invariant($"{streams + 2} 0 obj<</Length {declared}>>stream\n");

        for (var number = streams + 1; number >= 3; number--)
        {
            nested = Invariant($"{number} 0 obj<</S({nested})/Length {declared}>>stream\n");
        }

        var head = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" + nested;
        var offsets = new List<long> { 0, 9, head.IndexOf("2 0 obj", StringComparison.Ordinal) };

        for (var number = 3; number <= streams + 2; number++)
        {
            offsets.Add(head.IndexOf(Invariant($"{number} 0 obj<<"), StringComparison.Ordinal));
        }

        var body = head + new string('x', 1024 * 1024) + "\n";

        foreach (var text in after)
        {
            offsets.Add(body.Length);
            body += text;
        }

        var xref = new StringBuilder(Invariant($"xref\n0 {offsets.Count}\n0000000000 65535 f\r\n"));

        foreach (var offset in offsets.Skip(1))
        {
            xref.Append(Invariant($"{offset:D10} 00000 n\r\n"));
        }

        var file = Encoding.Latin1.GetBytes(body + xref + Invariant($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{body.Length}\n%%EOF\n"));

        return (file, head);
    }

    /// <summary>
    /// A document of <paramref name="streams"/> streams as <see cref="NestedStreams"/> writes them, each declaring 100,000
    /// bytes, then <paramref name="after"/>, then a string of the length that leaves the searches for <c>endstream</c>, once
    /// those streams are read, a few bytes at most of what they may read: fewer than
    /// <see cref="PdfFileReader.EndStreamSearchPasses"/>.
    /// </summary>
    private static byte[] NestedStreamsLeavingTheSearchesAFewBytes(int streams, params string[] after)
    {
        // What the searches of those streams read does not depend on what follows the next object, which ends each of them.
        const int Measured = 3_000_000;
        var padding = streams + 3 + after.Length;
        var measured = NestedStreams(streams, 100_000, [.. after, Padding(padding, Measured)]).File;
        long spent;

        using (var document = new PdfReader().Open(measured))
        {
            for (var number = 3; number <= streams + 2; number++)
            {
                document.GetObject(new PdfObjectId(number));
            }

            spent = document.Reader.EndStreamSearchBytes;
        }

        var length = (spent / PdfFileReader.EndStreamSearchPasses) + 1;
        var file = NestedStreams(streams, 100_000, [.. after, Padding(padding, Measured + (int)(length - measured.Length))]).File;
        file.Length.Should().Be((int)length);
        return file;

        static string Padding(int number, int length) => Invariant($"{number} 0 obj\n({new string('f', length)})\nendobj\n");
    }

    [Theory]
    [InlineData("", "endobj", false)]
    [InlineData("", "xyz", false)]
    [InlineData("long", "endobj", false)]
    [InlineData("long", "xyz", false)]
    [InlineData("", "endobj", true)]
    public void What_follows_an_endstream_a_search_finds_is_judged_from_the_bytes_it_holds_and_reads_nothing_more(string data, string follower, bool last)
    {
        // Stream 3's /Length is 3, and the endstream its search finds starts its data, or follows 20,000 bytes of it, past the
        // first read: the bytes the search holds there show an endobj after it, or another token, up to the end of the file,
        // which the endobj ends, where the object is the file's last. Judged from them, the stream's endobj is present or
        // absent, and the file is not read again where the endstream starts (#296).
        var text = data == "long" ? new string('y', 20_000) + "\n" : string.Empty;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[3] = file.Position;
        file.Raw("3 0 obj\n<< /Length 3 >>\nstream\n" + text + "endstream\n" + follower + (last ? string.Empty : "\n"));

        if (!last)
        {
            file.Table(4, rows, "/Size 4 /Root 1 0 R");
        }

        var bytes = file.Bytes;
        var endStream = Encoding.Latin1.GetString(bytes).IndexOf("endstream\n" + follower, (int)rows[3], StringComparison.Ordinal);
        using var source = new OffsetCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(3)).AsStream().Required().Data.Length.Should().Be(text.Length == 0 ? 0 : 20_000);
        document.Reader.IsEndObjMissing(3, out _).Should().Be(follower != "endobj");
        source.Reads.GetValueOrDefault(endStream).Should().Be(0);
        source.Reads.GetValueOrDefault(endStream - 1).Should().Be(0, "the data ends at the end-of-line before the keyword");
    }

    [Fact]
    public void One_body_many_numbers_read_through_one_search_reads_empty_for_the_last_and_where_its_object_ends_is_unknown()
    {
        // Forty headers on one comment line, every number's load reading the one body of 2 KB after it, whose /Length is wrong:
        // the search made for the first number serves the others, lengths taken unread, and past what such lengths may keep,
        // the data reads empty. What follows its data's start is the body, read whole with the object, but where an object
        // whose data so reads empty ends is unknown, and its endobj is not said to be missing (#280).
        var file = HostileInputTests.HeadersOnOneCommentLine(40, 2000, "/Length 7");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 4 }).Open(file);

        for (var number = 10; number < 50; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(49)).AsStream().Required().Data.Length.Should().Be(0);
        document.Reader.IsEndObjMissing(49, out _).Should().BeFalse();
    }

    [Fact]
    public void One_body_a_few_numbers_read_through_one_search_keeps_its_data_for_each_and_says_nothing_of_overlap()
    {
        // Three headers on one comment line, every number's load reading the one body after it, whose /Length is wrong: where
        // its data ends is searched once, for the first number read, and every other number takes that search's answer, a
        // length taken unread, far within what such lengths may keep. Each number keeps the data whole, and the wrong length is
        // said once (#280).
        var file = HostileInputTests.HeadersOnOneCommentLine(3, 1000, "/Length 7");
        using var document = new PdfReader().Open(file);

        for (var number = 10; number < 13; number++)
        {
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length.Should().Be(1000);
        }

        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().NotContain("overlap");
    }

    [Fact]
    public void What_follows_an_endstream_past_the_file_s_first_read_is_read_from_the_file_as_far_as_the_searches_may_read()
    {
        // Five streams whose data share a megabyte leave the searches for endstream a few bytes of what they may read. Stream 8's
        // endstream lies in the bytes its object is read with, and its endobj 100 spaces after it, past what the file's first
        // read after its data holds: the file is read on for it, which counts with the searches, and stream 9, whose length is
        // 20,000 bytes short, is left unsearched and keeps it. Judged from the bytes held, stream 8 read nothing, and stream 9
        // was searched (#296).
        const int Streams = 5;
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams,
            Invariant($"{Streams + 3} 0 obj\n<< /Length 3 >>\nstream\nabcdef\nendstream{new string(' ', 100)}\nendobj\n"),
            Invariant($"{Streams + 4} 0 obj\n<< /Length 5 >>\nstream\n{new string('y', 20_000)}\nendstream\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().Data.Length.Should().Be(6);
        var reports = document.Diagnostics.Count;
        document.GetObject(new PdfObjectId(Streams + 4)).AsStream().Required().Data.Length.Should().Be(5);

        document.Diagnostics.Skip(reports).Should().ContainSingle().Which.Message.Should().Be(
            "The stream declared 5 bytes, and no endstream follows them; the declared length is kept without a search, the document's searches for endstream having read as much of the file as they may.");
    }

    [Fact]
    public void What_follows_an_endstream_past_the_file_s_first_read_is_unseen_once_the_search_that_found_it_read_as_much_as_the_searches_may()
    {
        // As above, stream 8's endstream lies 20,000 bytes on, and the search that finds it reads past what the searches may;
        // 100 spaces follow the keyword, then a token that is not endobj. The file's first read after the data shows spaces
        // alone, and the searches may read no more: what follows the keyword is unseen, and the object is not said to lack
        // its endobj. Judged from the bytes the search held, it was (#296).
        const int Streams = 5;
        var file = NestedStreamsLeavingTheSearchesAFewBytes(
            Streams,
            Invariant($"{Streams + 3} 0 obj\n<< /Length 5 >>\nstream\n{new string('y', 20_000)}\nendstream{new string(' ', 100)}\nxyz\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().Data.Length.Should().Be(20_000);

        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
        document.Reader.IsEndObjMissing(Streams + 3, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("comment", true)]
    [InlineData("comment", false)]
    [InlineData("white space", true)]
    public void An_endstream_the_data_spells_past_which_the_searches_may_read_no_more_ends_data_that_is_the_guard_s(string gap, bool endObj)
    {
        // Ten streams whose data share a megabyte read as much of the file as the searches may. Then stream 13, whose
        // /Length, object 14, MaxObjectLength cuts, spells an endstream in a string, a long comment or 80 spaces after it,
        // then an endobj or not: what follows lies past what the file's first read after the keyword shows, and nothing
        // proves the endstream the stream's own. The data was taken for the file's, cut short unmarked, its object said to
        // lack its endobj where the data spells none; it is the guard's (#224). Past 80 spaces, the bytes the parser holds
        // show the endobj, where the searches no longer read on: the data is the guard's all the same.
        const int Streams = 10;
        var data = "BT (a\nendstream" + (gap == "comment" ? "\n%" + new string('c', 80) : new string(' ', 80)) + (endObj ? "\nendobj\n" : "\n") + ") Tj ET";
        var (file, _) = NestedStreams(
            Streams,
            100_000,
            Invariant($"{Streams + 3} 0 obj\n<< /Length {Streams + 4} 0 R >>\nstream\n{data}\nendstream\nendobj\n"),
            Invariant($"{Streams + 4} 0 obj\n{new string(' ', 2000)}{data.Length}\nendobj\n"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var stream = document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal("BT (a"u8.ToArray());
        stream.Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(Streams + 3, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("left out")]
    public void A_stream_left_unsearched_whose_length_a_guard_hid_is_the_guard_s(string guard)
    {
        // As above, stream 13's data running 20,000 bytes past the bytes its object is parsed with, its /Length cut by
        // MaxObjectLength or left out of the index by MaxIndexEntries: once the searches have read as much as they may, it is
        // not searched past them, and where it ends is unknown — the length that would say is the guard's. The data up to the
        // next object, its endstream and endobj taken in, or to the end of the file, was the file's, reported as a length the
        // reader did not search past; it is the guard's, as an endstream found and not proven is (#224).
        const int Streams = 10;
        var data = "BT " + new string('x', 20_000) + " ET";
        var (file, _) = NestedStreams(
            Streams,
            100_000,
            Invariant($"{Streams + 3} 0 obj\n<< /Length {Streams + 4} 0 R >>\nstream\n{data}\nendstream\nendobj\n"),
            Invariant($"{Streams + 4} 0 obj\n{(guard == "cut" ? new string(' ', 2000) : string.Empty)}{data.Length}\nendobj\n"));
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = Streams + 4 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var reports = document.Diagnostics.Count;
        var stream = document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(Streams + 3, out _).Should().BeFalse();
        document.Diagnostics.Skip(reports).Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? [PdfDiagnosticCodes.LimitObject] : []);
    }

    [Fact]
    public void Streams_left_unsearched_whose_length_runs_past_the_file_take_the_data_their_object_holds_until_the_lengths_taken_unread_have_kept_four_times_the_file()
    {
        // As streams whose data share a stretch exhaust what the searches may read, the others are left unsearched; each one's
        // declared length runs past the end of the file, and the data up to it is taken, without a search, and said so. Those
        // data are lengths taken unread: once they have kept four times the file, the last, inside whose data no index places
        // anything, reads empty, and says so (#280).
        const int Streams = 30;
        const int Declared = 10_000_000;
        var (file, _) = NestedStreams(Streams, Declared);
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var unsearched = Enumerable.Range(3, Streams).First(number => document.Reader.TryGetStreamLengthFault(number, out var fault) && fault.EndStream == EndStreamState.NotSearched);
        document.Reader.TryGetStreamLengthFault(unsearched, out var first).Should().BeTrue();
        first.Taken.Should().Be((int)(file.Length - first.DataStart));
        document.Diagnostics.Should().ContainSingle(d => d.Position == first.DataStart).Which.Message.Should().Be(
            Invariant($"The stream declared {Declared} bytes, and no endstream follows its data in the bytes read with its object; the {first.Taken} bytes to the end of the file are taken as its data without a search, the document's searches for endstream having read as much of the file as they may."));

        document.Reader.TryGetStreamLengthFault(Streams + 2, out var last).Should().BeTrue();
        last.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = Declared,
            Taken = 0,
            EndStream = EndStreamState.ReadEmpty,
            DataStart = last.DataStart,
        });
        document.GetObject(new PdfObjectId(Streams + 2)).AsStream().Required().Data.Length.Should().Be(0);
        document.Diagnostics.Should().ContainSingle(d => d.Position == last.DataStart).Which.Message.Should().Be(
            Invariant($"The stream declared {Declared} bytes, and no endstream follows its data in the bytes read with its object, the document's searches for endstream having read as much of the file as they may; its data reads empty without a search, the streams that overlap having kept as much of the file as they may."));
    }

    [Fact]
    public void A_stream_left_unsearched_that_declares_one_byte_says_so_in_the_singular()
    {
        // As streams whose data share a stretch exhaust what the searches may read, stream 33 is left unsearched: it declares
        // one byte, which no endstream follows within the bytes read with its object, and keeps it (#241).
        const int Streams = 30;
        var (file, _) = NestedStreams(Streams, 100_000, Invariant($"{Streams + 3} 0 obj\n<< /Length 1 >>\nstream\nX{Data(3 * Window)}\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var reports = document.Diagnostics.Count;
        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().Data.Length.Should().Be(1);

        document.Diagnostics.Skip(reports).Should().ContainSingle().Which.Message.Should().Be(
            "The stream declared 1 byte, and no endstream follows it; the declared length is kept without a search, the document's searches for endstream having read as much of the file as they may.");
    }

    [Fact]
    public void A_stream_left_unsearched_that_takes_one_byte_up_to_the_next_object_says_so_in_the_singular()
    {
        // As above, stream 33 is left unsearched, its dictionary ending where the window its object is read in does: of
        // its data, its object's bytes hold none, and the one byte up to object 34 is taken (#241).
        const int Streams = 30;
        var head = Invariant($"{Streams + 3} 0 obj\n<< /Length 99 /Pad (");
        var tail = ") >>\nstream\n";
        var stream = head + new string('p', Window - head.Length - tail.Length) + tail + "X";
        var (file, _) = NestedStreams(Streams, 100_000, stream, Invariant($"{Streams + 4} 0 obj\n(next)\nendobj\n"));
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var reports = document.Diagnostics.Count;
        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().Data.Length.Should().Be(1);

        document.Diagnostics.Skip(reports).Should().ContainSingle().Which.Message.Should().Be(
            "The stream declared 99 bytes, and no endstream follows its data in the bytes read with its object; the 1 byte up to the next object is taken as its data without a search, the document's searches for endstream having read as much of the file as they may.");
    }

    [Fact]
    public void A_stream_left_unsearched_whose_declared_length_is_kept_reads_empty_once_the_lengths_taken_unread_have_kept_four_times_the_file()
    {
        // Thirty streams, each one's header in a string of the dictionary before, each declaring a byte less than its data
        // holds up to the one endstream 100 KB on: the searches exhaust what they may read, the others keep their declared
        // length without a search, and once those lengths have kept four times the file, the innermost, inside whose data
        // nothing is placed, reads empty, and says so (#280).
        const int Streams = 30;
        var file = HostileInputTests.NestedInStrings(Streams, 100_000, shortBy: 1);
        using var document = new PdfReader().Open(file);

        for (var number = 10; number < 10 + Streams; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var last = document.GetObject(new PdfObjectId(10 + Streams - 1)).AsStream().Required();
        var declared = last.Dictionary.GetInteger(PdfName.Length);
        last.Data.Length.Should().Be(0);
        document.Reader.IsEndObjMissing(10 + Streams - 1, out _).Should().BeFalse("where the object ends is unknown");
        document.Reader.TryGetStreamLengthFault(10 + Streams - 1, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Declared = declared,
            Taken = 0,
            EndStream = EndStreamState.ReadEmpty,
            DataStart = last.Data.Position,
        });
        document.Diagnostics.Should().ContainSingle(d => d.Position == last.Data.Position).Which.Message.Should().Be(
            Invariant($"The stream declared {declared} bytes, which no endstream follows, the document's searches for endstream having read as much of the file as they may; its data reads empty without a search, the streams that overlap having kept as much of the file as they may."));
    }

    [Fact]
    public void A_stream_left_unsearched_is_reported_once_however_often_it_is_parsed()
    {
        // The last stream is left unsearched, as above, and reads empty, the lengths taken unread having kept four times the
        // file; seventy objects read after it let the cache drop it, and parsed again, it reads the same and says nothing
        // more: its fault was reported the first time.
        const int Streams = 30;
        var after = Enumerable.Range(Streams + 3, 70).Select(number => Invariant($"{number} 0 obj\n({number})\nendobj\n")).ToArray();
        var (file, _) = NestedStreams(Streams, 10_000_000, after);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.Reader.TryGetStreamLengthFault(Streams + 2, out var last).Should().BeTrue();
        last.EndStream.Should().Be(EndStreamState.ReadEmpty);
        var length = document.GetObject(new PdfObjectId(Streams + 2)).AsStream().Required().RawLength;
        length.Should().Be(0);

        for (var number = Streams + 3; number < Streams + 73; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 2)).AsStream().Required().RawLength.Should().Be(length);
        document.Diagnostics.Should().ContainSingle(d => d.Position == last.DataStart);
    }

    [Fact]
    public void A_comment_in_the_gap_that_runs_past_the_window_is_read_on_and_its_check_kept_for_a_second_reading()
    {
        // The declared length ends 20 bytes short of the window's edge, and a comment after it runs past the edge and past the
        // first read after it: the reader reads on through it to the endstream, and keeps what it found for the stream's next
        // reading, after the cache let the stream go, which reads nothing past its window and the first read after its data.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        const string Before = "4 0 obj\n<< /Length 0000 >>\nstream\n";
        var length = PdfFileReader.InitialObjectWindow - 20 - Before.Length;
        file.Raw(Before.Replace("0000", Invariant($"{length:D4}"), StringComparison.Ordinal) + new string('a', length) +
            "\n% " + new string('c', 200) + "\nendstream\nendobj\n");
        rows[6] = file.Object(6, "(six)");

        for (var number = 10; number < 80; number++)
        {
            rows[number] = file.Object(number, Invariant($"({number})"));
        }

        file.Table(80, rows, "/Size 80 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(length);

        for (var number = 10; number < 80; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var before = source.BytesRead;
        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(length);
        (source.BytesRead - before).Should().BeLessThanOrEqualTo(PdfFileReader.InitialObjectWindow + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
    }

    [Fact]
    public void An_endstreamx_read_on_past_the_window_confirms_the_length_and_is_no_endobj()
    {
        // White space after the declared length runs past the window's edge and the first read after it, to "endstreamx":
        // read as the parser reads what follows a stream, the length is confirmed, and its object lacks its endobj.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        const string Before = "4 0 obj\n<< /Length 0000 >>\nstream\n";
        var length = PdfFileReader.InitialObjectWindow - 20 - Before.Length;
        file.Raw(Before.Replace("0000", Invariant($"{length:D4}"), StringComparison.Ordinal) + new string('a', length) +
            "\n" + new string(' ', 100) + "endstreamx\nendobj\n");
        rows[6] = file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(length);
        document.Reader.IsEndObjMissing(4, out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("endstream\nendobj", true)]
    public void White_space_after_a_length_past_the_window_is_read_on_to_the_end_of_the_file(string end, bool ended)
    {
        // A file with no index, whose last object is a stream of 9,000 bytes followed by white space past the first read after
        // it — to the end of the file, or to an endstream and an endobj that end it.
        const int Length = 9000;
        var text = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            Invariant($"4 0 obj\n<< /Length {Length} >>\nstream\n") + new string('a', Length) + new string(' ', 200) + end;
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(Length);

        if (ended)
        {
            document.Diagnostics.Should().NotContain(entry => entry.Code.StartsWith("stream.", StringComparison.Ordinal));
            document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        }
        else
        {
            document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which.Message.Should().Be(
                "The stream declared 9000 bytes, and no endstream follows them before the end of the file; the declared length is kept.");
        }
    }

    [Fact]
    public void A_stream_read_once_the_searches_read_as_much_as_they_may_is_not_read_on_past_its_window()
    {
        // Once streams whose data share a stretch have read as much of the file as the searches may, white space after a
        // declared length that runs past the window is not read on: a length the first read after the window cannot confirm
        // is kept without a search, and one whose endstream that read ends after leaves what follows the keyword unseen.
        const int Streams = 30;
        var unread = Gapped(Streams + 3, new string(' ', 200) + "endstream\nendobj\n", out var length);
        var unseen = Gapped(Streams + 4, new string(' ', 50) + "endstream     endobj\n", out _);
        var (file, _) = NestedStreams(Streams, 100_000, unread, unseen);
        using var document = new PdfReader().Open(file);

        for (var number = 3; number <= Streams + 2; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(Streams + 3)).AsStream().Required().RawLength.Should().Be(length);
        document.Reader.TryGetStreamLengthFault(Streams + 3, out var fault).Should().BeTrue();
        fault.EndStream.Should().Be(EndStreamState.NotSearched);
        document.GetObject(new PdfObjectId(Streams + 4)).AsStream().Required().RawLength.Should().Be(length);
        document.Reader.TryGetStreamLengthFault(Streams + 4, out _).Should().BeFalse();

        // An object whose declared length ends 20 bytes short of its window's edge, followed by what follows it.
        static string Gapped(int number, string after, out int length)
        {
            var head = Invariant($"{number} 0 obj\n<< /Length 0000 >>\nstream\n");
            length = PdfFileReader.InitialObjectWindow - 20 - head.Length;
            return head.Replace("0000", Invariant($"{length:D4}"), StringComparison.Ordinal) + new string('a', length) + after;
        }
    }

    [Fact]
    public void An_endstream_int_MaxValue_bytes_past_the_data_start_ends_the_data_and_what_follows_it_is_read_from_the_search_s_bytes()
    {
        // In a file of more than 2 GB, made as it is read, object 3 declares 7 bytes, and its endstream follows int.MaxValue
        // bytes of data, the most a length the reader holds reaches: the search for endstream finds it, the data ends there,
        // and what follows it, its object's endobj, is read from the bytes the search holds, the file not asked there (#296).
        const string Head = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n3 0 obj\n<< /Length 7 >>\nstream\n";
        using var source = new GeneratedFile(Head, int.MaxValue, "\nendstream\nendobj\n", HeadersIn(Head, 1, 2, 3));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Unbounded }).Open(source, ownsSource: false);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();

        stream.Data.Length.Should().Be(int.MaxValue);
        source.Reads.Should().NotContainKey(source.FillerEnd, "the search's last read holds what follows the endstream");
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(Invariant($"The stream declared 7 bytes but ended after {int.MaxValue}."));
    }

    [Fact]
    public void An_endstream_past_int_MaxValue_bytes_leaves_the_data_to_the_end_of_the_file_and_where_its_object_ends_unknown()
    {
        // In a file of more than 2 GB, made as it is read, object 3 has no /Length, and its endstream, then its endobj, follow
        // a byte more than int.MaxValue bytes of data: no length the reader holds reaches that endstream, which the search
        // reads as none found. The data runs to the end of the file, which is said, and the endobj the search read on its way
        // leaves where the object ends unknown, not missing (#296).
        const string Head = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n3 0 obj\n<< >>\nstream\n";
        using var source = new GeneratedFile(Head, int.MaxValue + 1L, "\nendstream\nendobj\n", HeadersIn(Head, 1, 2, 3));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Unbounded }).Open(source, ownsSource: false);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();

        stream.Data.Length.Should().Be(int.MaxValue);
        document.Reader.IsEndObjMissing(3, out _).Should().BeFalse("the search read an endobj past the data");
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            Invariant($"The stream has no /Length, and no endstream follows its data before the end of the file; the {int.MaxValue} bytes to the end of the file are taken as its data."));
    }

    [Fact]
    public void Numbers_that_take_a_search_ended_by_an_endobj_past_int_MaxValue_bytes_are_weighed_at_int_MaxValue_bytes_each()
    {
        // In a file of more than 2 GB, made as it is read, objects 10 to 19, which the rows place on one comment line, read one
        // body with no /Length and no endstream, whose object's endobj follows a byte more than int.MaxValue bytes of data,
        // object 4 placed after it. Object 10 searches the data, whose endobj ends it at the most a length holds, int.MaxValue
        // bytes, and says so; every other number takes that search's answer, a length taken unread of int.MaxValue bytes:
        // past four times the file read before the reader counts and four times kept whole, object 19's data reads empty,
        // which is said (#280).
        var head = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var rows = HeadersIn(head.ToString(), 1, 2);

        for (var number = 10; number < 20; number++)
        {
            rows[number] = head.Length;
            head.Append(CultureInfo.InvariantCulture, $"{number} 0 %");
        }

        head.Append("\nobj<< >>stream\n");
        const string Tail = "\nendobj\n4 0 obj\nnull\nendobj\n";
        using var source = new GeneratedFile(head.ToString(), int.MaxValue + 1L, Tail, rows, new() { [4] = Tail.IndexOf("4 0 obj", StringComparison.Ordinal) });
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Unbounded }).Open(source, ownsSource: false);
        var lengths = Enumerable.Range(10, 10).Select(number => document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.Length).ToList();

        lengths.Should().Equal([.. Enumerable.Repeat(int.MaxValue, 9), 0]);
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.StreamTruncated, PdfDiagnosticCodes.StreamLengthInvalid);
    }

    /// <summary>Gives where the header of each object of <paramref name="numbers"/> starts in <paramref name="head"/>, at a line's start.</summary>
    private static Dictionary<int, int> HeadersIn(string head, params int[] numbers) =>
        numbers.ToDictionary(number => number, number => head.IndexOf(Invariant($"\n{number} 0 obj"), StringComparison.Ordinal) + 1);

    /// <summary>
    /// A file larger than a test can hold, made as it is read: a head, the letter z for as many bytes as asked, a tail, and
    /// a table that places objects at offsets in the head and the tail, its trailer naming object 1 the catalog. It counts the
    /// reads that start at each offset.
    /// </summary>
    private sealed class GeneratedFile : PdfFileSource
    {
        private readonly long _length;
        private readonly (long At, byte[] Bytes)[] _pieces;

        /// <summary>
        /// Makes the file: <paramref name="head"/>, <paramref name="filler"/> bytes of the letter z, <paramref name="tail"/>,
        /// and the table, which places each object of <paramref name="headRows"/> at its offset in the head, and each of
        /// <paramref name="tailRows"/> at its offset in the tail.
        /// </summary>
        public GeneratedFile(string head, long filler, string tail, Dictionary<int, int> headRows, Dictionary<int, int>? tailRows = null)
        {
            var headBytes = Encoding.Latin1.GetBytes(head);
            var tailBytes = Encoding.Latin1.GetBytes(tail);
            FillerEnd = headBytes.Length + filler;
            var xref = FillerEnd + tailBytes.Length;
            var rows = headRows.ToDictionary(row => row.Key, row => (long)row.Value);

            foreach (var (number, at) in tailRows ?? [])
            {
                rows[number] = FillerEnd + at;
            }

            var size = rows.Keys.Max() + 1;
            var table = new StringBuilder(Invariant($"xref\n0 {size}\n"));

            for (var number = 0; number < size; number++)
            {
                table.Append(rows.TryGetValue(number, out var offset) ? Invariant($"{offset:D10} 00000 n \n") : "0000000000 65535 f \n");
            }

            table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            var tableBytes = Encoding.Latin1.GetBytes(table.ToString());
            _length = xref + tableBytes.Length;
            _pieces = [(0, headBytes), (FillerEnd, tailBytes), (xref, tableBytes)];
        }

        /// <summary>Gets where the filler ends and the tail starts.</summary>
        public long FillerEnd { get; }

        /// <summary>Gets how many reads started at each offset.</summary>
        public Dictionary<long, int> Reads { get; } = [];

        /// <inheritdoc/>
        public override long Length => _length;

        /// <inheritdoc/>
        public override int Read(long offset, Span<byte> buffer)
        {
            Reads[offset] = Reads.GetValueOrDefault(offset) + 1;
            var count = (int)Math.Clamp(_length - offset, 0, buffer.Length);
            var span = buffer[..count];
            span.Fill((byte)'z');

            foreach (var (at, bytes) in _pieces)
            {
                var from = Math.Max(at, offset);
                var to = Math.Min(at + bytes.Length, offset + count);

                if (from < to)
                {
                    bytes.AsSpan((int)(from - at), (int)(to - from)).CopyTo(span[(int)(from - offset)..]);
                }
            }

            return count;
        }
    }
}
