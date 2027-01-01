using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>Drops what is found: for a text whose faults are an answer rather than a finding, as a condition of <c>@supports</c> is.</summary>
internal sealed class SilentCssReport : ICssReport
{
    private SilentCssReport()
    {
    }

    /// <summary>Gets the report.</summary>
    internal static SilentCssReport Instance { get; } = new();

    /// <inheritdoc/>
    public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column)
    {
    }
}
