using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Hyphenation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>The renderer registered for dependency injection, alone or beside the library's other services.</summary>
public class RendererRegistrationTests
{
    [Fact]
    public void The_renderer_is_a_singleton_with_its_default_options()
    {
        using var provider = new ServiceCollection().AddPdfRenderer().BuildServiceProvider();

        var renderer = provider.GetRequiredService<IPdfRenderer>();

        renderer.Should().BeOfType<PdfRenderer>().And.BeSameAs(provider.GetRequiredService<IPdfRenderer>());
        renderer.Options.Should().BeSameAs(PdfRenderOptions.Default);
    }

    [Fact]
    public void Each_registration_changes_the_options_of_those_before()
    {
        using var provider = new ServiceCollection()
            .AddPdfRenderer(new PdfRenderOptions { FindingCapacity = 3 })
            .AddPdfRenderer(options => options.ThrowOnLimit())
            .AddAdCodicemPdf(pdf => pdf.ConfigureRenderer(options => options.OnPagesOf(PdfPageSize.Letter)))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfRenderer>().Options.Should()
            .Match<PdfRenderOptions>(options => options.FindingCapacity == 3 && options.ThrowOnLimit && options.PageSize == PdfPageSize.Letter);
    }

    [Fact]
    public void Configuration_sets_what_does_not_belong_to_a_document()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Renderer:Resolution"] = "600",
            ["Renderer:Generation:Version"] = "Pdf20",
            ["Renderer:FindingCapacity"] = "7",
            ["Renderer:ThrowOnLimit"] = "true",
            ["Renderer:Limits:MaxDocumentLength"] = "6",
            ["Renderer:Limits:MaxNodes"] = "7",
            ["Renderer:Limits:MaxBoxDepth"] = "8",
            ["Renderer:Limits:MaxPages"] = "9",
            ["Renderer:Limits:MaxLayoutPasses"] = "19",
            ["Renderer:ReservedCounterDigits"] = "5",
            ["Renderer:Limits:MaxTableColumns"] = "8",
            ["Renderer:Limits:MaxSelectorMatchingSteps"] = "10",
            ["Renderer:Limits:MaxResourceCount"] = "11",
            ["Renderer:Limits:MaxResourceLength"] = "12",
            ["Renderer:Limits:MaxTotalResourceLength"] = "13",
            ["Renderer:Limits:MaxImportDepth"] = "14",
            ["Renderer:Limits:MaxTotalStylesheetLength"] = "15",
            ["Renderer:Limits:MaxCustomPropertyExpansion"] = "16",
            ["Renderer:Limits:MaxSelectorDepth"] = "17",
            ["Renderer:Limits:MaxShapingStepsPerCharacter"] = "18",
        }).Build();
        using var alone = new ServiceCollection().AddPdfRenderer(configuration.GetSection("Renderer")).BuildServiceProvider();
        using var beside = new ServiceCollection().AddAdCodicemPdf(configuration).AddPdfRenderer().BuildServiceProvider();

        foreach (var options in new[] { alone, beside }.Select(provider => provider.GetRequiredService<IPdfRenderer>().Options))
        {
            options.Resolution.Should().Be((PdfResolution)600);
            options.Generation.Version.Should().Be(PdfOutputVersion.Pdf20);
            options.FindingCapacity.Should().Be(7);
            options.ReservedCounterDigits.Should().Be(5);
            options.ThrowOnLimit.Should().BeTrue();
            options.Limits.Should().Be(new PdfRenderLimits
            {
                MaxDocumentLength = 6,
                MaxNodes = 7,
                MaxBoxDepth = 8,
                MaxPages = 9,
                MaxLayoutPasses = 19,
                MaxTableColumns = 8,
                MaxSelectorMatchingSteps = 10,
                MaxResourceCount = 11,
                MaxResourceLength = 12,
                MaxTotalResourceLength = 13,
                MaxImportDepth = 14,
                MaxTotalStylesheetLength = 15,
                MaxCustomPropertyExpansion = 16,
                MaxSelectorDepth = 17,
                MaxShapingStepsPerCharacter = 18,
            });
        }
    }

    [Theory]
    [InlineData("Resolution", "0", "*'Resolution' is '0', which is not a resolution*")]
    [InlineData("Limits:MaxPages", "0", "*'Limits:MaxPages' is refused*")]
    [InlineData("PageSize", "A4", "*'PageSize' is not an option of PdfRenderOptions that configuration sets*")]
    public void A_key_or_a_value_no_option_takes_is_an_error(string key, string value, string message)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();
        using var provider = new ServiceCollection().AddPdfRenderer(configuration).BuildServiceProvider();

        provider.Invoking(services => services.GetRequiredService<IPdfRenderer>()).Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    [Fact]
    public void Margins_that_leave_no_room_are_an_error_of_the_options()
    {
        using var provider = new ServiceCollection()
            .AddPdfRenderer(options => options.KeepMargins(300))
            .AddPdfRenderer()
            .BuildServiceProvider();

        provider.Invoking(services => services.GetRequiredService<IPdfRenderer>()).Should().ThrowExactly<OptionsValidationException>()
            .Which.Failures.Should().ContainSingle().Which.Should().StartWith("The margins leave no room");
    }

    [Fact]
    public async Task The_fonts_registered_are_drawn_with_and_the_liberation_ones_where_there_is_none()
    {
        using var fonts = new ServiceCollection()
            .AddAdCodicemPdf(pdf => pdf.ConfigureFonts(registry => registry.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)).UseForSerif((PdfFontFamily)"Noto Sans")))
            .AddPdfRenderer().BuildServiceProvider();
        using var none = new ServiceCollection().AddAdCodicemPdf().AddPdfRenderer().BuildServiceProvider();

        (await FontOf(fonts)).Should().Be("NotoSans-Regular");
        (await FontOf(none)).Should().Be("LiberationSerif");

        static async Task<string> FontOf(ServiceProvider provider)
        {
            using var output = new MemoryStream();
            await provider.GetRequiredService<IPdfRenderer>().RenderAsync(HtmlSource.FromText("a"), output, cancellationToken: TestContext.Current.CancellationToken);
            return ShownText.Of(output.ToArray()).Single().Font;
        }
    }

    [Fact]
    public void The_hyphenator_registered_is_taken_where_the_options_name_none()
    {
        var registered = Substitute.For<IPdfHyphenator>();
        var named = Substitute.For<IPdfHyphenator>();

        // Registered after the renderer, which looks for it once it is resolved.
        HyphenatorOf(services => services.AddPdfRenderer().AddSingleton(registered)).Should().BeSameAs(registered);
        HyphenatorOf(services => services.AddSingleton(registered).AddPdfRenderer(options => options.HyphenateWith(named))).Should().BeSameAs(named);
        HyphenatorOf(services => services.AddSingleton(registered).AddPdfRenderer(options => options.HyphenateNothing())).Should().NotBeNull().And.NotBeSameAs(registered);
        HyphenatorOf(services => services.AddPdfRenderer()).Should().BeNull();

        static IPdfHyphenator? HyphenatorOf(Action<IServiceCollection> register)
        {
            var services = new ServiceCollection();
            register(services);
            using var provider = services.BuildServiceProvider();
            return provider.GetRequiredService<IPdfRenderer>().Options.Hyphenator;
        }
    }

    [Fact]
    public void A_registration_refuses_null()
    {
        var services = new ServiceCollection();

        Refuses(() => ((IServiceCollection)null!).AddPdfRenderer(), "services");
        Refuses(() => ((IServiceCollection)null!).AddPdfRenderer(_ => { }), "services");
        Refuses(() => ((IServiceCollection)null!).AddPdfRenderer(new ConfigurationBuilder().Build()), "services");
        Refuses(() => services.AddPdfRenderer((Action<PdfRenderOptionsBuilder>)null!), "configure");
        Refuses(() => services.AddPdfRenderer((IConfiguration)null!), "configuration");
        Refuses(() => ((Pdf.DependencyInjection.PdfServicesBuilder)null!).ConfigureRenderer(_ => { }), "builder");

        static void Refuses(Action call, string parameter) => call.Should().ThrowExactly<ArgumentNullException>().WithParameterName(parameter);
    }
}
