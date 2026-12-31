namespace AdCodicem.Pdf.Validation.Rules;

/// <summary><c>layer.configuration-unknown-group</c>: a configuration of the layers lists what is no layer of the document.</summary>
internal sealed class LayerConfigurationUnknownGroupRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.LayerConfigurationUnknownGroup;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Layers.Unknown;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Take it out of the configuration, or list the layer in the /OCGs of the catalog's /OCProperties.");
        }

        // What the walk counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
