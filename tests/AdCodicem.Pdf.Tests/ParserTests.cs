using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

public class ParserTests
{
    [Fact]
    public void Parses_the_primitive_values()
    {
        Parse("true").Should().BeSameAs(PdfBoolean.True);
        Parse("false").Should().BeSameAs(PdfBoolean.False);
        Parse("null").Should().BeSameAs(PdfNull.Instance);
        Parse("42").Should().BeOfType<PdfInteger>().Subject.Value.Should().Be(42);
        Parse("3.5").Should().BeOfType<PdfReal>().Subject.Value.Should().Be(3.5);
        Parse("/Type").Should().BeOfType<PdfName>().Subject.Value.Should().Be("Type");
        Parse("(text)").Should().BeOfType<PdfString>().Subject.ToText().Should().Be("text");
    }

    [Fact]
    public void Keeps_whether_a_string_was_written_in_hexadecimal()
    {
        var hexadecimal = Parse("<74657874>").Should().BeOfType<PdfString>().Subject;
        var literal = Parse("(text)").Should().BeOfType<PdfString>().Subject;

        hexadecimal.IsHexadecimal.Should().BeTrue();
        literal.IsHexadecimal.Should().BeFalse();
        hexadecimal.ToText().Should().Be(literal.ToText());
    }

    [Fact]
    public void Parses_an_array()
    {
        var array = Parse("[1 2 /Three (four)]").Should().BeOfType<PdfArray>().Subject;

        array.Count.Should().Be(4);
        array[0].AsInteger().Should().Be(1);
        array[2].AsName()!.Value.Should().Be("Three");
    }

    [Fact]
    public void Parses_a_dictionary()
    {
        var dictionary = Parse("<< /Type /Page /Count 3 /Nested << /A true >> >>").Should().BeOfType<PdfDictionary>().Subject;

        dictionary.IsOfType(PdfName.Page).Should().BeTrue();
        dictionary.GetInteger(PdfName.Count).Should().Be(3);
        dictionary.GetDictionary(PdfName.Get("Nested")).Required();
    }

    [Fact]
    public void Distinguishes_a_reference_from_two_integers()
    {
        var reference = Parse("12 0 R").Should().BeOfType<PdfReference>().Subject;
        reference.Id.Should().Be(new PdfObjectId(12));

        var array = Parse("[1 2]").Should().BeOfType<PdfArray>().Subject;
        array.Count.Should().Be(2);
    }

    [Theory]
    [InlineData("[0 0 R]", 0)]
    [InlineData("[0 65535 R]", 65535)]
    public void Reads_a_reference_to_object_0_as_one_value(string text, int generation)
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        var array = parser.ParseObject().Should().BeOfType<PdfArray>().Subject;

        array.Count.Should().Be(1, "object 0 heads the free list, and a reference to it is one value (ISO 32000-1, 7.5.4)");
        array[0].Should().BeOfType<PdfReference>().Subject.Id.Should().Be(new PdfObjectId(0, generation));
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Keeps_a_dictionary_s_pairs_around_a_reference_to_object_0()
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /Parent 0 0 R /X 1 >>"), diagnostics: diagnostics);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        dictionary.Count.Should().Be(2);
        dictionary.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Subject.Id.Should().Be(new PdfObjectId(0));
        dictionary.GetInteger(PdfName.Get("X")).Should().Be(1);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[3000000000 0 R]", "an object number past int.MaxValue")]
    [InlineData("[4294967301 0 R]", "an object number that would wrap to 5 if narrowed to an int")]
    [InlineData("[-1 0 R]", "a negative object number")]
    [InlineData("[-4294967291 0 R]", "a negative object number that would wrap to 5 if narrowed to an int")]
    [InlineData("[5 -1 R]", "a negative generation")]
    [InlineData("[5 65536 R]", "a generation past 65535")]
    [InlineData("[92233720368547758085 0 R]", "an object number past a long, which once wrapped to 5")]
    [InlineData("[5 92233720368547758080 R]", "a generation past a long, which once wrapped to 0")]
    public void Makes_no_reference_of_numbers_an_object_identifier_cannot_hold(string text, string because)
    {
        var target = new PdfDictionary();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), source: ObjectSourceReturning(new PdfObjectId(5), target));

        var array = parser.ParseObject().Should().BeOfType<PdfArray>().Subject;

        array.Should().NotContain(value => value is PdfReference, because);
        array.Should().NotContain(value => ReferenceEquals(value.Resolve(), target), "nothing in it may lead to object 5");
    }

    [Fact]
    public void Backtracks_when_two_integers_are_not_followed_by_R()
    {
        var array = Parse("[1 2 3]").Should().BeOfType<PdfArray>().Subject;

        array.Count.Should().Be(3);
        array[2].AsInteger().Should().Be(3);
    }

    [Fact]
    public void Reads_an_indirect_object_definition()
    {
        var bytes = Encoding.ASCII.GetBytes("7 0 obj\n<< /Length 0 >>\nendobj\n");
        var parser = new PdfObjectParser(bytes);

        parser.TryReadIndirectObject(out var id, out var value).Should().BeTrue();

        id.Should().Be(new PdfObjectId(7));
        value.Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData("7 0 obj << /A 1 >> % 8 0 obj", "7 0 obj << /A 1 >>")]
    [InlineData("7 0 obj << /A 1 >> endo", "7 0 obj << /A 1 >>")]
    [InlineData("7 0 obj << /A 1 >> strea", "7 0 obj << /A 1 >>")]
    [InlineData("7 0 obj 12 ", "7 0 obj 12")]
    [InlineData("7 0 obj 12 0", "7 0 obj 12")]
    [InlineData("7 0 obj 12 0 R ", "7 0 obj 12 0 R")]
    [InlineData("7 0 obj 12", null)]
    [InlineData("7 0 obj << /A 1", null)]
    [InlineData("7 0 obj (abc", null)]
    [InlineData("7 0 obj [1 2 12 0 ob", null)]
    [InlineData("7 0 obj << /A 1 >> endobj", "7 0 obj << /A 1 >>")]
    [InlineData("7 0 obj << /A 1 >> endobj ", null)]
    public void Gives_where_a_value_read_whole_ends_when_only_what_follows_it_lies_past_the_buffer(string text, string? whole)
    {
        // What the reader needs to keep a value as read rather than read it again in a larger window (#362).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false);

        parser.TryReadIndirectObject(out _, out _).Should().BeTrue();

        parser.WholeValueEnd.Should().Be(whole?.Length ?? -1);
    }

    [Theory]
    [InlineData("7 0 obj\nnull\nendobj\n", 0, 1, 7)]
    [InlineData("  007 0 obj\nnull\nendobj\n", 2, 5, 7)]
    [InlineData("% a note\n+14 0 obj\nnull\nendobj\n", 9, 12, 14)]
    [InlineData("++14 0 obj\nnull\nendobj\n", 0, 4, 14)]
    [InlineData("+-+-014 0 obj\nnull\nendobj\n", 0, 7, 14)]
    public void Gives_where_an_object_header_starts_and_where_its_number_ends_past_the_signs_and_the_digits_it_is_written_with(
        string text, int start, int numberEnd, int number)
    {
        // The lexer reads a run of signs with the number as one token, the first sign deciding: the header starts at the
        // first sign, and the number ends past its digits, leading zeros among them (#327, #332).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text));

        parser.TryReadIndirectObject(out var id, out _).Should().BeTrue();

        id.Should().Be(new PdfObjectId(number));
        parser.HeaderStart.Should().Be(start);
        parser.HeaderNumberEnd.Should().Be(numberEnd);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Takes_an_obj_the_end_of_the_buffer_reaches_for_the_keyword_only_where_the_file_says_it_ends_there(bool? endsTokens, bool read)
    {
        // "5 0 obj" ends at the end of a buffer that is no end of the data: the file may go on "5 0 objx", which no header is.
        // Where the file says the keyword ends there, the header is read; where it goes on, or nothing says, the header is
        // undecided and a larger buffer asked for, so that whether a place holds a header does not depend on the window it was
        // read in (#452). Either way the buffer ended before the value, or before the keyword was known.
        var parser = new PdfObjectParser(
            "5 0 obj"u8.ToArray(), endsData: false, fileEdge: endsTokens is { } ends ? new FixedEdge(ends) : null);

        parser.TryReadIndirectObject(out _, out _).Should().Be(read);
        parser.IsTruncated.Should().BeTrue();
    }

    [Theory]
    [InlineData("7 0 obj", false, false)]
    [InlineData("7 0 obj\n   ", false, true)]
    [InlineData("7 0 obj\n% a comment that runs on", false, true)]
    [InlineData("7 0 obj\n<", false, true)]
    [InlineData("7 0 obj\n<<", false, false)]
    [InlineData("7 0 obj\n<4", false, false)]
    [InlineData("7 0 obj\n< ", false, false)]
    [InlineData("7 0 obj\n<< /Type /XRef", false, false)]
    [InlineData("7 0 obj\nnull   ", false, false)]
    [InlineData("7 0 obj\n12", false, false)]
    [InlineData("7 0 obj\n(", false, false)]
    [InlineData("7 0 obj\n   ", true, false)]
    [InlineData("7 0 obj\n<", true, false)]
    [InlineData("7 0", false, false)]
    public void Says_whether_the_end_of_the_buffer_came_before_an_object_s_value_said_what_it_is(string text, bool endsData, bool cut)
    {
        // A buffer that does not end the data, past a header read whole, may end before any byte of the value — white space
        // or a comment running on to its end —, or right after a < that may open a dictionary past it: what the value is lies
        // past the end. Any other first byte starts what is no dictionary however it goes on, and bytes that end the data cut
        // nothing; a header the end cuts reads no object — an obj the end reaches among them, which may be the start of a
        // longer keyword (#452).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: endsData);

        parser.TryReadIndirectObject(out _, out _);

        parser.ValueKindCut.Should().Be(cut);
    }

    [Theory]
    [InlineData("0 0 obj\nnull\nendobj\n")]
    [InlineData("3000000000 0 obj\nnull\nendobj\n")]
    [InlineData("7 -1 obj\nnull\nendobj\n")]
    [InlineData("7 65536 obj\nnull\nendobj\n")]
    [InlineData("7 0.5 obj\nnull\nendobj\n")]
    [InlineData("92233720368547758082 0 obj\nnull\nendobj\n")]
    [InlineData("4 92233720368547758080 obj\nnull\nendobj\n")]
    public void Refuses_an_object_header_whose_number_or_generation_is_out_of_range(string text)
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text));

        parser.TryReadIndirectObject(out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("7 0 ob", true)]
    [InlineData("7 6553", true)]
    [InlineData("0000", true)]
    [InlineData("7 65536 ob", false)]
    [InlineData("7 -1 ob", false)]
    [InlineData("7 0.5 ob", false)]
    [InlineData("0 0 ob", false)]
    public void Asks_for_more_data_only_for_a_header_its_end_cuts_that_no_whole_token_rules_out(string text, bool more)
    {
        // A header the end of the data reaches may be whole in a larger window; one whose number or generation is a whole
        // token no header begins with is none, however large the window (#175).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text));

        parser.TryReadIndirectObject(out _, out _).Should().BeFalse();
        parser.IsTruncated.Should().Be(more);
    }

    [Fact]
    public void Ends_the_containers_an_object_left_open_at_the_next_object_s_header_and_leaves_it_to_be_read()
    {
        // The object lost its ] and its endobj: the next object's header ends the array, and is where the parser stands to
        // read that object (#230).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("[1 2\n6 0 obj\n(six)\nendobj\n"), diagnostics: diagnostics);

        parser.ParseObject().AsArray().Required().Should().HaveCount(2);
        parser.TryReadIndirectObject(out var id, out var value).Should().BeTrue();

        id.Should().Be(new PdfObjectId(6));
        value.Should().BeOfType<PdfString>();
        diagnostics.Should().ContainSingle().Which.Message.Should().Be("An object header came inside an array, which was never closed.");
    }

    [Theory]
    [InlineData("hello\nendobj\n% a note\n6 0 obj\n", 5)]
    [InlineData("hello\nendobj % note endobj\n6 0 obj\n", 5)]
    [InlineData("hello\nendobj\n% a note\nx\n6 0 obj\n", -1)]
    [InlineData("hello endobjx\n6 0 obj\n", -1)]
    [InlineData("helloendobj\n6 0 obj\n", -1)]
    [InlineData("endobj\n6 0 obj\n", 0)]
    [InlineData("hello\n/endobj\n6 0 obj\n", -1)]
    [InlineData("hello\n%endobj\n6 0 obj\n", -1)]
    [InlineData("hello\n)endobj\n6 0 obj\n", 7)]
    [InlineData("hello\n[endobj\n6 0 obj\n", 7)]
    public void Ends_a_stream_s_data_at_its_object_s_endobj_that_only_white_space_and_comments_follow(string data, int length)
    {
        // Parsed alone, a stream with no endstream ends where its object's endobj ends it, a comment after which is white
        // space; a token after it leaves the data running to the next object's header (#174). A solidus or a percent sign
        // right before the keyword makes it part of a name or of a comment that starts there: "/endobj" is a name.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("4 0 obj\n<< /Length 200 >>\nstream\n" + data));

        parser.TryReadIndirectObject(out _, out var value).Should().BeTrue();

        value.AsStream().Required().RawLength.Should().Be(length < 0 ? data.IndexOf("6 0 obj", StringComparison.Ordinal) : length);
    }

    [Theory]
    [InlineData("<< /Length 5 >>", "hello\r\nends   tream\rendobj\n6 0 obj\n", 5)]
    [InlineData("<< /Length 5 >>", "hello\nendam\nendobj", 5)]
    [InlineData("<< /Length 5 >>", "hello\r\nXnds   tream\rendobj\n6 0 obj\n", 5)]
    [InlineData("<< /Length 5 >>", "hellondstream\rendobj", 5)]
    [InlineData("<< /Length 5 >>", "hello\r\nXnds   treaX\rendobj\n6 0 obj\n", 19)]
    [InlineData("<< >>", "hello\r\nendam\rendobj", 12)]
    public void Keeps_a_declared_length_that_what_is_left_of_a_damaged_endstream_parts_from_its_object_s_endobj(
        string dictionary, string data, int length)
    {
        // Parsed alone, as the reader reads it: a line between the declared length and the object's endobj that keeps the
        // keyword's first bytes or its last is what is left of its endstream, and the declared length is kept; any other is
        // data, and with no length, the line is too.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("4 0 obj\n" + dictionary + "\nstream\n" + data));

        parser.TryReadIndirectObject(out _, out var value).Should().BeTrue();

        value.AsStream().Required().RawLength.Should().Be(length);
    }

    [Theory]
    [InlineData("4 0 obj\n<< /Length 3 >>\nstream")]
    [InlineData("4 0 obj\n<< /Length 3 >>\nstream\r")]
    public void Leaves_a_stream_whose_window_ends_on_its_keyword_to_a_larger_one(string text)
    {
        // Parsed alone, which no file backs, a buffer that ends on the stream keyword, or on its carriage return, cannot say
        // where the data starts: a larger one says.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false);

        parser.TryReadIndirectObject(out _, out _);

        parser.IsTruncated.Should().BeTrue();
    }

    [Fact]
    public void Leaves_a_stream_with_no_endstream_in_a_window_to_a_larger_one()
    {
        // Parsed alone in a window that is not the end of the data, a stream with no length to confirm, whose endstream and
        // next header lie past the window, asks for a larger one, which may show them.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("4 0 obj\n<< >>\nstream\nabc"), endsData: false);

        parser.TryReadIndirectObject(out _, out _);

        parser.IsTruncated.Should().BeTrue();
    }

    [Theory]
    [InlineData("[", "an array")]
    [InlineData("<< /A ", "a dictionary")]
    public void Ends_a_container_skipped_for_its_depth_at_the_next_object_s_header(string opening, string what)
    {
        // Past the depth the parser follows, the container is skipped by counting brackets: the next object's header ends it,
        // as it ends one the parser follows (#230).
        var text = string.Concat(Enumerable.Repeat(opening, 130)) + "1\n6 0 obj\n";
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitNestingDepth, PdfDiagnosticCode.SyntaxTruncatedObject);
        diagnostics[1].Message.Should().Be(
            $"An object header came inside {what}, which was never closed; the 128 arrays or dictionaries around it were never closed either.");
    }

    [Theory]
    [InlineData("<< /A 1\n6")]
    [InlineData("<< /A 1\n6 0")]
    [InlineData("<< /A 1\n6 0 ")]
    [InlineData("<< /A 1\n6 0 o")]
    [InlineData("<< /A 1\n6 0 ob")]
    [InlineData("<< /A 1\n6 0 obj")]
    [InlineData("<< /A 1 /B\n6 0 obj")]
    [InlineData("<< /A [1\n6 0 obj")]
    public void Tokens_a_window_s_edge_leaves_undecided_as_a_header_are_no_stray_keys(string text)
    {
        // Inside a dictionary, the next object's header the window's edge cuts short: its number and generation were reported
        // as keys that are not names, and kept so wherever no larger window follows, where a larger one reads a header (#230).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false);

        parser.ParseObject().Should().BeOfType<PdfDictionary>();

        parser.IsTruncated.Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[1 2\n6 0 obj", true, 2)]
    [InlineData("[1 2\n6 0 obj ", false, 2)]
    [InlineData("[1 2\n6 0 obj\n", false, 2)]
    public void Takes_an_object_header_a_window_s_edge_reaches_for_none_until_a_larger_window_shows_obj_whole(
        string text, bool more, int count)
    {
        // "obj" the edge reaches may be the start of "objx", no keyword at all: what the window reads is dropped for a larger
        // window, which says (#230). The window ends the array where the header may start, its number no element.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false);

        parser.ParseObject().AsArray().Required().Should().HaveCount(count);
        parser.IsTruncated.Should().Be(more);
    }

    [Theory]
    [InlineData("<< /A [1 << /B 2\n6 0 obj\n", 2)]
    [InlineData("<< /A 1\n6 0 obj\n", 1)]
    [InlineData("<< /A\n6 0 obj\n", 1)]
    public void A_header_where_a_key_or_a_value_is_expected_ends_the_dictionary(string text, int depthOfCut)
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        parser.ParseObject().Should().BeOfType<PdfDictionary>();

        diagnostics.Should().ContainSingle().Which.Position.Should().Be(depthOfCut == 1 ? 0 : text.IndexOf("<< /B", StringComparison.Ordinal));
        parser.IsTruncated.Should().BeFalse();
    }

    [Fact]
    public void A_value_alone_that_is_a_header_s_number_is_an_integer()
    {
        // Outside a container a header ends nothing: "4 0 obj 5 0 obj" holds the integer 5, and its endobj is missing (#230).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("5 0 obj\n"));

        parser.ParseObject().Should().BeOfType<PdfInteger>().Which.Value.Should().Be(5);
    }

    [Fact]
    public void Reads_a_stream_whose_declared_length_is_correct()
    {
        var stream = ParseStream("<< /Length 11 >>\nstream\nHello World\nendstream");

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("Hello World");
    }

    [Fact]
    public void Recovers_a_stream_whose_declared_length_is_wrong()
    {
        var diagnostics = new PdfDiagnostics();
        var stream = ParseStream("<< /Length 3 >>\nstream\nHello World\nendstream", diagnostics);

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("Hello World");
        diagnostics.Contains(PdfDiagnosticCode.StreamLengthInvalid).Should().BeTrue();
    }

    [Theory]
    [InlineData("\nendstream\n", "EndStream")]
    [InlineData("     \n %a comment\r\n\t \fendstream endobj", "EndStream")]
    [InlineData("\nendstream", "Undecided")]
    [InlineData("x\nendstream", "None")]
    [InlineData("\nendstrean", "None")]
    [InlineData("      ", "Undecided")]
    [InlineData("\nendst", "Undecided")]
    [InlineData("\n%a comment the bytes end inside", "Undecided")]
    public void Reads_endstream_after_any_white_space_and_comments_or_says_the_bytes_cannot_tell(string bytes, string expected)
    {
        StreamEnds.ReadEnd(Encoding.ASCII.GetBytes(bytes), reachesEndOfFile: false).Kind.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData("      ")]
    [InlineData("\nendst")]
    [InlineData("\n%a comment the file ends inside")]
    public void Bytes_that_end_the_file_before_endstream_hold_none(string bytes)
    {
        StreamEnds.ReadEnd(Encoding.ASCII.GetBytes(bytes), reachesEndOfFile: true).Kind.Should().Be(StreamEndKind.None);
    }

    [Fact]
    public void Recovers_a_stream_that_never_ends()
    {
        var diagnostics = new PdfDiagnostics();
        var stream = ParseStream("<< /Length 99 >>\nstream\ntruncated", diagnostics);

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("truncated");
        diagnostics.Contains(PdfDiagnosticCode.StreamTruncated).Should().BeTrue();
    }

    [Fact]
    public void A_stream_that_lost_its_endstream_ends_at_its_own_endobj_before_the_next_object()
    {
        // The parser alone stops the search where the reader does, at the first header its bytes hold, and the object's
        // endobj before it ends the data (#174).
        var diagnostics = new PdfDiagnostics();
        var stream = ParseStream("<< /Length 3 >>\nstream\nhello\nendobj\n6 0 obj\n<< /Length 5 >>\nstream\nworld\nendstream\nendobj", diagnostics);

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("hello");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.StreamTruncated);
    }

    [Fact]
    public void A_stream_that_lost_its_endstream_runs_to_the_header_its_bytes_hold_when_no_endobj_precedes_it()
    {
        var diagnostics = new PdfDiagnostics();
        var stream = ParseStream("<< /Length 99 >>\nstream\nhello\n6 0 obj\n<< /Length 5 >>\nstream\nworld\nendstream\nendobj", diagnostics);

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("hello\n");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Theory]
    [InlineData("hello endobj x\n", true)]
    [InlineData("hello x\n", false)]
    public void A_stream_a_window_given_alone_runs_to_a_header_without_its_endobj_unless_its_data_holds_one(
        string data, bool holdsEndObj)
    {
        // A window no reader backs is searched as the reader searches the file: a stream that lost its endstream runs to the
        // header after it, and its object lacks its endobj unless the data taken holds one, which may be the object's own.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("5 0 obj\n<< /Length 99 >>\nstream\n" + data + "6 0 obj\n(six)\nendobj"));

        parser.TryReadIndirectObject(out _, out var value).Should().BeTrue();

        Encoding.ASCII.GetString(value.Should().BeOfType<PdfStream>().Subject.GetRawBytes().Span).Should().Be(data);
        parser.EndObj.Should().Be(holdsEndObj ? EndObjState.Unknown : EndObjState.Absent);
    }

    [Fact]
    public void A_window_given_to_the_parser_alone_that_cannot_say_where_a_stream_ends_asks_for_more()
    {
        // No endstream, no header, no endobj in the window: a larger one may hold them.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /Length 300 >>\nstream\n" + new string('d', 100)), endsData: false);

        parser.ParseObject().Should().BeOfType<PdfStream>();
        parser.IsTruncated.Should().BeTrue();
    }

    [Fact]
    public void Resolves_a_length_given_as_an_indirect_reference()
    {
        var source = ObjectSourceReturning(new PdfObjectId(9), PdfInteger.Create(5));
        var bytes = Encoding.ASCII.GetBytes("<< /Length 9 0 R >>\nstream\nABCDE\nendstream");
        var parser = new PdfObjectParser(bytes, source: source);

        var stream = parser.ParseObject().Should().BeOfType<PdfStream>().Subject;

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("ABCDE");
    }

    [Fact]
    public void Asks_the_object_source_for_an_indirect_length_exactly_once()
    {
        var source = ObjectSourceReturning(new PdfObjectId(9), PdfInteger.Create(5));
        var bytes = Encoding.ASCII.GetBytes("<< /Length 9 0 R >>\nstream\nABCDE\nendstream");
        var parser = new PdfObjectParser(bytes, source: source);

        parser.ParseObject();

        // Resolving a length reaches back into the reader, which is re-entrant and cached. Asking twice
        // would mean the parser re-resolves what it already knows, on the hottest path there is.
        source.Received(1).GetObject(new PdfObjectId(9));
    }

    [Fact]
    public void Reports_a_truncated_object_instead_of_throwing()
    {
        var diagnostics = new PdfDiagnostics();
        var bytes = Encoding.ASCII.GetBytes("<< /Type /Page /Kids [1 0 R");
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics);

        parser.ParseObject().Should().BeOfType<PdfDictionary>();

        parser.IsTruncated.Should().BeTrue();
    }

    [Theory]
    [InlineData(128, 128, false)]
    [InlineData(129, 128, true)]
    [InlineData(200, 200, false)]
    [InlineData(201, 200, true)]
    public void A_container_nested_past_the_parser_s_bound_reads_as_null_and_one_at_it_reads_whole(int levels, int bound, bool cut)
    {
        var diagnostics = new PdfDiagnostics();
        var bytes = Encoding.ASCII.GetBytes(new string('[', levels) + new string(']', levels));
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics, maxDepth: bound);

        Depth(parser.ParseObject()).Should().Be(Math.Min(levels, bound));

        parser.NestingCut.Should().Be(cut);
        parser.CutByStack.Should().BeFalse();
        diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth).Should().Be(cut);

        static int Depth(PdfObject value) => value is PdfArray array ? 1 + (array.Count > 0 ? Depth(array[0]) : 0) : 0;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_container_past_the_bound_is_cut_and_the_first_cut_kept_for_the_reader_when_no_report_is_kept(bool full)
    {
        // Two arrays nested past a bound of four in one object, parsed with no diagnostics, or with diagnostics that keep
        // none: both read as null, each cut counted where diagnostics count it, and the first cut's message is the one the
        // reader throws under ThrowOnLimit.
        var diagnostics = full ? new PdfDiagnostics { Capacity = 0 } : null;
        var bytes = Encoding.ASCII.GetBytes("[[[[[[0]]]]] [[[[[1]]]]]]");
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics, maxDepth: 4);

        var parsed = parser.ParseObject().Should().BeOfType<PdfArray>().Which;

        parsed.Should().HaveCount(2);
        parsed.Select(Depth).Should().Equal(3, 3);

        parser.NestingCut.Should().BeTrue();
        parser.NestingCutAt.Should().Be(4);
        parser.NestingCutMessage.Should().StartWith("An array nested inside 4 others reads as null");
        diagnostics?.SuppressedCount.Should().Be(2);

        static int Depth(PdfObject value) => value is PdfArray array ? 1 + (array.Count > 0 ? Depth(array[0]) : 0) : 0;
    }

    [Fact]
    public void A_container_cut_after_the_first_while_the_record_its_reports_end_in_is_full_is_reported_without_its_message_formatted()
    {
        // Two arrays nested past a bound of four, reported into diagnostics with room of their own that are kept in a full
        // record: what is added is dropped once kept, so the second cut, the first's message kept already for the reader, is
        // added under its code with the bare name of what was cut, its message not built (#163).
        var diagnostics = new PdfDiagnostics { Capacity = 8, KeptIn = new PdfDiagnostics { Capacity = 0 } };
        var bytes = Encoding.ASCII.GetBytes("[[[[[[0]]]]] [[[[[1]]]]]]");
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics, maxDepth: 4);

        _ = parser.ParseObject();

        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitNestingDepth, PdfDiagnosticCode.LimitNestingDepth);
        diagnostics[0].Message.Should().Be(parser.NestingCutMessage);
        diagnostics[1].Message.Should().Be("An array");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_guards_a_parser_is_given_word_the_report_of_a_container_its_bound_cuts(bool member)
    {
        // A parser told to cut containers past a bound of two, under guards whose MaxNestingDepth stands at the most the
        // reader can hold: the report says so, as those guards word it, rather than asking for a bound to be raised — for a
        // member of an object stream too, whose parser is given the same guards.
        var guard = new PdfLimitGuard(PdfReaderLimits.Unbounded, throwOnLimit: false);
        var diagnostics = new PdfDiagnostics();
        var bytes = Encoding.ASCII.GetBytes("5 0 [[[0]]]");
        var parser = member
            ? PdfObjectParser.ForObjectStreamMember(bytes, 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics, maxDepth: 2, guard: guard)
            : new PdfObjectParser(bytes, diagnostics: diagnostics, maxDepth: 2, guard: guard);
        parser.Position = 4;

        _ = parser.ParseObject();

        parser.NestingCut.Should().BeTrue();
        diagnostics.Should().ContainSingle().Which.Message.Should().EndWith("PdfReaderLimits.MaxNestingDepth is already at the most the reader can hold.");
    }

    [Fact]
    public void Refuses_to_follow_nesting_deeper_than_its_limit()
    {
        var diagnostics = new PdfDiagnostics();
        var bytes = Encoding.ASCII.GetBytes(new string('[', 5000) + new string(']', 5000));
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics);

        parser.ParseObject();

        diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth).Should().BeTrue();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("[1 [2] 3]")]
    public void Refuses_to_follow_dictionaries_nested_deeper_than_its_limit(string innermost)
    {
        var diagnostics = new PdfDiagnostics();
        var bytes = Encoding.ASCII.GetBytes(
            string.Concat(Enumerable.Repeat("<< /A ", 5000)) + innermost + string.Concat(Enumerable.Repeat(" >>", 5000)));
        var parser = new PdfObjectParser(bytes, diagnostics: diagnostics);

        parser.ParseObject().Should().BeOfType<PdfDictionary>();

        diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth).Should().BeTrue();

        // The levels past the limit are skipped whole, their delimiters balanced, an array among them included: the parse
        // ends with the input.
        parser.Position.Should().Be(bytes.Length);
    }

    [Fact]
    public void Drops_entries_whose_value_is_null_as_the_specification_requires()
    {
        var dictionary = Parse("<< /A 1 /B null >>").Should().BeOfType<PdfDictionary>().Subject;

        dictionary.Count.Should().Be(1);
        dictionary.ContainsKey(PdfName.Get("B")).Should().BeFalse();
    }

    [Theory]
    [InlineData("<< /B 3 /B 4 >>", "4", "8", "the last value given is kept")]
    [InlineData("<< /B 3 /B null >>", null, "8", "given null last, the key is left out")]
    [InlineData("<< /B null /B 3 >>", "3", "11", "the last value given is kept")]
    [InlineData("<< /B null /B null >>", null, "11", "given null last, the key is left out")]
    [InlineData("<< /B 1 /B null /B 2 >>", "2", "8 16", "given null last, the key is left out|the last value given is kept")]
    public void Keeps_the_last_value_of_a_key_given_again_and_reports_each_repeat(string text, string? kept, string positions, string outcomes)
    {
        // #172: ISO 32000-1 (7.3.7) forbids a repeat and says nothing of which value counts. The last does, as qpdf, pdf.js,
        // PDFBox, MuPDF and pdfium read it; a null given last removes the key, as an absent entry, and a null given first is a
        // repeat all the same.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        dictionary[PdfName.Get("B")]?.ToString().Should().Be(kept);
        dictionary.Count.Should().Be(kept is null ? 0 : 1);
        diagnostics.Select(entry => entry.Code).Should().OnlyContain(code => code == PdfDiagnosticCode.SyntaxKeyRepeated);
        diagnostics.Select(entry => entry.Position.ToString(System.Globalization.CultureInfo.InvariantCulture)).Should().Equal(positions.Split(' '));
        diagnostics.Select(entry => entry.Message).Should().Equal(
            outcomes.Split('|').Select(outcome => $"The dictionary gives the key /B more than once; {outcome}."));
    }

    [Theory]
    [InlineData("<< /B 3 /B >>", "A dictionary key had no value.")]
    [InlineData("<< /B 3 /B endobj", "An endobj ended the object inside a dictionary, which was never closed, before the value of its last key.")]
    public void Takes_a_key_given_again_with_no_value_for_one_given_null(string text, string fault)
    {
        // An absent value is null: given last, it removes what the key held, and the key given again is reported too.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        parser.ParseObject().Should().BeOfType<PdfDictionary>().Which.Should().BeEmpty();

        diagnostics.Select(entry => entry.Message).Should().Equal(
            fault, "The dictionary gives the key /B more than once; given null last, the key is left out.");
    }

    [Theory]
    [InlineData("<< /A null /B null /A 1 /B 2 >>", "1 2", 2)]
    [InlineData("<< /A null /B null /C null /B 1 /C null >>", "1", 2)]
    [InlineData("<< /A null /A null /A 3 >>", "3", 2)]
    [InlineData("<< /A null /B 1 /C null /D null >>", "1", 0)]
    public void Knows_a_key_given_null_again_however_many_were(string text, string values, int repeats)
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        string.Join(' ', dictionary.Select(entry => entry.Value.ToString())).Should().Be(values);
        diagnostics.Should().HaveCount(repeats).And.OnlyContain(entry => entry.Code == PdfDiagnosticCode.SyntaxKeyRepeated);
    }

    [Theory]
    [InlineData("<< /A 1 /A tr", "1", "its last value runs past what was read, and the value given before is kept")]
    [InlineData("<< /A 1 /A 12", "12", "the last value given is kept")]
    public void Reports_a_key_given_again_whose_value_a_window_s_edge_cuts(string text, string kept, string outcome)
    {
        // The repeat lies at the key, before the edge: it is the file's, and reported. The value the edge cut is kept as far
        // as it was read, but a null the edge made of a keyword cut short removes nothing.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        parser.IsTruncated.Should().BeTrue();
        dictionary[PdfName.Get("A")]!.ToString().Should().Be(kept);
        var report = diagnostics.Should().ContainSingle().Subject;
        report.Position.Should().Be(8);
        report.Message.Should().Be($"The dictionary gives the key /A more than once; {outcome}.");
    }

    [Fact]
    public void Says_a_key_given_again_is_written_with_escapes_only_when_it_holds_one()
    {
        // A number sign that is no escape keeps the key as long as the token: the key is written as it reads.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /A#zz 1 /A#zz 2 >>"), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.SyntaxKeyRepeated).Should().ContainSingle()
            .Which.Message.Should().Be("The dictionary gives the key /A#23zz more than once; the last value given is kept.");
    }

    [Fact]
    public void Takes_a_key_written_with_escapes_for_the_key_it_reads_as()
    {
        // Keys compare as they read: /F#69lter is /Filter given again, and its value is the one kept (erratum 438 of ISO
        // 32000-2 says as much).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /Filter /FlateDecode /F#69lter /ASCIIHexDecode >>"), diagnostics: diagnostics);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        dictionary.GetName(PdfName.Filter).Should().Be(PdfName.Get("ASCIIHexDecode"));
        var report = diagnostics.Should().ContainSingle().Subject;
        report.Position.Should().Be(24);
        report.Message.Should().Be("The dictionary gives the key /Filter more than once, written here with #xx escapes; the last value given is kept.");
    }

    [Fact]
    public void Counts_without_quoting_a_repeated_key_whose_report_the_diagnostics_drop()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /A 1 /A 2 /A null >>"), diagnostics: diagnostics);

        parser.ParseObject().Should().BeOfType<PdfDictionary>().Which.Should().BeEmpty();

        diagnostics.SuppressedCount.Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    public void Reads_a_number_past_the_largest_real_as_null_and_reports_it(string sign)
    {
        var number = sign + "1" + new string('0', 309);
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("[1 " + number + " 2]"), diagnostics: diagnostics);

        var array = parser.ParseObject().Should().BeOfType<PdfArray>().Subject;

        array.Count.Should().Be(3);
        array[1].Should().BeSameAs(PdfNull.Instance);
        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxNumberOutOfRange);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(3);
        report.Message.Should().Be(
            $"The number {number[..127]} (the first 127 of {number.Length} bytes) is beyond what a real can hold; it was read as null.");
    }

    [Fact]
    public void Reads_a_number_past_the_largest_real_as_null_with_no_diagnostics_to_report_to()
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("1" + new string('0', 400)));

        parser.ParseObject().Should().BeSameAs(PdfNull.Instance);
    }

    [Fact]
    public void Counts_a_number_past_the_largest_real_once_the_diagnostics_are_full()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("1" + new string('0', 400)), diagnostics: diagnostics);

        parser.ParseObject().Should().BeSameAs(PdfNull.Instance);

        diagnostics.Should().BeEmpty();
        diagnostics.SuppressedCount.Should().Be(1);
    }

    [Fact]
    public void Keeps_no_entry_for_a_number_past_the_largest_real_as_for_any_null()
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /A 1" + new string('0', 400) + " /B 2 >>"), diagnostics: diagnostics);

        var dictionary = parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject;

        dictionary.ContainsKey(PdfName.Get("A")).Should().BeFalse();
        dictionary.GetInteger(PdfName.Get("B")).Should().Be(2);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.SyntaxNumberOutOfRange);
    }

    [Fact]
    public void Reads_the_largest_real_a_double_holds()
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("179769313486231570" + new string('0', 291) + ".0"));

        parser.ParseObject().Should().BeOfType<PdfReal>().Which.Value.Should().Be(double.MaxValue);
    }

    [Fact]
    public void Reports_no_number_its_double_holds_however_it_rounds()
    {
        // An integer past a long reads as the real nearest to it; a decimal below the smallest double rounds to 0, and
        // one just past double.MaxValue, short of the halfway point to the next power, rounds back to it. None is a fault.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(
            Encoding.ASCII.GetBytes("[92233720368547758085 0." + new string('0', 400) + "5 179769313486231580" + new string('0', 291) + "]"),
            diagnostics: diagnostics);

        var array = parser.ParseObject().Should().BeOfType<PdfArray>().Subject;

        array.Select(value => value.Should().BeOfType<PdfReal>().Subject.Value).Should().Equal(92233720368547758085d, 0d, double.MaxValue);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Terminates_on_a_dictionary_that_is_never_closed()
    {
        var bytes = Encoding.ASCII.GetBytes("<< /A /B /C");
        var parser = new PdfObjectParser(bytes);

        parser.ParseObject().Should().BeOfType<PdfDictionary>().Subject.Count.Should().Be(1);
        parser.IsTruncated.Should().BeTrue();
    }

    [Fact]
    public void Treats_an_unresolvable_reference_as_null()
    {
        var reference = Parse("3 0 R").Should().BeOfType<PdfReference>().Subject;

        reference.Resolve().Should().BeSameAs(PdfNull.Instance);
    }

    [Theory]
    [InlineData("[1 2 3", 0, "The file ended inside an array, which was never closed.")]
    [InlineData("<< /A 1 /B 2", 0, "The file ended inside a dictionary, which was never closed.")]
    [InlineData("<< /A", 0, "The file ended inside a dictionary, which was never closed, before the value of its last key.")]
    [InlineData("(abc", 0, "The file ended inside a literal string, which takes the 4 bytes from where it opens to that end.")]
    [InlineData("(abc\\", 0, "The file ended inside a literal string, which takes the 5 bytes from where it opens to that end.")]
    [InlineData("(a(b)c", 0, "The file ended inside a literal string, which takes the 6 bytes from where it opens to that end.")]
    [InlineData("<414243", 0, "The file ended inside a hexadecimal string, which takes the 7 bytes from where it opens to that end.")]
    [InlineData("<", 0, "The file ended inside a hexadecimal string, which takes the 1 byte from where it opens to that end.")]
    [InlineData("[ << /A 1", 2, "The file ended inside a dictionary, which was never closed; the array or dictionary around it was never closed either.")]
    [InlineData("<< /A [1 2 (abc", 11, "The file ended inside a literal string, which takes the 4 bytes from where it opens to that end; the 2 arrays or dictionaries around it were never closed either.")]
    public void Reports_once_where_it_opens_the_innermost_construct_the_end_of_the_data_leaves_open(string text, int opens, string message)
    {
        // #119 and #172: whatever the end of the data cuts short is kept as read and reported once, for the innermost
        // construct, where it opens; the containers around it are counted in the message, not reported again.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), 100, diagnostics: diagnostics);

        _ = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxTruncatedObject);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(100 + opens);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("[1 2 3")]
    [InlineData("<< /A 1 /B 2")]
    [InlineData("<< /A")]
    [InlineData("(abc")]
    [InlineData("<414243")]
    [InlineData("<< /A [1 2 (abc")]
    [InlineData("")]
    public void Reports_nothing_a_window_s_edge_cuts_short(string text)
    {
        // A buffer that ends at a window's edge rather than where the data does says nothing of what lies past it: the
        // reader reads the object again through a larger window, or the guard is reported in its place.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false);

        _ = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[1 2 3]")]
    [InlineData("<< /A 1 >>")]
    [InlineData("(abc)")]
    [InlineData("(a\\\\)")]
    [InlineData("<414243>")]
    [InlineData("<>")]
    public void Reports_nothing_of_a_construct_closed_at_the_end_of_the_data(string text)
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /A >>", "A dictionary key had no value.")]
    [InlineData("[1 2 >>", "An array was closed by a dictionary end.")]
    public void Reports_what_a_whole_dictionary_end_at_a_window_s_edge_says(string text, string message)
    {
        // A ">>" is whole wherever it lies: the lexer tells it from its own two bytes. What it says of the syntax is the
        // file's, even at the edge of a window, which nothing will read again when the object ends with it.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false);

        _ = parser.ParseObject();

        parser.IsTruncated.Should().BeFalse();
        diagnostics.Should().ContainSingle().Which.Message.Should().Be(message);
    }

    [Fact]
    public void Keeps_what_the_end_of_the_data_cut_short_as_far_as_it_was_read()
    {
        var array = Parse("[1 2 3").Should().BeOfType<PdfArray>().Subject;
        var dictionary = Parse("<< /A 1 /B [2").Should().BeOfType<PdfDictionary>().Subject;
        var literal = Parse("(abc\\").Should().BeOfType<PdfString>().Subject;
        var hexadecimal = Parse("<41424").Should().BeOfType<PdfString>().Subject;

        array.Select(item => item.AsInteger()).Should().Equal(1, 2, 3);
        dictionary.GetInteger(PdfName.Get("A")).Should().Be(1);
        dictionary.GetArray(PdfName.Get("B")).Required().Should().ContainSingle();
        literal.ToText().Should().Be("abc");
        hexadecimal.Bytes.ToArray().Should().Equal((byte)0x41, 0x42, 0x40);
    }

    [Theory]
    [InlineData("5 0 << /A 6 0 o")]
    [InlineData("5 0 << /A 6 0 ob")]
    public void Reports_the_keys_of_a_member_a_window_s_edge_leaves_as_a_header_none_can_be(string text)
    {
        // An object stream's member has no header after it: its window's edge leaves none undecided, and the key 0 that is no
        // name is the file's, as in the whole member (#230).
        var diagnostics = new PdfDiagnostics();
        var parser = PdfObjectParser.ForObjectStreamMember(
            Encoding.ASCII.GetBytes(text), 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics, endsData: false);
        parser.Position = 4;

        _ = parser.ParseObject();

        diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.SyntaxUnexpectedToken);
    }

    [Fact]
    public void Says_an_object_stream_s_data_rather_than_the_file_ended_inside_a_member_s_construct()
    {
        var diagnostics = new PdfDiagnostics();
        var data = Encoding.ASCII.GetBytes("5 0 [1 2 (abc");
        var parser = PdfObjectParser.ForObjectStreamMember(data, 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics);
        parser.Position = 4;

        _ = parser.ParseObject();

        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxTruncatedObject);
        report.Position.Should().Be(1000);
        report.Message.Should().Be(
            "The object stream's decoded data ended inside a literal string, which takes the 4 bytes from where it opens to that end; " +
            "the array or dictionary around it was never closed either. It was met in object 5, at byte 9 of object stream 9's decoded data.");
    }

    [Fact]
    public void Reports_nothing_a_guard_cut_short_in_an_object_stream_s_data()
    {
        var diagnostics = new PdfDiagnostics();
        var data = Encoding.ASCII.GetBytes("5 0 [1 2 (abc");
        var parser = PdfObjectParser.ForObjectStreamMember(
            data, 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics, endsData: false);
        parser.Position = 4;

        _ = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Reports_the_end_of_a_container_skipped_for_its_depth_once_besides_the_depth()
    {
        // Past the depth the parser follows, the container is skipped by counting brackets; the end of the data inside it is
        // still reported, once, where the skipped container opens.
        var text = new string('[', 130) + "1 2";
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitNestingDepth, PdfDiagnosticCode.SyntaxTruncatedObject);
        diagnostics[1].Position.Should().Be(128);
        diagnostics[1].Message.Should().Be(
            "The file ended inside an array, which was never closed; the 128 arrays or dictionaries around it were never closed either.");
    }

    [Theory]
    [InlineData("[1 2 3 endobj", 0, 7, "An endobj ended the object inside an array, which was never closed.")]
    [InlineData("<< /A 1 endobj", 0, 8, "An endobj ended the object inside a dictionary, which was never closed.")]
    [InlineData("<< /A endobj", 0, 6, "An endobj ended the object inside a dictionary, which was never closed, before the value of its last key.")]
    [InlineData("[ << /A [1] endobj", 2, 12, "An endobj ended the object inside a dictionary, which was never closed; the array or dictionary around it was never closed either.")]
    public void Ends_every_container_an_endobj_finds_open_and_reports_the_innermost_once(string text, int opens, int endobj, string message)
    {
        // An endobj where a value or a key should be ends the object: the containers it finds open end there, as PDFBox and
        // pdfium read them, rather than take the objects after it (#119). The endobj itself is left for the object to end on.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text + " 5 0 obj << /X 1 >> endobj"), diagnostics: diagnostics);

        _ = parser.ParseObject();

        parser.Position.Should().Be(endobj);
        parser.IsTruncated.Should().BeFalse();
        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxTruncatedObject);
        report.Position.Should().Be(opens);
        report.Message.Should().Be(message);
    }

    [Fact]
    public void Reads_an_object_whose_array_an_endobj_ends_as_ending_there()
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("4 0 obj [1 2 3 endobj 5 0 obj << /X 1 >> endobj"), diagnostics: diagnostics);

        parser.TryReadIndirectObject(out var id, out var value).Should().BeTrue();

        id.Should().Be(new PdfObjectId(4));
        value.Should().BeOfType<PdfArray>().Which.Select(item => item.AsInteger()).Should().Equal(1, 2, 3);
        parser.EndObj.Should().Be(EndObjState.Present);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.SyntaxTruncatedObject);
    }

    [Theory]
    [InlineData("(abc endobj")]
    [InlineData("[(a endobj")]
    public void Leaves_an_endobj_inside_a_string_to_the_string(string text)
    {
        // Inside a string, endobj is data: the string takes it, and the end of the data is what leaves the string open.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("The file ended inside a literal string");
    }

    [Fact]
    public void Takes_no_endobj_a_window_s_edge_may_have_cut_for_one()
    {
        // At the edge of a window, "endobj" may be the start of a longer keyword: the array is read again through a larger
        // window rather than ended there.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("[1 2 endobj"), diagnostics: diagnostics, endsData: false);

        var array = parser.ParseObject().Should().BeOfType<PdfArray>().Subject;

        parser.IsTruncated.Should().BeTrue();
        array.Should().HaveCount(3);
        diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.SyntaxTruncatedObject);
    }

    [Fact]
    public void Names_a_string_open_where_a_key_should_be_as_the_innermost_construct()
    {
        // The string stands where a key should, which is reported too; it is still what the end of the data left open last.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("<< /A 1 (abc"), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Select(entry => (entry.Position, entry.Message)).Should().Equal(
            (8L, "The file ended inside a literal string, which takes the 4 bytes from where it opens to that end; the array or dictionary around it was never closed either."),
            (8L, "A dictionary key was not a name."));
    }

    [Fact]
    public void Ends_a_dictionary_skipped_for_its_depth_at_an_endobj()
    {
        var text = string.Concat(Enumerable.Repeat("<< /A ", 130)) + "1 endobj";
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitNestingDepth, PdfDiagnosticCode.SyntaxTruncatedObject);
        diagnostics[1].Message.Should().Be(
            "An endobj ended the object inside a dictionary, which was never closed; the 128 arrays or dictionaries around it were never closed either.");
    }

    [Fact]
    public void Says_an_object_stream_s_data_rather_than_the_file_ended_where_a_member_should_be()
    {
        // The member's offset falls in the white space that ends the decoded data: no value is there, and none is open.
        var diagnostics = new PdfDiagnostics();
        var data = Encoding.ASCII.GetBytes("5 0   ");
        var parser = PdfObjectParser.ForObjectStreamMember(data, 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics);
        parser.Position = 4;

        parser.ParseObject().Should().BeSameAs(PdfNull.Instance);

        diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "The object stream's decoded data ended in the middle of an object. It was met in object 5, at byte 6 of object stream 9's decoded data.");
    }

    [Fact]
    public void Ends_a_container_skipped_for_its_depth_at_an_endobj()
    {
        var text = new string('[', 130) + "1 2 endobj";
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        parser.Position.Should().Be(text.Length - "endobj".Length);
        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitNestingDepth, PdfDiagnosticCode.SyntaxTruncatedObject);
        diagnostics[1].Message.Should().Be(
            "An endobj ended the object inside an array, which was never closed; the 128 arrays or dictionaries around it were never closed either.");
    }

    [Theory]
    [InlineData("<FFxyz00GG1>", 3, "A hexadecimal string holds 5 bytes that are neither hexadecimal digits nor white space, the first here; they were skipped.")]
    [InlineData("[1 <41%42>]", 6, "A hexadecimal string holds a byte that is neither a hexadecimal digit nor white space; it was skipped.")]
    public void Reports_once_the_bytes_of_a_hexadecimal_string_that_are_neither_digits_nor_white_space(string text, int position, string message)
    {
        // #172: the bytes are skipped, as pdf.js and pdfium skip them, and the string is reported once, where the first lies.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxHexStringInvalid);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(position);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("/A#zzB#4", 2, "/A#23zzB#234")]
    [InlineData("<< /F#zz 1 >>", 5, "/F#23zz")]
    [InlineData("[/Ok /A#4]", 7, "/A#234")]
    public void Reports_once_a_name_whose_number_sign_two_hexadecimal_digits_do_not_follow(string text, int position, string quoted)
    {
        // #172: the number sign is kept as the byte it is, as PDF 1.1 read it and most readers still do; the name is reported
        // once, where that number sign lies, and quoted as it reads, the kept sign written #23 as a writer writes it.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        var report = diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxNameEscapeInvalid);
        report.Position.Should().Be(position);
        report.Message.Should().Be(
            $"A name holds a number sign that two hexadecimal digits do not follow, kept as the byte it is: the name reads as {quoted}.");
    }

    [Theory]
    [InlineData("/A#00B")]
    [InlineData("<41 42\n43\t\f>")]
    [InlineData("/A#20B")]
    public void Reports_nothing_of_a_name_or_a_hexadecimal_string_that_breaks_no_rule_of_the_syntax(string text)
    {
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[/A#4")]
    [InlineData("[<41zz")]
    public void Reports_nothing_of_a_name_or_a_hexadecimal_string_a_window_s_edge_cuts(string text)
    {
        // At the edge of a window, "#4" may be the start of "#41", and the string may close past the edge.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false);

        _ = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Counts_without_quoting_a_name_whose_report_the_diagnostics_drop()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes("[/A#zz <41zz42zz>]"), diagnostics: diagnostics);

        _ = parser.ParseObject();

        diagnostics.Should().BeEmpty();
        diagnostics.SuppressedCount.Should().Be(2);
    }

    [Theory]
    [InlineData("<< /A 1 >>", -1, "<</A 1>>")]
    [InlineData("<< /A 1 >>\nstream\nabc\nendstream", 0, "<</A 1>>")]
    [InlineData("<< /A << /B 1 >>\nstream\nabc\nendstream /C 2 >>", 1, "<<>>")]
    [InlineData("<< /P 1 /K << /A 1 >>\nstream\nabc\nendstream /L 2 >>", 1, "<</P 1>>")]
    [InlineData("<< /A [ << >>\nstream\nabc\nendstream ] /C 2 >>", 2, "<<>>")]
    [InlineData("[ << >>\nstream\nabc\nendstream ]", 1, "[<<>>]")]
    [InlineData("[ 0 << /A 1 >>\nstream\nabc\nendstream 5 ]", 1, "[0 <</A 1>>]")]
    [InlineData("[ 0 [ 1 << /A 1 >>\nstream\nabc\nendstream 5 ] 7 ]", 2, "[0 [1 <</A 1>>]]")]
    [InlineData("[ 0 << /P 1 /K << /A 1 >>\nstream\nabc\nendstream /L 2 >> 9 ]", 2, "[0 <</P 1>>]")]
    public void Says_where_and_how_deep_a_parse_that_reads_no_stream_stopped_at_a_stream_keyword_if_it_did_a_dictionary_without_the_key_holding_it_an_array_with_its_element(
        string text, int depth, string read)
    {
        // A parse that reads no stream stops at the keyword of the first stream it meets, its data unread, every container
        // open around the stream's dictionary ending there: a dictionary without the key whose value holds the stream, an
        // array with the element that holds it as far as it was read (#161, #171). The keyword's place and how many
        // containers stood around the dictionary are -1 when no stream stopped it.
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, readsStreams: false);

        var value = parser.ParseObject();

        parser.StoppedAtStream.Should().Be(depth >= 0);
        parser.StreamStop.Should().Be(text.IndexOf("stream", StringComparison.Ordinal));
        parser.StreamStopDepth.Should().Be(depth);
        Written(value).Should().Be(read);
        diagnostics.Should().BeEmpty("the stream's data, unread, gives no fault");
    }

    [Fact]
    public void Says_in_which_member_a_malformed_name_and_hexadecimal_string_lie()
    {
        var diagnostics = new PdfDiagnostics();
        var data = Encoding.ASCII.GetBytes("5 0 [/A#zz <4G>]");
        var parser = PdfObjectParser.ForObjectStreamMember(data, 9, 1000, 5, ObjectSourceReturning(new PdfObjectId(1), PdfNull.Instance), diagnostics);
        parser.Position = 4;

        _ = parser.ParseObject();

        diagnostics.Select(entry => (entry.Code, entry.Position, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.SyntaxNameEscapeInvalid, 1000L,
                "A name holds a number sign that two hexadecimal digits do not follow, kept as the byte it is: the name reads as /A#23zz. It was met in object 5, at byte 7 of object stream 9's decoded data."),
            (PdfDiagnosticCode.SyntaxHexStringInvalid, 1000L,
                "A hexadecimal string holds a byte that is neither a hexadecimal digit nor white space; it was skipped. It was met in object 5, at byte 13 of object stream 9's decoded data."));
    }

    private static PdfObject Parse(string text)
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text));
        return parser.ParseObject();
    }

    private static PdfStream ParseStream(string text, PdfDiagnostics? diagnostics = null)
    {
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics);
        return parser.ParseObject().Should().BeOfType<PdfStream>().Subject;
    }

    /// <summary>
    /// Writes <paramref name="value"/>, made of integers and of the arrays and dictionaries that hold them, as a file would
    /// with a single space between tokens, and a dictionary's keys in the order they were read.
    /// </summary>
    private static string Written(PdfObject value)
    {
        switch (value)
        {
            case PdfInteger integer:
                return integer.ToString();

            case PdfArray array:
                var elements = new List<string>();

                foreach (var element in array)
                {
                    elements.Add(Written(element));
                }

                return "[" + string.Join(' ', elements) + "]";

            case PdfDictionary dictionary:
                var entries = new List<string>();

                foreach (var (key, entry) in dictionary)
                {
                    entries.Add("/" + key.Value + " " + Written(entry));
                }

                return "<<" + string.Join(' ', entries) + ">>";

            default:
                throw new ArgumentException("Only integers, arrays and dictionaries are written.", nameof(value));
        }
    }

    [Theory]
    [InlineData("/Fl", "null")]
    [InlineData("1", "null")]
    [InlineData("1.", "null")]
    [InlineData("tru", "null")]
    [InlineData("[1 /Fl", "[1]")]
    [InlineData("[1 (x) 1.", "[1 (x)]")]
    [InlineData("<< /A 1 /Filter /Fl", "<</A 1>>")]
    [InlineData("<< /A 1 /Decode 1.", "<</A 1>>")]
    [InlineData("[[1 /Ab", "[[1]]")]
    [InlineData("[<< /A 1 /B /Lo", "[<</A 1>>]")]
    public void Drops_a_name_a_number_or_a_keyword_a_guard_s_edge_parts(string text, string read)
    {
        // The bytes end where a guard stops the reading, and the data goes on with a regular byte: what they hold of the last
        // token is none the file wrote. It reads as null alone, an array leaves it out, a dictionary the key whose value it
        // was — the drop is theirs alone, and the container around them keeps them —; and the parse says it met the edge,
        // for the guard to be reported (#279).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, fileEdge: new FixedEdge(endsTokens: false), guardEdge: true);

        var value = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        Describe(value).Should().Be(read);
    }

    [Theory]
    [InlineData("[3 0 R 4", true)]
    [InlineData("[3 0 R 4", false)]
    [InlineData("[3 0 R 4 0", true)]
    [InlineData("[3 0 R 4 0", false)]
    [InlineData("[3 0 R 4 0 R", false)]
    [InlineData("<< /A 3 0 R /B 4", true)]
    [InlineData("<< /A 3 0 R /B 4 0", true)]
    [InlineData("<< /A 3 0 R /B 4 0 R", false)]
    public void Drops_the_number_and_the_generation_of_a_reference_a_guard_s_edge_may_cut(string text, bool spaceAfter)
    {
        // The bytes end where a guard stops the reading, after the number of a reference, its generation, or an R a regular
        // byte goes on: the integers before the edge may start a reference, "4 0 R", which it hides, and are dropped, even
        // whole, a space after them — no two integers the file did not write as such (#262).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, fileEdge: new FixedEdge(spaceAfter), guardEdge: true);

        var value = parser.ParseObject();

        parser.IsTruncated.Should().BeTrue();
        Describe(value).Should().Be(text[0] == '[' ? "[3 0 R]" : "<</A 3 0 R>>");
    }

    [Theory]
    [InlineData("/FlateDecode", "/FlateDecode")]
    [InlineData("1.5", "1.5")]
    [InlineData("true", "true")]
    [InlineData("(abc)", "(abc)")]
    [InlineData("<414243>", "(ABC)")]
    [InlineData("[1 /FlateDecode", "[1 /FlateDecode]")]
    public void Keeps_a_token_a_guard_s_edge_reaches_that_the_data_goes_on_past_with_no_regular_byte(string text, string read)
    {
        // A closed string is whole wherever it ends, and a name, a real or a keyword the data goes on past with white space
        // or a delimiter ends at the edge: kept, and the edge is not met in a value alone, which reads as under a larger
        // window (#282). An array the edge leaves open has met it.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, fileEdge: new FixedEdge(endsTokens: true), guardEdge: true);

        var value = parser.ParseObject();

        Describe(value).Should().Be(read);
        parser.IsTruncated.Should().Be(text[0] == '[');
    }

    [Fact]
    public void Drops_a_name_a_guard_s_edge_reaches_where_nothing_says_what_follows_it()
    {
        // With nothing to ask what follows the bytes, a name the guard's edge reaches may go on, and is dropped.
        var parser = new PdfObjectParser("/FlateDecode"u8.ToArray(), endsData: false, guardEdge: true);

        parser.ParseObject().Should().BeSameAs(PdfNull.Instance);
        parser.IsTruncated.Should().BeTrue();
    }

    [Fact]
    public void Reads_whole_values_after_a_value_the_same_parser_dropped_at_a_guard_s_edge()
    {
        // Each parse starts afresh: a name an earlier parse dropped at the guard's edge leaves out nothing the next one reads.
        var parser = new PdfObjectParser("[1 2] /Fl"u8.ToArray(), endsData: false, guardEdge: true);
        parser.Position = "[1 2] ".Length;

        parser.ParseObject().Should().BeSameAs(PdfNull.Instance);
        parser.Position = 0;

        Describe(parser.ParseObject()).Should().Be("[1 2]");
    }

    [Theory]
    [InlineData("[1 [", "[1 []]")]
    [InlineData("<< /A <<", "<</A <<>>>>")]
    public void Keeps_a_container_a_guard_s_edge_leaves_open_as_far_as_it_was_read(string text, string read)
    {
        // A container the guard's edge opens is read as one left open there, even with nothing to ask what follows the bytes:
        // it is no token the edge parts, and what holds it is one the guard cut.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, guardEdge: true);

        Describe(parser.ParseObject()).Should().Be(read);
        parser.IsTruncated.Should().BeTrue();
    }

    [Theory]
    [InlineData("(ab", "null")]
    [InlineData("<4142", "null")]
    [InlineData("<", "null")]
    [InlineData(">", "null")]
    [InlineData("[1 (x", "[1]")]
    [InlineData("[1 <", "[1]")]
    [InlineData("[1 2 >", "[1 2]")]
    [InlineData("<< /A 1 /B (x", "<</A 1>>")]
    [InlineData("<< /A 1 /A (x", "<</A 1>>")]
    public void Drops_a_string_or_a_delimiter_a_guard_s_edge_leaves_undecided(string text, string read)
    {
        // A string the guard's edge leaves open is none the file wrote, nor is a lone < that may open a dictionary, or a lone >
        // that may be the first half of >>: each is dropped as a parted name is, an array leaving it out and a dictionary
        // giving its key nothing, the value given before kept, which the repeat's report says; nothing is reported of the token,
        // and the parse met the edge (#420).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false, guardEdge: true);

        Describe(parser.ParseObject()).Should().Be(read);
        parser.IsTruncated.Should().BeTrue();
        diagnostics.Select(entry => entry.Message).Should().Equal(
            text.Contains("/A 1 /A", StringComparison.Ordinal)
                ? ["The dictionary gives the key /A more than once; its last value runs past what was read, and the value given before is kept."]
                : []);
    }

    private const string Zeros400 =
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000";

    [Theory]
    [InlineData("]", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData(">>", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData("{", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData("}", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData(")", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData("foo", "null", PdfDiagnosticCodes.SyntaxUnexpectedToken)]
    [InlineData("/A#4", "/A#4", PdfDiagnosticCodes.SyntaxNameEscapeInvalid)]
    [InlineData("<41 4G>", "(A@)", PdfDiagnosticCodes.SyntaxHexStringInvalid)]
    [InlineData("1" + Zeros400 + ".0", "null", PdfDiagnosticCodes.SyntaxNumberOutOfRange)]
    public void Judges_a_whole_token_a_guard_s_edge_ends_as_under_a_larger_window(string text, string read, string code)
    {
        // A delimiter no byte extends, a closed string, and a name or a keyword the data goes on past with no regular byte end
        // at the guard's edge: each is read and reported as under a larger window, the parse not cut (#420, #421).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(
            Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false, fileEdge: new FixedEdge(endsTokens: true), guardEdge: true);

        Describe(parser.ParseObject()).Should().Be(read);
        parser.IsTruncated.Should().BeFalse();
        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.Create(code));
    }

    [Theory]
    [InlineData("<< /A 1 /A {", "<<>>")]
    [InlineData("<< /A 1 /A ]", "<<>>")]
    [InlineData("<< /A 1 /A )", "<<>>")]
    public void A_whole_delimiter_a_guard_s_edge_ends_is_a_dictionary_s_value_as_under_a_larger_window(string text, string read)
    {
        // The delimiter, given as the second /A's value, reads as null, which leaves the key out as a whole reading does, and
        // both are reported; the dictionary the edge leaves open is cut (#420).
        var diagnostics = new PdfDiagnostics();
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), diagnostics: diagnostics, endsData: false, guardEdge: true);

        Describe(parser.ParseObject()).Should().Be(read);
        parser.IsTruncated.Should().BeTrue();
        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.SyntaxUnexpectedToken, PdfDiagnosticCode.SyntaxKeyRepeated);
        diagnostics[^1].Message.Should().Contain("left out");
    }

    [Theory]
    [InlineData("[3 0 R 4 -", false, "[3 0 R]")]
    [InlineData("[3 0 R 4 +", false, "[3 0 R]")]
    [InlineData("[3 0 R 4 +-", false, "[3 0 R]")]
    [InlineData("<< /A 3 0 R /B 4 -", false, "<</A 3 0 R>>")]
    [InlineData("[3 0 R 4 -", true, "[3 0 R 4 null]")]
    public void Drops_the_number_of_a_reference_whose_signed_generation_a_guard_s_edge_parts(string text, bool signEnds, string read)
    {
        // A sign the guard's edge parts may start the generation, "4 -0 R": the number before it is dropped with it, as before
        // a generation the edge may cut. A sign the data ends at the edge is no generation: the number is kept, and the sign
        // reads as the token it is, as under a larger window (#422).
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, fileEdge: new FixedEdge(signEnds), guardEdge: true);

        Describe(parser.ParseObject()).Should().Be(read);
    }

    [Fact]
    public void Keeps_what_the_edge_of_a_window_that_may_grow_leaves_of_a_reference()
    {
        // A window the reader may grow is read again whole wherever its edge leaves a token: what it held is kept as read,
        // the parse asking for a larger one.
        var parser = new PdfObjectParser("[3 0 R 4 0"u8.ToArray(), endsData: false, fileEdge: new FixedEdge(endsTokens: true));

        Describe(parser.ParseObject()).Should().Be("[3 0 R 4 0]");
        parser.IsTruncated.Should().BeTrue();
    }

    [Theory]
    [InlineData("(abc)", "(abc)")]
    [InlineData("<414243>", "(ABC)")]
    [InlineData("/FlateDecode", "/FlateDecode")]
    [InlineData("1.5", "1.5")]
    [InlineData("true", "true")]
    public void Asks_for_a_larger_window_wherever_the_edge_of_one_that_may_grow_reaches_a_value(string text, string read)
    {
        // Only a guard's edge, past which no window reads, takes a token it reaches for whole: the edge of a window the reader
        // may grow asks for a larger one even where it reaches a closed string, or a token the file ends there, which the
        // larger window reads the same.
        var parser = new PdfObjectParser(Encoding.ASCII.GetBytes(text), endsData: false, fileEdge: new FixedEdge(endsTokens: true));

        Describe(parser.ParseObject()).Should().Be(read);
        parser.IsTruncated.Should().BeTrue();
    }

    /// <summary>Writes a value as the tests compare it: names, numbers, strings and references in their PDF form.</summary>
    private static string Describe(PdfObject value) => value switch
    {
        PdfArray array => "[" + string.Join(' ', array.Select(Describe)) + "]",
        PdfDictionary dictionary => "<<" + string.Join(' ', dictionary.Select(entry => "/" + entry.Key.Value + " " + Describe(entry.Value))) + ">>",
        PdfString text => "(" + text.ToText() + ")",
        PdfName name => "/" + name.Value,
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Says of every token that reaches the end of a parser's buffer that the data goes on past it, or not, with a regular byte.</summary>
    private sealed class FixedEdge(bool endsTokens) : IPdfFileEdge
    {
        public bool TokenEndsAt(long absoluteOffset) => endsTokens;
    }

    /// <summary>
    /// An object source that knows one object. Substituted rather than hand-written, so that tests can
    /// also assert how the parser uses it, not only what it gets back.
    /// </summary>
    private static IPdfObjectSource ObjectSourceReturning(PdfObjectId id, PdfObject value)
    {
        var source = Substitute.For<IPdfObjectSource>();

        // An unconfigured substitute answers null, which is exactly the kind of surprise the reader must
        // never meet: absence in PDF is the null object.
        source.GetObject(Arg.Any<PdfObjectId>()).Returns(PdfNull.Instance);
        source.GetObject(id).Returns(value);
        return source;
    }
}
