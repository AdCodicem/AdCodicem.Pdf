namespace AdCodicem.Pdf.DependencyInjection;

/// <summary>
/// One change to an immutable options record, registered in a service collection: the configuration callback of
/// <see cref="PdfServicesBuilder"/>, the options an <c>AddPdf…</c> method was given, or a configuration section to bind.
/// <see cref="PdfOptionsFactory{TOptions}"/> applies them in the order they were registered.
/// </summary>
/// <typeparam name="TOptions">The options record it changes.</typeparam>
internal sealed class PdfOptionsStep<TOptions>
    where TOptions : class
{
    private readonly Func<TOptions, TOptions> _apply;

    /// <summary>Initializes a step.</summary>
    /// <param name="apply">Gives the options that follow from the options so far.</param>
    public PdfOptionsStep(Func<TOptions, TOptions> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        _apply = apply;
    }

    /// <summary>Applies the step.</summary>
    /// <param name="options">The options so far.</param>
    /// <returns>The options that follow.</returns>
    /// <exception cref="InvalidOperationException">The step gave null.</exception>
    public TOptions Apply(TOptions options) =>
        _apply(options) ?? throw new InvalidOperationException($"A configuration of {typeof(TOptions).Name} returned null rather than options.");
}
