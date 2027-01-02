using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.Configuration;

namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// Sets the library's options from a configuration section, as the configuration overloads of
/// <see cref="Microsoft.Extensions.DependencyInjection.PdfServiceCollectionExtensions"/> say, without reflection: each key
/// names an init-only property, set with a <c>with</c> expression.
/// </summary>
/// <remarks>
/// <c>Microsoft.Extensions.Configuration.Binder</c> is not used: its source generator skips init-only properties, and its
/// reflection binder is a package the core does not take (invariant 1), is not compatible with trimming, and sets the
/// properties of the options' default instances in place.
/// </remarks>
internal static class PdfOptionsBinder
{
    private static readonly OptionBinding<PdfReaderLimits>[] LimitBindings =
    [
        new(nameof(PdfReaderLimits.MaxDecodedStreamLength), static (limits, section) => limits with { MaxDecodedStreamLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxStreamLength), static (limits, section) => limits with { MaxStreamLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxObjectLength), static (limits, section) => limits with { MaxObjectLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxXRefSectionLength), static (limits, section) => limits with { MaxXRefSectionLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxXRefSectionCount), static (limits, section) => limits with { MaxXRefSectionCount = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxTrailerLength), static (limits, section) => limits with { MaxTrailerLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxIndexEntries), static (limits, section) => limits with { MaxIndexEntries = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxFilterChainLength), static (limits, section) => limits with { MaxFilterChainLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxRebuildReadPasses), static (limits, section) => limits with { MaxRebuildReadPasses = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxObjectStreamDecodePasses), static (limits, section) => limits with { MaxObjectStreamDecodePasses = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxNestingDepth), static (limits, section) => limits with { MaxNestingDepth = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxNestedLoads), static (limits, section) => limits with { MaxNestedLoads = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxContentCheckLength), static (limits, section) => limits with { MaxContentCheckLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxSignatureClassifications), static (limits, section) => limits with { MaxSignatureClassifications = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxPageLabelLength), static (limits, section) => limits with { MaxPageLabelLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxProfileDecodeLength), static (limits, section) => limits with { MaxProfileDecodeLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxOutlineLength), static (limits, section) => limits with { MaxOutlineLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxPortfolioLength), static (limits, section) => limits with { MaxPortfolioLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxImagePieces), static (limits, section) => limits with { MaxImagePieces = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxSplitCatalogEntries), static (limits, section) => limits with { MaxSplitCatalogEntries = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxGeometryCopies), static (limits, section) => limits with { MaxGeometryCopies = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxResourceSearchMemory), static (limits, section) => limits with { MaxResourceSearchMemory = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxFontLength), static (limits, section) => limits with { MaxFontLength = Int32(section) }),
        new(nameof(PdfReaderLimits.MaxCharstringOperations), static (limits, section) => limits with { MaxCharstringOperations = Int32(section) }),
    ];

    private static readonly OptionBinding<PdfReaderOptions>[] ReaderBindings =
    [
        new(nameof(PdfReaderOptions.ObjectCacheCapacity), static (options, section) => options with { ObjectCacheCapacity = Int32(section) }),
        new(nameof(PdfReaderOptions.DiagnosticCapacity), static (options, section) => options with { DiagnosticCapacity = Int32(section) }),
        new(nameof(PdfReaderOptions.ThrowOnEncrypted), static (options, section) => options with { ThrowOnEncrypted = Boolean(section) }),
        new(nameof(PdfReaderOptions.ThrowOnLimit), static (options, section) => options with { ThrowOnLimit = Boolean(section) }),
        new(nameof(PdfReaderOptions.Limits), static (options, section) => options with { Limits = Bind(section, options.Limits, LimitBindings) }),
    ];

    private static readonly OptionBinding<PdfValidatorOptions>[] ValidatorBindings =
    [
        new(nameof(PdfValidatorOptions.Profile), static (options, section) => options with { Profile = Profile(section) }),
        new(nameof(PdfValidatorOptions.FindingCapacity), static (options, section) => options with { FindingCapacity = Int32(section) }),
        new(nameof(PdfValidatorOptions.IncludeContentRules), static (options, section) => options with { IncludeContentRules = Boolean(section) }),
    ];

    /// <summary>
    /// The repair's options configuration sets. <see cref="PdfRepairOptions.DocumentId"/> is not one of them: a file
    /// identifier belongs to one document, never to every repair an application makes.
    /// </summary>
    private static readonly OptionBinding<PdfRepairOptions>[] RepairBindings =
    [
        new(nameof(PdfRepairOptions.Mode), static (options, section) => options with { Mode = Named<PdfRepairMode>(section) }),
        new(nameof(PdfRepairOptions.AllowInvalidatingSignatures), static (options, section) => options with { AllowInvalidatingSignatures = Boolean(section) }),
        new(nameof(PdfRepairOptions.IncludeContentRules), static (options, section) => options with { IncludeContentRules = Boolean(section) }),
    ];

    /// <summary>
    /// The assembler's options configuration sets: the reader's, and the policies. The save options, the page labels, the
    /// viewer preferences, the page mode and layout describe the documents an application makes, which code sets.
    /// </summary>
    private static readonly OptionBinding<PdfAssemblyOptions>[] AssemblerBindings =
    [
        new(nameof(PdfAssemblyOptions.ReaderOptions), static (options, section) => options with { ReaderOptions = Bind(section, options.ReaderOptions, ReaderBindings) }),
        new(nameof(PdfAssemblyOptions.SignedParts), static (options, section) => options with { SignedParts = Named<PdfSignedPartPolicy>(section) }),
        new(nameof(PdfAssemblyOptions.CertifiedParts), static (options, section) => options with { CertifiedParts = Named<PdfCertifiedPartPolicy>(section) }),
        new(nameof(PdfAssemblyOptions.FieldCollisions), static (options, section) => options with { FieldCollisions = Named<PdfFieldCollisionPolicy>(section) }),
        new(nameof(PdfAssemblyOptions.Structure), static (options, section) => options with { Structure = Named<PdfStructurePolicy>(section) }),
    ];

    /// <summary>
    /// The unpacker's options configuration sets. <see cref="PdfUnpackOptions.ScratchStorage"/> is set by the path of a
    /// directory: a stream is opened by code alone, and the system's temporary file is the default.
    /// </summary>
    private static readonly OptionBinding<PdfUnpackOptions>[] UnpackerBindings =
    [
        new(nameof(PdfUnpackOptions.TitleField), static (options, section) => options with { TitleField = Value(section) }),
        new(nameof(PdfUnpackOptions.SignedMembers), static (options, section) => options with { SignedMembers = Named<PdfSignedMemberPolicy>(section) }),
        new(nameof(PdfUnpackOptions.ImageMembers), static (options, section) => options with { ImageMembers = Named<PdfImageMemberPolicy>(section) }),
        new(nameof(PdfUnpackOptions.CoverPages), static (options, section) => options with { CoverPages = Named<PdfCoverPagePolicy>(section) }),
        new(nameof(PdfUnpackOptions.MaxNestingDepth), static (options, section) => options with { MaxNestingDepth = Int32(section) }),
        new(nameof(PdfUnpackOptions.MaxMembers), static (options, section) => options with { MaxMembers = Int32(section) }),
        new(nameof(PdfUnpackOptions.MaxScratchLength), static (options, section) => options with { MaxScratchLength = Int64(section) }),
        new(nameof(PdfUnpackOptions.ScratchStorage), static (options, section) => options with { ScratchStorage = PdfScratchStorage.In(Value(section)) }),
        new(nameof(PdfUnpackOptions.AssemblyOptions), static (options, section) => options with { AssemblyOptions = Bind(section, options.AssemblyOptions, AssemblerBindings) }),
    ];

    /// <summary>What a value of a <see cref="long"/> option is, a number past its range included.</summary>
    private static readonly string LongWholeNumber = string.Create(CultureInfo.InvariantCulture, $"a whole number from {long.MinValue} to {long.MaxValue}");

    /// <summary>
    /// The splitter's options configuration sets: the names, the attached files and the policies. The strategy, the page labels
    /// and the save options describe the documents an application makes, which code sets.
    /// </summary>
    private static readonly OptionBinding<PdfSplitOptions>[] SplitterBindings =
    [
        new(nameof(PdfSplitOptions.FileNames), static (options, section) => options with { FileNames = section.Value! }),
        new(nameof(PdfSplitOptions.FrontMatter), static (options, section) => options with { FrontMatter = Named<PdfSplitFrontMatter>(section) }),
        new(nameof(PdfSplitOptions.CrossPartLinks), static (options, section) => options with { CrossPartLinks = Named<PdfCrossPartLinks>(section) }),
        new(nameof(PdfSplitOptions.Attachments), static (options, section) => options with { Attachments = Named<PdfSplitAttachments>(section) }),
        new(nameof(PdfSplitOptions.Separators), static (options, section) => options with { Separators = Named<PdfSplitSeparators>(section) }),
        new(nameof(PdfSplitOptions.SignedParts), static (options, section) => options with { SignedParts = Named<PdfSignedPartPolicy>(section) }),
        new(nameof(PdfSplitOptions.CertifiedParts), static (options, section) => options with { CertifiedParts = Named<PdfCertifiedPartPolicy>(section) }),
        new(nameof(PdfSplitOptions.Structure), static (options, section) => options with { Structure = Named<PdfStructurePolicy>(section) }),
    ];

    /// <summary>
    /// The imposer's options configuration sets: the distances, the borders and whether pages turn. The layout, the sheet and the save
    /// options describe the documents an application makes, which code sets.
    /// </summary>
    private static readonly OptionBinding<PdfImpositionOptions>[] ImposerBindings =
    [
        new(nameof(PdfImpositionOptions.Margin), static (options, section) => options with { Margin = Number(section) }),
        new(nameof(PdfImpositionOptions.CellSpacing), static (options, section) => options with { CellSpacing = Number(section) }),
        new(nameof(PdfImpositionOptions.Borders), static (options, section) => options with { Borders = Boolean(section) }),
        new(nameof(PdfImpositionOptions.TurnPages), static (options, section) => options with { TurnPages = Boolean(section) }),
        new(nameof(PdfImpositionOptions.FlattenAnnotations), static (options, section) => options with { FlattenAnnotations = Boolean(section) }),
    ];

    /// <summary>
    /// The generator's options configuration sets. What the documents say of themselves, what they ask of a viewer and their identifier
    /// belong to the documents an application makes, which code sets.
    /// </summary>
    private static readonly OptionBinding<PdfGenerationOptions>[] GeneratorBindings =
    [
        new(nameof(PdfGenerationOptions.Version), static (options, section) => options with { Version = Named<PdfOutputVersion>(section) }),
        new(nameof(PdfGenerationOptions.Language), static (options, section) => options with { Language = Language(section) }),
        new(nameof(PdfGenerationOptions.Compress), static (options, section) => options with { Compress = Boolean(section) }),
        new(nameof(PdfGenerationOptions.MissingCharacters), static (options, section) => options with { MissingCharacters = Named<PdfMissingCharacterPolicy>(section) }),
    ];

    /// <summary>The stamper's options configuration sets.</summary>
    private static readonly OptionBinding<PdfStampOptions>[] StamperBindings =
    [
        new(nameof(PdfStampOptions.Conformance), static (options, section) => options with { Conformance = Named<PdfConformancePolicy>(section) }),
        new(nameof(PdfStampOptions.ReplacesMarks), static (options, section) => options with { ReplacesMarks = Boolean(section) }),
    ];

    /// <summary>The annotator's options configuration sets.</summary>
    private static readonly OptionBinding<PdfAnnotatorOptions>[] AnnotatorBindings =
    [
        new(nameof(PdfAnnotatorOptions.Conformance), static (options, section) => options with { Conformance = Named<PdfConformancePolicy>(section) }),
    ];

    /// <summary>The font registry's options configuration sets. Which fonts it holds, and what they stand for, code sets.</summary>
    private static readonly OptionBinding<PdfFontRegistryOptions>[] FontBindings =
    [
        new(nameof(PdfFontRegistryOptions.EmbedRestrictedFonts), static (options, section) => options with { EmbedRestrictedFonts = Boolean(section) }),
        new(nameof(PdfFontRegistryOptions.Limits), static (options, section) => options with { Limits = Bind(section, options.Limits, LimitBindings) }),
    ];

    /// <summary>A renderer's guards.</summary>
    private static readonly OptionBinding<PdfRenderLimits>[] RenderLimitBindings =
    [
        new(nameof(PdfRenderLimits.MaxDocumentLength), static (limits, section) => limits with { MaxDocumentLength = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxNodes), static (limits, section) => limits with { MaxNodes = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxBoxDepth), static (limits, section) => limits with { MaxBoxDepth = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxPages), static (limits, section) => limits with { MaxPages = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxLayoutPasses), static (limits, section) => limits with { MaxLayoutPasses = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxTableColumns), static (limits, section) => limits with { MaxTableColumns = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxSelectorMatchingSteps), static (limits, section) => limits with { MaxSelectorMatchingSteps = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxSelectorDepth), static (limits, section) => limits with { MaxSelectorDepth = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxShapingStepsPerCharacter), static (limits, section) => limits with { MaxShapingStepsPerCharacter = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxCustomPropertyExpansion), static (limits, section) => limits with { MaxCustomPropertyExpansion = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxResourceCount), static (limits, section) => limits with { MaxResourceCount = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxResourceLength), static (limits, section) => limits with { MaxResourceLength = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxTotalResourceLength), static (limits, section) => limits with { MaxTotalResourceLength = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxTotalStylesheetLength), static (limits, section) => limits with { MaxTotalStylesheetLength = Int32(section) }),
        new(nameof(PdfRenderLimits.MaxImportDepth), static (limits, section) => limits with { MaxImportDepth = Int32(section) }),
    ];

    /// <summary>The renderer's options configuration sets. Where resources come from, the styles and the pages go with the documents an application makes: code sets them.</summary>
    private static readonly OptionBinding<PdfRenderOptions>[] RendererBindings =
    [
        new(nameof(PdfRenderOptions.Resolution), static (options, section) => options with { Resolution = Resolution(section) }),
        new(nameof(PdfRenderOptions.Generation), static (options, section) => options with { Generation = Bind(section, options.Generation) }),
        new(nameof(PdfRenderOptions.ReservedCounterDigits), static (options, section) => options with { ReservedCounterDigits = Int32(section) }),
        new(nameof(PdfRenderOptions.FindingCapacity), static (options, section) => options with { FindingCapacity = Int32(section) }),
        new(nameof(PdfRenderOptions.Limits), static (options, section) => options with { Limits = Bind(section, options.Limits, RenderLimitBindings) }),
        new(nameof(PdfRenderOptions.ThrowOnLimit), static (options, section) => options with { ThrowOnLimit = Boolean(section) }),
    ];

    /// <summary>What a value of an <see cref="int"/> option is, a number past its range included.</summary>
    private static readonly string WholeNumber = string.Create(CultureInfo.InvariantCulture, $"a whole number from {int.MinValue} to {int.MaxValue}");

    /// <summary>The profiles a validator's <c>Profile</c> key names, by their <see cref="ValidationProfile.Name"/>.</summary>
    internal static ValidationProfile[] Profiles { get; } = [ValidationProfile.Structural];

    /// <summary>Sets reader options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfReaderOptions Bind(IConfiguration configuration, PdfReaderOptions options) => Bind(configuration, options, ReaderBindings);

    /// <summary>Sets validator options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfValidatorOptions Bind(IConfiguration configuration, PdfValidatorOptions options) => Bind(configuration, options, ValidatorBindings);

    /// <summary>Sets repair options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfRepairOptions Bind(IConfiguration configuration, PdfRepairOptions options) => Bind(configuration, options, RepairBindings);

    /// <summary>Sets assembler options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfAssemblyOptions Bind(IConfiguration configuration, PdfAssemblyOptions options) => Bind(configuration, options, AssemblerBindings);

    /// <summary>Sets unpacker options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfUnpackOptions Bind(IConfiguration configuration, PdfUnpackOptions options) => Bind(configuration, options, UnpackerBindings);

    /// <summary>Sets splitter options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfSplitOptions Bind(IConfiguration configuration, PdfSplitOptions options) => Bind(configuration, options, SplitterBindings);

    /// <summary>Sets imposer options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfImpositionOptions Bind(IConfiguration configuration, PdfImpositionOptions options) => Bind(configuration, options, ImposerBindings);

    /// <summary>Sets generation options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfGenerationOptions Bind(IConfiguration configuration, PdfGenerationOptions options) => Bind(configuration, options, GeneratorBindings);

    /// <summary>Sets stamp options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfStampOptions Bind(IConfiguration configuration, PdfStampOptions options) => Bind(configuration, options, StamperBindings);

    /// <summary>Sets annotator options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfAnnotatorOptions Bind(IConfiguration configuration, PdfAnnotatorOptions options) => Bind(configuration, options, AnnotatorBindings);

    /// <summary>Sets font registry options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key is not an option, or a value is refused.</exception>
    public static PdfFontRegistryOptions Bind(IConfiguration configuration, PdfFontRegistryOptions options) => Bind(configuration, options, FontBindings);

    /// <summary>Sets render options from a configuration section.</summary>
    /// <param name="configuration">The section whose keys name the options.</param>
    /// <param name="options">The options so far.</param>
    /// <returns>The options with the section's values.</returns>
    /// <exception cref="InvalidOperationException">A key or a value is refused.</exception>
    public static PdfRenderOptions Bind(IConfiguration configuration, PdfRenderOptions options) => Bind(configuration, options, RendererBindings);

    private static TOptions Bind<TOptions>(IConfiguration configuration, TOptions options, OptionBinding<TOptions>[] bindings)
    {
        if (configuration is IConfigurationSection { Value.Length: > 0 } value)
        {
            throw new InvalidOperationException($"'{value.Path}' is a section of options, not a value.");
        }

        foreach (var section in configuration.GetChildren())
        {
            var binding = Find(bindings, section.Key) ?? throw new InvalidOperationException(
                $"'{section.Path}' is not an option of {typeof(TOptions).Name} that configuration sets; those are " +
                $"{string.Join(", ", bindings.Select(static binding => binding.Name))}.");

            if (string.IsNullOrEmpty(section.Value) && !section.GetChildren().Any())
            {
                continue;
            }

            try
            {
                options = binding.Apply(options, section);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"'{section.Path}' is refused: {exception.Message}", exception);
            }
        }

        return options;
    }

    private static OptionBinding<TOptions>? Find<TOptions>(OptionBinding<TOptions>[] bindings, string key)
    {
        foreach (var binding in bindings)
        {
            if (string.Equals(binding.Name, key, StringComparison.OrdinalIgnoreCase))
            {
                return binding;
            }
        }

        return null;
    }

    private static string Value(IConfigurationSection section) =>
        section.Value ?? throw new InvalidOperationException($"'{section.Path}' takes a value, not a section.");

    private static int Int32(IConfigurationSection section) =>
        int.TryParse(Value(section), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : throw Refused(section, WholeNumber);

    private static long Int64(IConfigurationSection section) =>
        long.TryParse(Value(section), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : throw Refused(section, LongWholeNumber);

    private static double Number(IConfigurationSection section) =>
        double.TryParse(Value(section), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : throw Refused(section, "a number, with a period before its decimals");

    private static bool Boolean(IConfigurationSection section) =>
        bool.TryParse(Value(section), out var value) ? value : throw Refused(section, "true or false");

    /// <summary>A value by its name alone: <see cref="Enum.TryParse{TEnum}(string?, bool, out TEnum)"/> takes numbers and lists of names too.</summary>
    private static TEnum Named<TEnum>(IConfigurationSection section)
        where TEnum : struct, Enum
    {
        var name = Value(section);
        foreach (var value in Enum.GetValues<TEnum>())
        {
            if (string.Equals(value.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        throw Refused(section, $"one of {string.Join(", ", Enum.GetNames<TEnum>())}");
    }

    private static PdfLanguage Language(IConfigurationSection section) =>
        PdfLanguage.TryCreate(Value(section), out var language) ? language : throw Refused(section, "a language's BCP 47 tag, such as en or fr-FR");

    private static PdfResolution Resolution(IConfigurationSection section) =>
        PdfResolution.TryCreate(Number(section), out var resolution) ? resolution : throw Refused(section, "a resolution in points per inch, above 0 and a million at most");

    private static ValidationProfile Profile(IConfigurationSection section)
    {
        var name = Value(section);
        foreach (var profile in Profiles)
        {
            if (string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return profile;
            }
        }

        throw Refused(section, $"the name of a profile: {string.Join(", ", Profiles.Select(static profile => profile.Name))}");
    }

    private static InvalidOperationException Refused(IConfigurationSection section, string expected) =>
        new($"'{section.Path}' is '{section.Value}', which is not {expected}.");

    /// <summary>A key a configuration section may hold, and how it sets the options.</summary>
    /// <typeparam name="TOptions">The options record the key sets.</typeparam>
    /// <param name="Name">The key, which is the property's name.</param>
    /// <param name="Apply">Gives the options with the section's value.</param>
    private sealed record OptionBinding<TOptions>(string Name, Func<TOptions, IConfigurationSection, TOptions> Apply);
}
