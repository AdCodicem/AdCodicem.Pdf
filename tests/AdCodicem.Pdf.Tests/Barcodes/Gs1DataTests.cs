using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>GS1 data read in its two forms, its Application Identifiers held to each other, and what is refused, with where.</summary>
public class Gs1DataTests
{
    private const string Gtin = "(01)09506000134352";

    [Theory]
    [InlineData("(01)09506000134352(17)201231(10)ABC123", "01095060001343521720123110ABC123")]        // the example of GS1's General Specifications
    [InlineData("(01)09506000134352(10)ABC123(17)201231", "010950600013435210ABC123\u001D17201231")]  // the order is the caller's
    [InlineData("(00)395011015300000011", "00395011015300000011")]
    [InlineData("(01)99506000134355(3103)001750(3922)299", "0199506000134355310300175039222" + "99")] // a variable measure and its price
    [InlineData("(91)A(92)B(91)A", "91A\u001D92B\u001D91A")]                                          // an AI may be repeated with its value
    public void Both_forms_give_the_same_data(string text, string elements)
    {
        var data = Gs1Data.Parse(text);

        data.Text.Should().Be(text);
        data.ToString().Should().Be(text);
        data.ElementString.Should().Be(elements);
        Gs1Data.Parse(elements).Should().Be(data);
        Gs1Data.Parse(elements).GetHashCode().Should().Be(data.GetHashCode());
        Gs1Data.Check(text).Value.Should().Be(data);
    }

    [Theory]
    [InlineData("0109506000134352\u001D10A", "010950600013435210A")]
    [InlineData("0109506000134352\u001D", "0109506000134352")]
    [InlineData("91A\u001D", "91A")]
    [InlineData("0109506000134352\u001D8005000100\u001D91A", "01095060001343528005000100\u001D91A")] // a length that is fixed is not one that is predefined
    public void A_separator_that_says_nothing_is_left_out(string elements, string expected) => Gs1Data.Parse(elements).ElementString.Should().Be(expected);

    [Fact]
    public void A_parenthesis_of_a_value_is_written_with_a_backslash_and_printed_without()
    {
        var data = Gs1Data.Parse(@"(91)A\(21)B\((92)C)");

        data.ElementString.Should().Be("91A(21)B(\u001D92C)");
        data.Text.Should().Be("(91)A(21)B((92)C)");
        Gs1Data.Parse(data.ElementString).Should().Be(data);
    }

    [Theory]
    [InlineData("", 0, "the text is empty")]
    [InlineData("(", 0, "No Application Identifier")]
    [InlineData("()1", 0, "No Application Identifier")]
    [InlineData("(01", 0, "No Application Identifier")]
    [InlineData("(1)1", 0, "No Application Identifier")]
    [InlineData("(011)1", 0, "No Application Identifier")]
    [InlineData("(31030)1", 0, "No Application Identifier")]
    [InlineData("(05)1", 0, "No Application Identifier")]
    [InlineData("(10)AB(C", 6, @"is written \(")]
    [InlineData("\u001D10A", 0, "No Application Identifier")]
    [InlineData("10A\u001D\u001D21B", 4, "No Application Identifier")]
    [InlineData("0109506000134352x", 16, "No Application Identifier")]
    [InlineData("ABC", 0, "No Application Identifier")]
    [InlineData("10", 2, "BATCH/LOT (10): the value has 1 to 20 characters, and 0 were given.")]
    [InlineData("(10)", 4, "1 to 20 characters, and 0")]
    [InlineData("(10)ABCDEFGHIJKLMNOPQRSTU", 24, "1 to 20 characters, and 21")]
    [InlineData("(01)0950600013435", 17, "GTIN (01): the value has 14 characters, and 13 were given.")]
    [InlineData("(01)095060001343522", 18, "14 characters, and 15")]
    [InlineData("010950600013\u001D10A", 12, "14 characters, and 10")]
    [InlineData("(01)0950600013435A", 17, "U+0041 is not among digits")]
    [InlineData("(10)A\\B", 5, "U+005C is not among the 82 characters")]
    [InlineData("(10)é", 4, "U+00E9 is not among")]
    [InlineData("(10)A B", 5, "U+0020 is not among")]
    [InlineData("(10)A\u001DB", 5, "U+001D is not among")]
    [InlineData("(10)\uD83D\uDE00", 4, "U+D83D is not among")]
    [InlineData(@"(10)\(\(\", 8, "U+005C is not among")]
    [InlineData(@"(10)\(A\(éB", 9, "U+00E9 is not among")]                                     // each backslash before it counts
    [InlineData(Gtin + "(8008)2002292", 31, "8 to 12 characters, and 7")]
    [InlineData(Gtin + "(8008)200229235", 33, "last part has 2 characters, and 1 were given")]
    public void A_text_is_refused_at_its_first_fault(string text, int position, string message)
    {
        var fault = Gs1Data.Check(text).Value.Should().BeOfType<Gs1Fault>().Subject;

        fault.Position.Should().Be(position, fault.Message);
        fault.Message.Should().Contain(message);
        FluentActions.Invoking(() => Gs1Data.Parse(text)).Should().Throw<Gs1DataException>()
            .WithMessage($"The GS1 data is wrong at position {position}: {fault.Message}").Which.Fault.Should().Be(fault);
    }

    [Theory]
    [InlineData("(02)09506000134352(37)20(00)395011015300000011")]
    [InlineData(Gtin + "(3103)001750(3922)299")]
    [InlineData("(255)9506000134352(3941)1234")]
    [InlineData("(253)95060001343521(8030)QQ")]
    [InlineData("(8003)095060001343521(8030)QQ")]
    [InlineData(Gtin + "(21)1(8030)QQ")]
    public void Identifiers_that_go_together_are_taken(string text) => Gs1Data.Parse(text).Text.Should().Be(text);

    [Theory]
    [InlineData("(02)09506000134352", 0, "CONTENT (02) needs beside it (37).")]
    [InlineData("(91)A(02)09506000134352", 5, "CONTENT (02) needs beside it (37).")]
    [InlineData(Gtin + "(8030)QQ", 18, "(01) with (21)")]                                      // it signs one thing
    [InlineData(Gtin + "(37)1", 18, "GTIN (01) and COUNT (37) cannot be together.")]
    [InlineData("(21)1" + Gtin + "(235)A", 23, "SERIAL (21) and TPX (235) cannot be together.")] // the later of the two, whichever excludes the other
    [InlineData("(235)A" + Gtin + "(21)1", 24, "SERIAL (21) and TPX (235) cannot be together.")]
    [InlineData("(3100)000001(3101)000001" + Gtin, 12, "(3100) and")]                          // one weight, whatever its decimals
    [InlineData("(3100)000001", 0, "needs beside it (01), or (02)")]
    [InlineData("(91)A(92)B(91)C", 10, "INTERNAL (91) is given twice, with two values.")]
    [InlineData("(253)9506000134352(8030)QQ", 0, "GDTI (253) needs its serial part beside a digital signature, (8030).")]
    [InlineData("(255)9506000134352(8030)QQ", 0, "GCN (255) needs its serial part")]
    [InlineData("(8003)09506000134352(8030)QQ", 0, "GRAI (8003) needs its serial part")]
    public void Identifiers_that_do_not_go_together_are_refused_at_the_one_that_is_wrong(string text, int position, string message)
    {
        var fault = Gs1Data.Check(text).Value.Should().BeOfType<Gs1Fault>().Subject;

        fault.Position.Should().Be(position, fault.Message);
        fault.Message.Should().Contain(message);
    }

    [Fact]
    public void A_text_no_code_holds_is_refused_for_its_length_before_it_is_read()
    {
        var longest = new string('1', Gs1Reader.MaximumLength);
        var huge = "(10)" + new string('A', 1_000_000);

        Gs1Data.Check(longest).Value.Should().BeOfType<Gs1Fault>().Which.Message.Should().NotContain("No code holds");
        Gs1Data.Check(longest + "1").Value.Should().BeOfType<Gs1Fault>().Which.Should().Be(new Gs1Fault(0, Gs1Reader.MaximumLength, "No code holds GS1 data of 14179 characters."));
        Allocations.Least(() => Gs1Data.Check(huge), out _).Should().BeLessThan(2_000);
    }

    [Fact]
    public void An_identifier_repeated_is_held_to_the_others_once()
    {
        // Each check of what (11) needs allocates: made for all of them, it would take some hundreds of bytes for each.
        var once = Allocations.Least(() => Gs1Data.Check(Gtin + "(11)201231(11)201231"), out _);
        var often = Allocations.Least(() => Gs1Data.Check(Gtin + string.Concat(Enumerable.Repeat("(11)201231", 1000))), out var read);

        read.Value.Should().BeOfType<Gs1Data>();
        ((often - once) / 1000).Should().BeLessThan(400);
    }

    [Fact]
    public void A_label_may_split_its_data_over_several_codes()
    {
        const string Content = "(02)09506000134352(37)20";
        const string Pallet = "(00)395011015300000011";

        Gs1Data.Check(Content).Value.Should().BeOfType<Gs1Fault>("(37) needs (00), which is in the other code");
        Gs1Data.ParseLabel(Content, Pallet).Select(data => data.Text).Should().Equal(Content, Pallet);
        Gs1Data.ParseLabel(Pallet, "020950600013435237" + "20").Select(data => data.ElementString).Should().Equal("00395011015300000011", "02095060001343523720");
        Gs1Data.ParseLabel(Pallet, Pallet).Should().HaveCount(2, "a code may repeat what another says");
        Gs1Data.ParseLabel(Gtin).Should().Equal(Gs1Data.Parse(Gtin));

        // An array says that it is a read-only list, and takes a value all the same.
        var list = Gs1Data.ParseLabel(Gtin).Should().BeAssignableTo<IList<Gs1Data>>().Subject;
        FluentActions.Invoking(() => list[0] = Gs1Data.Parse(Gtin)).Should().Throw<NotSupportedException>("a cast gives no way to change it");
    }

    [Theory]
    [InlineData(Gtin, "(10)A(17)201301", 1, 11, "13 is no month")]
    [InlineData("(10)A B", "(17)2", 0, 5, "U+0020")]
    [InlineData("(91)A", "(10)B", 1, 0, "BATCH/LOT (10) needs beside it")]
    [InlineData("(91)ABCDEF" + Gtin, "(37)1", 1, 0, "GTIN (01) and COUNT (37) cannot be together")]
    [InlineData(Gtin + "(21)1", "(235)A", 1, 0, "SERIAL (21) and TPX (235) cannot be together")]
    [InlineData("(91)A", "(92)A(91)B", 1, 5, "INTERNAL (91) is given twice")]
    [InlineData("(91)A", "(253)9506000134352(8030)QQ", 1, 0, "GDTI (253) needs its serial part")]
    public void A_fault_of_a_label_says_in_which_text_it_is(string first, string second, int textIndex, int position, string message)
    {
        var thrown = FluentActions.Invoking(() => Gs1Data.ParseLabel(first, second)).Should().Throw<Gs1DataException>().Which;

        (thrown.Fault.TextIndex, thrown.Fault.Position).Should().Be((textIndex, position), thrown.Message);
        thrown.Fault.Message.Should().Contain(message);
        thrown.Message.Should().StartWith(textIndex == 0
            ? $"The GS1 data is wrong at position {position}: "
            : $"The GS1 data is wrong at position {position} of the text at {textIndex}: ");
    }

    [Fact]
    public void A_label_has_one_text_at_least_and_none_is_null()
    {
        FluentActions.Invoking(() => Gs1Data.ParseLabel()).Should().Throw<ArgumentException>().WithParameterName("texts").WithMessage("*none was given*");
        FluentActions.Invoking(() => Gs1Data.ParseLabel(Gtin, null!)).Should().Throw<ArgumentNullException>().WithParameterName("texts");
    }

    [Fact]
    public void Null_is_refused_as_an_argument()
    {
        FluentActions.Invoking(() => Gs1Data.Parse(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => Gs1Data.Check(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
    }

    [Fact]
    public void Any_text_gives_data_that_reads_back_or_a_fault_within_it()
    {
        var parts = Gen.OneOf(
            Gen.Elements(
                "(01)", "01", "09506000134352", "(10)", "10", "(91)", "91", "(21)", "(3103)", "3103", "001750", "(8110)", "(8112)", "(8030)", "QQ==", "(8007)", "FR76", "(7258)", "1/2", "(8008)",
                "200229", "\u001D", "(", ")", @"\(", @"\", "%", "A", "0", "é", "\uD800", " "),
            Gen.Elements(AdCodicem.Pdf.Barcodes.Gs1Dictionary.All.ToArray()).Select(identifier => $"({identifier.First})"),
            Gen.Choose(0, 99_999_999).Select(number => number.ToString(CultureInfo.InvariantCulture)));
        var texts = from count in Gen.Choose(0, 12) from chosen in parts.ArrayOf(count) select string.Concat(chosen);

        Prop.ForAll(texts.ToArbitrary(), text => Gs1Data.Check(text) switch
        {
            Gs1Data data => Gs1Data.Parse(data.ElementString) == data && data.ElementString.All(char.IsAscii) && !data.ElementString.EndsWith('\x1D'),
            Gs1Fault fault => fault.Position >= 0 && fault.Position <= text.Length && fault.Message.Length > 0,
            null => false,
        }).Check(PropertyTests.Settings);
    }
}
