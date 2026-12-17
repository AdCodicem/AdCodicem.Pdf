using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// One object written as PDF syntax: read back by the reader's parser as the same object, every escape a name or a
/// string needs, the reals that must stay reals, and the values no output can hold refused, typed.
/// </summary>
public class ObjectSerializerTests
{
    private const ulong Seed = 0x5E71_A112UL;

    /// <summary>The second half of FsCheck's random state, odd as FsCheck requires.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    private static Config Settings => Config.QuickThrowOnFailure.WithMaxTest(500).WithReplay(Seed, Gamma).WithQuietOnSuccess(true);

    [Fact]
    public void Every_object_parses_back_to_itself()
    {
        Check.One(Settings, Prop.ForAll(Objects(3).ToArbitrary(), value =>
        {
            var written = Write(value);
            var diagnostics = new PdfDiagnostics();
            var parser = new PdfObjectParser(written, diagnostics: diagnostics);
            var read = parser.ParseObject();

            return Same(read, value) && diagnostics.Count == 0 && parser.Position == written.Length;
        }));
    }

    [Theory]
    [MemberData(nameof(CorpusReadingTests.AllDocuments), MemberType = typeof(CorpusReadingTests))]
    public void Every_object_of_a_corpus_document_parses_back_to_itself(string file)
    {
        var options = CorpusReadingTests.OptionsFor(Corpus.Get(file)) with { ThrowOnEncrypted = false };
        using var document = new PdfReader(options).Open(Corpus.PathOf(file));
        var serializer = new PdfObjectSerializer(options.Limits.MaxNestingDepth);
        var output = new ArrayBufferWriter<byte>();

        foreach (var number in document.ObjectNumbers)
        {
            var value = document.GetObject(number) is PdfStream stream ? stream.Dictionary : document.GetObject(number);
            output.ResetWrittenCount();
            serializer.Write(value, output);

            var diagnostics = new PdfDiagnostics();
            var read = new PdfObjectParser(output.WrittenMemory, diagnostics: diagnostics, maxDepth: options.Limits.MaxNestingDepth).ParseObject();
            (Same(read, value) && diagnostics.Count == 0).Should().BeTrue($"object {number} of {file} reads back as {Encoding.Latin1.GetString(output.WrittenSpan)}");
        }
    }

    [Fact]
    public void A_name_of_every_byte_writes_each_byte_outside_printable_ascii_the_number_sign_and_the_delimiters_escaped()
    {
        var everyByte = new char[256];
        for (var i = 0; i < everyByte.Length; i++)
        {
            everyByte[i] = (char)i;
        }

        var name = PdfName.Get(new string(everyByte));
        var expected = new StringBuilder("/");
        for (var i = 0; i < 256; i++)
        {
            var verbatim = i is >= 0x21 and <= 0x7E && "#()<>[]{}/%".IndexOf((char)i, StringComparison.Ordinal) < 0;
            expected.Append(verbatim ? ((char)i).ToString() : string.Create(CultureInfo.InvariantCulture, $"#{i:X2}"));
        }

        Text(name).Should().Be(expected.ToString());
        new PdfObjectParser(Write(name)).ParseObject().Should().BeSameAs(name);
    }

    [Theory]
    [InlineData("Type", "/Type")]
    [InlineData("", "/")]
    [InlineData("A B", "/A#20B")]
    [InlineData("a#b", "/a#23b")]
    [InlineData("(x)", "/#28x#29")]
    [InlineData("\0", "/#00")]
    [InlineData("\u007F\u0080ÿ", "/#7F#80#FF")]
    [InlineData("Café", "/Caf#E9")]
    public void A_name_writes_its_bytes(string value, string written) => Text(PdfName.Get(value)).Should().Be(written);

    [Fact]
    public void A_name_built_from_text_writes_its_utf8_bytes() =>
        Text(PdfName.FromText("Café \U0001F600")).Should().Be("/Caf#C3#A9#20#F0#9F#98#80");

    [Theory]
    [InlineData(new byte[0], false, "()")]
    [InlineData(new byte[] { (byte)'a', (byte)'(', (byte)'b', (byte)')', (byte)'\\', (byte)'c' }, false, @"(a\(b\)\\c)")]
    [InlineData(new byte[] { (byte)'\r', (byte)'\n', (byte)'\r', 0, 0xFF, (byte)'\t' }, false, "(\\r\n\\r\0ÿ\t)")]
    [InlineData(new byte[0], true, "<>")]
    [InlineData(new byte[] { 0x00, 0x0F, 0xA5, 0xFF }, true, "<000FA5FF>")]
    public void A_string_writes_its_bytes_in_the_notation_it_was_read_in(byte[] bytes, bool hexadecimal, string written) =>
        Text(new PdfString(bytes, hexadecimal)).Should().Be(written);

    [Fact]
    public void A_raw_carriage_return_in_a_literal_string_would_read_back_as_a_line_feed_so_it_is_escaped()
    {
        var value = new PdfString("\r\r\n"u8.ToArray());

        new PdfObjectParser(Encoding.Latin1.GetBytes("(\r\r\n)")).ParseObject().As<PdfString>().Bytes.ToArray().Should().Equal("\n\n"u8.ToArray());
        new PdfObjectParser(Write(value)).ParseObject().As<PdfString>().Bytes.ToArray().Should().Equal(value.Bytes.ToArray());
    }

    [Theory]
    [InlineData(4.0, "4.0")]
    [InlineData(-0.0, "-0.0")]
    [InlineData(0.5, "0.5")]
    [InlineData(1e-10, "0.0000000001")]
    [InlineData(1e17, "100000000000000000.0")]
    [InlineData(1e30, "1000000000000000000000000000000.0")]
    [InlineData(-1.5e-7, "-0.00000015")]
    [InlineData(0.0123457, "0.0123457")]
    public void A_real_stays_a_real_written_as_its_shortest_decimal_with_a_point_and_no_exponent(double value, string written)
    {
        Text(new PdfReal(value)).Should().Be(written);

        var read = new PdfObjectParser(Write(new PdfReal(value))).ParseObject();
        read.Should().BeOfType<PdfReal>().Which.Value.Should().Be(value);
        BitConverter.DoubleToInt64Bits(((PdfReal)read).Value).Should().Be(BitConverter.DoubleToInt64Bits(value));
    }

    [Theory]
    [InlineData(double.MaxValue, 311)]
    [InlineData(-double.MaxValue, 312)]
    [InlineData(-double.Epsilon, 327)]
    public void A_real_at_the_ends_of_a_double_is_written_whole_within_327_bytes(double value, int length)
    {
        var written = Write(new PdfReal(value));

        written.Should().HaveCount(length);
        new PdfObjectParser(written).ParseObject().As<PdfReal>().Value.Should().Be(value);
    }

    [Fact]
    public void Containers_write_their_entries_in_order_separated_by_one_space()
    {
        var kids = new PdfArray([new PdfReference(new PdfObjectId(3)), new PdfReference(new PdfObjectId(12, 65_535))]);
        var page = new PdfDictionary();
        page.Set(PdfName.Type, PdfName.Page);
        page.Set(PdfName.Kids, kids);
        page.Set(PdfName.Get("Empty"), new PdfArray());
        page.Set(PdfName.Get("None"), new PdfDictionary());
        page.Set(PdfName.Get("Flags"), new PdfArray([PdfBoolean.True, PdfBoolean.False, PdfNull.Instance]));
        page.Set(PdfName.Count, PdfInteger.Create(long.MinValue));
        page.Set(PdfName.Parent, PdfNull.Instance);

        Text(page).Should().Be("<</Type /Page /Kids [3 0 R 12 65535 R] /Empty [] /None <<>> /Flags [true false null] /Count -9223372036854775808 /Parent null>>");
    }

    [Fact]
    public void A_dictionary_writes_its_entries_in_the_order_they_were_parsed()
    {
        var read = new PdfObjectParser("<< /Z 1 /A 2 /M 3 >>"u8.ToArray()).ParseObject();

        Text(read).Should().Be("<</Z 1 /A 2 /M 3>>");
    }

    [Fact]
    public void Containers_nested_as_deep_as_the_bound_are_written_and_read_back()
    {
        var value = Nested(PdfObjectParser.DefaultMaxDepth);

        new PdfObjectParser(Write(value)).ParseObject().Should().Match<PdfObject>(read => Same(read, value));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(8, 9)]
    [InlineData(PdfObjectParser.DefaultMaxDepth, PdfObjectParser.DefaultMaxDepth + 1)]
    [InlineData(1_000, 1_001)]
    public void Containers_nested_past_the_bound_are_refused(int bound, int depth)
    {
        var serializer = new PdfObjectSerializer(bound);

        FluentActions.Invoking(() => serializer.Write(Nested(depth), new ArrayBufferWriter<byte>()))
            .Should().Throw<PdfWriteException>().WithMessage($"The object nests containers deeper than {bound}, *");
        FluentActions.Invoking(() => serializer.Write(Nested(depth - 1), new ArrayBufferWriter<byte>())).Should().NotThrow();
    }

    [Theory]
    [InlineData(PdfObjectParser.DefaultMaxDepth, 0, "The object nests containers deeper than 128, *")]
    [InlineData(int.MaxValue, 0, "The object holds a dictionary that holds itself, *")]
    [InlineData(int.MaxValue, 200, "The object holds an array that holds itself, *")]
    public void A_container_that_holds_itself_is_refused_under_any_bound(int bound, int enteredAt, string message)
    {
        // A loop of two: a dictionary whose /Kids array holds it, entered at its dictionary, or 200 arrays deep.
        var array = new PdfArray();
        array.Add(PdfInteger.Create(1));
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Kids, array);
        array.Add(dictionary);
        var value = enteredAt == 0 ? dictionary : Nested(enteredAt, array);

        FluentActions.Invoking(() => new PdfObjectSerializer(bound).Write(value, new ArrayBufferWriter<byte>()))
            .Should().Throw<PdfWriteException>().WithMessage(message);
    }

    [Fact]
    public void Nesting_is_followed_without_recursion()
    {
        var value = new PdfArray();
        for (var i = 1; i < 300_000; i++)
        {
            value = new PdfArray([value]);
        }

        Write(value, int.MaxValue).Should().HaveCount(600_000);
    }

    [Fact]
    public void A_container_held_twice_past_the_checked_depth_is_no_loop()
    {
        var shared = new PdfArray([PdfInteger.Create(7)]);
        var twice = new PdfArray([shared, shared, new PdfArray([shared])]);
        var value = Nested(300, twice);
        var serializer = new PdfObjectSerializer(1_000);

        var output = new ArrayBufferWriter<byte>();
        serializer.Write(value, output);

        new PdfObjectParser(output.WrittenMemory, maxDepth: 1_000).ParseObject().Should().Match<PdfObject>(read => Same(read, value));
    }

    [Fact]
    public void A_serializer_that_refused_an_object_keeps_nothing_of_it()
    {
        // The refusal leaves 200 containers open; once the loop is broken, the same containers are written.
        var loop = new PdfArray();
        loop.Add(loop);
        var value = Nested(200, loop);
        var serializer = new PdfObjectSerializer(int.MaxValue);

        FluentActions.Invoking(() => serializer.Write(value, new ArrayBufferWriter<byte>())).Should().Throw<PdfWriteException>();

        loop.Set(0, PdfInteger.Create(1));
        var output = new ArrayBufferWriter<byte>();
        serializer.Write(value, output);
        output.WrittenSpan.ToArray().Should().Equal(Write(value, int.MaxValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_serializer_holds_no_reference_to_an_object_once_written_or_refused(bool refused)
    {
        // A serializer lives as long as what writes through it: what it wrote is the caller's to let go.
        var serializer = new PdfObjectSerializer();
        var written = WriteAndForget(serializer, refused);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        written.TryGetTarget(out _).Should().BeFalse();
        GC.KeepAlive(serializer);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<PdfObject> WriteAndForget(PdfObjectSerializer serializer, bool refused)
    {
        var value = Entry(PdfName.Kids, new PdfArray([PdfInteger.Create(1), refused ? new PdfReal(double.NaN) : PdfNull.Instance]));

        try
        {
            serializer.Write(value, new ArrayBufferWriter<byte>());
        }
        catch (PdfWriteException) when (refused)
        {
        }

        return new WeakReference<PdfObject>(value);
    }

    /// <summary>What no output holds, each refused with its message.</summary>
    private static readonly Dictionary<string, (Func<PdfObject> Value, string Message)> Unwritables = new()
    {
        ["NaN"] = (() => new PdfReal(double.NaN), "A real is NaN, which PDF has no notation for: a real is finite."),
        ["infinity"] = (() => new PdfReal(double.PositiveInfinity), "A real is Infinity, which PDF has no notation for: a real is finite."),
        ["infinity in an array"] = (() => new PdfArray([PdfInteger.Create(1), new PdfReal(double.NegativeInfinity)]), "A real is -Infinity, *"),
        ["name past U+00FF"] = (() => PdfName.Get("\u0100"), "The name /#C4#80 holds U+0100 at character 0, past U+00FF, which no byte carries: PdfName.FromText builds a name from text."),
        ["name past U+00FF after the ends of a byte"] = (() => PdfName.Get("\0\u00FF\u0100"), "The name * holds U+0100 at character 2, past U+00FF, *"),
        ["key past U+00FF"] = (() => Entry(PdfName.Get("Caf\u20AC"), PdfNull.Instance), "The name /Caf#E2#82#AC holds U+20AC at character 3, past U+00FF, *"),
        ["stream"] = (() => Stream(), "A stream stands where a direct value does: a stream is written only as an indirect object, its dictionary and its data by the writer."),
        ["stream in a dictionary"] = (() => Entry(PdfName.Contents, Stream()), "A stream stands where a direct value does: *"),
        ["stream an invalid file writes in an array"] = (() => new PdfObjectParser("[<</Length 3>>stream\nabc\nendstream 7]"u8.ToArray()).ParseObject(), "A stream stands where a direct value does: *"),
        ["negative number"] = (() => new PdfReference(new PdfObjectId(-1)), "A reference names object -1 of generation 0, which no file numbers: a number is 0 or more, a generation 0 to 65,535."),
        ["negative generation"] = (() => new PdfReference(new PdfObjectId(1, -1)), "A reference names object 1 of generation -1, *"),
        ["generation past 65535"] = (() => new PdfReference(new PdfObjectId(1, 65_536)), "A reference names object 1 of generation 65536, *"),
    };

    public static TheoryData<string> UnwritableCases => [.. Unwritables.Keys];

    [Theory]
    [MemberData(nameof(UnwritableCases))]
    public void What_no_output_holds_is_refused_typed(string name)
    {
        var (value, message) = Unwritables[name];

        FluentActions.Invoking(() => Write(value())).Should().Throw<PdfWriteException>().WithMessage(message);
    }

    [Fact]
    public void A_reference_to_object_0_or_to_the_last_number_a_file_can_hold_is_written()
    {
        Text(new PdfReference(new PdfObjectId(0))).Should().Be("0 0 R");
        Text(new PdfReference(new PdfObjectId(int.MaxValue, 65_535))).Should().Be("2147483647 65535 R");
    }

    [Fact]
    public void An_output_that_gives_no_more_room_than_asked_receives_the_same_bytes()
    {
        var value = new PdfArray(
        [
            new PdfString(Bytes(5_000, i => (byte)i)),
            new PdfString(Bytes(5_000, i => (byte)"()\\\rx"[i % 5]), hexadecimal: false),
            new PdfString(Bytes(5_000, _ => (byte)'x')),
            new PdfString(Bytes(3_000, i => (byte)i), hexadecimal: true),
            PdfName.Get(new string('#', 2_000) + new string('n', 2_000)),
            new PdfReal(-double.Epsilon),
            Nested(50),
        ]);

        var tight = new TightBufferWriter();
        new PdfObjectSerializer().Write(value, tight);

        tight.Written.Should().Equal(Write(value));
        new PdfObjectParser(tight.Written).ParseObject().Should().Match<PdfObject>(read => Same(read, value));
        tight.LargestAsked.Should().BeLessThanOrEqualTo(512, "a name or a string is written in pieces");
    }

    [Fact]
    public void Writing_an_object_allocates_nothing_once_the_serializer_has_written_one_as_deep()
    {
        var value = new PdfDictionary();
        value.Set(PdfName.Type, PdfName.Page);
        value.Set(PdfName.MediaBox, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), new PdfReal(595.276), new PdfReal(841.89)]));
        value.Set(PdfName.Get("Title"), new PdfString("Contrat (signé)\r"u8.ToArray()));
        value.Set(PdfName.ID, new PdfString(Bytes(16, i => (byte)(i * 17)), hexadecimal: true));
        value.Set(PdfName.Resources, Nested(PdfObjectParser.DefaultMaxDepth - 1));
        value.Set(PdfName.Parent, new PdfReference(new PdfObjectId(2)));

        var serializer = new PdfObjectSerializer();
        var output = new ArrayBufferWriter<byte>(64 * 1024);
        serializer.Write(value, output);

        var allocated = Allocations.Least(() =>
        {
            output.ResetWrittenCount();
            serializer.Write(value, output);
            return output.WrittenCount;
        }, out _);

        allocated.Should().Be(0);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(21)]
    public void A_token_that_meets_the_end_of_a_piece_is_written_whole_in_the_next(int left)
    {
        // A literal string fills the first 512-byte piece but for what is left; the widest integer, the widest reference
        // and a real follow it.
        var value = new PdfArray(
        [
            new PdfString(Bytes(512 - 3 - left, _ => (byte)'a')),
            PdfInteger.Create(long.MinValue),
            new PdfReference(new PdfObjectId(int.MaxValue, 65_535)),
            new PdfReal(-double.Epsilon),
        ]);

        var tight = new TightBufferWriter();
        new PdfObjectSerializer().Write(value, tight);

        new PdfObjectParser(tight.Written).ParseObject().Should().Match<PdfObject>(read => Same(read, value));
    }

    [Fact]
    public void An_output_that_gives_less_room_than_asked_is_refused()
    {
        FluentActions.Invoking(() => new PdfObjectSerializer().Write(PdfInteger.Create(1), new TightBufferWriter(shortBy: 1)))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("TightBufferWriter.GetSpan returned 511 bytes when asked for 512; an IBufferWriter returns at least the size asked.");
    }

    [Fact]
    public void A_dictionary_written_with_replacements_leaves_their_keys_out_and_writes_them_last_in_order()
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Length, PdfInteger.Create(999));
        dictionary.Set(PdfName.Type, PdfName.Get("XObject"));
        dictionary.Set(PdfName.Get("Prev"), PdfInteger.Create(5));
        dictionary.Set(PdfName.Get("Inner"), Entry(PdfName.Length, PdfInteger.Create(7)));

        var text = WriteReplaced(dictionary, [
            new(PdfName.Get("ID"), new PdfArray([new PdfString(new byte[] { 1, 2 }, hexadecimal: true), PdfInteger.Create(3)])),
            new(PdfName.Get("Prev"), null),
            new(PdfName.Length, new PdfReference(new PdfObjectId(4))),
            new(PdfName.Get("Absent"), null),
        ]);

        text.Should().Be("<</Type /XObject /Inner <</Length 7>> /ID [<0102> 3] /Length 4 0 R>>", "a nested dictionary keeps its own /Length");
    }

    [Fact]
    public void A_dictionary_written_with_no_replacement_is_written_as_it_is()
    {
        var dictionary = Entry(PdfName.Length, PdfInteger.Create(1));

        WriteReplaced(dictionary, []).Should().Be(Text(dictionary));
        WriteReplaced(new PdfDictionary(), [new(PdfName.Length, PdfInteger.Create(2))]).Should().Be("<</Length 2>>");
        WriteReplaced(new PdfDictionary(), [new(PdfName.Length, null)]).Should().Be("<<>>");
    }

    [Fact]
    public void A_replacing_value_is_a_scalar_or_an_array_of_scalars()
    {
        var serializer = new PdfObjectSerializer();
        var output = new ArrayBufferWriter<byte>();

        foreach (var container in new PdfObject[] { new PdfDictionary(), Stream(), new PdfArray([new PdfArray()]), new PdfArray([new PdfDictionary()]), new PdfArray([Stream()]) })
        {
            FluentActions.Invoking(() => serializer.WriteDictionary(new PdfDictionary(), output, [new(PdfName.Length, container)]))
                .Should().Throw<ArgumentException>().WithMessage("The value replacing /Length is a container; a replacing value is a scalar or an array of scalars.*")
                .And.ParamName.Should().Be("replaced");
        }

        FluentActions.Invoking(() => serializer.WriteDictionary(new PdfDictionary(), output, [new(null!, PdfNull.Instance)]))
            .Should().Throw<ArgumentNullException>().And.ParamName.Should().Be("replaced");
        FluentActions.Invoking(() => serializer.WriteDictionary(null!, output, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => serializer.WriteDictionary(new PdfDictionary(), null!, [])).Should().Throw<ArgumentNullException>();
        output.WrittenCount.Should().Be(0, "nothing is written before the replacements are checked");
    }

    [Fact]
    public void A_replacing_array_is_held_to_the_bound_as_a_container_inside_the_dictionary()
    {
        var identifier = new PdfArray([PdfInteger.Create(1)]);

        FluentActions.Invoking(() => new PdfObjectSerializer(1).WriteDictionary(new PdfDictionary(), new ArrayBufferWriter<byte>(), [new(PdfName.Get("ID"), identifier)]))
            .Should().Throw<PdfWriteException>()
            .WithMessage("The object nests containers deeper than 1, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): an array inside 1 others would read as null.");

        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer(2).WriteDictionary(new PdfDictionary(), output, [new(PdfName.Get("ID"), identifier), new(PdfName.Get("N"), PdfInteger.Create(2))]);
        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be("<</ID [1] /N 2>>");
    }

    [Fact]
    public void A_dictionary_inside_another_is_written_with_the_entries_the_map_gives_in_place_of_its_own()
    {
        var inner = new PdfDictionary();
        inner.Set(PdfName.Type, PdfName.Get("Annot"));
        inner.Set(PdfName.Get("V"), PdfInteger.Create(1));
        var outer = new PdfDictionary();
        outer.Set(PdfName.Get("Inner"), inner);
        outer.Set(PdfName.Get("Kept"), Entry(PdfName.Get("V"), PdfInteger.Create(2)));
        var map = new Replacing(dictionary => ReferenceEquals(dictionary, inner) ? [new(PdfName.Get("V"), null), new(PdfName.Get("N"), PdfInteger.Create(3))] : null);

        Written(new PdfArray([outer]), map).Should().Be("[<</Inner <</Type /Annot /N 3>> /Kept <</V 2>>>>]");
        Written(inner, map).Should().Be("<</Type /Annot /V 1>>", "the outermost dictionary's replacements are the caller's");
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().WriteDictionary(outer, output, [new(PdfName.Get("Kept"), null)], map);
        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be("<</Inner <</Type /Annot /N 3>>>>");
    }

    [Fact]
    public void A_replacing_array_the_map_gives_is_held_to_the_bound_as_a_container_inside_its_dictionary()
    {
        var inner = new PdfDictionary();
        var map = new Replacing(dictionary => ReferenceEquals(dictionary, inner) ? [new(PdfName.Get("ID"), new PdfArray([PdfInteger.Create(1)]))] : null);
        var value = new PdfArray([inner]);

        FluentActions.Invoking(() => new PdfObjectSerializer(2).Write(value, new ArrayBufferWriter<byte>(), map))
            .Should().Throw<PdfWriteException>()
            .WithMessage("The object nests containers deeper than 2, the bound a reader follows (PdfReaderLimits.MaxNestingDepth): an array inside 2 others would read as null.");

        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer(3).Write(value, output, map);
        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be("[<</ID [1]>>]");
    }

    [Fact]
    public void A_serializer_takes_a_positive_bound_an_object_and_an_output()
    {
        FluentActions.Invoking(() => new PdfObjectSerializer(0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfObjectSerializer(-1)).Should().Throw<ArgumentOutOfRangeException>();
        new PdfObjectSerializer(1).MaxDepth.Should().Be(1);
        FluentActions.Invoking(() => new PdfObjectSerializer().Write(null!, new ArrayBufferWriter<byte>())).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfObjectSerializer().Write(PdfNull.Instance, null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_continued_array_is_written_with_the_references_after_its_elements_wherever_it_stands()
    {
        var kids = new PdfArray([new PdfReference(new PdfObjectId(3, 0))]);
        var other = new PdfArray([new PdfReference(new PdfObjectId(3, 0))]);
        var root = new PdfDictionary();
        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Get("Other"), other);
        var serializer = new PdfObjectSerializer();
        serializer.Continue(kids, new PdfObjectId[] { new(7, 0), new(5, 2) });
        var output = new ArrayBufferWriter<byte>();

        serializer.Write(root, output);
        serializer.Write(new PdfArray([kids]), output);

        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be(
            "<</Kids [3 0 R 7 0 R 5 2 R] /Other [3 0 R]>>[[3 0 R 7 0 R 5 2 R]]",
            "the array continued is known by its identity, an equal one left as it is");
        FluentActions.Invoking(() => serializer.Continue(null!, default)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_continued_arrays_references_are_mapped_as_its_own_elements_are()
    {
        var empty = new PdfArray();
        var serializer = new PdfObjectSerializer();
        serializer.Continue(empty, new PdfObjectId[] { new(7, 0), new(8, 0), new(9, 0) });
        var output = new ArrayBufferWriter<byte>();

        // 7 is renumbered, 8 names nothing and takes an object whose value is null, 9 names nothing and is written null.
        serializer.Write(empty, output, new Renumbering());

        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be("[70 0 R 80 0 R null]");
    }

    /// <summary>A map that renumbers object 7 as 70, and gives object 8, which names nothing, an object whose value is null.</summary>
    private sealed class Renumbering : IPdfReferenceMap
    {
        public bool TryMap(PdfReference reference, out PdfObjectId mapped) => TryMap(reference.Id, out mapped);

        public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
        {
            mapped = id.Number == 7 ? new PdfObjectId(70, 0) : default;
            return id.Number == 7;
        }

        public PdfObjectId MapNothing(PdfObjectId id) => id.Number == 8 ? new PdfObjectId(80, 0) : default;

        public PdfObjectId MapStream(PdfStream stream) => default;
    }

    /// <summary>A map that maps each reference to itself, and gives a dictionary inside another the entries <paramref name="replacing"/> does.</summary>
    private sealed class Replacing(Func<PdfDictionary, KeyValuePair<PdfName, PdfObject?>[]?> replacing) : IPdfReferenceMap
    {
        public bool TryMap(PdfReference reference, out PdfObjectId mapped) => TryMap(reference.Id, out mapped);

        public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
        {
            mapped = id;
            return true;
        }

        public PdfObjectId MapNothing(PdfObjectId id) => default;

        public PdfObjectId MapStream(PdfStream stream) => default;

        KeyValuePair<PdfName, PdfObject?>[]? IPdfReferenceMap.Replacing(PdfDictionary dictionary) => replacing(dictionary);
    }

    private static string Written(PdfObject value, IPdfReferenceMap map)
    {
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().Write(value, output, map);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static byte[] Write(PdfObject value, int maxDepth = PdfObjectParser.DefaultMaxDepth)
    {
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer(maxDepth).Write(value, output);
        return output.WrittenSpan.ToArray();
    }

    private static string Text(PdfObject value) => Encoding.Latin1.GetString(Write(value));

    private static string WriteReplaced(PdfDictionary dictionary, ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> replaced)
    {
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().WriteDictionary(dictionary, output, replaced);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static byte[] Bytes(int length, Func<int, byte> at)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = at(i);
        }

        return bytes;
    }

    private static PdfStream Stream() => new(new PdfDictionary(), PdfStreamData.FromMemory(ReadOnlyMemory<byte>.Empty));

    private static PdfDictionary Entry(PdfName key, PdfObject value)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(key, value);
        return dictionary;
    }

    /// <summary>
    /// <paramref name="depth"/> containers nested one in the next, arrays and dictionaries in turn, the innermost holding
    /// <paramref name="innermost"/>, or an integer.
    /// </summary>
    private static PdfObject Nested(int depth, PdfObject? innermost = null)
    {
        var value = innermost ?? PdfInteger.Create(depth);
        var containers = innermost is PdfArray or PdfDictionary ? depth - 1 : depth;

        for (var i = 0; i < containers; i++)
        {
            value = i % 2 == 0 ? new PdfArray([value]) : Entry(PdfName.Get("K"), value);
        }

        return value;
    }

    /// <summary>
    /// Whether <paramref name="read"/> is <paramref name="written"/>: the same type and value, a real to its bits, a name the
    /// same interned one, a string the same bytes in the same notation, a dictionary the same entries in the same order —
    /// an entry whose value is null being none, as the parser reads it (ISO 32000-1, 7.3.7).
    /// </summary>
    private static bool Same(PdfObject read, PdfObject written) => (read, written) switch
    {
        (PdfNull, PdfNull) => true,
        (PdfBoolean a, PdfBoolean b) => a.Value == b.Value,
        (PdfInteger a, PdfInteger b) => a.Value == b.Value,
        (PdfReal a, PdfReal b) => BitConverter.DoubleToInt64Bits(a.Value) == BitConverter.DoubleToInt64Bits(b.Value),
        (PdfName a, PdfName b) => ReferenceEquals(a, b),
        (PdfString a, PdfString b) => a.IsHexadecimal == b.IsHexadecimal && a.Bytes.Span.SequenceEqual(b.Bytes.Span),
        (PdfReference a, PdfReference b) => a.Id == b.Id,
        (PdfArray a, PdfArray b) => a.Count == b.Count && Enumerable.Range(0, a.Count).All(i => Same(a[i], b[i])),
        (PdfDictionary a, PdfDictionary b) => SameEntries(a, b),
        _ => false,
    };

    private static bool SameEntries(PdfDictionary read, PdfDictionary written)
    {
        var expected = written.Where(entry => entry.Value is not PdfNull).ToList();
        var actual = read.ToList();

        return actual.Count == expected.Count &&
            actual.Zip(expected).All(pair => ReferenceEquals(pair.First.Key, pair.Second.Key) && Same(pair.First.Value, pair.Second.Value));
    }

    /// <summary>
    /// Objects of every kind: names over all 256 byte values, strings of every byte, carriage returns among them, in both
    /// notations, integers over all of a <see cref="long"/>, reals from 1e-10 to 1e30 of either sign, −0 and any finite
    /// double drawn from its bits, references over every identifier a file can hold, and containers up to
    /// <paramref name="depth"/> levels deep.
    /// </summary>
    private static Gen<PdfObject> Objects(int depth)
    {
        var anyByte = Gen.Frequency((3, Gen.Choose(0, 255)), (1, Gen.Elements(0x00, 0x0D, 0x0A, 0x28, 0x29, 0x5C, 0x23, 0x2F, 0x20, 0x7F, 0xFF)));
        var name = from length in Gen.Choose(0, 12)
                   from values in Gen.ArrayOf(anyByte, length)
                   select (PdfObject)PdfName.Get(new string(Array.ConvertAll(values, value => (char)value)));
        var text = from length in Gen.Choose(0, 24)
                   from values in Gen.ArrayOf(anyByte, length)
                   from hexadecimal in Gen.Elements(false, true)
                   select (PdfObject)new PdfString(Array.ConvertAll(values, value => (byte)value), hexadecimal);
        var integer = from high in Gen.Choose(int.MinValue, int.MaxValue)
                      from low in Gen.Choose(int.MinValue, int.MaxValue)
                      from small in Gen.Choose(-1_000, 1_000)
                      from wide in Gen.Elements(false, true)
                      select (PdfObject)PdfInteger.Create(wide ? ((long)high << 32) | (uint)low : small);
        var ranged = from mantissa in Gen.Choose(1, int.MaxValue)
                     from exponent in Gen.Choose(-10, 30)
                     from negative in Gen.Elements(false, true)
                     let magnitude = Math.Clamp(mantissa / (double)int.MaxValue * Math.Pow(10, exponent), 1e-10, 1e30)
                     select negative ? -magnitude : magnitude;
        var anyBits = from high in Gen.Choose(int.MinValue, int.MaxValue)
                      from low in Gen.Choose(int.MinValue, int.MaxValue)
                      let value = BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)low)
                      where double.IsFinite(value)
                      select value;
        var real = Gen.Frequency((4, ranged), (2, anyBits), (1, Gen.Elements(-0.0, 0.0, 1e-10, 1e30, 4.0, -1.0)))
            .Select(value => (PdfObject)new PdfReal(value));
        var reference = from number in Gen.Frequency((4, Gen.Choose(0, 100_000)), (1, Gen.Choose(0, int.MaxValue)))
                        from generation in Gen.Frequency((4, Gen.Constant(0)), (1, Gen.Choose(0, PdfObjectId.MaxGeneration)))
                        select (PdfObject)new PdfReference(new PdfObjectId(number, generation));
        var keyword = Gen.Elements<PdfObject>(PdfBoolean.True, PdfBoolean.False, PdfNull.Instance);
        var scalar = Gen.OneOf(name, text, integer, real, reference, keyword);

        if (depth == 0)
        {
            return scalar;
        }

        var inner = Objects(depth - 1);
        var counts = Gen.Choose(0, 6);
        var array = from n in counts
                    from items in Gen.ArrayOf(inner, n)
                    select (PdfObject)new PdfArray(items);
        var dictionary = from n in counts
                         from keys in Gen.ArrayOf(name, n)
                         from values in Gen.ArrayOf(inner, n)
                         select (PdfObject)Dictionary(keys, values);

        return Gen.Frequency((3, scalar), (1, array), (1, dictionary));
    }

    private static PdfDictionary Dictionary(PdfObject[] keys, PdfObject[] values)
    {
        var dictionary = new PdfDictionary();
        for (var i = 0; i < keys.Length; i++)
        {
            dictionary.Set((PdfName)keys[i], values[i]);
        }

        return dictionary;
    }

    /// <summary>
    /// An output that gives exactly the room it is asked for, or <paramref name="shortBy"/> bytes less, and keeps what was
    /// written.
    /// </summary>
    private sealed class TightBufferWriter(int shortBy = 0) : IBufferWriter<byte>
    {
        private readonly List<byte> _written = [];
        private byte[] _room = [];

        public byte[] Written => [.. _written];

        public int LargestAsked { get; private set; }

        public void Advance(int count) => _written.AddRange(_room.AsSpan(0, count));

        public Memory<byte> GetMemory(int sizeHint = 0) => _room = new byte[Math.Max(sizeHint - shortBy, 1)];

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            LargestAsked = Math.Max(LargestAsked, sizeHint);
            return GetMemory(sizeHint).Span;
        }
    }
}
