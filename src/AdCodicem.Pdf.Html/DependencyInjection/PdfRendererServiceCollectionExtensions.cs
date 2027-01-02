using AdCodicem.Pdf.DependencyInjection;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Hyphenation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

// The namespace of IServiceCollection itself, as the library's other registration methods.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the renderer of HTML documents, <see cref="IPdfRenderer"/>.</summary>
/// <remarks>
/// The renderer is a singleton, built with the <see cref="PdfRenderOptions"/> registered, each change applied after those before it, and with the
/// <see cref="IPdfFontRegistry"/> registered where it has a font, the Liberation fonts otherwise. Where its options name no
/// <see cref="PdfRenderOptions.Hyphenator"/>, it takes the <see cref="IPdfHyphenator"/> registered, if there is one. Margins that leave no room on the pages are an
/// <c>OptionsValidationException</c> where the renderer is resolved, or where the application starts if it validates
/// <see cref="PdfRenderOptions"/> then.
/// </remarks>
public static class PdfRendererServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IPdfRenderer"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The renderer's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfRenderer(this IServiceCollection services, PdfRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        AddRenderer(services);

        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfRenderOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfRenderer"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the renderer's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfRenderer(this IServiceCollection services, Action<PdfRenderOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        AddRenderer(services);
        PdfServiceRegistration.AddStep<PdfRenderOptions>(services, options => PdfRenderOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfRenderer"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfRenderOptions"/>: <c>Resolution</c>, <c>FindingCapacity</c>, <c>ThrowOnLimit</c>,
    /// <c>Limits</c>, a section whose keys name the properties of <see cref="PdfRenderLimits"/>, and <c>Generation</c>, a section whose keys are those
    /// <see cref="PdfServiceCollectionExtensions.AddPdfGenerator(IServiceCollection, IConfiguration)"/> reads. The others — where resources come from, the
    /// stylesheets, the size of the pages and their margins — belong to the documents an application makes rather than to its configuration: code sets them,
    /// through <see cref="ConfigureRenderer"/>, a callback given to this method's overload or the options given whole. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>
    /// The section is read, and its errors reported, as
    /// <see cref="PdfServiceCollectionExtensions.AddPdfReader(IServiceCollection, IConfiguration)"/> says.
    /// </remarks>
    public static IServiceCollection AddPdfRenderer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        AddRenderer(services);
        PdfServiceRegistration.AddStep<PdfRenderOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfRenderer"/> beside the library's other services, and changes its options.</summary>
    /// <param name="builder">The builder <see cref="PdfServiceCollectionExtensions.AddAdCodicemPdf(IServiceCollection, Action{PdfServicesBuilder}?)"/> gives.</param>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is null.</exception>
    public static PdfServicesBuilder ConfigureRenderer(this PdfServicesBuilder builder, Action<PdfRenderOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddPdfRenderer(configure);
        return builder;
    }

    private static void AddRenderer(IServiceCollection services)
    {
        PdfServiceRegistration.AddFactory(services, PdfRenderOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PdfRenderOptions>, RenderOptionsValidation>());
        services.TryAddSingleton<IPdfRenderer>(static provider => new PdfRenderer(
            provider.GetService<IPdfFontRegistry>() is { Options.Fonts.Count: > 0 } fonts ? fonts : null,
            WithHyphenator(provider.GetRequiredService<IOptions<PdfRenderOptions>>().Value, provider)));
    }

    /// <summary>Gives the options with the hyphenator registered, where they name none.</summary>
    private static PdfRenderOptions WithHyphenator(PdfRenderOptions options, IServiceProvider provider) =>
        options.Hyphenator is null && provider.GetService<IPdfHyphenator>() is { } hyphenator ? options with { Hyphenator = hyphenator } : options;
}
