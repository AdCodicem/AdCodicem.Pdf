namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.DestinationNameUnresolved"/>: each named destination the document's navigation goes to is
/// defined, in the catalog's <c>/Dests</c> or in its <c>/Dests</c> name tree.
/// </summary>
/// <remarks>
/// A destination given as a name or a string is looked up (ISO 32000-1, 12.3.2.3): a name in the catalog's <c>/Dests</c>
/// (PDF 1.1), a string in the <c>/Names</c> dictionary's <c>/Dests</c> name tree (PDF 1.2). Viewers find either in either,
/// by its bytes, and so does the rule. One defined nowhere goes nowhere: a warning, the objects read as written (ADR 45). An
/// encrypted document's named destinations are not judged, its strings being ciphertext before M16; a name tree, or a
/// <c>/Dests</c>, one of the reader's limits read in part may define the name, which is then not judged
/// (<see cref="NavigationWalk"/>).
/// </remarks>
internal sealed class DestinationNameUnresolvedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.DestinationNameUnresolved;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Navigation.UnresolvedNames;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Define the name in the catalog's /Dests name tree, or point at the page itself.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
