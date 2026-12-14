namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.AnnotationWidgetFieldMissing"/>: each widget annotation a page lists belongs to a field
/// of the interactive form.
/// </summary>
/// <remarks>
/// A widget annotation is a field's when the form's <c>/Fields</c>, or a field's <c>/Kids</c>, lists it — a terminal field
/// whose dictionary it shares, or a field it is a kid of (ISO 32000-1, 12.7.3.1, 12.5.6.19). One no field lists is drawn,
/// and no form logic reaches it: no value, no submission, no calculation. The file reads as written: a warning (ADR 45).
/// A widget written in a page's <c>/Annots</c> rather than referred to is not judged, no field being able to name it; a
/// form one of the reader's limits cut, or a field a limit cut or left out, may list it, and leaves it unjudged
/// (<see cref="NavigationWalk"/>).
/// </remarks>
internal sealed class WidgetFieldMissingRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.AnnotationWidgetFieldMissing;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Navigation.WidgetsWithoutField;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Give the widget a field: list it in the form's /Fields or in a field's /Kids, or remove it.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
