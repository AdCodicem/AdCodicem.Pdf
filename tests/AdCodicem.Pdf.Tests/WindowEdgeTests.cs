using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The reader parses through windows — 8 KB for an object, 64 KB for a cross-reference table — and grows a
/// window when what it holds runs past its edge. Wherever that edge falls, the result must be the object
/// the file contains, and the diagnostics must be the file's, never the window's.
/// </summary>
/// <remarks>
/// T21 and T23 in <c>docs/status.md</c>: a stream whose <c>endstream</c> lay just past the window was
/// reported truncated, and an object longer than the window earned a syntax error where the window cut it.
/// Both were read correctly on the second, larger attempt; what the first attempt had reported stayed.
/// </remarks>
public class WindowEdgeTests
{
    private const int ObjectNumber = 5;

    private static readonly int Window = PdfFileReader.InitialObjectWindow;

    /// <summary>Every construct the parser reads, as dictionary entries: each one gets cut somewhere.</summary>
    private const string Entries =
        "/Name /Value /Int 12345 /Neg -42 /Real -3.25 /Ref 7 0 R /Str (a\\(b\\) c\\\\ \\n) /Nest (x (y) z) " +
        "/Hex <48 65 6C6C6F> /True true /False false /Null null /Arr [1 (x) /y <00> [2 3] << /K 3 >> 4 0 R] " +
        "/Dict << /A 1 /B [false] /C << >> >>";

    /// <summary>The same constructs as array elements.</summary>
    private const string Elements =
        "/Value 12345 -42 -3.25 7 0 R (a\\(b\\) c\\\\ \\n) (x (y) z) <48 65 6C6C6F> true false null " +
        "[1 (x) /y <00> [2 3]] << /K 3 >> 4 0 R";

    /// <summary>
    /// Objects longer than the window, each written as what comes before a run of filler, the filler, and
    /// what comes after it. The filler's length slides what comes after it across the window's edge.
    /// </summary>
    public static TheoryData<string, string, char, string> Shapes => new()
    {
        { "a dictionary", "<< /Pad (", 'x', ") " + Entries + " >>" },
        { "an array", "[(", 'x', ") " + Elements + "]" },
        { "a stream with CR LF", "<< /Pad (", 'x', ") " + Entries + " /Length 11 >>\r\nstream\r\nHello world\r\nendstream" },
        { "a stream with LF", "<< /Pad (", 'x', ") /Length 11 >>\nstream\nHello world\nendstream" },
        { "a stream with no end-of-line before endstream", "<< /Pad (", 'x', ") /Length 11 >>\nstream\nHello worldendstream" },
        { "a stream whose only endstream a comment between a header's tokens holds", "<< /Pad (", 'x', ") /Length 9999 >>\nstream\nHello\nendobj\n12 % endstream\n0 obj" },
        { "a literal string", "(", 'x', " \\(escaped\\) (nested (twice)) \\\\ \\r\\n\\t \\101 end)" },
        { "a hexadecimal string", "<", '0', "48 65 6c 6C 6F 2>" },
        { "a name", "/", 'n', "#20name" },
        { "a reference", "  ", ' ', "7 0 R" },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void An_object_reads_the_same_wherever_the_window_edge_cuts_it(
        string shape, string before, char filler, string after)
    {
        var failures = new List<string>();
        var header = Header(ObjectNumber);

        // From the edge a few bytes before what follows the filler, to past "endobj".
        var fixedLength = header.Length + before.Length;

        for (var cut = -4; cut <= after.Length + "\nendobj\n".Length + 2; cut++)
        {
            var fillerLength = Window - fixedLength - cut;
            var body = before + new string(filler, fillerLength) + after;

            var failure = ReadAndCompare(body);
            if (failure is not null)
            {
                failures.Add($"cut {cut} bytes into what follows the filler: {failure}");
            }
        }

        failures.Should().BeEmpty($"{shape} must read the same wherever the window's edge falls in it");
    }

    [Fact]
    public void A_stream_reads_whole_wherever_the_window_edge_falls_near_its_end()
    {
        // The data itself is what slides: it ends anywhere from twenty bytes before the edge to past it,
        // so the end-of-line, the "endstream" keyword and "endobj" each meet the edge at every byte.
        var failures = new List<string>();

        foreach (var endOfLine in new[] { "\n", "\r\n", "\r", " ", string.Empty })
        {
            for (var shortOfEdge = -20; shortOfEdge <= 24; shortOfEdge++)
            {
                var body = StreamEndingAt(Window - shortOfEdge, endOfLine);
                var failure = ReadAndCompare(body);

                if (failure is not null)
                {
                    failures.Add($"data ending {shortOfEdge} bytes before the edge, {Describe(endOfLine)}: {failure}");
                }
            }
        }

        failures.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("    ")]
    public void A_stream_ending_just_before_the_window_edge_is_confirmed_without_a_larger_window(string endOfLine)
    {
        // T21's shape: the data ends 0 to 10 bytes short of the window's edge — the hospital-bed guidance's
        // objects 604 and 2053 end 2 bytes short and right on it, before a CR LF — and its "endstream" lies
        // across or past the edge. The reader asks the file for a few bytes after the data instead of
        // parsing the object again through a window eight times larger, which the file, padded past that
        // size, would otherwise serve.
        var failures = new List<string>();

        for (var shortOfEdge = 0; shortOfEdge <= 10; shortOfEdge++)
        {
            var bytes = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .WithObject(ObjectNumber, StreamEndingAt(Window - shortOfEdge, endOfLine))
                .WithObject(6, "(" + new string('p', 12 * Window) + ")")
                .BuildClassic(rootNumber: 1);

            using var source = new StrictCountingSource(bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);
            var beforeLoading = source.BytesRead;

            var stream = document.GetObject(new PdfObjectId(ObjectNumber)).AsStream().Required();
            var read = source.BytesRead - beforeLoading;
            var length = stream.GetRawBytes().Length;

            if (read > Window + PdfFileReader.ByteBeforeRow + PdfObjectParser.EndObjLookahead || length != Window - shortOfEdge - DataStart(Window - shortOfEdge) ||
                document.Diagnostics.Count > 0)
            {
                failures.Add($"{shortOfEdge} bytes short: read {read} bytes, data of {length}, {document.Diagnostics.Count} diagnostics");
            }
        }

        failures.Should().BeEmpty($"{Describe(endOfLine)} must not cost a larger window");
    }

    [Theory]
    [InlineData("\n", true)]
    [InlineData("\r\n", true)]
    [InlineData("\r", true)]
    [InlineData("\n", false)]
    [InlineData("\r\n", false)]
    public void A_stream_reads_the_same_when_a_guard_s_window_ends_on_its_keyword(string endOfLine, bool ended)
    {
        // MaxObjectLength ends the window right after "stream", or after its carriage return: the dictionary is whole, and
        // the end-of-line, as the data, counts toward no window. The data starts past it, as under a window one byte
        // larger — never on it, a byte early, nor at the declared length past the cut with no search (#174).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(
                4,
                $"<< /Pad ({new string('x', 60)}) /Length {(ended ? 40 : 5000)} >>\nstream{endOfLine}" + new string('a', 40) +
                (ended ? "\nendstream" : string.Empty)),
            [6] = file.Object(6, "(six)"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var bytes = file.Bytes;
        var header = PdfTemplate.OffsetOf(bytes, "4 0 obj");
        var keywordEnd = PdfTemplate.OffsetOf(bytes, "stream" + endOfLine) + "stream".Length;
        var window = (int)(keywordEnd - header) + (endOfLine == "\r\n" ? 1 : 0);

        using var whole = new PdfReader().Open(bytes);
        using var guarded = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = window } }).Open(
            bytes);

        var expected = whole.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray();
        guarded.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal(expected);
        expected.Should().Equal(Encoding.ASCII.GetBytes(new string('a', 40)));
        guarded.Diagnostics.Select(entry => entry.Message).Should().Equal(whole.Diagnostics.Select(entry => entry.Message));
    }

    [Theory]
    [InlineData("X\nhello\nendstream")]
    [InlineData("endstream")]
    public void A_keyword_longer_than_stream_reads_the_same_wherever_the_window_edge_cuts_it(string tail)
    {
        // "streamX" is no stream keyword: the dictionary before it stands alone, its object lacking its endobj. A window that
        // ends right after "stream" cannot say so, and the file is not asked where the data starts past a keyword a regular
        // byte may go on: a larger window says (#174).
        var failures = new List<string>();

        for (var shift = -2; shift <= 2; shift++)
        {
            var head = "4 0 obj\n<< /Length 5 /Pad () >>\nstream";
            var pad = Window + shift - head.Length;
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [4] = file.Object(4, $"<< /Length 5 /Pad ({new string('x', pad)}) >>\nstream" + tail),
                [6] = file.Object(6, "(six)"),
            };
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            using var document = new PdfReader().Open(file.Bytes);

            var value = document.GetObject(new PdfObjectId(4));

            if (value is not PdfDictionary || !document.Reader.IsEndObjMissing(4, out _))
            {
                failures.Add($"shift {shift}: {value.GetType().Name}, endobj missing {document.Reader.IsEndObjMissing(4, out _)}");
            }
        }

        failures.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_endobj_a_regular_byte_goes_on_is_missing_wherever_the_window_edge_cuts_it(bool stream)
    {
        // "endobjx" is no endobj: the object lacks it. One the window's edge reaches may be the start of a longer keyword,
        // and is not taken whole: a stream's, as the file read on after its endstream says, and any other value's, as a larger
        // window says (#174).
        var failures = new List<string>();

        for (var shift = -2; shift <= 2; shift++)
        {
            // The data's length that ends the keyword "4 0 obj\n" and the body leave at the edge, shifted.
            var body = Enumerable.Range(0, Window)
                .Select(data => stream
                    ? string.Create(CultureInfo.InvariantCulture, $"<< /Length {data} >>\nstream\n") + new string('a', data) + "\nendstream\nendobj"
                    : "(" + new string('a', data) + ")\nendobj")
                .First(text => "4 0 obj\n".Length + text.Length == Window + shift);

            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [4] = file.Object(4, body + "x"),
                [6] = file.Object(6, "(six)"),
            };
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            using var document = new PdfReader().Open(file.Bytes);

            document.GetObject(new PdfObjectId(4));

            if (!document.Reader.IsEndObjMissing(4, out _))
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"shift {shift}: endobj taken whole"));
            }
        }

        failures.Should().BeEmpty();
    }

    [Fact]
    public void An_endobj_the_window_s_edge_reaches_ends_the_object_where_a_source_cut_short_after_opening_gives_no_byte_more()
    {
        // Object 6's endobj ends right at the edge of the 8 KB window it is read through, and an "x" follows it: "endobjx" is
        // no endobj, and the object lacks it. Once the document is open, the file is cut short right where the endobj ends,
        // as another process truncates it: the source gives no byte past the edge, and the file says the token ends there,
        // as where the file ends. The object reads whole, and nothing is reported (#174).
        const string Head = "6 0 obj\n(";
        const string Tail = ")\nendobj";
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [6] = file.Position,
        };
        file.Raw(Head + new string('a', Window - Head.Length - Tail.Length) + Tail + "x\n");
        rows[7] = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var bytes = file.Bytes;

        using var whole = new PdfReader().Open(bytes);
        using var source = new CutShortSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.CutAt((int)rows[6] + Window);

        whole.GetObject(new PdfObjectId(6));
        whole.Reader.IsEndObjMissing(6, out _).Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>().Which.Length.Should().Be(Window - Head.Length - Tail.Length);
        document.Reader.IsEndObjMissing(6, out _).Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_file_answers_for_a_window_s_edge_outside_it_without_asking_its_source()
    {
        // The parser asks the file what follows a token, or a stream keyword, its window's edge reaches, which lies inside the
        // file (#174, #224). Asked of an offset outside it, before its start or at its end, the file answers without asking
        // a source that refuses any read outside its data: no byte there goes on a token, nor is an end-of-line there skipped
        // before a stream's data, which starts where the keyword ends.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(new StrictCountingSource(bytes), ownsSource: true);
        var provider = (IPdfStreamDataProvider)document.Reader;

        provider.TokenEndsAt(-1).Should().BeTrue();
        provider.TokenEndsAt(bytes.Length).Should().BeTrue();
        provider.DataStart(-1).Should().Be(-1);
        provider.DataStart(bytes.Length).Should().Be(bytes.Length);
    }

    [Fact]
    public void A_cross_reference_stream_reads_whole_when_its_guard_s_window_ends_on_its_keyword()
    {
        // MaxTrailerLength ends the window right after the stream's keyword: its dictionary is whole, and its rows are read
        // past it, as under a window one byte larger — not a byte early, misaligned, which rebuilt the index and judged the
        // catalog missing (#174).
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildWithXRefStream(rootNumber: 1);
        var dictionary = PdfTemplate.OffsetOf(bytes, "/Type /XRef");
        var header = Encoding.Latin1.GetString(bytes).LastIndexOf(" 0 obj", (int)dictionary, StringComparison.Ordinal) - 1;
        var keywordEnd = Encoding.Latin1.GetString(bytes).IndexOf("stream", (int)dictionary, StringComparison.Ordinal) + "stream".Length;

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxTrailerLength = keywordEnd - header } }).Open(
            bytes);

        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        new PdfValidator().Validate(document).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void A_keyword_longer_than_stream_where_MaxObjectLength_ends_the_window_leaves_the_object_its_dictionary(int shift)
    {
        // "streamX" is no stream keyword. MaxObjectLength ends object 4's window a byte short of its "stream", right after
        // it or a byte past it: the object reads as its dictionary, cut by the guard, alike at each. Right after it, the file
        // is asked whether a regular byte follows, as it is of an endobj or an R (#294): taken whole, the keyword would make
        // the object a stream whose data, "X\nhel", the guard cut, and which decoding would lay on the file.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, "<< /Length 5 /Filter /FlateDecode >>\nstreamX\nhello\nendstream"),
            [6] = file.Object(6, "(six)"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var bytes = file.Bytes;
        var keywordEnd = PdfTemplate.OffsetOf(bytes, "streamX") + "stream".Length;

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = (int)(keywordEnd - rows[4]) + shift } }).Open(
            bytes);

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>();
        document.Reader.IsCutAtLimit(4).Should().BeTrue();
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.LimitObject);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void A_keyword_longer_than_stream_where_MaxTrailerLength_ends_the_window_leaves_the_cross_reference_stream_its_dictionary(int shift)
    {
        // The cross-reference stream's keyword is "streamX", no stream keyword: read whole, its dictionary is followed by no
        // stream data, the section malformed, and the catalog found by the rebuild. MaxTrailerLength ends the window a byte
        // short of its "stream", right after it or a byte past it: the section reads as read whole. Right after it, the file
        // says a regular byte follows (#294): taken whole, the keyword would have the section read, and the validator judge
        // the catalog missing.
        var built = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildWithXRefStream(rootNumber: 1);
        var dictionary = (int)PdfTemplate.OffsetOf(built, "/Type /XRef");
        var keywordEnd = Encoding.Latin1.GetString(built).IndexOf("stream", dictionary, StringComparison.Ordinal) + "stream".Length;
        var header = Encoding.Latin1.GetString(built).LastIndexOf(" 0 obj", dictionary, StringComparison.Ordinal) - 1;
        byte[] bytes = [.. built[..keywordEnd], (byte)'X', .. built[keywordEnd..]];

        using var whole = new PdfReader().Open(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxTrailerLength = keywordEnd - header + shift } }).Open(
            bytes);

        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;
        section.State.Should().Be(IO.XRef.XRefSectionState.Malformed);
        section.Fault.Should().Be("its dictionary is not followed by stream data").And.Be(whole.Reader.Structure.Sections.Single().Fault);
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.TrailerRootRecovered);
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.FileRootInvalid).Should().BeFalse();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1024 * 1024)]
    public void A_keyword_longer_than_stream_after_a_trailer_where_MaxTrailerLength_ends_the_window_leaves_the_trailer_whole(int shift)
    {
        // A classic table's trailer, longer than the table's window, is followed by "streamX", no stream keyword. The trailer
        // is read through a window of its own, which MaxTrailerLength ends a byte short of that "stream", right after it, a
        // byte past it, or far past: the trailer reads whole alike, and nothing is reported. Right after it, the file says a
        // regular byte follows (#294): taken whole, the keyword would make the trailer a stream, no dictionary, the guard
        // reported, and the validator judge the trailer malformed.
        var file = new HandWrittenFile();
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var table = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 3\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R /Pad ({new string('x', PdfFileReader.XRefWindow)}) >>\nstreamX\nstartxref\n{table}\n%%EOF\n"));
        var bytes = file.Bytes;
        var keywordEnd = PdfTemplate.OffsetOf(bytes, "streamX") + "stream".Length;
        var trailerEnd = PdfTemplate.OffsetOf(bytes, "trailer\n") + "trailer".Length;
        var bound = shift > 1 ? shift : (int)(keywordEnd - trailerEnd) + shift;

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxTrailerLength = bound } }).Open(bytes);

        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.FileTrailerMalformed).Should().BeFalse();
    }

    [Fact]
    public void An_anomaly_inside_an_object_longer_than_the_window_is_reported_once()
    {
        // Before the fix, every attempt reported what it saw: the key that is not a name came out twice,
        // once from the window that was too small and once from the one that was large enough.
        var body = "<< 12 /A 1 /Pad (" + new string('x', 2 * Window) + ") >>";

        using var document = new PdfReader().Open(Document(body));
        var value = document.GetObject(new PdfObjectId(ObjectNumber)).AsDictionary().Required();

        value[PdfName.Get("Pad")].Should().BeOfType<PdfString>().Which.Length.Should().Be(2 * Window);
        document.Diagnostics.Should().ContainSingle()
            .Which.Code.Should().Be(PdfDiagnosticCodes.SyntaxUnexpectedToken);
    }

    [Fact]
    public void An_object_the_file_really_cuts_short_is_still_reported_once()
    {
        // The window was never the problem here: the file ends inside the object. The last attempt, the
        // one that reaches the end of the file, reports it, where the dictionary the file ends inside opens; the
        // attempts before it do not.
        var marker = "/Cut 1 >>";
        var complete = Document("<< /Pad (" + new string('x', 3 * Window) + ") " + marker);
        var end = Encoding.Latin1.GetString(complete).IndexOf(marker, StringComparison.Ordinal) + "/Cut ".Length;

        using var document = new PdfReader().Open(complete.AsMemory(0, end));
        var value = document.GetObject(new PdfObjectId(ObjectNumber)).AsDictionary().Required();

        value[PdfName.Get("Pad")].Should().BeOfType<PdfString>().Which.Length.Should().Be(3 * Window);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCodes.SyntaxTruncatedObject)
            .Should().ContainSingle()
            .Which.Position.Should().Be(Encoding.Latin1.GetString(complete).IndexOf("<< /Pad", StringComparison.Ordinal));
        document.Diagnostics.Where(d => d.Code.StartsWith("syntax.", StringComparison.Ordinal) ||
                                        d.Code.StartsWith("stream.", StringComparison.Ordinal))
            .Should().ContainSingle();
    }

    [Fact]
    public void What_a_nested_load_reports_survives_the_attempt_that_is_dropped()
    {
        // The stream's /Length is an indirect object the index misplaces by three bytes, so resolving it
        // is a repair. It is resolved during the first attempt — which is then dropped, because the window
        // ends between the CR and the LF after "stream" and cannot say where the data starts. The repair
        // happened, and must stay reported, once; the second attempt finds the length already resolved.
        const string Data = "Hello world";
        var prefix = "<< /Length 6 0 R /Pad (";
        var suffix = ") >>\r\nstream";
        var fillerLength = Window - Header(ObjectNumber).Length - prefix.Length - suffix.Length - 1;
        var body = prefix + new string('x', fillerLength) + suffix + "\r\n" + Data + "\r\nendstream";

        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(ObjectNumber, body)
            .WithObject(6, Data.Length.ToString(CultureInfo.InvariantCulture))
            .BuildClassic(rootNumber: 1, offsetError: 3);

        using var document = new PdfReader().Open(bytes);
        var stream = document.GetObject(new PdfObjectId(ObjectNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be(Data);
        document.Diagnostics.Where(d => d.Message.StartsWith("Object 6 ", StringComparison.Ordinal))
            .Should().ContainSingle()
            .Which.Code.Should().Be(PdfDiagnosticCodes.XRefOffsetAdjusted);
        document.Diagnostics.Should().OnlyContain(d => d.Code == PdfDiagnosticCodes.XRefOffsetAdjusted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_classic_table_reads_whole_wherever_its_window_edge_falls_near_its_trailer(bool anomalous)
    {
        // The table's window is 64 KB. Its edge is slid over the end of the first subsection, the header
        // of the second, its rows, the "trailer" keyword and the dictionary, one byte at a time: a trailer
        // cut there lost its /Root, and a cut keyword or subsection header made the table unreadable. An
        // anomalous trailer — a key that is not a name — is reported exactly once, wherever the edge falls.
        var failures = new List<string>();
        var edges = new HashSet<int>();
        var expected = anomalous ? PdfDiagnosticCodes.SyntaxUnexpectedToken : string.Empty;

        for (var shift = 0; shift <= 220; shift++)
        {
            var file = LongTable(shift, anomalous);
            var cut = PdfFileReader.XRefWindow - (file.RegionStart - file.XRefOffset);

            if (cut < 0 || cut > file.RegionEnd - file.RegionStart)
            {
                continue;
            }

            edges.Add(cut);
            using var document = new PdfReader().Open(file.Bytes);

            if (document.WasRepaired || string.Join(";", document.Diagnostics.Select(d => d.Code)) != expected ||
                document.Trailer.GetInteger(PdfName.Size) != file.Size ||
                document.Catalog?.IsOfType(PdfName.Catalog) != true)
            {
                failures.Add($"edge {cut} bytes into the region: repaired {document.WasRepaired}, " +
                             $"{document.Diagnostics.Count} diagnostics, /Size {document.Trailer.GetInteger(PdfName.Size)}");
            }
        }

        // A sweep that never reached the region would pass on anything.
        edges.Should().HaveCount(LongTable(0, anomalous).RegionEnd - LongTable(0, anomalous).RegionStart + 1);
        failures.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-7)]
    [InlineData(5)]
    public void A_cross_reference_stream_whose_length_is_wrong_is_read_whole_and_reported(int error)
    {
        // 2,000 rows of 7 bytes: data past the 8 KB object window, inside the 64 KB a cross-reference stream
        // is read through, so its /Length is checked against the data — a first version of this change,
        // parsing it from 8 KB, took the length on trust and dropped the rows it did not cover. The
        // catalog is in the last row.
        const int Size = 2000;
        var text = new StringBuilder("%PDF-1.7\n");
        var pages = text.Length;
        text.Append("1 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var catalog = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"{Size - 1} 0 obj\n<< /Type /Catalog /Pages 1 0 R >>\nendobj\n");
        var xref = text.Length;

        var rows = new List<byte>(Size * 7);
        for (var number = 0; number < Size; number++)
        {
            rows.AddRange(number switch
            {
                1 => XRefRow(pages),
                Size - 1 => XRefRow(catalog),
                _ => [0, 0, 0, 0, 0, 0, 0],
            });
        }

        text.Append(CultureInfo.InvariantCulture, $"{Size} 0 obj\n<< /Type /XRef /Size {Size} /W [1 4 2] /Root {Size - 1} 0 R ")
            .Append(CultureInfo.InvariantCulture, $"/Length {rows.Count + error} >>\nstream\n")
            .Append(Encoding.Latin1.GetString(rows.ToArray()))
            .Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.ToString()));

        document.WasRepaired.Should().BeFalse();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamLengthInvalid);
    }

    [Fact]
    public void A_cross_reference_stream_after_more_white_space_than_the_object_window_is_read_from_the_index()
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var xref = text.Length;
        text.Append(' ', Window + 800);

        byte[] rows = [0, 0, 0, 0, 0, 0xFF, 0xFF, .. XRefRow(catalog), .. XRefRow(pages), .. XRefRow(xref)];
        text.Append(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /XRef /Size 4 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n")
            .Append(Encoding.Latin1.GetString(rows))
            .Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.ToString()));

        document.WasRepaired.Should().BeFalse();
        document.Trailer.GetInteger(PdfName.Size).Should().Be(4);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_object_that_lost_its_end_ends_at_the_next_header_wherever_the_window_edge_cuts_it()
    {
        // The header that ends an array which lost its ] and its endobj meets the edge at every byte, and a byte or two
        // before and after: the edge never makes the header an integer and a stray keyword, nor hides it (#230).
        var failures = new List<string>();
        const string Before = "[(";
        const string After = ") 1 2 3\n6 0 obj\n(six)";
        var header = Header(ObjectNumber);

        for (var shortOfEdge = -2; shortOfEdge <= 10; shortOfEdge++)
        {
            var filler = Window - header.Length - Before.Length - ") 1 2 3\n".Length - shortOfEdge;
            using var document = new PdfReader().Open(Document(Before + new string('x', filler) + After));

            var read = document.GetObject(new PdfObjectId(ObjectNumber));
            var reports = string.Join(" | ", document.Diagnostics.Select(entry => entry.Message));

            if (read is not PdfArray { Count: 4 } ||
                reports != "An object header ended the object inside an array, which was never closed." ||
                !document.Reader.IsEndObjMissing(ObjectNumber, out _))
            {
                failures.Add($"the header {shortOfEdge} bytes before the edge: {read}, {reports}");
            }
        }

        failures.Should().BeEmpty();
    }

    [Theory(Timeout = 60_000)]
    [InlineData(100, 0, 0, false, false)]
    [InlineData(100, -2, 0, true, false)]
    [InlineData(100, 2, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 8, 0, 0, false, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 7, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 4, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 3, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 2, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 1, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow, 0, 0, true, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 6, 0, 0, true, false, "6 0 xy")]
    [InlineData(100, 0, 0, true, false, "6 % c")]
    [InlineData(100, 0, 10_000, false, false)]
    [InlineData(PdfFileReader.InitialObjectWindow - 7, 0, 10_000, false, true)]
    [InlineData(100, 0, PdfFileReader.InitialObjectWindow, false, true)]
    public async Task A_dictionary_whose_stream_keyword_lies_past_the_window_is_read_whole_unless_the_window_holds_a_header_placed_past_it(
        int headerAt, int rowShift, int guard, bool stream, bool cut, string header = "6 0 obj << >>")
    {
        // Object 5's dictionary, then more comment lines than the window holds, then its stream keyword; the table places
        // object 6 at a header a comment line holds headerAt bytes into object 5, or rowShift bytes from it. Where the window
        // holds that header's tokens and the byte after them, short of the largest window MaxObjectLength allows, object 5 is
        // kept as read, a dictionary, and reaches no guard; a row that is no header's start, or a header the window's edge
        // cuts, leaves the window to grow and read the stream — and so does a row whose third token, which the edge ends, can
        // be no obj, or whose second token lies past the edge, beyond the comments after its integer; and the largest window
        // reaches the guard, which is reported, whatever header it holds (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        const string Head = "5 0 obj\n<< /Length 3 >>\n";
        file.Raw(Head + "%" + new string('c', headerAt - Head.Length - 4) + "\n% ");
        rows[6] = file.Position + rowShift;
        file.Raw(header + "\n%" + new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var limits = PdfReaderLimits.Default;
        using var document = new PdfReader(new PdfReaderOptions { Limits = guard > 0 ? limits with { MaxObjectLength = guard } : limits }).Open(
            file.Bytes);

        // A row's lexing may meet a comment that runs on to the window's edge: it must end there, within a time.
        var read = await Task.Run(() => document.GetObject(new PdfObjectId(ObjectNumber)), TestContext.Current.CancellationToken);

        (read is PdfStream).Should().Be(stream);
        (read is PdfStream { Dictionary: var dictionary } ? dictionary : read.AsDictionary().Required())
            .GetInteger(PdfName.Length).Should().Be(3);
        document.Reader.IsCutAtLimit(ObjectNumber).Should().Be(cut);
        document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(cut ? [PdfDiagnosticCodes.LimitObject] : []);
    }

    [Fact]
    public void A_header_at_an_objects_own_row_past_its_value_does_not_keep_it_from_being_read_on()
    {
        // Object 5's row places it at the header of object 9 a comment past its dictionary holds; the search near the row
        // finds its header. That row is its own, and keeps no window from growing: the stream keyword past the comment lines
        // makes object 5 a stream (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Raw("5 0 obj\n<< /Length 3 >>\n% ");
        rows[ObjectNumber] = file.Position;
        file.Raw("9 0 obj << >>\n%" + new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n");
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).Should().BeOfType<PdfStream>();
    }

    [Theory]
    [InlineData("(", PdfFileReader.MaxPlacedHeadersInValue, 0, 0, "whole")]
    [InlineData("(", PdfFileReader.MaxPlacedHeadersInValue + 1, 0, 0, "cut")]
    [InlineData("(", PdfFileReader.MaxPlacedHeadersInValue + 1, -1, 0, "cut")]
    [InlineData("(", PdfFileReader.MaxPlacedHeadersInValue + 1, 0, 8 * 1024, "guard")]
    [InlineData("(", PdfFileReader.MaxPlacedHeadersInValue + 1, 0, 13_005, "guard")]
    [InlineData("[", PdfFileReader.MaxPlacedHeadersInValue + 1, 0, 0, "cut")]
    [InlineData("<< /Length 3 >>", PdfFileReader.MaxPlacedHeadersInValue, -1, 0, "whole")]
    [InlineData("<< /Length 3 >>", PdfFileReader.MaxPlacedHeadersInValue + 1, -1, 0, "kept")]
    public void A_value_left_open_past_more_headers_a_table_places_than_the_bound_ends_at_the_first(
        string opening, int lines, int rowShift, int guard, string outcome)
    {
        // Object 5 opens a string, an array or a dictionary, then holds lines of 200 bytes, each "% N 0 obj" and filler,
        // whose headers the table places, or places a byte early, then closes what it opened, and ends with a stream keyword
        // after a dictionary. Past MaxPlacedHeadersInValue rows inside it, an open value's data ends at the first, which is
        // reported, and a whole one is kept as read, its stream keyword unseen; up to the bound, the window grows and reads
        // it whole; and the largest window MaxObjectLength allows reaches the guard first, which is reported, the bound not
        // asked there even where that window holds the row past it (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        file.Raw("5 0 obj\n" + opening);

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position + rowShift;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 200 - header.Length));
        }

        var dictionary = opening.StartsWith('<');
        file.Raw((opening switch { "(" => ")", "[" => "]", _ => "\nstream\nabc\nendstream" }) + "\nendobj\n");
        file.Table(100 + lines, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {100 + lines} /Root 1 0 R"));
        var limits = PdfReaderLimits.Default;
        using var document = new PdfReader(new PdfReaderOptions { Limits = guard > 0 ? limits with { MaxObjectLength = guard } : limits }).Open(
            file.Bytes);

        var read = document.GetObject(new PdfObjectId(ObjectNumber));
        var reports = document.Diagnostics.Select(entry => entry.Code + ": " + entry.Message).ToList();

        switch (outcome)
        {
            case "whole":
                (dictionary ? read is PdfStream : read is PdfString { Length: > 200 * PdfFileReader.MaxPlacedHeadersInValue }).Should().BeTrue();
                reports.Should().BeEmpty();
                break;

            case "cut":
                (opening == "(" ? read.AsText() : read.AsArray()?.Count.ToString(CultureInfo.InvariantCulture)).Should().Be(
                    opening == "(" ? (rowShift < 0 ? "\n%" : "\n% ") : "0");
                reports.Should().Equal(string.Create(
                    CultureInfo.InvariantCulture,
                    $"syntax.truncated-object: The place the index gives another object, the first of more than {PdfFileReader.MaxPlacedHeadersInValue} inside this one, came inside {(opening == "[" ? "an array, which was never closed" : $"a literal string, which takes the {(rowShift < 0 ? 3 : 4)} bytes from where it opens to that end")}."));
                document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().BeTrue();
                break;

            case "kept":
                read.Should().BeOfType<PdfDictionary>();
                reports.Should().BeEmpty();
                document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().BeFalse();
                break;

            default:
                document.Reader.IsCutAtLimit(ObjectNumber).Should().BeTrue();
                reports.Should().ContainSingle().Which.Should().StartWith(PdfDiagnosticCodes.LimitObject);
                break;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_value_that_stale_rows_of_the_chain_end_reads_the_same_before_and_after_a_rebuild(bool rebuildFirst)
    {
        // Object 200's string grew by 20,000 bytes, and the table still gives the objects written after it their places
        // before: their rows, a hundred and one, fall inside the string, which they end at the first (#387). Object 3's row is
        // as stale, and no header lies near it, so that loading it rebuilds the index, which places every header anew. The
        // chain's rows still count after the rebuild, so that the string reads the same whichever is read first (#449).
        const int Growth = 20_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        var string200 = file.Object(200, "(" + new string('a', Growth + 100) + ")");
        rows[200] = string200;
        rows[3] = file.Object(3, "(three)") - Growth;

        for (var number = 10; number < 110; number++)
        {
            rows[number] = file.Object(number, "(moved)") - Growth;
        }

        file.Table(201, rows, "/Size 201 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        if (rebuildFirst)
        {
            document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");
        }

        var read = document.GetObject(new PdfObjectId(200)).Should().BeOfType<PdfString>().Which;

        if (!rebuildFirst)
        {
            document.WasRepaired.Should().BeFalse();
            document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");
        }

        document.WasRepaired.Should().BeTrue();
        read.Length.Should().Be((int)(rows[3] - string200 - "200 0 obj\n(".Length));
        document.Diagnostics.Any(entry => entry.Code == PdfDiagnosticCodes.SyntaxTruncatedObject).Should().BeTrue();
    }

    [Theory]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue, true)]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue + 1, false)]
    public void A_value_open_past_its_first_window_with_the_bound_s_rows_inside_it_is_read_whole(int lines, bool whole)
    {
        // Object 5's string holds lines of 100 bytes, each with a header the table places, all within the window a load starts
        // with, then 4 KB of filler past it before it closes. As many rows as the bound are read past, the window growing; one
        // more ends the string at the first (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        file.Raw("5 0 obj\n(");

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 100 - header.Length));
        }

        file.Raw(new string('x', 4096) + ")\nendobj\n");
        file.Table(100 + lines, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {100 + lines} /Root 1 0 R"));
        using var document = new PdfReader().Open(file.Bytes);

        var read = document.GetObject(new PdfObjectId(ObjectNumber)).Should().BeOfType<PdfString>().Subject;

        (read.Length > 4096).Should().Be(whole);
    }

    [Theory]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue, false)]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue + 6, true)]
    public void Settling_reads_a_header_rows_part_as_a_load_reads_it(int lines, bool rebuilds)
    {
        // Object 5's header, "5 0", lines of comment each holding a header the table places, then obj. Past the bound, a load
        // refuses the header and rebuilds the index: settling, which the validator runs first, rebuilds it too, rather than
        // vouch for a header the load then refuses; up to the bound, neither rebuilds (#450).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        file.Raw("5 0");

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 150 - header.Length));
        }

        file.Raw("\nobj (five)\nendobj\n");
        file.Table(100 + lines, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {100 + lines} /Root 1 0 R"));
        using var settled = new PdfReader().Open(file.Bytes);
        using var loaded = new PdfReader().Open(file.Bytes);

        settled.Reader.SettleIndex();
        settled.WasRepaired.Should().Be(rebuilds);
        settled.GetObject(new PdfObjectId(ObjectNumber));
        loaded.GetObject(new PdfObjectId(ObjectNumber));

        settled.WasRepaired.Should().Be(rebuilds);
        loaded.WasRepaired.Should().Be(rebuilds);
    }

    [Theory]
    [InlineData("rows past the header", true)]
    [InlineData("the row past the bound at obj's last byte", true)]
    [InlineData("the row past the bound a byte before", false)]
    [InlineData("obj ending the first window", true)]
    [InlineData("obj ending the largest window", false)]
    public void Settling_refuses_a_header_rows_part_where_a_load_refuses_it(string shape, bool placed)
    {
        // Object 5's header, "5 0", comment lines each holding a row the table places, then obj past the first window a load
        // reads. A load refuses it where more than MaxPlacedHeadersInValue rows follow the place and the window that ends a
        // byte past the row past the bound — the first window, or one grown to it — cuts it: not where the rows past the
        // bound lie past obj, nor where that window ends at obj's last byte or later, nor where the first window ends there;
        // and where the largest window ends at obj's last byte, the rows part it short of that window. Settling, and the
        // validator's probe, place the header as the load does (#450).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        var place = file.Position;
        var (lines, length) = shape switch
        {
            "rows past the header" => (40, 220),
            "obj ending the first window" => (PdfFileReader.MaxPlacedHeadersInValue + 1, 120),
            "obj ending the largest window" => (PdfFileReader.MaxPlacedHeadersInValue + 6, 150),
            _ => (PdfFileReader.MaxPlacedHeadersInValue, 150),
        };
        file.Raw("5 0");

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', length - header.Length));
        }

        if (shape == "obj ending the first window")
        {
            // A comment line that brings obj's last byte to the first window's.
            var room = (int)(place + PdfFileReader.InitialObjectWindow - file.Position) - "\nobj".Length;
            file.Raw("\n%" + new string('p', room - 2));
        }

        file.Raw("\nobj");
        var objEnd = file.Position;

        switch (shape)
        {
            case "rows past the header":
                file.Raw(" (");

                for (var k = 0; k < 40; k++)
                {
                    file.Raw("\n");
                    rows[200 + k] = file.Position;
                    file.Raw(string.Create(CultureInfo.InvariantCulture, $"{200 + k} 0 obj filler"));
                }

                file.Raw(")\nendobj\n");
                break;
            default:
                if (shape.StartsWith("the row past the bound", StringComparison.Ordinal))
                {
                    rows[99] = objEnd - (shape.EndsWith("last byte", StringComparison.Ordinal) ? 1 : 2);
                }

                file.Raw(" (five)\nendobj\n");
                break;
        }

        file.Table(300, rows, "/Size 300 /Root 1 0 R");
        var guard = shape == "obj ending the largest window" ? (int)(objEnd - place) : PdfReaderLimits.Default.MaxObjectLength;
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = guard } }).Open(
            file.Bytes);
        document.Reader.ChainIndex!.TryGet(ObjectNumber, out var entry).Should().BeTrue();

        document.Reader.PlaceHeader(ObjectNumber, entry, new HeaderReading(document.Reader.HeaderReadingAllowance)).Place.Should().Be(
            placed ? HeaderPlace.AtOffset : HeaderPlace.NotFound);
    }

    [Fact]
    public void A_header_whose_row_past_the_bound_lies_at_the_first_window_s_end_is_read_in_the_window_a_byte_larger()
    {
        // Object 5's header, "5 0", 64 comment lines each holding a row the table places, then obj, whose last byte lies one
        // past the window a load starts with, white space after it; a 65th row, of an object no one reads, places it at that
        // window's end, on obj's last byte. The first window cuts the header; the window that holds the byte at the row past
        // the bound is one byte larger, and holds obj whole: the header is read there, not refused, by a load and by settling
        // after it, which answers from what the load learned as the load would (#387, #452).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        var place = file.Position;
        file.Raw("5 0");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 120 - header.Length));
        }

        // A comment line that brings obj's last byte to one past the first window's.
        var room = (int)(place + Window + 1 - file.Position) - "\nobj".Length;
        file.Raw("\n%" + new string('p', room - 2) + "\nobj");
        rows[99] = file.Position - 1;
        file.Raw(" (five)\nendobj\n");
        file.Table(200, rows, "/Size 200 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).AsText().Should().Be("five");
        document.WasRepaired.Should().BeFalse();
        document.Reader.ChainIndex!.TryGet(ObjectNumber, out var entry).Should().BeTrue();
        document.Reader.PlaceHeader(ObjectNumber, entry, new HeaderReading(document.Reader.HeaderReadingAllowance)).Place
            .Should().Be(HeaderPlace.AtOffset);
    }

    [Fact]
    public void Settling_answers_from_what_a_load_learned_where_rows_part_a_header_short_of_the_guard()
    {
        // Object 5's row places a header, "5 0", whose obj 90 comment lines holding rows the table places push past
        // MaxObjectLength; object 5 is written whole a little before it. A load refuses the header at the row where the rows
        // part it short of the guard, reports nothing, and finds the object near the row. What it learned answers settling
        // there: no header at the row, and no guard reached (#450).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Object(ObjectNumber, "(near)");
        rows[ObjectNumber] = file.Position;
        file.Raw("5 0");

        for (var k = 0; k < 90; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 150 - header.Length));
        }

        file.Raw("\nobj (five)\nendobj\n");
        file.Table(190, rows, "/Size 190 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 12_000 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).AsText().Should().Be("near");
        document.Reader.ChainIndex!.TryGet(ObjectNumber, out var entry).Should().BeTrue();
        var placement = document.Reader.PlaceHeader(ObjectNumber, entry, new HeaderReading(document.Reader.HeaderReadingAllowance));

        placement.Place.Should().Be(HeaderPlace.Nearby);
        placement.GuardAtOffset.Should().BeFalse();
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void Settling_answers_a_header_a_load_cut_before_as_the_load_answers_it()
    {
        // Objects 3 and 4 share a place whose header runs past MaxObjectLength behind comment lines; a load of 3 reaches the
        // guard there, and what it learned answers the next reading of the place: settling, then a load of 4, reach the guard
        // as the first load did, rebuild nothing, and report nothing more (#450).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[3] = rows[4] = file.Position;

        for (var k = 0; k < 40; k++)
        {
            file.Raw("% " + new string('c', 100) + "\n");
        }

        file.Raw("3 0 obj (three)\nendobj\n");
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(3));
        var reported = document.Diagnostics.Select(entry => entry.Code).ToList();
        document.Reader.SettleIndex();

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(reported);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void A_header_number_a_cross_reference_read_held_whole_up_to_the_object_guard_s_edge_names_no_other_object_there()
    {
        // The chain's cross-reference stream, object 9, is written "9 0", 70 KB of comment, then obj, its number written with
        // leading zeros that end it exactly at MaxObjectLength from its place, where the stream's own rows place object 4 too.
        // Its 64 KB window cuts the header, and MaxTrailerLength, larger than MaxObjectLength, lets the next read it whole.
        // What that read learned, the number whole within a window larger than a load's, does not say a load's window holds
        // it whole: the largest window the object guard allows ends right past its last digit, which may go on past it, and
        // settling object 4 there reaches that guard rather than finding a header of another object (#453).
        const int Guard = 4096;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var place = file.Position;
        rows[4] = (1, place, 0);
        var header = new string('0', Guard - 1) + "9 0\n%" + new string('z', 70_000) + "\nobj";
        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R", header: header);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = Guard, MaxTrailerLength = 1024 * 1024 } }).Open(
            file.Bytes);
        document.Reader.ChainIndex!.TryGet(4, out var entry).Should().BeTrue();

        var placement = document.Reader.PlaceHeader(4, entry, new HeaderReading(document.Reader.HeaderReadingAllowance));

        placement.GuardAtOffset.Should().BeTrue();
    }

    [Fact]
    public void A_cross_reference_stream_whose_header_a_window_cut_reads_again_as_the_section_a_prev_near_it_names()
    {
        // A hybrid file's update stream, stream 13, its number written after 70,000 signs: the table's /XRefStm reads it from
        // its first sign, its 64 KB window cutting the header, the next, which MaxTrailerLength allows, holding it whole. The
        // table's /Prev names a place 511 bytes past the stream's digits, where no section reads, and the search near it
        // comes to those digits and reads the stream again from where the /XRefStm's reading started. What the first reading
        // learned of the header there — its number, 13, whole — rules out no object a reading that asks for any object may
        // find: the stream is taken, and the chain goes on through it to the oldest table (#453).
        const int Signs = 70_000;
        var (file, oldest, stream, newest) = HybridFiles.NamingTheUpdatesStreamAtOrInsideItsNumber(
            0, "the oldest table", catalogInStream: true, new string('+', Signs) + "13 0 obj", prevFrom: Signs + 511);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 } }).Open(
            file);

        document.Reader.Structure.Sections.Select(section => (section.NamedBy, section.State, section.Kind, section.Offset)).Should().Equal(
            ("startxref", XRefSectionState.Read, XRefSectionKind.Table, newest),
            ("/XRefStm", XRefSectionState.NamedAgain, XRefSectionKind.Unknown, stream),
            ("/Prev", XRefSectionState.Relocated, XRefSectionKind.Stream, stream),
            ("/Prev", XRefSectionState.Read, XRefSectionKind.Table, oldest));
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    public void A_guard_reached_on_a_header_several_rows_place_is_reported_alike_whichever_is_read_first(int first, int second)
    {
        // Objects 3 to 8 share a place whose header runs past MaxObjectLength behind comment lines: the guard is reported once
        // for the place, and names none of them, whichever is read first (#451).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var place = file.Position;

        for (var number = 3; number <= 8; number++)
        {
            rows[number] = place;
        }

        for (var k = 0; k < 40; k++)
        {
            file.Raw("% " + new string('c', 100) + "\n");
        }

        file.Raw("3 0 obj (three)\nendobj\n");
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(first));
        document.GetObject(new PdfObjectId(second));

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.LimitObject).Which.Message.Should().Be(
            "The header of the object at this place runs past 1 KB; no object was read there. Raise PdfReaderLimits.MaxObjectLength to read past it.");
    }

    [Theory]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue, "five", "")]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue + 6, null, "")]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue, null, "a row at the byte past the place")]
    public void A_header_more_rows_than_the_bound_part_is_none_at_its_place(int lines, string? read, string also)
    {
        // Object 5's header, "5 0", lines of comment each holding a header the table places, then obj: past the window a load
        // starts with, within the next. As many rows as the bound part a header read whole; more part none, counted from the
        // byte past the place a load reads it at (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        rows[ObjectNumber] = file.Position;

        if (also.StartsWith("a row at", StringComparison.Ordinal))
        {
            rows[6] = file.Position + 1;
        }

        file.Raw("5 0");

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 150 - header.Length));
        }

        file.Raw("\nobj (five)\nendobj\n");
        file.Table(100 + lines, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {100 + lines} /Root 1 0 R"));
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).AsText().Should().Be(read);
    }

    [Fact]
    public void A_cut_header_whose_whole_number_names_another_object_is_refused_under_the_guard_without_reaching_it()
    {
        // Object 4's row places it at object 9's header, whose number its first window holds whole and whose obj lies past
        // MaxObjectLength 32 KB; object 4's own header lies 100 bytes before. The load refuses the header for its number,
        // reaching no guard, and the search near the row finds object 4 (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Object(4, "(four)");
        file.Raw(new string(' ', 80) + "\n");
        rows[4] = file.Position;
        file.Raw("9 0" + string.Concat(Enumerable.Repeat("\n%" + new string('y', 250), 160)) + "\nobj (nine)\nendobj\n");
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("four");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCodes.LimitObject);
    }

    [Fact]
    public void A_header_read_whole_after_a_cut_answers_a_later_load_of_its_own_object_as_whole()
    {
        // Rows place objects 4 and 9 at object 9's header, which 20 KB of comment lines precede, under MaxObjectLength 32 KB;
        // object 4's own header lies before it. Object 4's load reads the header whole through a grown window, finds it names
        // object 9, and the search near its row finds object 4; object 9's load then reads its header, which no window cut at
        // that size, the file going on past it (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Object(4, "(four)");
        var at = file.Position;
        rows[4] = at;
        rows[9] = at;
        file.Raw(string.Concat(Enumerable.Repeat("\n%" + new string('y', 250), 80)) + "\n9 0 obj (nine)\nendobj\n");
        file.Padding(8, 40_000);
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("four");
        document.GetObject(new PdfObjectId(9)).AsText().Should().Be("nine");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCodes.LimitObject);
    }

    [Theory]
    [InlineData("/Prev")]
    [InlineData("/XRefStm")]
    public void A_header_a_cross_reference_read_cut_under_a_smaller_trailer_guard_reads_whole_in_a_load_s_first_window(string link)
    {
        // Object 9's header, "9 0", 120 comment lines each holding a row, then obj, 5 KB in all; the trailer names it as its
        // /Prev or /XRefStm, which the chain reads under MaxTrailerLength 4 KB, a window that cuts the header. A load's first
        // window, 8 KB, holds it whole: object 9 reads as written, whatever rows lie inside its header (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var run = new StringBuilder("9 0");

        for (var k = 0; k < 120; k++)
        {
            rows[20 + k] = at + run.Length + 1;
            run.Append('\n').Append('%').Append('y', 40);
        }

        file.Raw(run + "\nobj (nine)\nendobj\n");
        rows[9] = at;
        file.Table(140, rows, string.Create(CultureInfo.InvariantCulture, $"/Size 140 /Root 1 0 R {link} {at}"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 4096 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(9)).AsText().Should().Be("nine");
    }

    [Theory]
    [InlineData(8 * 1024)]
    [InlineData(32 * 1024)]
    public void A_header_a_guard_cut_throws_again_for_each_object_placed_at_it(int guard)
    {
        // Rows place objects 4 and 5 at a run of comment lines holding more rows than the bound, the header 5 0 obj past
        // MaxObjectLength: 8 KB, the window a load starts with, which the guard stops at before the rows' refusal; or 32 KB,
        // the row past the bound one byte short of it. A document opened to throw on a guard throws for each object read
        // there, whatever was read before (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var run = new StringBuilder();
        var spacing = guard == 8 * 1024 ? 100 : 500;

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue + 1; k++)
        {
            run.Append('\n').Append('%').Append('y', spacing - 2);
            rows[20 + k] = at + run.Length;
        }

        if (guard == 32 * 1024)
        {
            // The row past the bound at the guard's last byte but one.
            var last = rows[20 + PdfFileReader.MaxPlacedHeadersInValue];
            rows[20 + PdfFileReader.MaxPlacedHeadersInValue] = at + guard - 1;
            run.Append('\n').Append('%').Append('y', (int)(at + guard - last) + 1000);
        }

        file.Raw(run + string.Concat(Enumerable.Repeat("\n%" + new string('z', 250), guard / 200)) + "\n5 0 obj (five)\nendobj\n");
        rows[4] = at;
        rows[5] = at;
        file.Table(20 + PdfFileReader.MaxPlacedHeadersInValue + 1, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {20 + PdfFileReader.MaxPlacedHeadersInValue + 1} /Root 1 0 R"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = guard }, ThrowOnLimit = true }).Open(
            file.Bytes);

        foreach (var number in new[] { 5, 4, 5 })
        {
            FluentActions.Invoking(() => document.GetObject(new PdfObjectId(number))).Should().Throw<PdfLimitExceededException>();
        }
    }

    [Fact]
    public void A_header_the_bound_s_rows_part_reads_whole_again_once_the_cache_let_it_go()
    {
        // Object 5's header, "5 0", 64 comment lines each holding a row, then 80 KB of comment lines, then obj: a window of
        // 64 KB still cuts it. Read, let go by a cache of 64 objects, and read again from what the first reading learned, it
        // reads whole: as many rows as the bound part it, and no more (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        // The objects that fill the cache lie before object 5, so that no row past its header is theirs.
        for (var number = 200; number < 300; number++)
        {
            rows[number] = file.Object(number, "1");
        }

        rows[ObjectNumber] = file.Position;
        file.Raw("5 0");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 150 - header.Length));
        }

        file.Raw(string.Concat(Enumerable.Repeat("\n%" + new string('z', 250), 320)) + "\nobj (five)\nendobj\n");
        file.Table(300, rows, "/Size 300 /Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).AsText().Should().Be("five");

        for (var number = 200; number < 300; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(ObjectNumber)).AsText().Should().Be("five");
    }

    [Fact]
    public void A_header_at_the_row_past_the_bound_that_fills_the_room_after_it_ends_the_value()
    {
        // Object 5 opens an array that lost its closing, 64 comment lines inside it each holding a row and an element, then the
        // header of object 300, which the table places, 63 bytes wide and the byte after it, the row 63 bytes short of the
        // window a load starts with. The window grows by the room a header takes past that row, and reads the header, which
        // ends the array: 64 rows lie inside it, which the bound reads past (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var objectAt = file.Position;
        rows[ObjectNumber] = objectAt;
        var text = new StringBuilder("5 0 obj\n[ 1 2 3");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue; k++)
        {
            text.Append("\n% ");
            rows[100 + k] = objectAt + text.Length;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            text.Append(header).Append('x', 100 - header.Length).Append("\n7");
        }

        const string Wide = "300" + "                            " + "0" + "                            " + "obj";
        var rowAt = PdfFileReader.InitialObjectWindow - 63;
        text.Append(' ', rowAt - 1 - text.Length).Append('\n');
        rows[300] = objectAt + text.Length;
        text.Append(Wide).Append(" (next)\nendobj\n");
        file.Raw(text.ToString());
        file.Padding(8, 20_000);
        file.Table(301, rows, "/Size 301 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        Wide.Length.Should().Be(63);
        (rows[300] - objectAt).Should().Be(PdfFileReader.InitialObjectWindow - 63);
        document.GetObject(new PdfObjectId(ObjectNumber)).AsArray().Required().Count.Should().Be(3 + PdfFileReader.MaxPlacedHeadersInValue);
    }

    [Fact]
    public void A_row_the_chain_left_inside_the_value_of_an_object_a_rebuild_moved_is_not_one_the_bound_counts()
    {
        // The table places object 5 inside its own value, at a comment line 4 KB past its header, where no header lies: the
        // load there finds none, and the rebuild places 5 at its header. The array it opens holds 64 comment lines, each with
        // a row and an element, the table's stale row of 5 among them, then the header of object 300, which ends it: the
        // stale row is the object's own, which the bound steps over as it does its own row in the rebuilt index (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var objectAt = file.Position;
        var text = new StringBuilder("5 0 obj\n[ 1 2 3");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue; k++)
        {
            text.Append("\n% ");
            rows[100 + k] = objectAt + text.Length;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            text.Append(header).Append('x', 200 - header.Length).Append("\n7");

            if (k == 20)
            {
                text.Append("\n% ");
                rows[ObjectNumber] = objectAt + text.Length;
                text.Append('z', 100);
            }
        }

        text.Append('\n');
        rows[300] = objectAt + text.Length;
        text.Append("300 0 obj (next)\nendobj\n");
        file.Raw(text.ToString());
        file.Padding(8, 20_000);
        file.Table(301, rows, "/Size 301 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(ObjectNumber)).AsArray().Required().Count.Should().Be(3 + PdfFileReader.MaxPlacedHeadersInValue);
        document.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void The_place_a_rebuild_gives_an_object_inside_the_value_the_chain_places_is_not_one_the_bound_counts()
    {
        // The table places object 3 at bytes that hold none, whose load rebuilds the index, and object 5 at a header that opens
        // a string never closed, past 64 comment lines, each with a row of its own, then a later header of 5, which the
        // rebuild's scan takes, the last of its number, and more than a window of bytes. Read where the table places it, past
        // the rebuild, object 5's string runs past the 64 rows and the rebuilt index's row of 5: that row is the object's own,
        // which the bound steps over as it does the object's row in the chain's index, so the string is not ended at the
        // first row (#387, #449).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[3] = file.Position + 5;
        file.Raw("garbage garbage\n");
        var objectAt = file.Position;
        rows[ObjectNumber] = objectAt;
        var text = new StringBuilder("5 0 obj\n[ 1 2 3 (");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue; k++)
        {
            text.Append("\n% ");
            rows[100 + k] = objectAt + text.Length;
            text.Append(string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj xxxx"));
        }

        var rebuiltAt = objectAt + text.Length + 1;
        text.Append("\n5 0 obj\n<< /Rebuilt true >>\nendobj\n").Append('y', 2 * PdfFileReader.InitialObjectWindow).Append('\n');
        file.Raw(text.ToString());
        file.Table(200, rows, "/Size 200 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(ObjectNumber, out var rebuilt).Should().BeTrue();
        rebuilt.Offset.Should().Be(rebuiltAt);
        document.Reader.ChainIndex!.TryGet(ObjectNumber, out var entry).Should().BeTrue();

        var read = document.Reader.ReadWhereChainPlaces(ObjectNumber, entry).Should().BeOfType<PdfArray>().Which;

        read.Count.Should().Be(4);
        read[3].AsText().Should().Contain("\n5 0 obj\n<< /Rebuilt true >>\nendobj\n");
    }

    [Fact]
    public void Rows_only_the_rebuilt_index_places_inside_a_value_count_toward_the_bound()
    {
        // Object 5 opens a string that never closes, past 70 objects the table does not list; the table places object 3 at
        // bytes that hold none, whose load rebuilds the index, which finds the 70. Read then, object 5's data ends at the first
        // of them, more than the bound lying inside its value, though the table, the chain's index, places none there (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[ObjectNumber] = file.Position;
        var text = new StringBuilder("5 0 obj\n[ 1 2 3 (");

        for (var k = 0; k < PdfFileReader.MaxPlacedHeadersInValue + 6; k++)
        {
            text.Append(string.Create(CultureInfo.InvariantCulture, $"\n{100 + k} 0 obj\n<< /A 1 >>\nendobj"));
        }

        file.Raw(text.Append('\n').ToString());
        rows[3] = file.Position + 5;
        file.Raw("garbage garbage\n");
        file.Padding(8, 20_000);
        file.Table(200, rows, "/Size 200 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        var read = document.GetObject(new PdfObjectId(ObjectNumber)).AsArray().Required();
        read.Count.Should().Be(4);
        read[3].AsText().Should().Be("\n");
        document.GetObject(new PdfObjectId(120)).Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue, "")]
    [InlineData(PdfFileReader.MaxPlacedHeadersInValue + 1, "xref.section-missing")]
    public void A_section_s_header_the_bound_s_rows_part_is_read_the_row_at_its_place_aside(int past, string reported)
    {
        // The table places object 10 at the cross-reference stream its /Prev names, whose header a comment longer than the
        // window a section is read with parts, and objects 11 on at rows inside that comment: the row at the place itself is
        // not one of those parting the header, so the bound's rows read it, one more makes it none (#387). A trailer guard
        // larger than that window lets the count, not the guard, answer.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var sectionAt = file.CrossReferenceStream(
            10,
            11,
            new() { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0) },
            "/Root 1 0 R",
            header: "10 0 %" + new string('x', 70_000) + "\nobj");
        rows[10] = sectionAt;

        for (var k = 1; k <= past; k++)
        {
            rows[10 + k] = sectionAt + (100 * k);
        }

        file.Table(11 + past, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {11 + past} /Root 1 0 R /Prev {sectionAt}"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        string.Join(";", document.Diagnostics.Select(d => d.Code)).Should().Be(reported);
    }

    [Theory]
    [InlineData("rows before the value", "missing")]
    [InlineData("the object's own row inside the value", "whole")]
    [InlineData("a header the parse meets at the row past the bound", "ended")]
    [InlineData("a read the source gives short at the first row", "file")]
    public void Rows_the_bound_counts_are_those_inside_the_value_before_a_header_ends_it(string shape, string outcome)
    {
        // Object 5 is a value its first window leaves open. Rows a table places in the comments between its header and its
        // value count as rows inside it: past the bound, the value is missing. Its own row, which the search near it reads
        // past, is no other object's: the window grows, and the value reads whole. A header the table places past 64 rows
        // inside an array that lost its closing ends it there, the window grown far enough to read it. A source that gives
        // the read up to the first row short ends the data there, which no header does (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var objectAt = file.Position;
        rows[ObjectNumber] = objectAt;
        var lines = shape is "rows before the value" or "a read the source gives short at the first row"
            ? PdfFileReader.MaxPlacedHeadersInValue + 1
            : PdfFileReader.MaxPlacedHeadersInValue;
        file.Raw("5 0 obj\n" + shape switch { "rows before the value" => string.Empty, "a header the parse meets at the row past the bound" => "[ 1 2 3", _ => "(" });

        for (var k = 0; k < lines; k++)
        {
            file.Raw("\n% ");
            rows[100 + k] = file.Position;
            var header = string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj ");
            file.Raw(header + new string('x', 200 - header.Length) + (shape.StartsWith("a header", StringComparison.Ordinal) ? "\n7" : string.Empty));
        }

        switch (shape)
        {
            case "rows before the value":
                file.Raw("\n<< /A [" + string.Join(' ', Enumerable.Range(0, 3_000)) + "] >>\nendobj\n");
                break;

            case "the object's own row inside the value":
                rows[ObjectNumber] = objectAt + 12;
                file.Raw(")\nendobj\n");
                break;

            case "a header the parse meets at the row past the bound":
                file.Raw("\n");
                rows[300] = file.Position;
                file.Raw("300 0 obj (next) endobj\n");
                break;

            default:
                file.Raw("\nendobj\n");
                break;
        }

        file.Table(301, rows, "/Size 301 /Root 1 0 R");
        var bytes = file.Bytes;
        var firstRow = rows[100];
        using var source = new ShortCountSource(
            bytes, (offset, held) => shape.StartsWith("a read", StringComparison.Ordinal) && offset == objectAt && held == firstRow - objectAt ? held - 5 : held);
        using var document = new PdfReader().Open(source, ownsSource: false);

        var read = document.GetObject(new PdfObjectId(ObjectNumber));
        var truncated = document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCodes.SyntaxTruncatedObject).Select(entry => entry.Message).ToList();

        switch (outcome)
        {
            case "missing":
                read.Should().BeSameAs(PdfNull.Instance);
                truncated.Should().Equal(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The place the index gives another object, the first of more than {PdfFileReader.MaxPlacedHeadersInValue} inside this one, came in the middle of an object."));
                break;

            case "whole":
                read.Should().BeOfType<PdfString>().Which.Length.Should().BeGreaterThan(200 * PdfFileReader.MaxPlacedHeadersInValue);
                truncated.Should().BeEmpty();
                break;

            case "ended":
                read.AsArray().Required().Count.Should().Be(3 + PdfFileReader.MaxPlacedHeadersInValue);
                truncated.Should().Equal("An object header ended the object inside an array, which was never closed.");
                break;

            default:
                truncated.Should().Equal("The file ended in the middle of an object.");
                break;
        }
    }

    [Theory(Timeout = 60_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rows_past_a_value_whose_lexing_crosses_lines_to_a_word_the_window_cuts_leave_a_header_after_them_to_count(bool header)
    {
        // Object 5's dictionary, then comment lines "% 7 % c" the table places objects 100 to 139 at the integers of, then a
        // line holding object 6's header, which the table places, then a word longer than the window. The lexing from each
        // integer crosses the lines after it to that word, which is no generation: no header starts there, and the header
        // after them keeps object 5 as read, a dictionary whose endobj is unseen. Without that header the window grows until
        // it holds the word, which takes the place of endobj (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        file.Raw("5 0 obj\n<< /Length 3 >>\n");

        for (var number = 100; number < 140; number++)
        {
            file.Raw("% ");
            rows[number] = file.Position;
            file.Raw("7 % c\n");
        }

        if (header)
        {
            file.Raw("% ");
            rows[6] = file.Position;
            file.Raw("6 0 obj << >>\n");
        }

        file.Raw(new string('x', 2 * Window) + "\nendobj\n");
        file.Table(140, rows, "/Size 140 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        // Each row's lexing meets a comment past the last one the lexing before it met: it must go on past it, within a time.
        var read = await Task.Run(() => document.GetObject(new PdfObjectId(ObjectNumber)), TestContext.Current.CancellationToken);

        read.AsDictionary().Required().GetInteger(PdfName.Length).Should().Be(3);
        document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().Be(!header);
    }

    [Theory]
    [InlineData("% x|6 0 obj << >>", false)]
    [InlineData("% %%EOF|6 0 obj << >>", true)]
    [InlineData("% |+6 0 obj << >>", true)]
    [InlineData("% |-6 0 obj << >>", false)]
    [InlineData("% |6 -1 obj << >>", false)]
    [InlineData("% |6 -0 obj << >>", true)]
    [InlineData("% |6 65536 obj << >>", false)]
    [InlineData("% |6.5 0 obj << >>", false)]
    [InlineData("% |6 0 xyz << >>", false)]
    [InlineData("% |6 0 objx << >>", false)]
    [InlineData("% |7 % a |8 % b |6 0 obj << >>", true)]
    [InlineData("% | |6 0 obj << >>", true)]
    [InlineData("% |0 0 obj << >>", false)]
    [InlineData("% |2147483647 0 obj << >>", true)]
    [InlineData("% |2147483648 0 obj << >>", false)]
    [InlineData("% |6 65535 obj << >>", true)]
    [InlineData("% |7 obj << >>", false)]
    [InlineData("% |-6 |6 0 obj << >>", true)]
    [InlineData("% |6 0.5 obj << >>", false)]
    [InlineData("% |7\n% |6 0 obj << >>", true)]
    [InlineData("% |7\n% |6 0 obj << >>", false, "1")]
    [InlineData("( |7\n0\nobj ", true)]
    [InlineData("( |7\n% |1\n0\n0 obj ", false)]
    [InlineData("( |7 % |9\n1 0 obj ", false)]
    [InlineData("( |7% |1%\r0%\n5 obj ", false)]
    public void A_row_past_a_value_keeps_it_as_read_only_where_a_header_starts_at_the_row(string line, bool kept, string word = "")
    {
        // Object 5's dictionary, then comment lines the table places objects 101 and on at, one row at each bar, then a word
        // longer than the window, which may start with a digit; or a string the line opens, which runs on past the window. A
        // header starts at a row as a load reads one: the byte before it ends a token, or the end-of-file marker a writer glued
        // an update to; a positive number, signed or not, up to the largest an object may have; a generation within its
        // bounds, signed or not; and obj, a whole keyword. Where one does, object 5 is kept as read, a dictionary whose endobj is unseen; where
        // none does, at that row or at the rows after it, the window grows until it holds the word or the string, which takes
        // the place of endobj; and so it does where a row's lexing reaches a token the window's edge cuts, which may be a
        // number, whatever rows follow it. A row's lexing that crosses a comment another row's crossed, on the line it ends,
        // goes on from that comment's end; one that crosses a line to another token than the last row's reads that token
        // (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        file.Raw("5 0 obj\n<< /Length 3 >>\n");
        var parts = line.Split('|');
        file.Raw(parts[0]);

        for (var k = 1; k < parts.Length; k++)
        {
            rows[100 + k] = file.Position;
            file.Raw(parts[k]);
        }

        var inString = line.StartsWith('(');
        file.Raw((inString ? "" : "\n") + word + new string('x', 2 * Window) + (inString ? ")" : "") + "\nendobj\n");
        file.Table(110, rows, "/Size 110 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var read = document.GetObject(new PdfObjectId(ObjectNumber));

        read.AsDictionary().Required().GetInteger(PdfName.Length).Should().Be(3);
        document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().Be(!kept);
    }

    [Theory]
    [InlineData("xx", true)]
    [InlineData("ob", false)]
    public void A_row_whose_third_token_the_window_s_edge_cuts_says_nothing_only_where_that_token_may_be_obj(string third, bool kept)
    {
        // A string past object 5's dictionary holds a line "7", a comment line holding object 6's header, comment lines of
        // padding, and "8 ", then a word whose first two bytes the window holds; the table places objects at the 7 and at
        // object 6's header. The lexing from the 7 crosses the comment lines to 8, an integer, then to that word: two bytes
        // that cannot start obj start no header there, and the header the comment line holds keeps object 5 as read, a
        // dictionary whose endobj is unseen; two that may cannot say, and the window grows until it holds the string (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [ObjectNumber] = file.Position,
        };
        var start = file.Position;
        file.Raw("5 0 obj\n<< /Length 3 >>\n( ");
        rows[100] = file.Position;
        file.Raw("7\n% ");
        rows[6] = file.Position;
        file.Raw("6 0 obj << >>\n%");
        file.Raw(new string('c', (int)(start + Window - 2 - "\n8 ".Length - file.Position)) + "\n8 ");
        var thirdAt = file.Position;
        file.Raw(third + new string('x', 2 * Window) + ")\nendobj\n");
        file.Table(110, rows, "/Size 110 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var read = document.GetObject(new PdfObjectId(ObjectNumber));

        (thirdAt - start).Should().Be(Window - 2);
        read.AsDictionary().Required().GetInteger(PdfName.Length).Should().Be(3);
        document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().Be(!kept);
    }

    [Fact]
    public void A_header_the_reader_found_near_a_row_does_not_keep_a_value_before_it_as_read_until_a_rebuild()
    {
        // Stream 4 has lost its endstream, and the scan for objects reads its data as the bytes give it: object 5's dictionary,
        // then a comment line holding object 6's header, which the scan takes there, then more comment lines than the window
        // holds, then object 5's stream keyword. The table places object 6 two bytes past its header, at its generation, where
        // no header starts. Read first, object 6 is found near its row, and the reader's index places it at its header; but
        // the rows asked past a value are those of the chain's index, which still places it two bytes on, until a rebuild:
        // object 5's window grows, and reads the stream (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Position,
        };
        file.Raw("4 0 obj\n<< /Length 5 >>\nstream\nabcde\nendobj\n");
        rows[ObjectNumber] = file.Position;
        file.Raw("5 0 obj\n<< /Length 3 >>\n% ");
        rows[6] = file.Position + 2;
        file.Raw("6 0 obj << >>\n%" + new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var six = document.GetObject(new PdfObjectId(6));
        var read = document.GetObject(new PdfObjectId(ObjectNumber));

        six.Should().NotBeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeFalse();
        read.Should().BeOfType<PdfStream>();
    }

    [Fact]
    public void A_header_only_the_rebuilt_index_places_past_a_value_keeps_it_as_read_past_a_row_of_the_chain_s_just_before_it()
    {
        // Stream 4 has lost its endstream, and the rebuild's scan reads its data as objects: object 5's dictionary, then a
        // comment line holding object 100's header, which the scan takes there, then more comment lines than the window holds,
        // then object 5's stream keyword. The table places objects 4 and 5, object 9 at the byte before object 100's header,
        // where none starts, and object 8 inside a comment, which sets a rebuild off once read. The rows asked past object 5's
        // value are both indexes': the chain's row before object 100's header is stepped over, the rebuilt index's row after
        // it starts a header, and object 5 is kept as read, a dictionary (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Position,
        };
        file.Raw("4 0 obj\n<< /Length 5 >>\nstream\nabcde\nendobj\n");
        rows[ObjectNumber] = file.Position;
        file.Raw("5 0 obj\n<< /Length 3 >>\n% ");
        rows[9] = file.Position;
        file.Raw(" 100 0 obj << >>\n%");
        rows[8] = file.Position + (Window / 2);
        file.Raw(new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n");
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(8)).Should().BeSameAs(PdfNull.Instance);
        var read = document.GetObject(new PdfObjectId(ObjectNumber));

        document.WasRepaired.Should().BeTrue();
        document.Reader.ChainIndex.Should().NotBeNull();
        document.Reader.Index.TryGet(100, out _).Should().BeTrue();
        read.Should().NotBeOfType<PdfStream>();
        read.AsDictionary().Required().GetInteger(PdfName.Length).Should().Be(3);
    }

    [Fact]
    public void An_object_stream_the_chain_places_before_another_header_of_its_number_the_rebuilt_index_places_is_read_whole_there()
    {
        // Stream 4 has lost its endstream, and the rebuild's scan reads its data as objects: object stream 6's dictionary, then
        // a comment line holding another header of object 6, which the scan takes last, then more comment lines than the
        // window holds, then the object stream's data, which holds object 7. A cross-reference stream places object 6 at its
        // first header, object 7 in it, and object 9 inside a comment, which sets a rebuild off once read. The rebuilt index
        // places object 6 at the header the comment holds, past the dictionary the chain's row leads to: where the validator
        // reads object stream 6 as the chain places it, that row of the object's own is stepped over, as the chain's is, and
        // the window grows to the stream keyword (#362).
        using var output = new MemoryStream();
        var offsets = new Dictionary<int, long>();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        Write("%PDF-1.7\n");
        offsets[1] = output.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = output.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        offsets[4] = output.Position;
        Write("4 0 obj\n<< /Length 5 >>\nstream\nabcde\nendobj\n");
        const string Data = "7 0 (seven)";
        offsets[6] = output.Position;
        Write(string.Create(CultureInfo.InvariantCulture, $"6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {Data.Length} >>\n% 6 0 obj << >>\n%"));
        offsets[9] = output.Position + (Window / 2);
        Write(new string('c', Window) + "\nstream\n" + Data + "\nendstream\nendobj\n");
        var xref = output.Position;
        offsets[10] = xref;
        var rows = new byte[11 * 7];

        for (var number = 0; number < 11; number++)
        {
            var row = rows.AsSpan(number * 7, 7);

            if (offsets.TryGetValue(number, out var offset))
            {
                row[0] = 1;
                row[1] = (byte)(offset >> 24);
                row[2] = (byte)(offset >> 16);
                row[3] = (byte)(offset >> 8);
                row[4] = (byte)offset;
            }
            else if (number == 7)
            {
                row[0] = 2;
                row[4] = 6;
            }
        }

        Write(string.Create(CultureInfo.InvariantCulture, $"10 0 obj\n<< /Type /XRef /Size 11 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n"));
        output.Write(rows);
        Write(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n"));
        using var document = new PdfReader().Open(output.ToArray());

        document.GetObject(new PdfObjectId(9)).Should().BeSameAs(PdfNull.Instance);
        document.Reader.ChainIndex!.TryGet(6, out var chained).Should().BeTrue();
        var read = document.Reader.ReadWhereChainPlaces(6, chained);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(6, out var rebuilt).Should().BeTrue();
        rebuilt.Offset.Should().BeGreaterThan(offsets[6]);
        read.Should().BeOfType<PdfStream>().Which.Dictionary.GetName(PdfName.Type).Should().Be(PdfName.Get("ObjStm"));
    }

    [Fact]
    public void A_trailer_whose_dictionary_the_window_cuts_is_read_whole_whatever_header_a_row_places_in_it()
    {
        // Three sections, MaxTrailerLength raised to a mebibyte. The middle one's trailer holds a string longer than the window
        // a table is read in, a line of which spells object 6's header, and /Prev after it, which names the oldest section,
        // the only one that places the catalog and the page tree; the newest section places object 6 at that header, and is
        // read first. The trailer is read again in a window of its own, which its string runs past. A trailer's dictionary is
        // no indirect object, and has no value of which a header placed past it could be the next: its window grows, and the
        // trailer, read whole, leads on to the oldest section (#362).
        var text = new StringBuilder("%PDF-1.7\n");
        var one = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var two = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var oldest = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \n")
            .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n");
        var middle = text.Length;
        text.Append("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 3 /Pad (").Append('p', 100).Append('\n');
        var six = text.Length;
        text.Append("6 0 obj << >>\n").Append('p', 80 * 1024)
            .Append(CultureInfo.InvariantCulture, $") /Prev {oldest} >>\nstartxref\n{middle}\n%%EOF\n");
        var newest = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \n")
            .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 7 /Root 1 0 R /Prev {middle} >>\nstartxref\n{newest}\n%%EOF\n");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 } }).Open(
            Encoding.Latin1.GetBytes(text.ToString()));

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
        document.GetObject(new PdfObjectId(2)).AsDictionary().Required().GetName(PdfName.Type).Should().Be(PdfName.Get("Pages"));
    }

    [Fact(Timeout = 60_000)]
    public async Task An_object_written_before_the_file_s_header_whose_value_a_run_of_comment_lines_follows_is_read_on()
    {
        // No table: objects 1, 2 and 5 are written before the %PDF header, object 5 last, its dictionary followed by the header
        // and more comment lines than the window holds, then its stream keyword. The rebuilt index places the three objects
        // before the header, and none past object 5's value: its window grows, and reads the stream (#362).
        var text = "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "5 0 obj\n<< /Length 3 >>\n%PDF-1.7\n%" + new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n"
            + "trailer\n<< /Root 1 0 R >>\n%%EOF\n";

        var read = await Task.Run(
            () =>
            {
                using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
                return (document.WasRepaired, document.GetObject(new PdfObjectId(ObjectNumber)) is PdfStream);
            },
            TestContext.Current.CancellationToken);

        read.Should().Be((true, true));
    }

    [Theory]
    [InlineData("places it", true)]
    [InlineData("marks it free", true)]
    [InlineData("does not number it", true)]
    [InlineData("places it", false)]
    public void A_header_the_chain_s_index_places_past_a_value_keeps_it_as_read_after_a_rebuild_whatever_that_index_says_of_it(
        string chain, bool placed)
    {
        // Object 5's dictionary, then more comment lines than the window holds, then its stream keyword; the table places
        // object 3 at a header a comment line past the dictionary holds, or nowhere, and object 4 inside a comment, far from
        // any header, which sets a rebuild off once read. The rebuild's scan places object 5, which the table places too, or
        // marks free, or does not number, its /Size short of it, and not the header the comment holds. The rows asked past
        // the value are both indexes': the chain's still places that header, which keeps object 5 as read, a dictionary,
        // whatever that index says of object 5; where it does not, the window grows and reads the stream (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var five = file.Position;
        file.Raw("5 0 obj\n<< /Length 3 >>\n% ");

        if (placed)
        {
            rows[3] = file.Position;
        }

        file.Raw("6 0 obj << >>\n%");
        rows[4] = file.Position + (Window / 2);
        file.Raw(new string('c', Window) + "\nstream\nabc\nendstream\nendobj\n");

        if (chain == "places it")
        {
            rows[ObjectNumber] = five;
        }

        var size = chain == "does not number it" ? ObjectNumber : 7;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R"));
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance);
        var read = document.GetObject(new PdfObjectId(ObjectNumber));

        document.WasRepaired.Should().BeTrue();
        document.Reader.ChainIndex.Should().NotBeNull();
        (read is PdfStream).Should().Be(!placed);
        (read is PdfStream { Dictionary: var dictionary } ? dictionary : read.AsDictionary().Required())
            .GetInteger(PdfName.Length).Should().Be(3);
        document.Reader.IsEndObjMissing(ObjectNumber, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_inside_a_value_the_first_window_cuts_keeps_it_from_being_read_whole(bool rowsInHeaderGap)
    {
        // Object 10's string runs past the window a load starts with; the table places a row inside it, at an integer whose
        // lexing crosses only comment lines up to the table — or places objects 11 to 40 at the integers of the comment lines
        // that part object 10's header tokens, each with that header and value. A row inside a value is not past its end: the
        // window grows, and the string is read whole, its endobj after it (#362).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [10] = file.Position,
        };
        file.Raw("10\n");

        for (var number = 11; number <= 40 && rowsInHeaderGap; number++)
        {
            file.Raw("%");
            rows[number] = file.Position;
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"{number}\n"));
        }

        file.Raw("0 obj ( ");
        rows[999] = file.Position;
        file.Raw("999\n%" + new string('x', Window) + "\n%) endobj\n");

        for (var line = 0; line < 2 * Window / 100; line++)
        {
            file.Raw("%" + new string('z', 98) + "\n");
        }

        rows[3] = file.Object(3, "(three)");
        file.Table(1000, rows, "/Size 1000 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        foreach (var number in rowsInHeaderGap ? [10, 11, 40] : new[] { 10 })
        {
            document.GetObject(new PdfObjectId(number)).Should().BeOfType<PdfString>()
                .Which.Length.Should().Be(" 999\n%".Length + Window + "\n%".Length);
            document.Reader.IsEndObjMissing(number, out _).Should().BeFalse();
        }

        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-40)]
    [InlineData(-20)]
    [InlineData(-3)]
    [InlineData(0)]
    [InlineData(5)]
    public void What_follows_an_endstream_the_window_holds_is_read_wherever_the_window_edge_falls(int shift)
    {
        // An integer follows object 4's endstream in place of its endobj, starting shift bytes past the window's edge: where
        // the edge cut that integer, or the white space before it, the object's endobj was judged unseen, and its loss went
        // unreported. What follows the keyword is read on in the file, as past the buffer (#174).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var start = file.Position;
        rows[4] = start;
        const string Before = "4 0 obj\n<< /Length 0000 >>\nstream\n";
        const string After = "\nendstream ";
        var length = Window + shift - Before.Length - After.Length;
        file.Raw(Before.Replace("0000", length.ToString("D4", CultureInfo.InvariantCulture), StringComparison.Ordinal) +
            new string('a', length) + After + "7777777777\n");
        rows[6] = file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(length);
        document.Reader.IsEndObjMissing(4, out _).Should().BeTrue();
    }

    [Theory]
    [InlineData(-30)]
    [InlineData(-21)]
    [InlineData(-18)]
    [InlineData(-15)]
    [InlineData(-13)]
    [InlineData(-11)]
    [InlineData(-9)]
    [InlineData(-7)]
    [InlineData(-5)]
    [InlineData(-3)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(12)]
    public void An_object_s_endobj_ends_data_with_no_endstream_wherever_the_reads_part_what_follows_it(int shift)
    {
        // Object 4 lost its endstream. Its endobj, a comment, and a header no index places, which stops the search, fall
        // across the edge of the window and of the first read of the file past it: the keyword parted between two reads, the
        // header started in the read before the one that shows it whole. The data ends at the endobj wherever they fall (#174).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        const string Before = "4 0 obj\n<< /Length 3 >>\nstream\n";
        var length = Window + shift - Before.Length;
        file.Raw(Before + new string('a', length) + "\nendobj\n% c\n7 0 obj\n(stray)\nendobj\n");
        rows[6] = file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(length);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamTruncated)
            .Which.Message.Should().EndWith(string.Create(CultureInfo.InvariantCulture, $"its object's endobj ends it, after {length} bytes."));
    }

    [Theory]
    [InlineData(-7)]
    [InlineData(-5)]
    [InlineData(-3)]
    [InlineData(-1)]
    public void An_endobj_that_ends_a_longer_token_ends_no_data_wherever_the_reads_part_it(int shift)
    {
        // As above, but the keyword ends the token "aendobj", parted between the window and the first read past it: no endobj
        // ends the data, and the declared length, which ends before the next object, is kept.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        const string Before = "4 0 obj\n<< /Length 3 >>\nstream\n";
        var length = Window + shift - Before.Length;
        file.Raw(Before + new string('a', length) + "endobj\n% c\n7 0 obj\n(stray)\nendobj\n");
        rows[6] = file.Object(6, "(six)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().RawLength.Should().Be(3);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamLengthInvalid)
            .Which.Message.Should().EndWith("the declared length is kept.");
    }

    [Theory]
    [InlineData("\nendobj\n12 % endobj\n0 obj", 0, true)]
    [InlineData("\n12 % endobj\n0 obj", 1, false)]
    [InlineData("\nendobj\n12\n% endobj\n0 obj", 0, true)]
    [InlineData("\nendobj\n12 0 % endobj\nobj", 0, true)]
    [InlineData("\nendobj\n12\n% endobj\n% endobj x\n0\n% endobj\nobj", 0, true)]
    [InlineData("\nendobj\n1234567 % endobj\n00000 % endobj\nobj", 0, true)]
    [InlineData("\nendobj \n 12 \n % endobj \n 0 \n obj", 0, true)]
    [InlineData("\nendobj\n12 % endobjx\n0 obj", 0, true)]
    public void An_endobj_a_comment_between_a_header_s_tokens_holds_changes_nothing_wherever_the_reads_part_the_header(
        string header, int past, bool ended)
    {
        // Object 5 lost its endstream, and its data runs to a header no index places whose tokens a comment holding endobj
        // parts (#261). The window, the first read of the file past it, or a lower object guard ends inside that header,
        // after the comment's endobj and before the read that decides the header: the data ends at the object's own endobj
        // or at the header, its endobj judged present or missing, the same wherever the reads part the header.
        var windowEdge = Window - LostEndPrefix.Length;
        var firstReadEdge = windowEdge - PdfFileReader.EndStreamSearchOverlap + PdfFileReader.EndStreamSearchFirstRead(windowEdge);
        var splits = new List<(int Filler, int? Guard)>();

        foreach (var edge in new[] { windowEdge, firstReadEdge })
        {
            for (var filler = edge - header.Length - 2; filler <= edge + 2; filler++)
            {
                splits.Add((filler, null));
            }
        }

        // A guard below the 8 KB window parses the object through a smaller one, and moves both edges: the window's to where
        // the guard ends, and the first read's to three times as far into the data, less what the reads repeat.
        for (var guard = 6000 + LostEndPrefix.Length - 2; guard <= 6000 + LostEndPrefix.Length + header.Length + 2; guard++)
        {
            splits.Add((6000, guard));
        }

        for (var held = (18_000 + PdfFileReader.EndStreamSearchOverlap - 2) / 3; held <= (18_000 + PdfFileReader.EndStreamSearchOverlap + header.Length + 2) / 3; held++)
        {
            for (var shift = 0; shift < 3; shift++)
            {
                splits.Add((18_000 + shift, held + LostEndPrefix.Length));
            }
        }

        foreach (var (filler, guard) in splits)
        {
            var length = filler + past;
            var ending = HeaderEnding(header, filler, guard);

            ending.Length.Should().Be(length, "the filler is {0} bytes and the guard {1}", filler, guard);
            ending.Diagnostic.Should().Be(
                ended
                    ? $"{PdfDiagnosticCodes.StreamTruncated}: its object's endobj ends it, after {CountText.Bytes(length)}."
                    : $"{PdfDiagnosticCodes.StreamLengthInvalid}: the {CountText.Bytes(length)} up to that object are taken as its data.",
                "the filler is {0} bytes and the guard {1}",
                filler,
                guard);
            ending.EndObjMissing.Should().Be(!ended, "the filler is {0} bytes and the guard {1}", filler, guard);
            ending.RuleFires.Should().Be(!ended, "the filler is {0} bytes and the guard {1}", filler, guard);
        }
    }

    [Theory]
    [InlineData("\nendobj\n12 % endstream\n0 obj", 0, true)]
    [InlineData("\n12 % endstream\n0 obj", 1, false)]
    [InlineData("\nendobj\n12 0 % endstream\nobj", 0, true)]
    [InlineData("\nendobj\n12\n% endstream\n0 obj", 0, true)]
    [InlineData("\nendobj\n12 % endstream\n0 % endstream\nobj", 0, true)]
    [InlineData("\nendobj\n12 % c\n% endstream\n% endstream x\n0\n% endstream\nobj", 0, true)]
    [InlineData("\nendobj\n12 %endstream\r0\robj", 0, true)]
    [InlineData("\nendobj \n 12 \n % endstream \n 0 \n obj", 0, true)]
    [InlineData("\n(x\n12 % endstream\n0 obj", 4, false)]
    [InlineData("\r(x\r12 % endstream\r0 obj", 4, false)]
    public void An_endstream_a_comment_between_a_header_s_tokens_holds_ends_no_data_wherever_the_reads_part_the_header(
        string header, int past, bool ended)
    {
        // Object 5 lost its endstream, and its data runs to a header no index places whose tokens a comment holding endstream
        // parts (#261) — the line before it holding a string it leaves open, or not. That endstream, the first of the data,
        // ended it, inside the header, which the data ran into, and the object's own endobj before the header was judged
        // missing, where a search whose next object is the header, the index placing it, stopped there. What follows the
        // comment's line is read until it decides the header: the data ends at the object's own endobj or at the header, the
        // same wherever the window, the first read of the file past it, or a lower object guard parts the header, and whether
        // the index places the header's object or not.
        var windowEdge = Window - LostEndPrefix.Length;
        var firstReadEdge = windowEdge - PdfFileReader.EndStreamSearchOverlap + PdfFileReader.EndStreamSearchFirstRead(windowEdge);
        var splits = new List<(int Filler, int? Guard)>();

        foreach (var edge in new[] { windowEdge, firstReadEdge })
        {
            for (var filler = edge - header.Length - 2; filler <= edge + 2; filler++)
            {
                splits.Add((filler, null));
            }
        }

        for (var guard = 6000 + LostEndPrefix.Length - 2; guard <= 6000 + LostEndPrefix.Length + header.Length + 2; guard++)
        {
            splits.Add((6000, guard));
        }

        foreach (var (filler, guard) in splits)
        {
            var length = filler + past;
            var ending = HeaderEnding(header, filler, guard);

            ending.Length.Should().Be(length, "the filler is {0} bytes and the guard {1}", filler, guard);
            ending.Diagnostic.Should().Be(
                ended
                    ? $"{PdfDiagnosticCodes.StreamTruncated}: its object's endobj ends it, after {CountText.Bytes(length)}."
                    : $"{PdfDiagnosticCodes.StreamLengthInvalid}: the {CountText.Bytes(length)} up to that object are taken as its data.",
                "the filler is {0} bytes and the guard {1}",
                filler,
                guard);
            ending.EndObjMissing.Should().Be(!ended, "the filler is {0} bytes and the guard {1}", filler, guard);
            ending.RuleFires.Should().Be(!ended, "the filler is {0} bytes and the guard {1}", filler, guard);
        }

        HeaderEnding(header, 100, null, placed: true).Should().Be(HeaderEnding(header, 100, null));
        HeaderEnding(header, 20_000, null, placed: true).Should().Be(HeaderEnding(header, 20_000, null));
    }

    [Theory]
    [InlineData("\nendobj\n12 % endstream\n0 obj", "\n0 ", 10, 4)]
    [InlineData("\nendobj\n12 % endstream\n% 7 0 obj\n(x)", "% 7 0 obj\n", 10, 4)]
    [InlineData("\nendobj\n12 % endstream\n0 obj", "\n0 ob", 1, 0)]
    public void An_endstream_a_comment_between_a_header_s_tokens_holds_is_decided_alike_through_reads_a_source_cuts_short(
        string header, string upTo, int before, int then)
    {
        // As above, through a source whose reads may give fewer bytes than asked before the end of the file (#52). A read
        // that starts in the data more than the bytes given before the end of the text given, and would reach past that end,
        // stops there; where a count is given, the read that starts ten bytes before that end gives only that many bytes,
        // and so ends before the read before it did. Such a read took back what the reads before had reached, and read the
        // header's generation, or a comment line's text, again as tokens; and reads a byte apart that end inside obj led to
        // one that starts past obj's first byte, from which the header before it was read back outside the read. The data
        // ends where whole reads end it. Object 6 is long enough that the file's last 4,096 bytes, which hold its startxref,
        // lie past the data.
        const int Filler = 20_000;
        var file = HeaderFile(header, Filler, padding: PdfFileReader.TailSearchLength);
        var dataStart = DataStartIn(file);
        var edge = dataStart + Filler + header.IndexOf(upTo, StringComparison.Ordinal) + upTo.Length;
        var source = new ShortCountSource(file, (offset, held) =>
            offset > dataStart && offset < edge - before && offset + held > edge ? (int)(edge - offset)
            : offset == edge - PdfFileReader.EndStreamSearchOverlap && then > 0 ? then
            : held);

        HeaderEnding(source, PdfReaderOptions.Default).Should().Be(HeaderEnding(PdfFileSource.FromMemory(file), PdfReaderOptions.Default));
        source.ShortReads.Should().BePositive();
    }

    [Theory]
    [InlineData("\n", 11)]
    [InlineData("\n", 12)]
    [InlineData("\n", 40)]
    [InlineData("\r\n", 11)]
    [InlineData("\r\n", 12)]
    [InlineData("\r\n", 40)]
    public void An_endstream_past_the_window_ends_the_data_alike_through_reads_a_source_cuts_short_to_more_bytes_than_the_overlap(
        string endOfLine, int cap)
    {
        // Object 5 declares a length past the file, and its endstream, which a line feed or a carriage return and a line
        // feed precede, lies past the window, through a source whose reads that start in the data give at most cap bytes,
        // before the end of the file (#52). A read of more bytes than the overlap, short or not, makes the next repeat the
        // overlap whole, so the read that first holds the keyword whole holds the end of line before it too: the data ends
        // where whole reads end it, wherever the reads fall about the keyword. One of no more bytes than the overlap repeats
        // less of it, and what then follows is short reads' to settle (#52), not held here: reads of 10 bytes leave the
        // carriage return of the pair in the data, reads of 9 the line feed as well, and reads shorter than the keyword miss
        // it, the data then running to the object's endobj, or, in reads of fewer than four bytes, which never hold obj and
        // the byte after it, past the next object's header to that object's endobj, which the reader takes for its own.
        // Object 6 is long enough that the file's last 4,096 bytes, which hold its startxref, lie past the reads cut short.
        var header = endOfLine + "endstream\nendobj\n12 0 obj";
        var windowEdge = Window - LostEndPrefix.Length;

        for (var filler = windowEdge + 30; filler < windowEdge + 60; filler++)
        {
            var file = HeaderFile(header, filler, padding: PdfFileReader.TailSearchLength);
            var dataStart = DataStartIn(file);
            var source = new ShortCountSource(file, (offset, held) =>
                offset > dataStart && offset < dataStart + filler + header.Length ? Math.Min(held, cap) : held);
            var whole = HeaderEnding(PdfFileSource.FromMemory(file), PdfReaderOptions.Default);

            HeaderEnding(source, PdfReaderOptions.Default).Should().Be(whole, "the filler is {0} bytes", filler);
            whole.Length.Should().Be(filler, "the filler is {0} bytes", filler);
            source.ShortReads.Should().BePositive("the filler is {0} bytes", filler);
        }
    }

    [Theory]
    [InlineData(512)]
    [InlineData(1024)]
    [InlineData(4096)]
    public void An_endstream_a_comment_between_a_header_s_tokens_holds_is_decided_alike_through_a_source_that_reads_by_blocks(int block)
    {
        // As above, through a source whose reads stop at the end of the block they start in, as one over a store of blocks
        // may (#52), the header's obj two bytes before a block ends: the reads that end there start a byte apart, and the
        // first past the block's end starts past obj's first byte. The reads at the end of the file, cut short too, leave
        // the startxref unread, and the index is rebuilt as the document opens, which reads the stream then.
        const string Header = "\nendobj\n12 % endstream\n0 obj";
        var obj = DataStartIn(HeaderFile(Header, 0)) + Header.LastIndexOf("obj", StringComparison.Ordinal);
        var filler = 20_000 + (((block - 2 - ((obj + 20_000) % block)) + block) % block);
        var file = HeaderFile(Header, filler);
        var source = new ShortCountSource(file, (offset, held) => (int)Math.Min(held, block - (offset % block)));

        HeaderEnding(source, PdfReaderOptions.Default).Should().Be(HeaderEnding(PdfFileSource.FromMemory(file), PdfReaderOptions.Default));
        ((obj + filler) % block).Should().Be(block - 2);
    }

    [Theory]
    [InlineData("\nAAAA % endstream\n0 obj", 8, true)]
    [InlineData("\n/Name % endstream\n12 0 obj", 9, true)]
    [InlineData("\n12 % endstream\n0 0 obj", 6, true)]
    [InlineData("\n12 % endstream\n5 0 obj", 6, true)]
    [InlineData("\n12 % endstream\n0 abc\n12 0 obj", 6, true)]
    [InlineData("\n12 % endstream\nendobj\n12 0 obj", 6, false)]
    [InlineData("\n12 % endstream\n(0) obj", 6, true)]
    [InlineData("\n12 % endstream\n0 objx\n12 0 obj", 6, true)]
    [InlineData("\n12 % endstream\n0 obi\n12 0 obj", 6, true)]
    [InlineData("\n12 % endstream\n0 oxobj\n12 0 obj", 6, true)]
    [InlineData("\n12 % endstream\n0\n", 6, true)]
    [InlineData("\n12 (% endstream\n0 obj", 7, true)]
    [InlineData("\nendstream 12 0\nobj", 0, true)]
    public void An_endstream_in_a_comment_ends_the_data_where_no_header_that_starts_before_it_ends_past_it(
        string header, int past, bool endObjMissing)
    {
        // As above, but nothing after the comment's line ends a header that starts before the endstream: the line's tokens
        // end in a keyword or a name, a second number — which starts a header past the endstream —, a keyword or a string
        // follows the first, an obj a regular byte follows, a keyword in its place starts with an o and is three bytes
        // long or ends in obj, or the first number is the last token before the end of the object. An endstream in a
        // string, or one that is a token, is in no comment, and a header after it starts past it. The endstream, the first
        // of the data, ends it, wherever the reads part what follows, and its object's endobj is judged by what follows it.
        foreach (var filler in new[] { 100, 20_000, Window - LostEndPrefix.Length - header.Length + 6 })
        {
            var ending = HeaderEnding(header, filler, null);

            ending.Length.Should().Be(filler + past, "the filler is {0} bytes", filler);
            ending.Diagnostic.Should().StartWith(PdfDiagnosticCodes.StreamLengthInvalid + ":", "the filler is {0} bytes", filler);
            ending.EndObjMissing.Should().Be(endObjMissing, "the filler is {0} bytes", filler);
        }
    }

    [Theory]
    [InlineData("\nendobj\n12 % ", 0, true)]
    [InlineData("\n5 12 % ", 3, false)]
    public void An_endobj_a_long_comment_of_a_header_holds_changes_nothing_wherever_the_reads_after_its_number_end(
        string before, int past, bool ended)
    {
        // As above, but the comment runs on for 40,000 bytes, the header's numbers read long before it ends: two reads past
        // the window carry them, and the third decides the header. The second read takes in the comment's endobj, or stops
        // before it, where text after the endobj leaves the header to the next read; the tail is taken as the copy the first
        // read kept, and the second kept again, where the header's number starts.
        var header = before + new string('c', 40_000) + " endobj " + new string('c', 16) + "\n0 obj";
        var windowEdge = Window - LostEndPrefix.Length;
        var size = PdfFileReader.EndStreamSearchFirstRead(windowEdge);
        var secondRead = windowEdge - (2 * PdfFileReader.EndStreamSearchOverlap) + size;
        var secondReadEdge = secondRead + Math.Min(2 * size, PdfFileReader.EndStreamSearchChunk);
        var keyword = header.LastIndexOf("endobj", StringComparison.Ordinal);

        for (var filler = secondReadEdge - keyword - 36; filler <= secondReadEdge - keyword - 8; filler++)
        {
            var ending = HeaderEnding(header, filler, null);

            ending.Length.Should().Be(filler + past, "the filler is {0} bytes", filler);
            ending.EndObjMissing.Should().Be(!ended, "the filler is {0} bytes", filler);
            ending.RuleFires.Should().Be(!ended, "the filler is {0} bytes", filler);
        }
    }

    [Fact]
    public void An_endobj_a_comment_holds_changes_nothing_when_the_header_s_number_starts_where_a_read_does()
    {
        // As above, the header's number where the first read of the file past the window starts, or a byte either side of
        // it, and its comment as long as puts the comment's endobj in that read and leaves the header to the next: the copy
        // of the tail kept where the number starts is the one taken before that read reads on.
        var windowEdge = Window - LostEndPrefix.Length;
        var firstRead = windowEdge - PdfFileReader.EndStreamSearchOverlap;
        var firstReadEdge = firstRead + PdfFileReader.EndStreamSearchFirstRead(windowEdge);
        const string Before = "\nendobj\n12 % ";
        var after = " endobj " + new string('c', 16) + "\n0 obj";

        for (var shift = -1; shift <= 1; shift++)
        {
            var filler = firstRead - Before.Length + "12 % ".Length + shift;

            for (var comment = firstReadEdge - filler - Before.Length - 40; comment <= firstReadEdge - filler - Before.Length - 10; comment++)
            {
                var ending = HeaderEnding(Before + new string('c', comment) + after, filler, null);

                ending.Length.Should().Be(filler, "the number is {0} bytes off the read's start, the comment {1} bytes long", shift, comment);
                ending.EndObjMissing.Should().BeFalse("the number is {0} bytes off the read's start, the comment {1} bytes long", shift, comment);
            }
        }
    }

    [Fact]
    public void An_object_whose_header_lies_past_the_window_is_read_where_the_index_says()
    {
        // The index points at white space that runs past the 8 KB window before the object's header: the
        // header the edge cut is read again in a larger window, not searched for nearby and then rebuilt.
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var padded = text.Length;
        text.Append(' ', Window + 100).Append("3 0 obj\n(padded)\nendobj\n");
        var xref = text.Length;
        text.Append("xref\n0 4\n0000000000 65535 f\r\n")
            .Append(CultureInfo.InvariantCulture, $"{catalog:D10} 00000 n\r\n{pages:D10} 00000 n\r\n{padded:D10} 00000 n\r\n")
            .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text.ToString()));

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(40)]
    [InlineData(15_000)]
    public void A_stream_the_end_of_the_file_cuts_short_is_reported_once(int kept)
    {
        // A declared length the file cannot hold is no longer taken as it is and quietly shortened: a window
        // that reaches the end of the file finds no "endstream", and says the stream was cut.
        var complete = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
            "2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n" +
            "3 0 obj << /Length 20000 >>\nstream\n" + new string('d', 20000) + "\nendstream\nendobj\n");
        var dataStart = Encoding.ASCII.GetString(complete).IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;

        using var document = new PdfReader().Open(complete.AsMemory(0, dataStart + kept));
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();

        stream.GetRawBytes().Length.Should().Be(kept);
        document.Diagnostics.Where(d => d.Code.StartsWith("stream.", StringComparison.Ordinal))
            .Should().ContainSingle()
            .Which.Code.Should().Be(PdfDiagnosticCodes.StreamTruncated);
    }

    [Fact]
    public void A_stream_whose_length_the_file_cannot_hold_is_read_to_its_endstream()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(ObjectNumber, "<< /Length 999999 >>\nstream\nshort\nendstream")
            .WithObject(6, "(" + new string('p', 3 * Window) + ")")
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader().Open(bytes);
        var stream = document.GetObject(new PdfObjectId(ObjectNumber)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("short");
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCodes.StreamLengthInvalid);
    }

    [Fact]
    public void A_stream_the_file_cuts_short_keeps_its_declared_length_without_asking_the_source_past_its_end()
    {
        // The file ends inside "endstream". The reader asks the file for the bytes after the data, and a
        // source may refuse a read that runs past its end: it must be asked only for the six there are. No endstream
        // nor endobj follows the declared length, which ends before the end of the file: it is kept, and reported (#174).
        var bytes = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
            "2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n" +
            "3 0 obj << /Length 5 >> stream\nhello\nendst");

        using var document = new PdfReader().Open(new StrictCountingSource(bytes), ownsSource: true);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("hello");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCodes.StreamLengthInvalid).Which.Message.Should().Be(
            "The stream declared 5 bytes, and no endstream follows them before the end of the file; the declared length is kept.");
    }

    /// <summary>
    /// Reads object 5 of a document built around <paramref name="body"/>, and compares it with what the
    /// parser makes of the same bytes when it sees all of them at once: the same object, and the same
    /// diagnostics. Returns null when they agree, and what differs otherwise.
    /// </summary>
    internal static string? ReadAndCompare(string body)
    {
        var whole = new PdfDiagnostics();
        var expected = Canonical(new PdfObjectParser(Encoding.Latin1.GetBytes(body), diagnostics: whole).ParseObject());

        // Through a source that refuses any read past its end, which is all the reader may ever ask for.
        using var document = new PdfReader().Open(new StrictCountingSource(Document(body)), ownsSource: true);
        var actual = Canonical(document.GetObject(new PdfObjectId(ObjectNumber)));

        if (actual != expected)
        {
            return $"read {Shorten(actual)}, expected {Shorten(expected)}";
        }

        var reported = string.Join("; ", document.Diagnostics.Select(d => d.Code));
        var seen = string.Join("; ", whole.Select(d => d.Code));

        return reported == seen ? null : $"reported [{reported}], where the whole object gives [{seen}]";
    }

    /// <summary>What comes before the data of the stream <see cref="HeaderEnding"/> reads: its header, a length past the file, the keyword.</summary>
    private const string LostEndPrefix = "5 0 obj\n<< /Length 9999999 >>\nstream\n";

    /// <summary>
    /// Reads object 5, a stream that lost its <c>endstream</c>, whose data is <paramref name="filler"/> bytes and then
    /// <paramref name="header"/>, a header no index places — unless <paramref name="placed"/> says the index places object 12
    /// where the header's first <c>12</c> starts, which then reads as the string its header begins —, under an object guard
    /// of <paramref name="guard"/> bytes or the default: what its data ends at — its length, what the report says of it,
    /// from the colon on, under its code —, whether the reader judges its <c>endobj</c> missing, and whether the validator
    /// does, the catalog naming it.
    /// </summary>
    private static (int Length, string Diagnostic, bool EndObjMissing, bool RuleFires) HeaderEnding(
        string header, int filler, int? guard, bool placed = false)
    {
        var options = guard is { } bytes
            ? PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = bytes } }
            : PdfReaderOptions.Default;

        return HeaderEnding(PdfFileSource.FromMemory(HeaderFile(header, filler, placed)), options, placed);
    }

    /// <summary>
    /// Reads object 5 of a file <see cref="HeaderFile"/> wrote, through <paramref name="source"/>, under
    /// <paramref name="options"/>, as <see cref="HeaderEnding(string, int, int?, bool)"/> says, object 12 included.
    /// </summary>
    private static (int Length, string Diagnostic, bool EndObjMissing, bool RuleFires) HeaderEnding(
        PdfFileSource source, PdfReaderOptions options, bool placed = false)
    {
        using var document = new PdfReader(options).Open(source, ownsSource: true);

        var length = document.GetObject(new PdfObjectId(ObjectNumber)).AsStream().Required().RawLength;
        var reported = document.Diagnostics.Single(d => d.Code is PdfDiagnosticCodes.StreamTruncated or PdfDiagnosticCodes.StreamLengthInvalid);
        var message = reported.Message;
        var colon = message.IndexOfAny([':', ';']);

        if (placed)
        {
            document.GetObject(new PdfObjectId(12)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("twelve");
        }

        return (
            length,
            reported.Code + ":" + message[(colon + 1)..],
            document.Reader.IsEndObjMissing(ObjectNumber, out _),
            new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.ObjectEndObjMissing));
    }

    /// <summary>
    /// Writes the file <see cref="HeaderEnding(string, int, int?, bool)"/> reads: object 5, a stream that lost its
    /// <c>endstream</c>, whose data is <paramref name="filler"/> bytes and then <paramref name="header"/>, then object 6, a
    /// string of <paramref name="padding"/> bytes, or <c>(six)</c> where that is 0; the index places object 12 where the
    /// header's first <c>12</c> starts where <paramref name="placed"/> says so.
    /// </summary>
    private static byte[] HeaderFile(string header, int filler, bool placed = false, int padding = 0)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 5 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[ObjectNumber] = file.Position;

        if (placed)
        {
            rows[12] = file.Position + LostEndPrefix.Length + filler + header.IndexOf("12", StringComparison.Ordinal);
        }

        file.Raw(LostEndPrefix + new string('A', filler) + header + "\n(twelve)\nendobj\n");
        rows[6] = padding > 0 ? file.Padding(6, padding) : file.Object(6, "(six)");
        file.Table(placed ? 13 : 7, rows, placed ? "/Size 13 /Root 1 0 R" : "/Size 7 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>Gives where the data of the stream a file <see cref="HeaderFile"/> wrote starts.</summary>
    private static int DataStartIn(byte[] file) =>
        Encoding.Latin1.GetString(file).IndexOf(LostEndPrefix, StringComparison.Ordinal) + LostEndPrefix.Length;

    private static byte[] Document(string body) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(ObjectNumber, body)
            .BuildClassic(rootNumber: 1);

    /// <summary>What <see cref="TestPdfBuilder"/> writes before an object's body.</summary>
    private static string Header(int number) => $"{number} 0 obj\n";

    private static int DataStart(int dataEnd) =>
        Header(ObjectNumber).Length + StreamPrefix(dataEnd).Length;

    private static string StreamPrefix(int dataEnd)
    {
        // The declared length depends on where the data starts, which depends on how many digits the
        // length has: four for every window this test uses.
        var guess = $"<< /Length {dataEnd:D4} >>\nstream\n";
        var length = dataEnd - Header(ObjectNumber).Length - guess.Length;
        return $"<< /Length {length:D4} >>\nstream\n";
    }

    /// <summary>A stream whose data ends <paramref name="dataEnd"/> bytes into its object.</summary>
    private static string StreamEndingAt(int dataEnd, string endOfLine)
    {
        var prefix = StreamPrefix(dataEnd);
        var length = dataEnd - Header(ObjectNumber).Length - prefix.Length;
        var data = new StringBuilder(length);

        for (var i = 0; i < length; i++)
        {
            data.Append((char)('a' + (i % 26)));
        }

        return prefix + data + endOfLine + "endstream";
    }

    /// <summary>
    /// A classic table of 3,272 entries in two subsections, then its trailer, with rows of the standard
    /// twenty bytes. <paramref name="shift"/> spaces after the first subsection's header move everything
    /// after it, one byte each; the region is from the first subsection's last two rows to the trailer's end.
    /// An <paramref name="anomalous"/> trailer holds a key that is not a name.
    /// </summary>
    private static (byte[] Bytes, int XRefOffset, int RegionStart, int RegionEnd, int Size) LongTable(int shift, bool anomalous)
    {
        const int First = 3270;
        const int Second = 2;
        var size = First + Second;
        var text = new StringBuilder();

        text.Append("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        var xref = text.Length;
        text.Append("xref\n0 ").Append(First).Append(' ', shift + 1).Append('\n');
        text.Append("0000000000 65535 f\r\n");
        text.Append(CultureInfo.InvariantCulture, $"{catalog:D10} 00000 n\r\n");
        text.Append(CultureInfo.InvariantCulture, $"{pages:D10} 00000 n\r\n");

        for (var i = 3; i < First; i++)
        {
            text.Append("0000000000 00000 f\r\n");
        }

        var regionStart = text.Length - 40;
        text.Append(First).Append(' ').Append(Second).Append('\n');
        text.Append("0000000000 00000 f\r\n0000000000 00000 f\r\n");
        text.Append("trailer\n<< /Size ").Append(size).Append(anomalous ? " 12" : string.Empty).Append(" /Root 1 0 R >>\n");
        var regionEnd = text.Length;
        text.Append("startxref\n").Append(xref).Append("\n%%EOF\n");

        return (Encoding.ASCII.GetBytes(text.ToString()), xref, regionStart, regionEnd, size);
    }

    /// <summary>A row of a cross-reference stream with fields 1, 4 and 2 bytes wide: an object at an offset.</summary>
    private static byte[] XRefRow(int offset) =>
        [1, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0];

    /// <summary>A form of an object that two parses agree on exactly when they found the same object.</summary>
    private static string Canonical(PdfObject value)
    {
        var text = new StringBuilder();
        Write(value, text);
        return text.ToString();

        static void Write(PdfObject value, StringBuilder text)
        {
            switch (value)
            {
                case PdfStream stream:
                    Write(stream.Dictionary, text);
                    text.Append(" stream ").Append(Convert.ToHexString(stream.GetRawBytes().Span));
                    break;

                case PdfDictionary dictionary:
                    text.Append("<<");
                    foreach (var key in dictionary.Keys.OrderBy(k => k.Value, StringComparer.Ordinal))
                    {
                        text.Append(" /").Append(key.Value).Append(' ');
                        Write(dictionary[key]!, text);
                    }

                    text.Append(" >>");
                    break;

                case PdfArray array:
                    text.Append('[');
                    foreach (var item in array)
                    {
                        text.Append(' ');
                        Write(item, text);
                    }

                    text.Append(" ]");
                    break;

                case PdfName name:
                    text.Append("PdfName:/").Append(name.Value);
                    break;

                case PdfString content:
                    text.Append(content.IsHexadecimal ? "<" : "(")
                        .Append(Convert.ToHexString(content.Bytes.Span))
                        .Append(content.IsHexadecimal ? ">" : ")");
                    break;

                default:
                    text.Append(value.GetType().Name).Append(':').Append(value);
                    break;
            }
        }
    }

    [Theory]
    [InlineData("40 % a comment of a hundred bytes ----------------------------------------------------------------\n0 obj", 40, "forty")]
    [InlineData("7 0 obj null endobj 40 % a comment of a hundred bytes ----------------------------------------------------------------\n0 obj", 40, "forty")]
    [InlineData("1000000000000000000000000000000000000000000000000000000000000000000000004 0 obj", 0, null)]
    [InlineData("++40 0 obj", 40, "forty")]
    [InlineData("%%EOF40 0 obj", 40, "forty")]
    [InlineData("abc40 0 obj", 0, null)]
    [InlineData("<<40 0 obj", 40, "forty")]
    [InlineData("<<<40 0 obj", 0, null)]
    // Leading zeros carry the number back past the bytes a piece holds before where its search starts, so that the
    // piece starts inside what the number is glued to.
    [InlineData("%%EOF000000000000000000000000000000000000000000000000000000000000000000000040 0 obj", 40, "forty")]
    [InlineData("abc00000000000000000000000000000000000000000000000000000000000000000000004 0 obj", 0, null)]
    [InlineData("<<0000000000000000000000000000000000000000000000000000000000000000000000040 0 obj", 40, "forty")]
    [InlineData("<<<0000000000000000000000000000000000000000000000000000000000000000000000040 0 obj", 0, null)]
    // A run of < as long carries the piece's start inside it.
    [InlineData("<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<40 0 obj", 40, "forty")]
    [InlineData("<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<40 0 obj", 0, null)]
    public void A_header_across_the_start_of_a_piece_of_the_rebuild_s_scan_is_read_whole_wherever_the_piece_starts(
        string header, int number, string? text)
    {
        // The scan reads the file a megabyte at a time. A header whose walk back from its obj reached the start of a piece
        // was read from there: the 4 of 40, where a comment of a hundred bytes parts the number from the generation, was cut,
        // and object 40 lost; the 1 of a number past any object number was cut, and the run after it read as object 4,
        // which then replaced the file's own. The walk reads on from further back, as far as it takes, so that wherever
        // the piece's start falls in the header, the scan takes what the file holds (#171): a number glued to the end-of-file
        // marker, which a piece may start inside, or to a dictionary's <<, which the lexer pairs from the first < of a run
        // a piece may start inside, and none glued to a word, or to a < left alone, which opens a hex string (#353). A walk
        // that reaches where the object before the header ends, on the header's line, reads it from there as from the start
        // of the data, though that object ended in the piece before. Object 4 is the file's own, written before.
        var probe = Build(header, text, 2);
        var offset = probe.AsSpan().IndexOf(Encoding.Latin1.GetBytes(header));

        // A piece starts a few bytes short of each megabyte: the header is slid across the first megabyte's end.
        for (var start = (1024 * 1024) - 80 - header.Length; start < 1024 * 1024; start += 3)
        {
            var file = Build(header, text, start - offset + 2);
            using var document = new PdfReader().Open(file);

            document.WasRepaired.Should().BeTrue();
            document.GetObject(new PdfObjectId(4)).AsText().Should().Be("real four", $"the header starts at {start}");

            if (number > 0)
            {
                document.GetObject(new PdfObjectId(number)).AsText().Should().Be(text, $"the header starts at {start}");
            }
        }

        static byte[] Build(string header, string? text, int padding) => Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "4 0 obj\n(real four)\nendobj\n%" + new string('-', Math.Max(0, padding - 2)) + "\n"
            + header + "\n(" + (text ?? "big") + ")\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
    }

    [Theory]
    [InlineData("5 0 obj\n<< /Length 24 >>\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n")]
    [InlineData("5 0 obj\n<< /Length 6 0 R >>\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n6 0 obj\n24\nendobj\n")]
    [InlineData("6 0 obj\n24\nendobj\n5 0 obj\n<< /Length 6 0 R >>\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n")]
    [InlineData("5 0 obj\n12 0 R\nendobj\n4 0 obj\n(written again)\nendobj\n")]
    [InlineData("5 0 obj\n<< /A 1 % >> /B 2\n/S (\nsee 4 0 obj (in a string)\n) >>\nendobj\n")]
    [InlineData("5 0 obj\n% objects\n<< /Length 24 >>\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n")]
    // The comment that holds the word objects inside the stream's dictionary, or between the dictionary and stream.
    [InlineData("5 0 obj\n<< % objects\n/Length 24 >>\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n")]
    [InlineData("5 0 obj\n<< /Length 24 >> % objects\nstream\n4 0 obj (in data) endobj\nendstream\nendobj\n")]
    public void An_object_the_end_of_a_piece_of_the_rebuild_s_scan_cuts_is_read_as_one_it_holds_whole(string objects)
    {
        // Object 5 — a stream whose data, which its length an endstream confirms, spells a header, the length direct or
        // held by object 6, after it or before it; a reference; a dictionary whose string spells a header, after a comment
        // that holds >>; a stream whose header a comment that holds the word objects comes after — is slid across the end
        // of the scan's first piece, so that the piece ends inside each of its tokens in turn: the stream keyword after the
        // dictionary, object 6's header, which the scan reads from its piece where the piece holds it and from the file
        // otherwise, the generation of the reference, the comment, past its obj too, which the bytes cut then rather than
        // end as a word (#358). The scan reads a value its piece cuts again from its header, and takes what it takes from a
        // piece that holds the object whole (#171, #363).
        var whole = Read(Build(objects, 2));

        for (var start = (1024 * 1024) - 40 - objects.Length; start < 1024 * 1024; start++)
        {
            var file = Build(objects, 2);
            var offset = file.AsSpan().IndexOf("5 0 obj"u8);
            Read(Build(objects, start - offset + 2)).Should().Be(whole, $"object 5 starts at {start}");
        }

        static string Read(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            document.WasRepaired.Should().BeTrue();
            return $"{document.GetObject(new PdfObjectId(4))} {document.GetObject(new PdfObjectId(5))}";
        }

        static byte[] Build(string objects, int padding) => Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "4 0 obj\n(real four)\nendobj\n%" + new string('-', Math.Max(0, padding - 2)) + "\n"
            + objects + "trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
    }

    [Theory]
    [InlineData("(a\\) ", "4 0 obj (in a string) endobj)", "real four")]
    [InlineData("%%EOF", "4 0 obj (after the marker) endobj", "after the marker")]
    public void A_line_between_objects_hides_the_same_headers_wherever_a_piece_of_the_rebuild_s_scan_starts(
        string opening, string header, string text)
    {
        // A line between objects opens with a string whose parenthesis an escape keeps open, or with the end-of-file marker
        // %%EOF, a comment that ends with itself, and holds a header a hundred spaces on. The sweep that tells a header in a
        // comment or a string stopped at a byte chosen by where the next piece started, and the next sweep went on from
        // there: from the parenthesis the escape takes, which then closed the string, or from the second % of the marker,
        // which then opened a comment. The sweep goes on from where the bytes it read end, an escape's or a marker's whole,
        // and wherever a piece starts, the line hides what it hides (#171). Object 4 is the file's own, written before.
        var line = opening + new string(' ', 100) + header;
        var probe = Build(line, 2);
        var offset = probe.AsSpan().IndexOf(Encoding.Latin1.GetBytes(line));

        // A piece starts a few dozen bytes short of the first megabyte's end: the line's opening is slid across it.
        for (var start = (1024 * 1024) - 160; start < (1024 * 1024) - 40; start++)
        {
            var file = Build(line, start - offset + 2);
            using var document = new PdfReader().Open(file);

            document.WasRepaired.Should().BeTrue();
            document.GetObject(new PdfObjectId(4)).AsText().Should().Be(text, $"the line starts at {start}");
        }

        static byte[] Build(string line, int padding) => Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "4 0 obj\n(real four)\nendobj\n%" + new string('-', Math.Max(0, padding - 2)) + "\n"
            + line + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
    }

    [Theory]
    [InlineData(784_056)]
    [InlineData(785_356)]
    public void A_stream_s_data_spells_no_object_whatever_piece_of_the_rebuild_s_scan_ends_a_stretch_the_memo_s_reads_cross(int padding)
    {
        // A file of 4,000,000 bytes with no table. 43 stream headers, each the first bytes of the data of the one before,
        // have direct lengths that all end where 262,144 spaces start, which the scan reads through for each to confirm it.
        // Past a comment line of padding, stream 5's indirect /Length names object 6, the first in its data, and no endstream
        // follows; 400,000 bytes after it hold no stream keyword before an intact stream. Stream 20's data spells object 77,
        // and its direct length ends where a million spaces start before its endstream. Whether the read that tells stream
        // 5's data from an intact stream's crosses those 400,000 bytes depends on whether a piece of the scan holds them:
        // with object 6 short of the first mebibyte's end, they cross it, and counted with the reads that confirm lengths
        // they left stream 20 unconfirmed, object 77 taken from its data; 1,300 bytes on, they did not (#361). The reads
        // made for the memo's kinds have a budget of their own, and data the scan cannot confirm once the confirmations' is
        // spent is read up to its first endstream, nothing taken there: object 77 is not taken at either padding.
        const string Head = "8 0 obj << /Length 0000000 >> stream\n";
        var text = new StringBuilder("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n");
        var first = text.Length;
        var run = first + (43 * Head.Length);

        for (var i = 0; i < 43; i++)
        {
            var length = run - (first + ((i + 1) * Head.Length));
            text.Append(Head.Replace("0000000", length.ToString("D7", CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }

        text.Append(' ', 262_144).Append("endobj\n%").Append('x', padding - 2).Append('\n')
            .Append("5 0 obj << /Length 6 0 R >> stream\n6 0 obj 2 endobj\n").Append('y', 400_000).Append('\n')
            .Append("9 0 obj << /Length 3 >> stream\nabc\nendstream\nendobj\n")
            .Append("20 0 obj << /Length 24 >> stream\n77 0 obj\n(inner)\nendobj\n").Append(' ', 1_000_000).Append("\nendstream\nendobj\n");
        const string Tail = "trailer << /Size 78 /Root 1 0 R >>\n%%EOF\n";
        text.Append('\n').Append(' ', 4_000_000 - text.Length - Tail.Length - 1).Append(Tail);
        var file = Encoding.Latin1.GetBytes(text.ToString());

        using var document = new PdfReader().Open(file);

        (file.AsSpan().IndexOf("6 0 obj 2"u8) < 1024 * 1024).Should().Be(padding == 784_056, "object 6 lies in the first piece at the shorter padding");
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(77)).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(new PdfObjectId(9)).AsStream().Required().GetRawBytes().Length.Should().Be(3);
    }

    [Theory]
    [InlineData("3\n% 9 0 obj\n0 obj", "three")]
    [InlineData("3 % trailer\n0 obj", "three")]
    [InlineData("3 0 % trailer\nobj", "three")]
    [InlineData("(a\\\n3 % trailer\n0 obj", "old three")]
    [InlineData("(a\\\n3 % trailer \\\n0 obj \\\n3 % trailer\n0 obj", "old three")]
    [InlineData("3 % 9 0 obj \\\n0 obj << /A %%EOF (\\\n>> endobj 3 % 9 0 obj \\\n0 obj", "three")]
    public void A_header_whose_tokens_a_comment_holding_a_header_or_a_trailer_parts_is_taken_wherever_a_piece_of_the_rebuild_s_scan_starts(
        string header, string three)
    {
        // Object 3's header has its tokens parted by a comment that holds object 9's header or a trailer keyword. The scan
        // meets the keyword in the comment first, and its sweep moves into the comment, which hides it; the walk from object
        // 3's obj then reads a header that starts before where the sweep stands, which the sweep's own state, a comment's,
        // hid. A position the sweep has passed is judged from its own line (#358), wherever the piece's start falls in the
        // header: a line a string runs on to over an end of line a backslash comes right before is the line before's too,
        // and that string hides the number, the second header it runs on to as well; past an object the scan took on that
        // line, from where that object ends, whatever a sweep from the line's start would stand in there. Objects 3 and 9
        // are written before.
        var probe = Build(header, 2);
        var offset = probe.AsSpan().IndexOf(Encoding.Latin1.GetBytes(header));

        for (var start = (1024 * 1024) - 80 - header.Length; start < 1024 * 1024; start += 3)
        {
            var file = Build(header, start - offset + 2);
            using var document = new PdfReader().Open(file);

            document.WasRepaired.Should().BeTrue();
            document.GetObject(new PdfObjectId(3)).AsText().Should().Be(three, $"the header starts at {start}");
            document.GetObject(new PdfObjectId(9)).AsText().Should().Be("real nine", $"the header starts at {start}");
        }

        static byte[] Build(string header, int padding) => Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "3 0 obj\n(old three)\nendobj\n9 0 obj\n(real nine)\nendobj\n%" + new string('-', Math.Max(0, padding - 2)) + "\n"
            + header + "\n(three)\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_header_whose_line_runs_back_past_MaxObjectLength_to_the_object_before_it_is_read_wherever_a_piece_of_the_rebuild_s_scan_starts(
        bool acrossThePieceStart)
    {
        // Object 5's number comes after 5,000 spaces on the line after object 4's endobj, under a MaxObjectLength of 4 KB, and
        // its generation on the next line: the walk back from its obj reads the number's line to its start. Where object 4
        // ends in the header's piece, the walk read the line from there, however long; where it ends in the piece before,
        // the walk back from the later piece stopped at MaxObjectLength, and object 5 was lost. It reads as far as where
        // the object before ends, as within one piece (#358).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (acrossThePieceStart)
        {
            file.Raw("%" + new string('-', (1024 * 1024) - 3000 - (int)file.Position) + "\n");
        }

        file.Object(4, "(four)");
        file.Raw(new string(' ', 5000) + "5\n0 obj\n(five)\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var bytes = file.Bytes;
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = new PdfReader(options).Open(bytes);

        (bytes.AsSpan().IndexOf("5\n0 obj"u8) > 1024 * 1024).Should().Be(acrossThePieceStart, "the header lies past the first piece only then");
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("five");
        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("four");
    }

    [Theory]
    [InlineData(0, true, "three")]
    [InlineData(66_000, false, "three")]
    [InlineData(66_000, true, "old three")]
    public void A_header_judged_from_its_own_line_is_judged_from_where_the_source_gives_the_search_for_the_line_s_start_short(
        int stringLength, bool shortRead, string three)
    {
        // Object 3's header has its tokens parted by a comment that holds a trailer keyword, and starts 100 bytes past the
        // start of the rebuild's scan's second piece, after a comment line a mebibyte long, or at the end of a line that a
        // string of 66,000 bytes holding a % opens: the search for the start of the header's line reads back from the file,
        // 64 KB at a time. Where the source gives its first read short, the search ends where that read starts (#52), and
        // the header is judged from there as from its line's start: inside the string, whose % then hides it.
        const string Header = "3 % trailer\n0 obj";
        var before = stringLength == 0 ? string.Empty : "(" + new string('a', stringLength) + "% b) ";
        var probe = Build(2, before);
        var offset = probe.AsSpan().IndexOf(Encoding.Latin1.GetBytes(Header));
        var file = Build((1024 * 1024) + 100 - offset + 2, before);
        var at = file.AsSpan().IndexOf(Encoding.Latin1.GetBytes(Header));
        using var source = new ShortCountSource(
            file, (read, held) => shortRead && read == at - PdfFileReader.EndStreamSearchChunk - 1 ? held / 2 : held);
        using var document = new PdfReader().Open(source, ownsSource: false);

        (source.ShortReads > 0).Should().Be(shortRead);
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be(three);
        document.GetObject(new PdfObjectId(9)).AsText().Should().Be("real nine");

        static byte[] Build(int padding, string before) => Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"
            + "3 0 obj\n(old three)\nendobj\n9 0 obj\n(real nine)\nendobj\n%" + new string('-', Math.Max(0, padding - 2)) + "\n"
            + before + Header + "\n(three)\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
    }

    [Fact]
    public void A_header_judged_from_its_own_line_is_read_from_the_end_of_line_the_file_starts_with()
    {
        // The file starts with an end of line, then object 3's header, its tokens parted by a comment that holds a trailer
        // keyword, and no %PDF- line: the search for the start of the header's line reads back to the file's first byte,
        // which ends the line before it (#358).
        var file = Encoding.Latin1.GetBytes(
            "\n3 % trailer\n0 obj\n(three)\nendobj\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
            + "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");
    }

    [Fact]
    public void A_header_judged_from_its_own_line_is_read_from_the_bytes_the_scan_s_piece_holds_up_to_its_first_byte()
    {
        // The file starts with a string of 65,536 bytes that holds a %, then object 3's header, its tokens parted by a
        // comment that holds a trailer keyword, and no %PDF- line: the search for the start of the header's line reads back
        // to the file's first byte, which the scan's first piece holds, and judges the header from there, the string closed
        // before it. A source that would give that read short again, read from the file, changes nothing (#52, #358).
        var file = Encoding.Latin1.GetBytes(
            "(" + new string('a', 65_531) + "% b) 3 % trailer\n0 obj\n(three)\nendobj\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
            + "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var at = file.AsSpan().IndexOf("3 % trailer"u8);
        using var source = new ShortCountSource(file, (read, held) => read == 0 && held == at ? held / 2 : held);
        using var document = new PdfReader().Open(source, ownsSource: false);

        at.Should().Be(PdfFileReader.EndStreamSearchChunk + 1);
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");
    }

    [Fact]
    public void A_read_a_failure_stopped_after_its_first_window_keeps_where_an_earlier_read_found_the_header_s_first_token()
    {
        // Object 3's row holds 30,000 blanks, then 3 0, blanks, and obj ending 70,000 bytes past the row; the reader reads no
        // object past 64 KB, counted from the header's first token. A first read finds that token past the blanks and reads
        // the object whole. A read where the chain places it, stopped by a failing source after its first window, which
        // holds only blanks, must not forget where the first read found the token: a read after it grows its window past
        // the blanks again, and reads the object whole, no guard reached.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var text = new StringBuilder().Append(' ', 30000).Append("3 0");
        text.Append(' ', 70000 - 3 - text.Length).Append("obj\n(three)\nendobj\n");
        file.Raw(text.ToString());
        rows[3] = at;
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        using var source = new FailingAtSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 65536 } }).Open(source, ownsSource: false);
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("three");
        document.Reader.ChainIndex!.TryGet(3, out var entry).Should().BeTrue();

        source.Arm(at, failOn: 2);
        FluentActions.Invoking(() => document.Reader.ReadWhereChainPlaces(3, entry)).Should().Throw<IOException>();
        source.Disarm();

        document.Reader.ReadWhereChainPlaces(3, entry).Should().BeOfType<PdfString>().Which.ToText().Should().Be("three");
        document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>A source that throws on the given read of those starting at an offset, or the byte before it, once armed.</summary>
    private sealed class FailingAtSource(byte[] data) : PdfFileSource
    {
        private long _at = -1;
        private int _failOn;
        private int _count;

        public override long Length => data.Length;

        public void Arm(long at, int failOn)
        {
            _at = at;
            _failOn = failOn;
            _count = 0;
        }

        public void Disarm() => _at = -1;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (_at >= 0 && (offset == _at || offset == _at - 1) && ++_count == _failOn)
            {
                throw new IOException("The source failed.");
            }

            var count = (int)Math.Min(buffer.Length, data.Length - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }

    private static string Shorten(string text) => text.Length <= 200 ? text : text[..100] + " … " + text[^100..];

    private static string Describe(string endOfLine) => endOfLine switch
    {
        "\n" => "LF",
        "\r\n" => "CR LF",
        "\r" => "CR",
        " " => "a space",
        _ => "nothing",
    } + " before endstream";
}
