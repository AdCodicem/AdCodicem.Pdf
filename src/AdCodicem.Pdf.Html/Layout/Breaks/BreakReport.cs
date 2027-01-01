using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Rendering;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Says where pages end against what the document asks.</summary>
/// <param name="findings">Where it is said.</param>
/// <param name="locate">Gives where an element is.</param>
internal sealed class BreakReport(RenderFindings findings, Func<IElement, HtmlLocation> locate)
{
    /// <summary>Says what ending a page goes against, if it does.</summary>
    /// <param name="end">Where the page ends.</param>
    /// <param name="number">The number of the page.</param>
    internal void Tell(in BreakPoint end, int number)
    {
        switch (end.Rank)
        {
            case BreakRank.Allowed:
                break;

            case BreakRank.FewLines:
                Relax(end, "fewer lines than orphans or widows asks for are left on one side of it");
                break;

            case BreakRank.Avoided or BreakRank.AvoidedWithFewLines:
            case BreakRank.Edge when end.Frame.Avoided > 0:
                Relax(end, "break-before, break-after or break-inside asks that none does");
                break;

            case BreakRank.Edge:
                break;

            // Said once, where it starts, and not on each of the pages it takes.
            case BreakRank.Cut or BreakRank.CutAtTop when end.Place is not RestOf { FirstPage: var first } || first == number:
                var source = end.Place is RestOf { Whole.Fragment: BoxFragment { Box: var box } } ? box.Source : end.Frame.Box.Source;
                findings.Record(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCode.LayoutMonolithicOverflow,
                    "This element, or a line of it, may not be cut, and is higher than the room a page has for it: it is cut, where each page ends.",
                    locate(source.Element));
                break;

            case BreakRank.Cut or BreakRank.CutAtTop:
                break;
        }
    }

    private void Relax(in BreakPoint end, string rule)
    {
        var block = end.Place is NextChild { Index: var index } && end.Frame.Children!.TryRead(index, out var next) ? next : end.Frame.Box;
        findings.Record(
            PdfDiagnosticSeverity.Information,
            PdfDiagnosticCode.LayoutBreakRuleRelaxed,
            $"A page ends here, where {rule}: no other place on it was left.",
            locate(block.Source.Element));
    }
}
