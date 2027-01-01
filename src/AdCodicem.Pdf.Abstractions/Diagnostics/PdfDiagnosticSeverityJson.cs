namespace AdCodicem.Pdf.Diagnostics;

/// <summary>The names severities have in the JSON of the library's reports.</summary>
internal static class PdfDiagnosticSeverityJson
{
    /// <summary>Gives the name of <paramref name="severity"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is none of <see cref="PdfDiagnosticSeverity"/>'s: one a caller built, the library raising none.</exception>
    public static string NameOf(PdfDiagnosticSeverity severity) => severity switch
    {
        PdfDiagnosticSeverity.Information => "information",
        PdfDiagnosticSeverity.Repair => "repair",
        PdfDiagnosticSeverity.Warning => "warning",
        PdfDiagnosticSeverity.ConformanceLoss => "conformanceLoss",
        _ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is not one of PdfDiagnosticSeverity's."),
    };
}
