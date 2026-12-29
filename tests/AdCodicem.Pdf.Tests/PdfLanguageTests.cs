using AdCodicem.Pdf.Content;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests;

/// <summary>What every value object owes, held on <see cref="PdfLanguage"/> by the contract kit.</summary>
public sealed class PdfLanguageContract : ValueObjectContract<PdfLanguage, string>
{
    protected override IEnumerable<string> AcceptedValues => ["en", "fr-FR", "zh-Hant-TW", "de-CH-1996", "x-whatever", "abcdefgh"];

    protected override IEnumerable<string> RejectedValues => ["", " ", "fr_FR", "fr-", "-fr", "fr--FR", "abcdefghi", "fr-abcdefghi", "abcdefghi-fr", "\u00E9-fr", "fr FR", " fr", "fr\n", "fran\u00E7ais", "\u0661"];
}

/// <summary>The language of a text and of a document, a value object of BCP 47's form (ADR 72).</summary>
public class PdfLanguageTests
{
    [Fact]
    public void A_language_is_one_whatever_its_case_and_is_written_as_it_was_given()
    {
        var language = (PdfLanguage)"fr-FR";

        language.Should().Be((PdfLanguage)"FR-fr").And.NotBe((PdfLanguage)"fr-CA");
        language.GetHashCode().Should().Be(((PdfLanguage)"FR-fr").GetHashCode());
        ((PdfLanguage)"FR-fr").Value.Should().Be("FR-fr");
    }

    [Fact]
    public void A_language_refused_says_what_one_is() =>
        FluentActions.Invoking(() => (PdfLanguage)"fr_FR").Should().Throw<ValueObjectException>().WithMessage("*BCP 47 tag, such as en or fr-FR*");
}
