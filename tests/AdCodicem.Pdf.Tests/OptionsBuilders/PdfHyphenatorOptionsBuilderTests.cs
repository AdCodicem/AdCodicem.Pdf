using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>The builder of what a hyphenator knows beside its own languages.</summary>
public sealed class PdfHyphenatorOptionsBuilderTests() : OptionsBuilderTests<PdfHyphenatorOptions, PdfHyphenatorOptionsBuilder>(
    new("AddPatterns", builder => builder.AddPatterns("sv", Text), options => options with { Patterns = [.. options.Patterns, new((PdfLanguage)"sv", Text)] }),
    new("AddPatterns", builder => builder.AddPatterns("FR-ca", Text, 3, 4), options => options with { Patterns = [.. options.Patterns, new((PdfLanguage)"fr-CA", Text, 3, 4)] }))
{
    private const string Text = @"\patterns{a1b}";

    protected override PdfHyphenatorOptions Defaults => PdfHyphenatorOptions.Default;

    protected override PdfHyphenatorOptionsBuilder Create() => PdfHyphenatorOptions.CreateBuilder();

    protected override PdfHyphenatorOptionsBuilder ToBuilder(PdfHyphenatorOptions options) => options.ToBuilder();

    protected override PdfHyphenatorOptions Build(PdfHyphenatorOptionsBuilder builder) => builder.Build();

    [Fact]
    public void What_is_no_language_no_patterns_or_no_count_is_refused()
    {
        Refusing(builder => builder.AddPatterns(null!, Text)).Should().Throw<ArgumentNullException>().WithParameterName("language");
        Refusing(builder => builder.AddPatterns("sv", null!)).Should().Throw<ArgumentNullException>().WithParameterName("patterns");
        Refusing(builder => builder.AddPatterns("no language", Text)).Should().Throw<ValueObjectException>();
        Refusing(builder => builder.AddPatterns("sv", "a1b")).Should().Throw<PdfHyphenationPatternsException>().Which.Line.Should().Be(1);
        Refusing(builder => builder.AddPatterns("sv", Text, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("minimumBefore");
        Refusing(builder => builder.AddPatterns("sv", Text, 1, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("minimumAfter");
    }

    [Fact]
    public void A_list_is_kept_as_it_was_given_and_holds_no_null()
    {
        PdfHyphenationPatterns[] given = [new((PdfLanguage)"sv", Text)];
        var options = new PdfHyphenatorOptions { Patterns = given };
        given[0] = new((PdfLanguage)"da", Text);

        options.Patterns.Should().ContainSingle().Which.Language.Should().Be((PdfLanguage)"sv");
        options.Patterns.Should().NotBeAssignableTo<PdfHyphenationPatterns[]>();
        FluentActions.Invoking(() => new PdfHyphenatorOptions { Patterns = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Patterns");
        FluentActions.Invoking(() => new PdfHyphenatorOptions { Patterns = [given[0], null!] }).Should().Throw<ArgumentException>().WithParameterName("Patterns");
    }

    private static Func<PdfHyphenatorOptionsBuilder> Refusing(Func<PdfHyphenatorOptionsBuilder, PdfHyphenatorOptionsBuilder> verb) =>
        () => verb(PdfHyphenatorOptions.CreateBuilder());
}
