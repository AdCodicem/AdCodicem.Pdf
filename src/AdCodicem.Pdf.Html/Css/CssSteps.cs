using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// What is left of the steps a document, or a section of it, may take to have its selectors matched and its elements styled
/// (<see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>). Each thing is counted by the time it takes, a step being about a tenth of a microsecond.
/// </summary>
/// <param name="most">How many steps there are; <see cref="int.MaxValue"/> bounds nothing.</param>
/// <param name="report">Receives that they were all taken.</param>
internal sealed class CssSteps(int most, ICssReport report)
{
    /// <summary>A step in the units counted: one is a character or an attribute read, which costs far less than an element.</summary>
    internal const int Step = 64;

    /// <summary>What trying a selector costs, or each simple one of a compound, or a language: a few comparisons.</summary>
    internal const int Trial = 8;

    private const string Reached =
        "Matching the selectors and styling the elements took more steps than PdfRenderLimits.MaxSelectorMatchingSteps allows; from this one on, selectors with a combinator or with others in them match nothing, and none does once as many more were taken.";

    private const string Approximated =
        "The selector asks for what is in the sections before or after the one it is matched in, each of which is read alone: it was answered as if that one were the whole of the body.";

    private readonly long _least = -(long)most * Step;
    private long _units = most == int.MaxValue ? long.MaxValue : (long)most * Step;
    private bool _isReported;

    /// <summary>Gets whether they were all taken, which is still to be reported.</summary>
    internal bool IsToReport => _units < 0 && !_isReported;

    /// <summary>Gets whether there are some left.</summary>
    internal bool HasSome => _units >= 0;

    /// <summary>Gets whether nothing matches any more: the steps were all taken, and as many again.</summary>
    internal bool IsSpent => _units < _least;

    /// <summary>Reports that a selector was answered by what is in a section of the document alone.</summary>
    /// <param name="source">Its stylesheet.</param>
    /// <param name="line">The line.</param>
    /// <param name="column">The column.</param>
    internal void ReportApproximated(CssSource source, int line, int column) =>
        report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssStreamedSelectorApproximated, Approximated, source, line, column);

    /// <summary>Counts what is asked of other elements, and gives whether there was as much left.</summary>
    /// <param name="units">What it costs.</param>
    /// <returns>Whether there was.</returns>
    internal bool TrySpend(long units)
    {
        if (_units < 0)
        {
            return false;
        }

        _units -= units;

        return _units >= 0;
    }

    /// <summary>Counts what an element alone is asked or has done for it, which goes on past the last step until as many more were taken.</summary>
    /// <param name="units">What it costs.</param>
    /// <returns>Whether it may go on.</returns>
    internal bool TrySpendOwn(long units)
    {
        _units -= units;

        return !IsSpent;
    }

    /// <summary>Reports that the steps were all taken, once.</summary>
    /// <param name="source">The stylesheet of the selector they were taken at, or the document.</param>
    /// <param name="line">The line.</param>
    /// <param name="column">The column.</param>
    internal void Report(CssSource source, int line, int column)
    {
        _isReported = true;
        report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitSelectorCost, Reached, source, line, column);
    }
}
