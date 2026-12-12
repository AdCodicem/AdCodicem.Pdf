using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// Builds one of the library's immutable options records for <c>Microsoft.Extensions.Options</c>: its defaults, then each
/// <see cref="PdfOptionsStep{TOptions}"/> in the order it was registered, then the validations the caller registered.
/// </summary>
/// <remarks>
/// It takes the place of <see cref="OptionsFactory{TOptions}"/>, which creates the options with <see cref="Activator"/> and
/// has <see cref="IConfigureOptions{TOptions}"/> change them in place, which an init-only property refuses. Such a
/// configuration is not ignored: <see cref="Create"/> throws, naming the way that works. Every name gets the same options.
/// Each validation is called through the delegate the registration gives, written over the options' own type: generic
/// code of the library reaches no member of <c>Microsoft.Extensions.Options</c> over a type parameter, which
/// <c>SeededComparerTests</c> could not tell from a table built without the seeded comparer.
/// </remarks>
/// <typeparam name="TOptions">The options record it builds.</typeparam>
internal sealed class PdfOptionsFactory<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions> : IOptionsFactory<TOptions>
    where TOptions : class
{
    private readonly TOptions _defaults;
    private readonly IEnumerable<PdfOptionsStep<TOptions>> _steps;
    private readonly IEnumerable<IValidateOptions<TOptions>> _validations;
    private readonly Func<IValidateOptions<TOptions>, string, TOptions, ValidateOptionsResult> _validate;
    private readonly bool _changedInPlace;

    /// <summary>Initializes a factory.</summary>
    /// <param name="defaults">The options before any step.</param>
    /// <param name="steps">The changes, in the order they were registered.</param>
    /// <param name="setups">The setups that would change the options in place, which the factory refuses.</param>
    /// <param name="postSetups">The post-setups that would change the options in place, which the factory refuses.</param>
    /// <param name="validations">The validations the options must pass.</param>
    /// <param name="validate">Calls a validation over the options, with the name they are built for.</param>
    public PdfOptionsFactory(
        TOptions defaults,
        IEnumerable<PdfOptionsStep<TOptions>> steps,
        IEnumerable<IConfigureOptions<TOptions>> setups,
        IEnumerable<IPostConfigureOptions<TOptions>> postSetups,
        IEnumerable<IValidateOptions<TOptions>> validations,
        Func<IValidateOptions<TOptions>, string, TOptions, ValidateOptionsResult> validate)
    {
        _defaults = defaults;
        _steps = steps;
        _validations = validations;
        _validate = validate;
        _changedInPlace = setups.Any() || postSetups.Any();
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// A <see cref="IConfigureOptions{TOptions}"/> or a <see cref="IPostConfigureOptions{TOptions}"/> is registered for the
    /// options, or a step gave null.
    /// </exception>
    /// <exception cref="OptionsValidationException">The options fail one of the validations.</exception>
    public TOptions Create(string name)
    {
        if (_changedInPlace)
        {
            throw new InvalidOperationException(
                $"{typeof(TOptions).Name} is immutable, and Configure and PostConfigure change options in place: configure it with " +
                "AddAdCodicemPdf, or with the Add method of its service, which take a callback, options or a configuration section.");
        }

        var options = _defaults;
        foreach (var step in _steps)
        {
            options = step.Apply(options);
        }

        List<string>? failures = null;
        foreach (var validation in _validations)
        {
            var result = _validate(validation, name, options);
            if (result.Failed)
            {
                (failures ??= []).AddRange(result.Failures);
            }
        }

        return failures is null ? options : throw new OptionsValidationException(name, typeof(TOptions), failures);
    }
}
