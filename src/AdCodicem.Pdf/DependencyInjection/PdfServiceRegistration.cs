using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// What the registration methods share: each service a singleton built with the options <see cref="IOptions{TOptions}"/>
/// gives, and those options built by <see cref="PdfOptionsFactory{TOptions}"/> from the steps registered for them.
/// </summary>
internal static class PdfServiceRegistration
{
    public static void AddReader(IServiceCollection services)
    {
        AddFactory(services, PdfReaderOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfReader>(static provider => new PdfReader(provider.GetRequiredService<IOptions<PdfReaderOptions>>().Value));
    }

    public static void AddValidator(IServiceCollection services)
    {
        AddFactory(services, PdfValidatorOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfValidator>(static provider => new PdfValidator(provider.GetRequiredService<IOptions<PdfValidatorOptions>>().Value));
    }

    public static void AddRepairer(IServiceCollection services)
    {
        AddFactory(services, PdfRepairOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfRepairer>(static provider => new PdfRepairer(provider.GetRequiredService<IOptions<PdfRepairOptions>>().Value));
    }

    public static void AddAssembler(IServiceCollection services)
    {
        AddFactory(services, PdfAssemblyOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfAssembler>(static provider => new PdfAssembler(provider.GetRequiredService<IOptions<PdfAssemblyOptions>>().Value));
    }

    public static void AddSplitter(IServiceCollection services)
    {
        AddFactory(services, PdfSplitOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfSplitter>(static provider => new PdfSplitter(provider.GetRequiredService<IOptions<PdfSplitOptions>>().Value));
    }

    public static void AddImposer(IServiceCollection services)
    {
        AddFactory(services, PdfImpositionOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfImposer>(static provider => new PdfImposer(provider.GetRequiredService<IOptions<PdfImpositionOptions>>().Value));
    }

    public static void AddUnpacker(IServiceCollection services)
    {
        AddFactory(services, PdfUnpackOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfUnpacker>(static provider => new PdfUnpacker(provider.GetRequiredService<IOptions<PdfUnpackOptions>>().Value));
    }

    public static void AddGenerator(IServiceCollection services)
    {
        AddFactory(services, PdfGenerationOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfGenerator>(static provider => new PdfGenerator(
            provider.GetRequiredService<IOptions<PdfGenerationOptions>>().Value,
            provider.GetService<IPdfFontRegistry>()));
    }

    public static void AddStamper(IServiceCollection services)
    {
        AddFactory(services, PdfStampOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfStamper>(static provider => new PdfStamper(
            provider.GetService<IPdfFontRegistry>(),
            provider.GetRequiredService<IOptions<PdfStampOptions>>().Value));
    }

    public static void AddAnnotator(IServiceCollection services)
    {
        AddFactory(services, PdfAnnotatorOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfAnnotator>(static provider => new PdfAnnotator(
            provider.GetService<IPdfFontRegistry>(),
            provider.GetRequiredService<IOptions<PdfAnnotatorOptions>>().Value));
    }

    public static void AddFontRegistry(IServiceCollection services)
    {
        AddFactory(services, PdfFontRegistryOptions.Default, static (validation, name, options) => validation.Validate(name, options));
        services.TryAddSingleton<IPdfFontRegistry>(static provider => new PdfFontRegistry(provider.GetRequiredService<IOptions<PdfFontRegistryOptions>>().Value));
    }

    /// <summary>Registers a change to the options, applied after those registered before it.</summary>
    public static void AddStep<TOptions>(IServiceCollection services, Func<TOptions, TOptions> apply)
        where TOptions : class
    {
        ArgumentNullException.ThrowIfNull(apply);
        services.AddSingleton(new PdfOptionsStep<TOptions>(apply));
    }

    /// <summary>
    /// Registers the factory of the options. <paramref name="validate"/> is written by the caller, over the options' own type,
    /// as <see cref="PdfOptionsFactory{TOptions}"/> says.
    /// </summary>
    private static void AddFactory<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services,
        TOptions defaults,
        Func<IValidateOptions<TOptions>, string, TOptions, ValidateOptionsResult> validate)
        where TOptions : class
    {
        services.AddOptions();
        services.TryAddTransient<IOptionsFactory<TOptions>>(provider => new PdfOptionsFactory<TOptions>(
            defaults,
            provider.GetServices<PdfOptionsStep<TOptions>>(),
            provider.GetServices<IConfigureOptions<TOptions>>(),
            provider.GetServices<IPostConfigureOptions<TOptions>>(),
            provider.GetServices<IValidateOptions<TOptions>>(),
            validate));
    }
}
