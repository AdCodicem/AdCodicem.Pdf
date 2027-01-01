using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AdCodicem.Pdf.Tests.Hyphenation;

/// <summary>The hyphenator registered for dependency injection.</summary>
public class PdfHyphenatorRegistrationTests
{
    private const string Text = @"\patterns{a1b}";

    [Fact]
    public void The_hyphenator_is_a_singleton_with_its_default_options()
    {
        using var provider = new ServiceCollection().AddPdfHyphenator().AddPdfHyphenator().BuildServiceProvider();

        var hyphenator = provider.GetRequiredService<IPdfHyphenator>();

        hyphenator.Should().BeOfType<PdfHyphenator>().Which.Options.Should().BeSameAs(PdfHyphenatorOptions.Default);
        provider.GetServices<IPdfHyphenator>().Should().ContainSingle().Which.Should().BeSameAs(hyphenator);
    }

    [Fact]
    public void Each_registration_changes_the_options_of_those_before()
    {
        using var provider = new ServiceCollection()
            .AddPdfHyphenator(options => options.AddPatterns("fi", Text))
            .AddPdfHyphenator(PdfHyphenatorOptions.CreateBuilder().AddPatterns("sv", Text).Build())
            .AddPdfHyphenator(options => options.AddPatterns("da", Text))
            .AddPdfHyphenator()
            .BuildServiceProvider();

        ((PdfHyphenator)provider.GetRequiredService<IPdfHyphenator>()).Options.Patterns.Select(patterns => patterns.Language.Value).Should().Equal("sv", "da");
    }

    [Fact]
    public void A_hyphenator_of_the_application_stays()
    {
        var own = Substitute.For<IPdfHyphenator>();
        using var provider = new ServiceCollection().AddSingleton(own).AddPdfHyphenator().BuildServiceProvider();

        provider.GetRequiredService<IPdfHyphenator>().Should().BeSameAs(own);
    }

    [Fact]
    public void No_services_and_no_callback_are_refused()
    {
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddPdfHyphenator()).Should().Throw<ArgumentNullException>().WithParameterName("services");
        FluentActions.Invoking(() => ((IServiceCollection)null!).AddPdfHyphenator(_ => { })).Should().Throw<ArgumentNullException>().WithParameterName("services");
        FluentActions.Invoking(() => new ServiceCollection().AddPdfHyphenator((Action<PdfHyphenatorOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }
}
