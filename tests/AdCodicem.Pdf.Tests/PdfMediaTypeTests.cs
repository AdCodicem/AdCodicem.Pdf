using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a media type owes as a value object.</summary>
public sealed class PdfMediaTypeContract : ValueObjectContract<PdfMediaType, string>
{
    /// <summary>The longest name RFC 6838 allows: a letter or a digit, and 126 more.</summary>
    private static readonly string Longest = new('a', 127);

    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues =>
        ["text/xml", "application/vnd.ms-excel.sheet.macroEnabled.12", "image/svg+xml", "1/2", "a!#$&-^_.+/b!#$&-^_.+", $"{Longest}/{Longest}"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
    [
        "", " ", "xml", "/", "/xml", "text/", "text//xml", "text/xml/1", "text/xml;charset=utf-8", "text/xml; charset=utf-8", "text/*", " text/xml", "text/xml ",
        "text/xml\n", "text/.xml", "+text/xml", "te xt/xml", "text/x\u00E9", "t\u00E9xt/xml", "\u0661/xml", "text/\uFF11", $"{Longest}a/xml", $"xml/{Longest}a",
    ];
}

/// <summary>The media type of a file (ADR 77).</summary>
public class PdfMediaTypeTests
{
    [Fact]
    public void A_media_type_is_one_whatever_its_case_and_is_written_as_it_was_given()
    {
        var type = (PdfMediaType)"text/xml";

        type.Should().Be((PdfMediaType)"Text/XML").And.NotBe((PdfMediaType)"text/csv");
        type.GetHashCode().Should().Be(((PdfMediaType)"Text/XML").GetHashCode());
        ((PdfMediaType)"Text/XML").Value.Should().Be("Text/XML");
    }

    [Fact]
    public void A_schema_is_given_the_length_of_the_longest_media_type() => PdfMediaType.Schema.MaxLength.Should().Be(255);

    [Fact]
    public void A_media_type_refused_says_what_one_is() =>
        FluentActions.Invoking(() => (PdfMediaType)"xml").Should().Throw<ValueObjectException>().WithMessage("*a type and a subtype separated by a slash*such as text/xml*");
}
