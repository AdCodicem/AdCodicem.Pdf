using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>Receives what the CSS engine finds, in the order of each text. What is found again, and how much is kept, is the receiver's to settle.</summary>
internal interface ICssReport
{
    /// <summary>Receives a finding.</summary>
    /// <param name="severity">Its severity.</param>
    /// <param name="code">Its code.</param>
    /// <param name="message">What was found and what was done about it: a constant, so that a stylesheet of a million faults allocates no message.</param>
    /// <param name="source">What the text was taken from.</param>
    /// <param name="line">The line in <paramref name="source"/>, from 1.</param>
    /// <param name="column">The column in <paramref name="source"/>, from 1, in UTF-16 code units.</param>
    void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column);
}
