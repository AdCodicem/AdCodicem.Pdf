using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Hyphenation.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

// The namespace of IServiceCollection itself, as the library's other registration methods.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the hyphenator, <see cref="IPdfHyphenator"/>.</summary>
/// <remarks>
/// The hyphenator is a singleton, built with <see cref="PdfHyphenatorOptions.Default"/> and the changes registered, each applied after those before it. Where the
/// application registered an <see cref="IPdfHyphenator"/> of its own first, that one stays.
/// </remarks>
public static class PdfHyphenatorServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IPdfHyphenator"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The hyphenator's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfHyphenator(this IServiceCollection services, PdfHyphenatorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (options is not null)
        {
            services.AddSingleton(new PdfHyphenatorOptionsStep(_ => options));
        }

        return AddHyphenator(services);
    }

    /// <summary>Registers <see cref="IPdfHyphenator"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the hyphenator's options, from those registered before, or the defaults. It is called where the hyphenator is resolved.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfHyphenator(this IServiceCollection services, Action<PdfHyphenatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddSingleton(new PdfHyphenatorOptionsStep(options => PdfHyphenatorOptionsBuilder.Apply(options, configure)));
        return AddHyphenator(services);
    }

    private static IServiceCollection AddHyphenator(IServiceCollection services)
    {
        services.TryAddSingleton<IPdfHyphenator>(static provider => new PdfHyphenator(
            provider.GetServices<PdfHyphenatorOptionsStep>().Aggregate(PdfHyphenatorOptions.Default, static (options, step) => step.Apply(options))));
        return services;
    }
}
