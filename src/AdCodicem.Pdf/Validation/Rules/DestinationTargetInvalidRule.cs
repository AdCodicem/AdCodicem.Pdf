namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.DestinationTargetInvalid"/>: each destination the document's navigation goes to names a
/// page of the page tree and a view ISO 32000 defines, with the parameters it takes.
/// </summary>
/// <remarks>
/// An explicit destination is an array: a page, by an indirect reference to it, then the view — <c>/XYZ</c> and its three
/// parameters, <c>/Fit</c>, <c>/FitH</c> and <c>/FitV</c> and their one, <c>/FitR</c> and its four, <c>/FitB</c>,
/// <c>/FitBH</c> and <c>/FitBV</c> (ISO 32000-1, 12.3.2.2, Table 151) —, each parameter a number or <c>null</c>. A page
/// given as a number is a destination in another file's; a reference to an object the page tree does not list goes to no
/// page a viewer shows. A viewer goes nowhere, or where it guesses: the objects read as written, a warning (ADR 45).
/// Parameters past those the view takes are read as viewers read them, and not judged. A named destination is judged
/// through what it names. Where the destinations are read from, and what is left unjudged, is <see cref="NavigationWalk"/>'s.
/// </remarks>
internal sealed class DestinationTargetInvalidRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.DestinationTargetInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Navigation.InvalidTargets;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Point the destination at a page of the page tree, with a view ISO 32000 defines.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
