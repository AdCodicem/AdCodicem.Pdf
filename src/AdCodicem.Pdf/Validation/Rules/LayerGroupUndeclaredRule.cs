namespace AdCodicem.Pdf.Validation.Rules;

/// <summary><c>layer.group-undeclared</c>: a content, a form, an image or an annotation is in a layer the document does not declare.</summary>
internal sealed class LayerGroupUndeclaredRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.LayerGroupUndeclared;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Layers.Undeclared;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "List the layer in the /OCGs of the catalog's /OCProperties.");
        }

        // What the walk counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
