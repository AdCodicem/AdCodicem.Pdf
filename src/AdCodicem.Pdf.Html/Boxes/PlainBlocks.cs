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

    /// <summary>Looks at what the style of an element asks for.</summary>
    /// <param name="style">The style.</param>
    /// <param name="element">The element.</param>
    internal void Tell(ComputedStyle style, IElement element)
    {
        TellPart(style, element);

        switch (style.Box.Display)
        {
            case Keyword.Table or Keyword.InlineTable or Keyword.TableCaption or Keyword.TableCell or Keyword.TableColumn or Keyword.TableColumnGroup or Keyword.TableFooterGroup
                or Keyword.TableHeaderGroup or Keyword.TableRow or Keyword.TableRowGroup:
                Tell("table", "The rows and the cells of a table are", element);
                break;
            case Keyword.Flex or Keyword.InlineFlex:
                Tell("flex", "What is in a flexible box is", element);
                break;
            case Keyword.Grid or Keyword.InlineGrid:
                Tell("grid", "What is in a grid is", element);
                break;
        }

        if (style.Box.Display != Keyword.Inline && (style.Page.ColumnCount is NumberValue { Number: > 1 } || (style.Page.ColumnCount is KeywordValue && style.Page.ColumnWidth is not KeywordValue)))
        {
            Tell("columns", "What is to be in columns is", element);
        }
    }

    /// <summary>Looks at what the style of a text that is generated asks for. It is one text, which any layout of what is in a box has as a block has it.</summary>
    /// <param name="style">The style.</param>
    /// <param name="element">The element it is before or after.</param>
    internal void TellPart(ComputedStyle style, IElement element)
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
    }

    /// <summary>Gives whether an element is anywhere but where the flow has it. One that is relative to its place, and is moved by nothing, is there.</summary>
    private static bool IsPlaced(BoxGroup box) => box.Position switch
    {
        KeywordValue { Keyword: Keyword.Static or Keyword.Sticky } => false,
        KeywordValue { Keyword: Keyword.Relative } => Moves(box.Top) || Moves(box.Right) || Moves(box.Bottom) || Moves(box.Left),
        FunctionValue => false,
        _ => true,
    };

    private static bool Moves(StyleValue offset) => offset is not KeywordValue and not LengthValue { Pixels: 0 } and not PercentageValue { Percent: 0 };

    private void Tell(string kind, string what, IElement element)
    {
        if (_told.Add(kind))
        {
            findings.Record(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LayoutModeUnsupported, $"{what} laid out as blocks, one under the other: this version has no other layout for it.", locate(element));
        }
    }
}
