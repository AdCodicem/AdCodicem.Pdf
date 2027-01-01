using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Keeps what the CSS engine reports.</summary>
internal sealed class CssFindings : ICssReport
{
    internal List<(PdfDiagnosticSeverity Severity, PdfDiagnosticCode Code, string Message, string Source, int Line, int Column)> All { get; } = [];

    /// <summary>Gets the thread that reported each.</summary>
    internal List<int> Threads { get; } = [];

    public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column)
    {
        All.Add((severity, code, message, source.Name, line, column));
        Threads.Add(Environment.CurrentManagedThreadId);
    }
}
