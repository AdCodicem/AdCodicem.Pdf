namespace AdCodicem.Pdf.Validation.Rules;

/// <summary><see cref="PdfValidationRuleId.AnnotationReplyCycle"/>: no annotation answers one that answers it in turn (<see cref="AnnotationThreads"/>).</summary>
internal sealed class AnnotationReplyCycleRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.AnnotationReplyCycle;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Threads.ReplyCycles;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Take the /IRT out of the annotation that began the thread.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
