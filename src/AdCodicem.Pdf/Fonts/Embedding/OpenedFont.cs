using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>The program of a face opened for one document, and what holds open what it is read from.</summary>
/// <param name="program">The program.</param>
/// <param name="reports">Where the program reports what is wrong with it as it is used, without the font's name.</param>
/// <param name="source">What this disposes of with it.</param>
internal sealed class OpenedFont(PdfFontProgram program, PdfDiagnostics reports, IDisposable source) : IDisposable
{
    private readonly int _known = reports.Count;

    /// <summary>Gets the program.</summary>
    public PdfFontProgram Program { get; } = program;

    /// <summary>
    /// Gets what was reported since the font was opened, and the limits reached: a glyph past one is drawn empty. What else was wrong with it as it
    /// was opened was when its registry read it, which said so.
    /// </summary>
    public IEnumerable<PdfDiagnostic> Reports => reports.Where((report, i) => i >= _known || report.Code.IsLimit);

    /// <inheritdoc/>
    public void Dispose() => source.Dispose();
}
