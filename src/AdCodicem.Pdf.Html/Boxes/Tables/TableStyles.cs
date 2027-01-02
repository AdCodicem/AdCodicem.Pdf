using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>
/// Shares out the style of each part of a table between its boxes, which are then laid out and painted as any other block is: the one that has the margins is not the
/// one that has the border (CSS 2.2, section 17.4), rows have neither, and where the borders are collapsed a cell has half of those around it (section 17.6.2).
/// </summary>
/// <param name="styles">The styles of the document.</param>
internal sealed class TableStyles(IBoxStyles styles)
{
    private static readonly KeywordValue Auto = Keywords.ValueOf(Keyword.Auto);
    private static readonly KeywordValue None = Keywords.ValueOf(Keyword.None);
    private static readonly ColorValue Unseen = new(0, 0, 0, 0);

    private readonly Dictionary<(ComputedStyle Style, Part Part, BoxEdges Border), ComputedStyle> _made = [];

    private enum Part
    {
        Wrapper,
        Grid,
        CollapsedGrid,
        Rows,
        Cell,
        CollapsedCell,
        HiddenCell,
    }

    /// <summary>Gives the style of a box of no element.</summary>
    /// <param name="around">That of the box it is in.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle AnonymousIn(ComputedStyle around) => styles.AnonymousIn(around);

    /// <summary>Gives the style of the box that holds the table and its captions: where it is, and what its width is to be.</summary>
    /// <param name="table">That of the table.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle WrapperOf(ComputedStyle table) => Make(table, Part.Wrapper, default);

    /// <summary>Gives the style of the box that holds the rows, in that one: what is seen of the table.</summary>
    /// <param name="table">That of the table.</param>
    /// <param name="border">Its border, where it is collapsed with those of the cells; null where it is its own.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle GridOf(ComputedStyle table, BoxEdges? border) => Make(table, border is null ? Part.Grid : Part.CollapsedGrid, border ?? default);

    /// <summary>Gives the style of a row, or of a group of them: how pages break there, and how far it is from its place.</summary>
    /// <param name="rows">What is asked for.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle RowsOf(ComputedStyle rows) => Make(rows, Part.Rows, default);

    /// <summary>Gives the style of a cell, whose place the table gives.</summary>
    /// <param name="cell">What is asked for.</param>
    /// <param name="border">Its border, where it is collapsed with those around; null where it is its own.</param>
    /// <param name="isHidden">Whether neither its border nor its background is to be seen.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle CellOf(ComputedStyle cell, BoxEdges? border, bool isHidden) =>
        Make(cell, border is not null ? Part.CollapsedCell : isHidden ? Part.HiddenCell : Part.Cell, border ?? default);

    private ComputedStyle Make(ComputedStyle style, Part part, BoxEdges border)
    {
        if (!_made.TryGetValue((style, part, border), out var made))
        {
            made = Share(style, part, border);
            _made.Add((style, part, border), made);
        }

        return made;
    }

    private ComputedStyle Share(ComputedStyle style, Part part, BoxEdges border) => part switch
    {
        Part.Wrapper => WithPlaceOf(styles.AnonymousIn(style), style).With(
            (PropertyId.MarginTop, style.Box.MarginTop),
            (PropertyId.MarginRight, style.Box.MarginRight),
            (PropertyId.MarginBottom, style.Box.MarginBottom),
            (PropertyId.MarginLeft, style.Box.MarginLeft),
            (PropertyId.Float, Keywords.ValueOf(style.Box.Float)),
            (PropertyId.Clear, Keywords.ValueOf(style.Box.Clear)),
            (PropertyId.VerticalAlign, style.Box.VerticalAlign)),
        Part.Grid => WithoutPlace(style),
        Part.CollapsedGrid => WithBorder(WithoutPlace(style), border).With(
            (PropertyId.PaddingTop, LengthValue.Zero),
            (PropertyId.PaddingRight, LengthValue.Zero),
            (PropertyId.PaddingBottom, LengthValue.Zero),
            (PropertyId.PaddingLeft, LengthValue.Zero)),
        Part.Rows => WithPlaceOf(styles.AnonymousIn(style), style),
        Part.CollapsedCell => WithBorder(WithMoved(WithoutPlace(style), style), border),
        Part.HiddenCell => WithBorder(
                WithMoved(WithoutPlace(style), style),
                new BoxEdges(
                    LayoutUnit.Of(style.Border.BorderTopWidth), LayoutUnit.Of(style.Border.BorderRightWidth), LayoutUnit.Of(style.Border.BorderBottomWidth), LayoutUnit.Of(style.Border.BorderLeftWidth)))
            .With((PropertyId.BackgroundColor, Unseen), (PropertyId.BackgroundImage, None)),
        _ => WithMoved(WithoutPlace(style), style),
    };

    /// <summary>Gives a style the place of another, and where pages break around it.</summary>
    private static ComputedStyle WithPlaceOf(ComputedStyle style, ComputedStyle other) => WithMoved(style, other)
        .With(
            (PropertyId.BreakBefore, Keywords.ValueOf(other.Page.BreakBefore)),
            (PropertyId.BreakAfter, Keywords.ValueOf(other.Page.BreakAfter)),
            (PropertyId.BreakInside, Keywords.ValueOf(other.Page.BreakInside)),
            (PropertyId.Page, other.Page.Page));

    /// <summary>Gives a style how another is moved from where it is, and drawn over what is around it.</summary>
    private static ComputedStyle WithMoved(ComputedStyle style, ComputedStyle other) => style.With(
        (PropertyId.Position, other.Box.Position),
        (PropertyId.Top, other.Box.Top),
        (PropertyId.Right, other.Box.Right),
        (PropertyId.Bottom, other.Box.Bottom),
        (PropertyId.Left, other.Box.Left),
        (PropertyId.ZIndex, other.Box.ZIndex));

    /// <summary>Gives a style with none of what another box has: its margins, its sizes, and how it is placed.</summary>
    private ComputedStyle WithoutPlace(ComputedStyle style)
    {
        var initial = styles.AnonymousIn(style);

        return style.With(
            (PropertyId.Display, Keywords.ValueOf(Keyword.Block)),
            (PropertyId.Position, initial.Box.Position),
            (PropertyId.Float, None),
            (PropertyId.Clear, None),
            (PropertyId.Width, Auto),
            (PropertyId.Height, Auto),
            (PropertyId.MinWidth, Auto),
            (PropertyId.MinHeight, Auto),
            (PropertyId.MaxWidth, None),
            (PropertyId.MaxHeight, None),
            (PropertyId.AspectRatio, Auto),
            (PropertyId.MarginTop, LengthValue.Zero),
            (PropertyId.MarginRight, LengthValue.Zero),
            (PropertyId.MarginBottom, LengthValue.Zero),
            (PropertyId.MarginLeft, LengthValue.Zero),
            (PropertyId.ZIndex, Auto));
    }

    /// <summary>Gives a style a border that takes its room and is not seen.</summary>
    private static ComputedStyle WithBorder(ComputedStyle style, BoxEdges border) => style.With(
        (PropertyId.BorderTopWidth, LengthValue.Of(border.Top.Pixels)),
        (PropertyId.BorderRightWidth, LengthValue.Of(border.Right.Pixels)),
        (PropertyId.BorderBottomWidth, LengthValue.Of(border.Bottom.Pixels)),
        (PropertyId.BorderLeftWidth, LengthValue.Of(border.Left.Pixels)),
        (PropertyId.BorderTopColor, Unseen),
        (PropertyId.BorderRightColor, Unseen),
        (PropertyId.BorderBottomColor, Unseen),
        (PropertyId.BorderLeftColor, Unseen));
}
