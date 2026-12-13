namespace AdCodicem.Pdf.Validation;

/// <summary>One thing a validation rule found wrong with a document, or worth knowing about it.</summary>
/// <remarks>
/// A finding is the validator's verdict on the file, where a <see cref="Diagnostics.PdfDiagnostic"/> is the
/// reader's account of what it did to read it. Its <see cref="RuleId"/> is the stable part: callers filter on
/// it, and repair keys its remedies off it. The message and the remedy are for people, and may be reworded.
/// </remarks>
public sealed record PdfValidationFinding
{
    /// <summary>
    /// Initializes a finding, as a rule reports one: a caller's test builds with it the report a substitute of
    /// <see cref="IPdfValidator"/> returns (ADR 64).
    /// </summary>
    /// <param name="ruleId">The identifier of the rule that found it, one of <see cref="PdfValidationRuleIds"/>.</param>
    /// <param name="severity">How wrong it says the document is.</param>
    /// <param name="location">Where in the document it applies; the default value for the document as a whole.</param>
    /// <param name="message">What is wrong, for people.</param>
    /// <param name="remedy">What would put it right, or null when there is nothing to put right.</param>
    /// <exception cref="ArgumentException"><paramref name="ruleId"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not one of <see cref="PdfValidationSeverity"/>.</exception>
    public PdfValidationFinding(
        string ruleId, PdfValidationSeverity severity, PdfValidationLocation location, string message, string? remedy = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(ruleId);
        ArgumentNullException.ThrowIfNull(message);

        if (severity is < PdfValidationSeverity.Information or > PdfValidationSeverity.Error)
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is not one of PdfValidationSeverity.");
        }

        RuleId = ruleId;
        Severity = severity;
        Location = location;
        Message = message;
        Remedy = remedy;
    }

    /// <summary>
    /// Gets the identifier of the rule that found it, one of <see cref="PdfValidationRuleIds"/>: stable, and
    /// part of the public contract.
    /// </summary>
    public string RuleId { get; }

    /// <summary>Gets how wrong the finding says the document is. A rule always reports at the same severity.</summary>
    public PdfValidationSeverity Severity { get; }

    /// <summary>Gets where in the document the finding applies.</summary>
    public PdfValidationLocation Location { get; }

    /// <summary>Gets a human-readable explanation, in English.</summary>
    public string Message { get; }

    /// <summary>
    /// Gets what would put it right, as a hint rather than an action — so that a report reads as a plan — or
    /// null when there is nothing to put right.
    /// </summary>
    public string? Remedy { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Severity} {RuleId} at {Location}: {Message}";
}
