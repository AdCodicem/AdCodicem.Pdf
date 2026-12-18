using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// Sets the options of the services <see cref="PdfServiceCollectionExtensions.AddAdCodicemPdf(IServiceCollection, Action{PdfServicesBuilder}?)"/>
/// registers. The options are immutable records: each method takes a function that returns the options to use from the
/// options so far, usually through a <c>with</c> expression.
/// </summary>
/// <remarks>
/// <para>
/// The functions run each time a service's options are built, after the configuration sections registered before
/// them and before those registered after, each change applying to what the previous ones gave. A package that extends the
/// library registers its own services through <see cref="Services"/>.
/// </para>
/// <example>
/// <code>
/// services.AddAdCodicemPdf(pdf => pdf
///     .ConfigureReader(options => options with { ThrowOnLimit = true })
///     .ConfigureValidator(options => options with { IncludeContentRules = false }));
/// </code>
/// </example>
/// </remarks>
public sealed class PdfServicesBuilder
{
    internal PdfServicesBuilder(IServiceCollection services) => Services = services;

    /// <summary>Gets the service collection the services are registered in.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Changes the options of the registered <see cref="IPdfReader"/>.</summary>
    /// <param name="configure">Returns the options to use from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureReader(Func<PdfReaderOptions, PdfReaderOptions> configure)
    {
        PdfServiceRegistration.AddStep(Services, configure);
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfValidator"/>.</summary>
    /// <param name="configure">Returns the options to use from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureValidator(Func<PdfValidatorOptions, PdfValidatorOptions> configure)
    {
        PdfServiceRegistration.AddStep(Services, configure);
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfRepairer"/>.</summary>
    /// <param name="configure">Returns the options to use from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureRepairer(Func<PdfRepairOptions, PdfRepairOptions> configure)
    {
        PdfServiceRegistration.AddStep(Services, configure);
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfAssembler"/>.</summary>
    /// <param name="configure">Returns the options to use from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureAssembler(Func<PdfAssemblyOptions, PdfAssemblyOptions> configure)
    {
        PdfServiceRegistration.AddStep(Services, configure);
        return this;
    }
}
