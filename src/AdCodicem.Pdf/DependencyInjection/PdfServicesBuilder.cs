using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// Sets the options of the services <see cref="PdfServiceCollectionExtensions.AddAdCodicemPdf(IServiceCollection, Action{PdfServicesBuilder}?)"/>
/// registers: each method takes a callback over the options' builder, which starts from the options so far.
/// </summary>
/// <remarks>
/// <para>
/// The callbacks run each time a service's options are built, after the configuration sections registered before
/// them and before those registered after, each change applying to what the previous ones gave. What a callback returns is not
/// read: options built whole are given to the <c>AddPdf…</c> method of their service. A package that extends the
/// library registers its own services through <see cref="Services"/>.
/// </para>
/// <example>
/// <code>
/// services.AddAdCodicemPdf(pdf => pdf
///     .ConfigureReader(reader => reader.ThrowOnLimit())
///     .ConfigureValidator(validator => validator.SkipContent()));
/// </code>
/// </example>
/// </remarks>
public sealed class PdfServicesBuilder
{
    internal PdfServicesBuilder(IServiceCollection services) => Services = services;

    /// <summary>Gets the service collection the services are registered in.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Changes the options of the registered <see cref="IPdfReader"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureReader(Action<PdfReaderOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfReaderOptions>(Services, options => PdfReaderOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfValidator"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureValidator(Action<PdfValidatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfValidatorOptions>(Services, options => PdfValidatorOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfRepairer"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureRepairer(Action<PdfRepairOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfRepairOptions>(Services, options => PdfRepairOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfAssembler"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureAssembler(Action<PdfAssemblyOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfAssemblyOptions>(Services, options => PdfAssemblyOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfSplitter"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureSplitter(Action<PdfSplitOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfSplitOptions>(Services, options => PdfSplitOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfImposer"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureImposer(Action<PdfImpositionOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfImpositionOptions>(Services, options => PdfImpositionOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfUnpacker"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureUnpacker(Action<PdfUnpackOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfUnpackOptions>(Services, options => PdfUnpackOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfGenerator"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureGenerator(Action<PdfGenerationOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfGenerationOptions>(Services, options => PdfGenerationOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfStamper"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureStamper(Action<PdfStampOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfStampOptions>(Services, options => PdfStampOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfAnnotator"/>.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureAnnotator(Action<PdfAnnotatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfAnnotatorOptions>(Services, options => PdfAnnotatorOptionsBuilder.Apply(options, configure));
        return this;
    }

    /// <summary>Changes the options of the registered <see cref="IPdfFontRegistry"/>: the fonts it holds, first.</summary>
    /// <param name="configure">Changes the options, from the options so far.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfServicesBuilder ConfigureFonts(Action<PdfFontRegistryOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStep<PdfFontRegistryOptions>(Services, options => PdfFontRegistryOptionsBuilder.Apply(options, configure));
        return this;
    }
}
