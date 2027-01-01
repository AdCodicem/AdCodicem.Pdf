using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Records what the CSS engine finds in the report of a render, and has a limit it reaches reported as every other is.</summary>
/// <param name="findings">Where findings go.</param>
/// <param name="guard">The limits.</param>
internal sealed class CssFindingReport(RenderFindings findings, LimitGuard guard) : ICssReport
{
    /// <inheritdoc/>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column)
    {
        var location = new HtmlLocation(source.Name, line, column);

        if (code == PdfDiagnosticCode.LimitSelectorCost)
        {
            guard.Report(code, nameof(PdfRenderLimits.MaxSelectorMatchingSteps), guard.Limits.MaxSelectorMatchingSteps, message, location);
        }
        else if (code == PdfDiagnosticCode.LimitSelectorDepth)
        {
            guard.Report(code, nameof(PdfRenderLimits.MaxSelectorDepth), guard.Limits.MaxSelectorDepth, message, location);
        }
        else
        {
            findings.Record(severity, code, message, location);
        }
    }
}
