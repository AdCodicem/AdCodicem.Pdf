using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Says what a document asks of the layout that the engine does not have yet, and that is laid out as blocks one under the other: each once, where it first is.</summary>
/// <param name="findings">Where it is said.</param>
/// <param name="locate">Gives where an element is.</param>
internal sealed class PlainBlocks(RenderFindings findings, Func<IElement, HtmlLocation> locate)
{
    private readonly HashSet<string> _told = [];

    /// <summary>Looks at what the style of an element, or of a part of it, asks for.</summary>
    /// <param name="style">The style.</param>
    /// <param name="element">The element.</param>
    internal void Tell(ComputedStyle style, IElement element)
    {
        var box = style.Box;

        if (box.Float != Keyword.None)
        {
            Tell("float", "An element that floats is", element);
        }

        if (IsPlaced(box))
        {
            Tell("position", "An element with a place of its own (position) is", element);
        }

        switch (box.Display)
        {
            case Keyword.Table or Keyword.InlineTable:
                Tell("table", "The rows and the cells of a table are", element);
                break;
            case Keyword.Flex or Keyword.InlineFlex:
                Tell("flex", "What is in a flexible box is", element);
                break;
            case Keyword.Grid or Keyword.InlineGrid:
                Tell("grid", "What is in a grid is", element);
                break;
        }

        if (style.Page.ColumnCount is not KeywordValue || style.Page.ColumnWidth is not KeywordValue)
        {
            Tell("columns", "What is to be in columns is", element);
        }
    }

    /// <summary>Gives whether an element is anywhere but where the flow has it. One that is relative to its place, and says nothing more, is there.</summary>
    private static bool IsPlaced(BoxGroup box) => box.Position switch
    {
        KeywordValue { Keyword: Keyword.Static or Keyword.Sticky } => false,
        KeywordValue { Keyword: Keyword.Relative } => box.Top is not KeywordValue || box.Right is not KeywordValue || box.Bottom is not KeywordValue || box.Left is not KeywordValue,
        FunctionValue => false,
        _ => true,
    };

    private void Tell(string kind, string what, IElement element)
    {
        if (_told.Add(kind))
        {
            findings.Record(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LayoutModeUnsupported, $"{what} laid out as blocks, one under the other: this version has no other layout for it.", locate(element));
        }
    }
}
