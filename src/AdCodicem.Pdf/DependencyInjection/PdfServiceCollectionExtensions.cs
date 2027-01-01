using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.DependencyInjection;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.Configuration;

// The namespace of IServiceCollection itself, where an application looks for the methods that register a library's
// services, as Microsoft's own libraries place theirs.
namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the library's services for dependency injection (ADR 64): <see cref="IPdfReader"/>, <see cref="IPdfValidator"/>,
/// <see cref="IPdfRepairer"/>, <see cref="IPdfAssembler"/>, <see cref="IPdfSplitter"/>, <see cref="IPdfImposer"/>,
/// <see cref="IPdfUnpacker"/>, <see cref="IPdfGenerator"/>, <see cref="IPdfStamper"/>, <see cref="IPdfAnnotator"/> and <see cref="IPdfFontRegistry"/>, each a singleton built with its immutable options, which a
/// configuration section, a callback or the options themselves set.
/// </summary>
/// <remarks>
/// <para>
/// A service is built the first time it is resolved, with the options <c>IOptions&lt;TOptions&gt;</c> gives then; a
/// configuration reloaded later does not change it. The options are built from their defaults by each configuration
/// section, callback and options registered for them, in the order of registration, each applying to what the ones
/// before gave: a section or a callback changes the options it names, options given whole replace every one set before
/// them. The validations registered with <c>AddOptions&lt;TOptions&gt;().Validate(…)</c> then apply. The
/// <c>Configure</c> methods of <c>Microsoft.Extensions.Options</c>, which change options in place, cannot set immutable
/// options: resolving options one of them was registered for throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// A service registered before, a substitute in a test for instance, is kept: each method registers a service only where
/// none is. Registering one after replaces the library's.
/// </para>
/// </remarks>
public static class PdfServiceCollectionExtensions
{
    /// <summary>The section of the configuration given to <see cref="AddAdCodicemPdf(IServiceCollection, IConfiguration, Action{PdfServicesBuilder}?)"/> that sets the reader's options.</summary>
    private const string ReaderSection = "Reader";

    /// <summary>The section that sets the validator's options.</summary>
    private const string ValidatorSection = "Validator";

    /// <summary>The section that sets the repairer's options.</summary>
    private const string RepairerSection = "Repairer";

    /// <summary>The section that sets the assembler's options.</summary>
    private const string AssemblerSection = "Assembler";

    /// <summary>The section that holds the splitter's options.</summary>
    private const string SplitterSection = "Splitter";

    /// <summary>The section that sets the imposer's options.</summary>
    private const string ImposerSection = "Imposer";

    /// <summary>The section that sets the unpacker's options.</summary>
    private const string UnpackerSection = "Unpacker";

    /// <summary>The section that sets the generator's options.</summary>
    private const string GeneratorSection = "Generator";

    /// <summary>The section that sets the stamper's options.</summary>
    private const string StamperSection = "Stamper";

    /// <summary>The section that sets the annotator's options.</summary>
    private const string AnnotatorSection = "Annotator";

    /// <summary>The section that sets the font registry's options.</summary>
    private const string FontsSection = "Fonts";

    /// <summary>The section that sets the options of the renderer, which the package <c>AdCodicem.Pdf.Html</c> registers.</summary>
    private const string RendererSection = "Renderer";

    /// <summary>
    /// Registers every service of the library: <see cref="IPdfReader"/>, <see cref="IPdfValidator"/>,
    /// <see cref="IPdfRepairer"/>, <see cref="IPdfAssembler"/>, <see cref="IPdfSplitter"/>, <see cref="IPdfImposer"/>,
    /// <see cref="IPdfUnpacker"/>, <see cref="IPdfGenerator"/>, <see cref="IPdfStamper"/>, <see cref="IPdfAnnotator"/> and <see cref="IPdfFontRegistry"/>, with the options registered for them before, or their
    /// defaults, as <paramref name="configure"/> changes them.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the options of the services, or null to keep their defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddAdCodicemPdf(this IServiceCollection services, Action<PdfServicesBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddReader(services);
        PdfServiceRegistration.AddValidator(services);
        PdfServiceRegistration.AddRepairer(services);
        PdfServiceRegistration.AddAssembler(services);
        PdfServiceRegistration.AddSplitter(services);
        PdfServiceRegistration.AddImposer(services);
        PdfServiceRegistration.AddUnpacker(services);
        PdfServiceRegistration.AddGenerator(services);
        PdfServiceRegistration.AddStamper(services);
        PdfServiceRegistration.AddAnnotator(services);
        PdfServiceRegistration.AddFontRegistry(services);
        configure?.Invoke(new PdfServicesBuilder(services));
        return services;
    }

    /// <summary>
    /// Registers every service of the library, with the options <paramref name="configuration"/> sets, then those
    /// <paramref name="configure"/> changes.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section that holds the options: its <c>Reader</c> section sets <see cref="PdfReaderOptions"/>, its
    /// <c>Validator</c> section <see cref="PdfValidatorOptions"/>, its <c>Repairer</c> section
    /// <see cref="PdfRepairOptions"/>, its <c>Assembler</c> section <see cref="PdfAssemblyOptions"/>, its <c>Splitter</c>
    /// section <see cref="PdfSplitOptions"/>, its <c>Imposer</c> section <see cref="PdfImpositionOptions"/>, its <c>Unpacker</c>
    /// section <see cref="PdfUnpackOptions"/>, its <c>Generator</c> section <see cref="PdfGenerationOptions"/>, its
    /// <c>Stamper</c> section <see cref="PdfStampOptions"/>, its <c>Annotator</c> section <see cref="PdfAnnotatorOptions"/> and its <c>Fonts</c>
    /// section <see cref="PdfFontRegistryOptions"/>, as the method of
    /// each service says; its <c>Renderer</c> section sets <see cref="PdfRenderOptions"/>, for the renderer the package <c>AdCodicem.Pdf.Html</c> registers.
    /// A section missing leaves its options as they were, and one of these twelve that holds a value
    /// rather than keys is an error; a section of another name is left to the packages that extend the library, so a
    /// misspelled section name is not reported.
    /// </param>
    /// <param name="configure">Changes the options after the configuration, or null.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <example>
    /// With this <c>appsettings.json</c>, <c>services.AddAdCodicemPdf(configuration.GetSection("AdCodicem:Pdf"))</c> reads
    /// every document with its streams up to 512 MB, refuses one past the limits, and validates without the content rules:
    /// <code language="json">
    /// {
    ///   "AdCodicem": {
    ///     "Pdf": {
    ///       "Reader": { "ThrowOnLimit": true, "Limits": { "MaxStreamLength": 536870912 } },
    ///       "Validator": { "IncludeContentRules": false }
    ///     }
    ///   }
    /// }
    /// </code>
    /// </example>
    public static IServiceCollection AddAdCodicemPdf(this IServiceCollection services, IConfiguration configuration, Action<PdfServicesBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddPdfReader(configuration.GetSection(ReaderSection));
        services.AddPdfValidator(configuration.GetSection(ValidatorSection));
        services.AddPdfRepairer(configuration.GetSection(RepairerSection));
        services.AddPdfAssembler(configuration.GetSection(AssemblerSection));
        services.AddPdfSplitter(configuration.GetSection(SplitterSection));
        services.AddPdfImposer(configuration.GetSection(ImposerSection));
        services.AddPdfUnpacker(configuration.GetSection(UnpackerSection));
        services.AddPdfGenerator(configuration.GetSection(GeneratorSection));
        services.AddPdfStamper(configuration.GetSection(StamperSection));
        services.AddPdfAnnotator(configuration.GetSection(AnnotatorSection));
        services.AddPdfFontRegistry(configuration.GetSection(FontsSection));
        PdfServiceRegistration.AddStep<PdfRenderOptions>(services, options => PdfOptionsBinder.Bind(configuration.GetSection(RendererSection), options));
        configure?.Invoke(new PdfServicesBuilder(services));
        return services;
    }

    /// <summary>Registers <see cref="IPdfReader"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The reader's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfReader(this IServiceCollection services, PdfReaderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddReader(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfReaderOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfReader"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the reader's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfReader(this IServiceCollection services, Action<PdfReaderOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddReader(services);
        PdfServiceRegistration.AddStep<PdfReaderOptions>(services, options => PdfReaderOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfReader"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name the properties of <see cref="PdfReaderOptions"/>: <c>ObjectCacheCapacity</c>,
    /// <c>DiagnosticCapacity</c>, <c>ThrowOnEncrypted</c>, <c>ThrowOnLimit</c>, and <c>Limits</c>, a section whose keys
    /// name the properties of <see cref="PdfReaderLimits"/>. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>
    /// The section is read each time the options are built: once for <c>IOptions&lt;TOptions&gt;</c> and the service, again
    /// in each scope for <c>IOptionsSnapshot&lt;TOptions&gt;</c>. Its errors are reported then, as an
    /// <see cref="InvalidOperationException"/> that names the key's path: a key the options do not have, which is not
    /// ignored, so that a misspelled option does not leave its default in force; a value where a section is expected, or
    /// the reverse; a value that is not a whole number or a boolean where one is expected; a value the option refuses. Keys are matched ignoring case, and a key with an empty
    /// value leaves its option as it was.
    /// </remarks>
    public static IServiceCollection AddPdfReader(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddReader(services);
        PdfServiceRegistration.AddStep<PdfReaderOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfValidator"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The validator's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfValidator(this IServiceCollection services, PdfValidatorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddValidator(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfValidatorOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfValidator"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the validator's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfValidator(this IServiceCollection services, Action<PdfValidatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddValidator(services);
        PdfServiceRegistration.AddStep<PdfValidatorOptions>(services, options => PdfValidatorOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfValidator"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name the properties of <see cref="PdfValidatorOptions"/>: <c>Profile</c>, the
    /// <see cref="ValidationProfile.Name"/> of a profile (<c>structural</c>), <c>FindingCapacity</c> and
    /// <c>IncludeContentRules</c>. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>
    /// The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says;
    /// a profile no name of which matches is an error too.
    /// </remarks>
    public static IServiceCollection AddPdfValidator(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddValidator(services);
        PdfServiceRegistration.AddStep<PdfValidatorOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfRepairer"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The repairer's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfRepairer(this IServiceCollection services, PdfRepairOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddRepairer(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfRepairOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfRepairer"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the repairer's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfRepairer(this IServiceCollection services, Action<PdfRepairOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddRepairer(services);
        PdfServiceRegistration.AddStep<PdfRepairOptions>(services, options => PdfRepairOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfRepairer"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name the properties of <see cref="PdfRepairOptions"/>: <c>Mode</c>, the name of a
    /// <see cref="PdfRepairMode"/>, <c>AllowInvalidatingSignatures</c> and <c>IncludeContentRules</c>.
    /// <see cref="PdfRepairOptions.DocumentId"/> is not among them: a file identifier belongs to one document, never to
    /// every repair an application makes. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfRepairer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddRepairer(services);
        PdfServiceRegistration.AddStep<PdfRepairOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfAssembler"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The assembler's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfAssembler(this IServiceCollection services, PdfAssemblyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddAssembler(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfAssemblyOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfAssembler"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the assembler's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfAssembler(this IServiceCollection services, Action<PdfAssemblyOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddAssembler(services);
        PdfServiceRegistration.AddStep<PdfAssemblyOptions>(services, options => PdfAssemblyOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfAssembler"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfAssemblyOptions"/>: <c>ReaderOptions</c>, a section whose keys
    /// are those <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> reads, and the names of the policies'
    /// values: <c>SignedParts</c>, <c>CertifiedParts</c>, <c>FieldCollisions</c> and <c>Structure</c>. The other options —
    /// the save options, the page labels, the viewer preferences, the page mode and layout, the open action, the base part
    /// and the deduplication — belong to the documents an application makes rather than to its configuration: code sets
    /// them, through
    /// <see cref="PdfServicesBuilder.ConfigureAssembler"/>, a callback given to this method's overload or the options given whole. A key missing leaves its option as it
    /// was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfAssembler(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddAssembler(services);
        PdfServiceRegistration.AddStep<PdfAssemblyOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfSplitter"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The splitter's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfSplitter(this IServiceCollection services, PdfSplitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddSplitter(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfSplitOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfSplitter"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the splitter's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfSplitter(this IServiceCollection services, Action<PdfSplitOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddSplitter(services);
        PdfServiceRegistration.AddStep<PdfSplitOptions>(services, options => PdfSplitOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfSplitter"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfSplitOptions"/>: <c>FileNames</c>, the pattern of the names, and
    /// the names of the values of <c>Attachments</c>, <c>FrontMatter</c>, <c>CrossPartLinks</c>, <c>Separators</c>,
    /// <c>SignedParts</c>, <c>CertifiedParts</c> and <c>Structure</c>. The strategy, the page labels and the save options belong
    /// to the documents an application makes rather than to its configuration: code sets them, through
    /// <see cref="PdfServicesBuilder.ConfigureSplitter"/>, a callback given to this method's overload or the options given
    /// whole. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfSplitter(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddSplitter(services);
        PdfServiceRegistration.AddStep<PdfSplitOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfImposer"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The imposer's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfImposer(this IServiceCollection services, PdfImpositionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddImposer(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfImpositionOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfImposer"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the imposer's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfImposer(this IServiceCollection services, Action<PdfImpositionOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddImposer(services);
        PdfServiceRegistration.AddStep<PdfImpositionOptions>(services, options => PdfImpositionOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfImposer"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfImpositionOptions"/>: <c>Margin</c> and <c>CellSpacing</c>, in points with a
    /// period before their decimals, <c>Borders</c>, <c>TurnPages</c> and <c>FlattenAnnotations</c>. The layout, the sheet and the save options belong
    /// to the documents an application makes rather than to its configuration: code sets them, through
    /// <see cref="PdfServicesBuilder.ConfigureImposer"/>, a callback given to this method's overload or the options given
    /// whole. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfImposer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddImposer(services);
        PdfServiceRegistration.AddStep<PdfImpositionOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfUnpacker"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The unpacker's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfUnpacker(this IServiceCollection services, PdfUnpackOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddUnpacker(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfUnpackOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfUnpacker"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the unpacker's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfUnpacker(this IServiceCollection services, Action<PdfUnpackOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddUnpacker(services);
        PdfServiceRegistration.AddStep<PdfUnpackOptions>(services, options => PdfUnpackOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfUnpacker"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name the properties of <see cref="PdfUnpackOptions"/>: <c>TitleField</c>, the key of a field; the
    /// names of the policies' values, <c>SignedMembers</c>, <c>ImageMembers</c> and <c>CoverPages</c>; the guards
    /// <c>MaxNestingDepth</c>, <c>MaxMembers</c> and <c>MaxScratchLength</c>; <c>ScratchStorage</c>, the path of the directory
    /// members are decoded in; and <c>AssemblyOptions</c>, a section whose keys are those
    /// <see cref="AddPdfAssembler(IServiceCollection, IConfiguration)"/> reads. The unpacker reads nothing of the
    /// <c>Reader</c> and <c>Assembler</c> sections. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfUnpacker(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddUnpacker(services);
        PdfServiceRegistration.AddStep<PdfUnpackOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfGenerator"/>, with <paramref name="options"/> if given. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The generator's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfGenerator(this IServiceCollection services, PdfGenerationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddGenerator(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfGenerationOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfGenerator"/>, with the options <paramref name="configure"/> changes. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the generator's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfGenerator(this IServiceCollection services, Action<PdfGenerationOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddGenerator(services);
        PdfServiceRegistration.AddStep<PdfGenerationOptions>(services, options => PdfGenerationOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfGenerator"/>, with the options <paramref name="configuration"/> sets. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfGenerationOptions"/>: <c>Version</c> and <c>MissingCharacters</c>, the names of
    /// their values, <c>Language</c> and <c>Compress</c>. What the documents say of themselves and their identifier are those of the documents an
    /// application makes, which code sets. A key missing leaves its option as it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfGenerator(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddGenerator(services);
        PdfServiceRegistration.AddStep<PdfGenerationOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfStamper"/>, with <paramref name="options"/> if given. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The stamper's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfStamper(this IServiceCollection services, PdfStampOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddStamper(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfStampOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfStamper"/>, with the options <paramref name="configure"/> changes. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the stamper's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfStamper(this IServiceCollection services, Action<PdfStampOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddStamper(services);
        PdfServiceRegistration.AddStep<PdfStampOptions>(services, options => PdfStampOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfStamper"/>, with the options <paramref name="configuration"/> sets. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfStampOptions"/>: <see cref="PdfStampOptions.Conformance"/> and
    /// <see cref="PdfStampOptions.ReplacesMarks"/>.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfStamper(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddStamper(services);
        PdfServiceRegistration.AddStep<PdfStampOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfAnnotator"/>, with <paramref name="options"/> if given. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The annotator's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfAnnotator(this IServiceCollection services, PdfAnnotatorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddAnnotator(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfAnnotatorOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfAnnotator"/>, with the options <paramref name="configure"/> changes. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the annotator's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfAnnotator(this IServiceCollection services, Action<PdfAnnotatorOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddAnnotator(services);
        PdfServiceRegistration.AddStep<PdfAnnotatorOptions>(services, options => PdfAnnotatorOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfAnnotator"/>, with the options <paramref name="configuration"/> sets. It draws with the fonts of the <see cref="IPdfFontRegistry"/> registered, if one is.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfAnnotatorOptions"/>: <see cref="PdfAnnotatorOptions.Conformance"/>.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfAnnotator(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddAnnotator(services);
        PdfServiceRegistration.AddStep<PdfAnnotatorOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }

    /// <summary>Registers <see cref="IPdfFontRegistry"/>, with <paramref name="options"/> if given.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">The registry's options, or null to keep those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    public static IServiceCollection AddPdfFontRegistry(this IServiceCollection services, PdfFontRegistryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        PdfServiceRegistration.AddFontRegistry(services);
        if (options is not null)
        {
            PdfServiceRegistration.AddStep<PdfFontRegistryOptions>(services, _ => options);
        }

        return services;
    }

    /// <summary>Registers <see cref="IPdfFontRegistry"/>, with the options <paramref name="configure"/> changes.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes the registry's options, from those registered before, or the defaults.</param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is null.</exception>
    public static IServiceCollection AddPdfFontRegistry(this IServiceCollection services, Action<PdfFontRegistryOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        PdfServiceRegistration.AddFontRegistry(services);
        PdfServiceRegistration.AddStep<PdfFontRegistryOptions>(services, options => PdfFontRegistryOptionsBuilder.Apply(options, configure));
        return services;
    }

    /// <summary>Registers <see cref="IPdfFontRegistry"/>, with the options <paramref name="configuration"/> sets.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">
    /// The section whose keys name properties of <see cref="PdfFontRegistryOptions"/>: <c>EmbedRestrictedFonts</c>, and <c>Limits</c>, a section
    /// of <see cref="PdfReaderLimits"/>. Which fonts the registry holds, and what they stand for, code sets. A key missing leaves its option as
    /// it was.
    /// </param>
    /// <returns>The service collection, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is null.</exception>
    /// <remarks>The section is read, and its errors reported, as <see cref="AddPdfReader(IServiceCollection, IConfiguration)"/> says.</remarks>
    public static IServiceCollection AddPdfFontRegistry(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        PdfServiceRegistration.AddFontRegistry(services);
        PdfServiceRegistration.AddStep<PdfFontRegistryOptions>(services, options => PdfOptionsBinder.Bind(configuration, options));
        return services;
    }
}
