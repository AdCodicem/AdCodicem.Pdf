using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Says of which font a report is, where what reads the font does not know its name.</summary>
internal static class FontReportExtensions
{
    /// <summary>Records <paramref name="report"/> in <paramref name="target"/>, after the font's <paramref name="name"/>.</summary>
    public static void ReportOf(this PdfDiagnostic report, string name, PdfDiagnostics target)
    {
        if (report.Code.IsLimit)
        {
            target.ReachLimit(report.Code, $"{name}: {report.Message}", -1);
        }
        else
        {
            target.Record(report.Severity, report.Code, $"{name}: {report.Message}");
        }
    }
}
