namespace AdCodicem.Pdf.Validation.Rules;

/// <summary><c>layer.group-unused</c>: the document declares a layer nothing is in.</summary>
internal sealed class LayerGroupUnusedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.LayerGroupUnused;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Layers.Unused;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Remove the layer from /OCProperties, unless something is to be put in it.");
        }

        // What the walk counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
