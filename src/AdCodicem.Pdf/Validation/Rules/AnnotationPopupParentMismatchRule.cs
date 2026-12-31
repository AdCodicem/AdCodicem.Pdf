namespace AdCodicem.Pdf.Validation.Rules;

/// <summary><see cref="PdfValidationRuleId.AnnotationPopupParentMismatch"/>: each popup names the annotation that opens it (<see cref="AnnotationThreads"/>).</summary>
internal sealed class AnnotationPopupParentMismatchRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.AnnotationPopupParentMismatch;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Threads.PopupParents;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Have the popup's /Parent name the annotation whose /Popup names it.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
