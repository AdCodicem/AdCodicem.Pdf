using System.Text.Json;
using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary><see cref="PdfStampText"/>, a mark's text with fields (ADR 74): what it is read as, and where what it refuses stands.</summary>
public class StampTextTests
{
    private static readonly Config Properties =
        Config.QuickThrowOnFailure.WithMaxTest(1000).WithReplay(0x5EED_1315UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Fact]
    public void Every_field_is_read_where_it_stands()
    {
        PdfStampText.Create("{page}{pages}{label}{title}{piece}{piece-page}{piece-pages}").ReadParts().Should().Equal(
            new StampTextFieldPart(StampTextField.Page, 0),
            new StampTextFieldPart(StampTextField.Pages, 6),
            new StampTextFieldPart(StampTextField.Label, 13),
            new StampTextFieldPart(StampTextField.Title, 20),
            new StampTextFieldPart(StampTextField.Piece, 27),
            new StampTextFieldPart(StampTextField.PiecePage, 34),
            new StampTextFieldPart(StampTextField.PiecePages, 46));
    }

    [Fact]
    public void The_text_between_fields_is_one_part_its_braces_written_once()
    {
        PdfStampText.Create("a {{b}} c {page}}} d{{").ReadParts().Should().Equal(
            new StampTextLiteral("a {b} c "), new StampTextFieldPart(StampTextField.Page, 10), new StampTextLiteral("} d{"));
    }

    [Fact]
    public void A_text_with_fields_is_its_text_in_json()
    {
        var text = PdfStampText.Create("Page {page} / {pages}");

        var json = JsonSerializer.Serialize(text);

        json.Should().Be("\"Page {page} / {pages}\"");
        JsonSerializer.Deserialize<PdfStampText>(json).Should().Be(text);
    }

    [Theory]
    [InlineData("Page {page} / {total}", 14, "no such field")]
    [InlineData("{bates}", 0, "no such field")]
    [InlineData("{}", 0, "no such field")]
    [InlineData("{Page}", 0, "no such field")]
    [InlineData("a {page", 2, "nothing closes")]
    [InlineData("a {b{page}", 2, "nothing closes")]
    [InlineData("{{a}", 3, "ends no field")]
    [InlineData("a } b", 2, "ends no field")]
    public void What_is_refused_is_said_with_its_position(string text, int position, string why)
    {
        PdfStampText.TryCreate(text, out _, out var validation).Should().BeFalse();

        validation.ErrorMessage.Should().Contain($"at position {position}:").And.Contain(why);
    }

    [Fact]
    public void Any_text_is_read_or_refused_and_one_whose_braces_are_doubled_reads_back_as_it_was()
    {
        Check.One(Properties, Prop.ForAll(ArbMap.Default.ArbFor<NonNull<string>>(), given =>
        {
            var text = given.Get + "{" + given.Get + "}";
            _ = PdfStampText.TryCreate(text, out _);
            var doubled = PdfStampText.Create(text.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));
            return doubled.ReadParts() is [StampTextLiteral literal] && literal.Text == text;
        }));
    }
}
