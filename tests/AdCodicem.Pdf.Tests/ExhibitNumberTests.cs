using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary><see cref="PdfExhibitNumber"/>, a piece's number (ADR 74): what is one, how it is written, and the order of pieces.</summary>
public class ExhibitNumberTests
{
    private static readonly Config Properties =
        Config.QuickThrowOnFailure.WithMaxTest(1000).WithReplay(0x5EED_1315UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    private static readonly string[] InOrder =
    [
        "1", "2", "2.1", "2.1.1", "2.1 bis", "2.2", "2.9", "2.10", "2 bis", "2 ter", "2 decies", "2 vicies", "3", "12", "12.1", "12.1 bis", "12 bis", "12 ter", "13",
        "2147483647",
    ];

    private static Arbitrary<PdfExhibitNumber> Numbers => (
        from levels in Gen.Choose(1, 3).NonEmptyListOf()
        from ordinal in Gen.Elements("", " bis", "ter", " Quater")
        select PdfExhibitNumber.Create(string.Join('.', levels.Take(5)) + ordinal)).ToArbitrary();

    [Theory]
    [InlineData("2", "2")]
    [InlineData(" 2.1 ", "2.1")]
    [InlineData("12bis", "12 bis")]
    [InlineData("12 \u00a0BIS", "12 bis")]
    [InlineData("2.10 ter", "2.10 ter")]
    [InlineData("1 vicies", "1 vicies")]
    public void A_number_is_written_one_way(string text, string expected)
    {
        var number = PdfExhibitNumber.Create(text);

        number.Value.Should().Be(expected);
        number.ToString().Should().Be(expected);
        number.IsEmpty.Should().BeFalse();
        PdfExhibitNumber.Parse(text.AsSpan(), CultureInfo.InvariantCulture).Should().Be(number);
        PdfExhibitNumber.Parse(text, CultureInfo.InvariantCulture).Should().Be(number);
        PdfExhibitNumber.Create(text).Should().Be(number);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("0")]
    [InlineData("01")]
    [InlineData("2.0")]
    [InlineData("2.")]
    [InlineData(".2")]
    [InlineData("2..1")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("2147483648")]
    [InlineData("99999999999999999999")]
    [InlineData("bis")]
    [InlineData("12 encore")]
    [InlineData("12 bis.1")]
    [InlineData("12 bis ter")]
    [InlineData("2. 1")]
    [InlineData("\u0662")]
    public void Any_other_text_is_refused(string? text)
    {
        PdfExhibitNumber.TryParse(text, out var number).Should().BeFalse();
        PdfExhibitNumber.TryParse(text, CultureInfo.InvariantCulture, out _).Should().BeFalse();
        PdfExhibitNumber.TryParse(text.AsSpan(), CultureInfo.InvariantCulture, out _).Should().BeFalse();
        PdfExhibitNumber.TryCreate(text, out _).Should().BeFalse();
        number.IsEmpty.Should().BeTrue();
        FluentActions.Invoking(() => PdfExhibitNumber.Create(text!)).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void A_number_of_100_characters_is_the_longest()
    {
        var longest = string.Join('.', Enumerable.Repeat(1, 49)) + ".10";

        longest.Should().HaveLength(100);
        PdfExhibitNumber.Create(longest).Value.Should().Be(longest);
        PdfExhibitNumber.TryCreate(longest + "0", out _, out var validation).Should().BeFalse();
        validation.ErrorMessage.Should().Contain("100 characters");
    }

    [Fact]
    public void A_text_is_measured_as_given_and_as_the_number_is_written()
    {
        var levels = string.Join('.', Enumerable.Repeat(1, 49));

        PdfExhibitNumber.TryCreate($"1{new string(' ', 96)}bis", out _).Should().BeTrue();
        PdfExhibitNumber.TryCreate($"1{new string(' ', 97)}bis", out _).Should().BeFalse();
        PdfExhibitNumber.TryCreate(levels[..^2] + " bis", out _).Should().BeTrue();
        PdfExhibitNumber.TryCreate(levels + "bis", out var number, out var validation).Should().BeFalse();
        number.IsEmpty.Should().BeTrue();
        validation.ErrorMessage.Should().Contain("100 characters");
    }

    [Fact]
    public void The_nineteen_ordinals_are_in_order()
    {
        string[] ordinals =
        [
            "bis", "ter", "quater", "quinquies", "sexies", "septies", "octies", "nonies", "decies", "undecies", "duodecies", "terdecies",
            "quaterdecies", "quindecies", "sexdecies", "septdecies", "octodecies", "novodecies", "vicies",
        ];

        ordinals.Select(ordinal => PdfExhibitNumber.Create("4 " + ordinal)).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Pieces_are_in_the_order_a_case_file_has_them()
    {
        var numbers = InOrder.Select(PdfExhibitNumber.Parse).ToList();

        for (var left = 0; left < numbers.Count; left++)
        {
            for (var right = 0; right < numbers.Count; right++)
            {
                var (one, other) = (numbers[left], numbers[right]);
                Math.Sign(one.CompareTo(other)).Should().Be(left.CompareTo(right), "{0} and {1}", one, other);
                (one < other).Should().Be(left < right);
                (one <= other).Should().Be(left <= right);
                (one > other).Should().Be(left > right);
                (one >= other).Should().Be(left >= right);
                (one == other).Should().Be(left == right);
                (one != other).Should().Be(left != right);
            }
        }
    }

    [Fact]
    public void The_order_is_total_and_transitive_and_agrees_with_equality()
    {
        Check.One(Properties, Prop.ForAll(Numbers, Numbers, Numbers, (a, b, c) =>
            Math.Sign(a.CompareTo(b)) == -Math.Sign(b.CompareTo(a))
            && (a.CompareTo(b) == 0) == a.Equals(b)
            && (!a.Equals(b) || a.GetHashCode() == b.GetHashCode())
            && (a > b || b > c || a <= c)));
    }

    [Fact]
    public void Any_text_gives_a_number_that_reads_back_or_none()
    {
        Check.One(Properties, Prop.ForAll(ArbMap.Default.ArbFor<string?>(), Numbers, (text, number) =>
            (!PdfExhibitNumber.TryParse(text, out var read) || PdfExhibitNumber.Create(read.Value) == read)
            && PdfExhibitNumber.Create(number.Value) == number));
    }

    [Fact]
    public void A_number_is_text_in_json_as_a_value_and_as_a_key()
    {
        var pieces = new Dictionary<PdfExhibitNumber, PdfExhibitNumber> { [PdfExhibitNumber.Create("2.1")] = PdfExhibitNumber.Create("12bis") };

        var json = JsonSerializer.Serialize(pieces);

        json.Should().Be("""{"2.1":"12 bis"}""");
        JsonSerializer.Deserialize<Dictionary<PdfExhibitNumber, PdfExhibitNumber>>(json).Should().Equal(pieces);
    }

    [Theory]
    [InlineData("2.1")]
    [InlineData("null")]
    [InlineData("\"2.\"")]
    public void Json_that_is_no_number_is_refused(string json) =>
        FluentActions.Invoking(() => JsonSerializer.Deserialize<PdfExhibitNumber>(json)).Should().Throw<JsonException>();

    [Fact]
    public void The_default_is_no_number_comes_first_and_is_never_written_as_json()
    {
        PdfExhibitNumber none = default;

        none.IsEmpty.Should().BeTrue();
        none.ToString().Should().BeEmpty();
        none.Should().Be(default(PdfExhibitNumber)).And.BeLessThan(PdfExhibitNumber.Create("1"));
        none.CompareTo(default).Should().Be(0);
        none.GetHashCode().Should().Be(default(PdfExhibitNumber).GetHashCode());
        FluentActions.Invoking(() => JsonSerializer.Serialize(none)).Should().Throw<JsonException>();
        FluentActions.Invoking(() => JsonSerializer.Serialize(new Dictionary<PdfExhibitNumber, int> { [none] = 1 })).Should().Throw<JsonException>();
    }

    [Fact]
    public void A_number_compares_with_an_object_as_with_a_number()
    {
        IComparable two = PdfExhibitNumber.Create("2");

        two.CompareTo(PdfExhibitNumber.Create("10")).Should().BeNegative();
        two.CompareTo(null).Should().BePositive();
        FluentActions.Invoking(() => two.CompareTo("2")).Should().Throw<ArgumentException>();
        two.Equals("2").Should().BeFalse();
        two.Equals(PdfExhibitNumber.Create("2")).Should().BeTrue();
    }
}
