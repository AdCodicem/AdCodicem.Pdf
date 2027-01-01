using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What the styles of a document, or of a section of it, are computed with, the same for every element.</summary>
/// <param name="guard">Says that a limit was reached.</param>
/// <param name="report">Receives the other findings.</param>
internal sealed class StyleEnvironment(LimitGuard guard, ICssReport report)
{
    /// <summary>
    /// How many times the limit of one expansion the styles of a document may take in all, what is short aside: a stylesheet has as many elements to expand
    /// for as the document, and each keeps its own.
    /// </summary>
    internal const int ExpansionsAtLimit = 64;

    /// <summary>What a value weighs to count for the document. Shorter ones cost no more than the declarations they are in.</summary>
    internal const int ShortWeight = 32;

    /// <summary>What is said where the document has no more to spend on a value.</summary>
    internal const string TooManyValues = "A value was dropped: those before it in the document, element after element, already came to the most they may.";

    private readonly Dictionary<string, CustomPropertyRegistration> _registrations = new(StringComparer.Ordinal);
    private CustomPropertyRegistration[]? _notInherited;
    private long _spent;

    /// <summary>Gets the limits.</summary>
    internal PdfRenderLimits Limits => guard.Limits;

    /// <summary>Gets what receives the findings that reach no limit of this class.</summary>
    internal ICssReport Findings => report;

    /// <summary>Gets what the document may still spend.</summary>
    private long Left => ((long)ExpansionsAtLimit * guard.Limits.MaxCustomPropertyExpansion) - _spent;

    /// <summary>Gets the registered properties an element does not take from its parent.</summary>
    internal ReadOnlySpan<CustomPropertyRegistration> NotInherited => _notInherited ??= [.. _registrations.Values.Where(registration => !registration.IsInherited)];

    /// <summary>Gets the initial values of the registered properties.</summary>
    internal CustomPropertyMap InitialProperties =>
        CustomPropertyMap.Empty.With(_registrations.Values.ToDictionary(registration => registration.Name, registration => registration.Initial, StringComparer.Ordinal));

    /// <summary>Registers a custom property, in place of what an earlier rule said of it. Done before any style is computed.</summary>
    /// <param name="registration">What its rule says.</param>
    internal void Register(CustomPropertyRegistration registration)
    {
        _registrations[registration.Name] = registration;
        _notInherited = null;
    }

    /// <summary>Finds what is registered of a custom property.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>What is; null where nothing is.</returns>
    internal CustomPropertyRegistration? FindRegistration(string name) => _registrations.GetValueOrDefault(name);

    /// <summary>Puts variables in a text, within the limit, and counts for the document what it takes, whatever comes of it.</summary>
    /// <param name="template">The text.</param>
    /// <param name="scope">The custom properties.</param>
    /// <param name="tooLong">What is said where the value alone is over the limit.</param>
    /// <param name="place">Where the text is.</param>
    /// <returns>The text; null where it has no value.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal CustomPropertyValue? Expand(TokenTemplate template, ICustomProperties scope, string tooLong, CssPlace place)
    {
        // Variables without a value are looked for all the same.
        if (!CanSpend(template.PartCount))
        {
            ReportLimit(TooManyValues, place);

            return null;
        }

        var limit = guard.Limits.MaxCustomPropertyExpansion;
        var most = (int)Math.Min(limit, Math.Max(ShortWeight, Left));
        var value = template.Expand(scope, most, out var work, out var isOverLimit);

        if (isOverLimit)
        {
            ReportLimit(most < limit ? TooManyValues : tooLong, place);
        }

        if (work > ShortWeight)
        {
            _spent += work;
        }

        return value;
    }

    /// <summary>Gives whether the document may still spend something, which is asked before what would be done for nothing.</summary>
    /// <param name="weight">What it weighs, in tokens.</param>
    /// <returns>Whether it may.</returns>
    internal bool CanSpend(int weight) => weight <= ShortWeight || weight <= Left;

    /// <summary>Counts for the document what an element has read, computed or kept for itself, unless it is short.</summary>
    /// <param name="weight">What it weighs, in tokens.</param>
    /// <param name="tooMuch">What is said where the limit is reached.</param>
    /// <param name="place">Where it is declared; null where that is not known.</param>
    /// <returns>Whether the document may have it.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal bool TrySpend(int weight, string tooMuch, CssPlace? place)
    {
        if (!CanSpend(weight))
        {
            ReportLimit(tooMuch, place);

            return false;
        }

        if (weight > ShortWeight)
        {
            _spent += weight;
        }

        return true;
    }

    private void ReportLimit(string reached, CssPlace? place) => guard.Report(
        PdfDiagnosticCode.LimitCustomPropertyExpansion,
        nameof(PdfRenderLimits.MaxCustomPropertyExpansion),
        guard.Limits.MaxCustomPropertyExpansion,
        reached,
        place is { } at ? new HtmlLocation(at.Source.Name, at.Line, at.Column) : null);

    /// <summary>Reports a finding.</summary>
    /// <param name="severity">Its severity.</param>
    /// <param name="code">Its code.</param>
    /// <param name="message">What was found.</param>
    /// <param name="place">Where.</param>
    internal void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssPlace place) =>
        report.Report(severity, code, message, place.Source, place.Line, place.Column);
}
