using System.Text;
using AdCodicem.Pdf.Barcodes;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

public class DataMatrixTests
{
    /// <summary>Contents that make an encoder change encodations.</summary>
    private static Gen<byte[]> Contents(int runs, int length) =>
        from count in Gen.Choose(1, runs)
        from parts in Gen.OneOf(
            Characters("0123456789", length), Characters("ABCXYZ 0189", length), Characters("abcxyz 0189", length), Characters("ABZ09 \r*>", length),
            Characters("!/:@A[^", length), Characters("\0\u001f_`{\u007f", length), Gen.Choose(0, 255).Select(value => (byte)value).ArrayOf(length)).ArrayOf(count)
        select parts.SelectMany(part => part).ToArray();

    private static Gen<byte[]> Characters(string characters, int length) =>
        from count in Gen.Choose(1, length)
        from some in Gen.Elements(characters.Select(character => (byte)character)).ArrayOf(count)
        select some;

    [Fact]
    public void Any_bytes_read_back_from_the_modules()
    {
        Prop.ForAll(Contents(12, 40).ToArbitrary(), content =>
        {
            var code = DataMatrix.Create(content);
            var read = DataMatrixReader.Read(code.Modules);
            var start = content.AsSpan(0, int.Min(content.Length, 47)).ToArray();
            return read.Content.AsSpan().SequenceEqual(content) && !read.DeclaresUtf8 && code.Equals(DataMatrix.Create(content))
                && DataMatrixReader.Read(DataMatrix.Create(start, options => options.AsRectangle()).Modules).Content.AsSpan().SequenceEqual(start);
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void No_choice_of_encodations_takes_a_smaller_symbol()
    {
        Prop.ForAll(Contents(4, 5).Where(content => content.Length <= 14).ToArbitrary(), Gen.Elements(Enum.GetValues<DataMatrixShape>()).ToArbitrary(), (content, shape) =>
        {
            var code = DataMatrix.Create(content, new DataMatrixOptions { Shape = shape });
            var read = DataMatrixReader.Read(code.Modules);
            var sizes = DataMatrixReader.Sizes.Where(size => size.Rows == size.Columns == (shape == DataMatrixShape.Square)).Select(size => size.Data);
            return read.Content.AsSpan().SequenceEqual(content) && read.Data == DataMatrixSearch.Smallest(content, sizes);
        }).Check(PropertyTests.Settings);
    }

    [Theory]
    [InlineData("0123456789", "A")]
    [InlineData("ABCDEFGHI", "C")]
    [InlineData("abcdefghijkl", "T")]
    [InlineData(">AB*CDEF\rGHI", "X")]
    [InlineData("!A!A!A!A!A!A!A!", "E")]
    [InlineData("\u0080\u0081\u0082\u0083\u0084", "B")]
    [InlineData("0123456789abcdefghijkl\u0080\u0081\u0082\u0083\u0084ABCDEFGHI", "ATBC")]
    public void An_encodation_is_chosen_where_it_is_the_shortest(string text, string encodations)
    {
        var read = DataMatrixReader.Read(DataMatrix.Create(Encoding.Latin1.GetBytes(text)).Modules);

        read.Encodations.Should().Be(encodations);
        read.Content.Should().Equal(Encoding.Latin1.GetBytes(text));
    }

    /// <summary>The ends of an encodation at the last codewords of a symbol, which each of these fills.</summary>
    [Theory]
    [InlineData("12AAAAAAAA", "AC", 8)] // Two letters that make no group of three.
    [InlineData("12AAAAAAAAA", "AC", 8)] // A whole group, and no codeword to leave it.
    [InlineData("ABCDEFGHI\t", "CA", 8)] // A last codeword that is read in ASCII.
    [InlineData("ABCDEFGHI", "C", 8)] // A last codeword that leaves the encodation, with nothing after.
    [InlineData("!A!A!A!A01", "EA", 8)] // One codeword after EDIFACT, then two, that are read in ASCII.
    [InlineData("((((((((((((ab", "EA", 12)]
    [InlineData("/////////////", "AE", 12)] // The last three, for three characters and what ends EDIFACT.
    [InlineData("12\u0080\u0081\u0082\u0083\u0084", "AB", 8)] // A run of bytes to the end.
    public void An_encodation_ends_with_its_symbol(string text, string encodations, int data)
    {
        var read = DataMatrixReader.Read(DataMatrix.Create(Encoding.Latin1.GetBytes(text)).Modules);

        (read.Encodations, read.Used, read.Data).Should().Be((encodations, data, data));
        read.Content.Should().Equal(Encoding.Latin1.GetBytes(text));
    }

    public static TheoryData<int, int> EverySize => [.. DataMatrixReader.Sizes.Select(size => (size.Rows, size.Columns))];

    /// <summary>The capacity of each size, in digits, capitals and bytes, by its codewords: 3,116, 2,335 and 1,556 at most, as Wikipedia has them.</summary>
    [Theory]
    [MemberData(nameof(EverySize))]
    public void A_size_holds_what_its_codewords_do_and_no_more(int rows, int columns)
    {
        var size = DataMatrixReader.Sizes.Single(size => (size.Rows, size.Columns) == (rows, columns));
        var options = new DataMatrixOptions { Shape = rows == columns ? DataMatrixShape.Square : DataMatrixShape.Rectangle };
        var letters = ((size.Data - 1) / 2 * 3) + ((size.Data - 1) % 2);

        foreach (var (character, count) in new[] { ('7', 2 * size.Data), ('A', int.Max(letters, size.Data)), ('\u00ff', size.Data - 2) })
        {
            var content = Encoding.Latin1.GetBytes(new string(character, count));
            var code = DataMatrix.Create(content, options);
            (code.Rows, code.Columns).Should().Be((rows, columns), $"{count} of {character}");
            DataMatrixReader.Read(code.Modules).Content.Should().Equal(content);

            byte[] more = [.. content, content[0]];

            if ((rows, columns) is (144, 144) or (16, 48))
            {
                FluentActions.Invoking(() => DataMatrix.Create(more, options)).Should().Throw<ArgumentException>().WithParameterName("content");
            }
            else
            {
                DataMatrix.Create(more, options).Modules.Should().NotBe(code.Modules);
                (DataMatrix.Create(more, options).Columns > columns || DataMatrix.Create(more, options).Rows > rows).Should().BeTrue();
            }
        }
    }

    [Fact]
    public void A_long_run_of_bytes_says_how_long_it_is_in_two_codewords()
    {
        foreach (var length in new[] { 249, 250, 251, 499, 500, 1000, 1554, 1555, 1556 })
        {
            var content = Enumerable.Range(0, length).Select(value => (byte)(128 + (value % 100))).ToArray();
            DataMatrixReader.Read(DataMatrix.Create(content).Modules).Content.Should().Equal(content, $"{length} bytes");
        }

        // Then an encodation of its own for what follows.
        byte[] mixed = [.. Enumerable.Repeat((byte)200, 300), .. "0123456789012345"u8];
        var read = DataMatrixReader.Read(DataMatrix.Create(mixed).Modules);
        (read.Encodations, read.Used).Should().Be(("BA", 1 + 2 + 300 + 8));
        read.Content.Should().Equal(mixed);
    }

    [Theory]
    [InlineData("Facture n° 2026-118", true)]
    [InlineData("\ud83d\ude00", true)]
    [InlineData("INVOICE 2026-118\n", false)]
    public void A_text_outside_ascii_says_it_is_in_utf_8_unless_told_not_to(string text, bool declares)
    {
        var declared = DataMatrixReader.Read(DataMatrix.Create(text).Modules);
        var guessed = DataMatrixReader.Read(DataMatrix.Create(text, options => options.LeaveEncodingUndeclared()).Modules);

        Encoding.UTF8.GetString(declared.Content).Should().Be(text);
        guessed.Content.Should().Equal(declared.Content);
        (declared.DeclaresUtf8, guessed.DeclaresUtf8).Should().Be((declares, false));
        DataMatrixReader.Read(DataMatrix.Create(Encoding.UTF8.GetBytes(text), options => options.AsRectangle()).Modules).DeclaresUtf8.Should().BeFalse();
    }

    [Theory]
    [InlineData("(01)09506000134352(10)1234(17)201231", "A")]
    [InlineData("(10)ABCDEFGHIJK(01)09506000134352", "ACA")]
    [InlineData("(01)09506000134352(10)ABCDEFGH(21)IJKLMNOPQR", "AC")] // The separator is in capitals,
    [InlineData("(01)09506000134352(10)abcdefgh(21)ijklmnopqr", "AT")] // then in small letters.
    public void Gs1_data_starts_with_fnc1_and_has_one_between_its_elements(string text, string encodations)
    {
        var data = Gs1Data.Parse(text);
        var read = DataMatrixReader.Read(DataMatrix.Create(data).Modules);
        var plain = DataMatrixReader.Read(DataMatrix.Create(data.ElementString).Modules);

        (read.IsGs1, read.DeclaresUtf8, read.Encodations).Should().Be((true, false, encodations));
        read.Content.Should().Equal(Encoding.ASCII.GetBytes(data.ElementString));
        plain.IsGs1.Should().BeFalse("the same characters are GS1 data where it is said alone");
        DataMatrix.Create(data).Should().NotBe(DataMatrix.Create(data.ElementString));
        DataMatrixReader.Read(DataMatrix.Create(data, options => options.AsRectangle()).Modules).Content.Should().Equal(read.Content);
    }

    [Fact]
    public void No_choice_of_encodations_takes_a_smaller_symbol_for_gs1_data()
    {
        var contents = from texts in Contents(3, 5).ArrayOf(2)
                       select texts.Select(text => string.Concat(text.Where(value => char.IsAsciiLetterOrDigit((char)value) || value is (byte)'/' or (byte)'!').Take(9).Select(value => (char)value))).ToArray();

        Prop.ForAll(contents.Where(texts => texts.All(text => text.Length > 0)).ToArbitrary(), texts =>
        {
            var data = Gs1Data.Parse($"(91){texts[0]}(92){texts[1]}");
            var content = Encoding.ASCII.GetBytes(data.ElementString);
            var read = DataMatrixReader.Read(DataMatrix.Create(data).Modules);
            var sizes = DataMatrixReader.Sizes.Where(size => size.Rows == size.Columns).Select(size => size.Data);
            return read.IsGs1 && read.Content.AsSpan().SequenceEqual(content) && read.Data == DataMatrixSearch.Smallest(content, sizes, before: 1);
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void Gs1_data_no_code_holds_is_refused()
    {
        FluentActions.Invoking(() => DataMatrix.Create((Gs1Data)null!)).Should().Throw<ArgumentNullException>().WithParameterName("data");
        FluentActions.Invoking(() => DataMatrix.Create(Gs1Data.Parse("(91)A"), (Action<DataMatrixOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");

        // A rectangle has 49 codewords: FNC1 takes one, and each pair of digits one.
        var most = Gs1Data.Parse($"(00)395011015300000011(91){new string('1', 74)}");
        DataMatrix.Create(most, options => options.AsRectangle()).Columns.Should().Be(48);
        FluentActions.Invoking(() => DataMatrix.Create(Gs1Data.Parse(most.Text + "11"), options => options.AsRectangle())).Should().Throw<ArgumentException>().WithParameterName("data")
            .WithMessage("*takes 50 codewords of its 49, 1 of them to say that it is GS1 data.*");
        FluentActions.Invoking(() => DataMatrix.Create(Gs1Data.Parse(most.Text + "1111"), options => options.AsRectangle())).Should().Throw<ArgumentException>().WithParameterName("data")
            .WithMessage("*has 100 characters.*");
    }

    [Fact]
    public void A_content_no_code_holds_is_refused_and_a_huge_one_before_any_work()
    {
        FluentActions.Invoking(() => DataMatrix.Create((string)null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => DataMatrix.Create("a", (Action<DataMatrixOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => DataMatrix.Create("a"u8, (Action<DataMatrixOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("options");
        FluentActions.Invoking(() => DataMatrix.Create("")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*none was given*");
        FluentActions.Invoking(() => DataMatrix.Create(ReadOnlySpan<byte>.Empty)).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*none was given*");
        FluentActions.Invoking(() => DataMatrix.Create("a\uD800")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*U+D800 at 1*");

        FluentActions.Invoking(() => DataMatrix.Create(new string('1', 3117))).Should().Throw<ArgumentException>().WithParameterName("text")
            .WithMessage("*Square holds at most 3116 digits, 2335 capitals and digits, or 1556 bytes, and this content has 3117 characters.*");
        FluentActions.Invoking(() => DataMatrix.Create(new string('1', 99), options => options.AsRectangle())).Should().Throw<ArgumentException>()
            .WithMessage("*Rectangle holds at most 98 digits, 72 capitals and digits, or 47 bytes, and this content has 99 characters.*");
        FluentActions.Invoking(() => DataMatrix.Create(new string('€', 1500))).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*has 4500 bytes.*");
        FluentActions.Invoking(() => DataMatrix.Create(Enumerable.Repeat((byte)200, 1557).ToArray())).Should().Throw<ArgumentException>().WithParameterName("content")
            .WithMessage("*takes 1559 codewords of its 1558.*");

        FluentActions.Invoking(() => DataMatrix.Create(new byte[3117])).Should().Throw<ArgumentException>().WithParameterName("content").WithMessage("*has 3117 bytes.*");

        // What says the encoding takes two codewords.
        var full = new string('é', 777);
        DataMatrixReader.Read(DataMatrix.Create(full).Modules).Content.Should().Equal(Encoding.UTF8.GetBytes(full));
        FluentActions.Invoking(() => DataMatrix.Create(full + "é")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*takes 1560 codewords of its 1558, 2 of them to say that it is in UTF-8.*");
        DataMatrix.Create(full + "é", options => options.LeaveEncodingUndeclared()).Rows.Should().Be(144);

        // The length is refused before the text is read into a buffer, which would find the surrogate.
        FluentActions.Invoking(() => DataMatrix.Create(new string('1', 10_000) + "\uD800")).Should().Throw<ArgumentException>().WithMessage("*has 10001 characters.*");
    }

    [Fact]
    public void Codes_are_equal_by_what_they_say_and_how()
    {
        var code = DataMatrix.Create("ABC-000123");

        code.Should().Be(DataMatrix.Create("ABC-000123"u8)).And.NotBe(DataMatrix.Create("ABC-000124"));
        code.Should().NotBe(DataMatrix.Create("ABC-000123", options => options.AsRectangle()));
    }
}
