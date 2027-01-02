using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Lays out a document page after page. Each is made when it is asked for, and keeps nothing of those before but where they stopped.</summary>
/// <remarks>
/// A page is never without end: it has more of the document than the one before, or, where a margin, a border or a padding takes all of it, less of these to
/// put on the next. How many there are is what the document asks for, which <see cref="PdfRenderLimits.MaxPages"/> holds.
/// </remarks>
/// <param name="blocks">What lays out blocks.</param>
/// <param name="sheets">What gives the sheets.</param>
/// <param name="report">What is told where pages end against what is asked.</param>
/// <param name="guard">The limits.</param>
/// <param name="locate">Gives where an element is.</param>
internal sealed class Paginator(BlockLayout blocks, IPageSheets sheets, BreakReport report, LimitGuard guard, Func<IElement, HtmlLocation> locate)
{
    /// <summary>Lays out a document.</summary>
    /// <param name="root">Its box.</param>
    /// <returns>Its pages.</returns>
    internal IEnumerable<LaidOutPage> Paginate(Box root)
    {
        var isRightToLeft = IsRightToLeft(root);

        // A side asked for before all there is changes the side of the first page, and puts none before it (CSS Paged Media 3, section 3.3).
        var side = BoxOpening.Of(root, isRightToLeft).Break switch
        {
            BreakValue.Left => PageSide.Left,
            BreakValue.Right => PageSide.Right,
            _ => isRightToLeft ? PageSide.Left : PageSide.Right,
        };
        var turn = BreakValue.Auto;
        var isForced = true;
        BreakToken? from = null;
        var rests = new AbsoluteRests();
        PageTraits? last = null;

        for (var number = 1; ; number++)
        {
            if (number > guard.Limits.MaxPages)
            {
                guard.Report(
                    PdfDiagnosticCode.LimitPages,
                    nameof(PdfRenderLimits.MaxPages),
                    guard.Limits.MaxPages,
                    "The document has more pages than it may: what comes after is left out.",
                    locate(last is null ? ElementAt(root, from) : root.Source.Element));

                yield break;
            }

            var isBlank = (turn, side) is (BreakValue.Left, PageSide.Right) or (BreakValue.Right, PageSide.Left);
            // Past the end of the document, pages only have what its last ones leave of what is out of the flow.
            var traits = last is null ? TraitsOf(root, from, number, side, isBlank) : After(last, side);
            var sheet = sheets.Of(traits);
            turn = BreakValue.Auto;
            side = side == PageSide.Left ? PageSide.Right : PageSide.Left;

            if (isBlank)
            {
                yield return new LaidOutPage(traits, sheet, Root: null);

                continue;
            }

            var page = new PageRun(number, isForced, isRightToLeft, LayoutUnit.Longer(LayoutUnit.Of(sheet.Content.Height), LayoutUnit.Pixel));
            (var content, from) = LayOut(root, LayoutUnit.Of(sheet.Content.Width), page, from, rests, isOver: last is not null);
            turn = page.Turn;
            isForced = turn >= BreakValue.Page;
            last = page.IsOver ? null : traits;

            yield return new LaidOutPage(traits, sheet, content);

            if (last is not null && rests.Count == 0)
            {
                yield break;
            }
        }
    }

    // Apart, so that nothing of the page is kept by the iterator.
    private (PlacedFragment? Root, BreakToken? Next) LayOut(Box root, LayoutUnit width, PageRun page, BreakToken? from, AbsoluteRests rests, bool isOver)
    {
        var (content, next) = isOver ? default : blocks.LayOutPage(root, width, page, from);
        content = blocks.AddRests(rests.TakeOf(page.Height), root, content, page);
        rests.EndPage(content, page);

        if (page is { IsOver: true, End: { } end })
        {
            report.Tell(end, page.Number);
        }

        return (content, next);
    }

    /// <summary>Gives whether the document is read from right to left: what <c>body</c> says goes before what the root does (CSS Writing Modes 3, section 8).</summary>
    private static bool IsRightToLeft(Box root) =>
        (root is BlockBox { Content: BlockChildren children } && children.FirstOrDefault() is { Source.Element.LocalName: "body" } body ? body : root).Style.IsRightToLeft;

    private static IElement ElementAt(Box root, BreakToken? from)
    {
        while (from is { Place: InChild { Child: var child } })
        {
            from = child;
        }

        return from switch
        {
            null => root.Source.Element,
            { Place: NextChild { Index: var index }, Children: { } children } when children.TryRead(index, out var next) => next.Source.Element,
            _ => from.Box.Source.Element,
        };
    }

    /// <summary>Gives what the page after another is, where nothing starts on it.</summary>
    private static PageTraits After(PageTraits page, PageSide side) =>
        page with { Number = page.Number + 1, Side = side, Groups = [.. page.Groups.Select(static group => group with { Place = group.Place + 1 })] };

    /// <summary>Gives what a page is, from what comes first on it (CSS Paged Media 3, section 8.1; CSS GCPM 3, section 3.2).</summary>
    private static PageTraits TraitsOf(Box root, BreakToken? from, int number, PageSide side, bool isBlank)
    {
        var name = string.Empty;
        List<PageGroupPlace> groups = [];
        var first = from is null ? root : null;

        // The blocks that pages before have a part of.
        while (from is not null)
        {
            Enter(from.Box, from.FirstPage);

            switch (from.Place)
            {
                case InChild inside:
                    from = inside.Child;
                    continue;
                case NextChild next when from.Children!.TryRead(next.Index, out var child):
                    first = child;
                    break;
                case RestOf { Whole.Fragment: BoxFragment { Box: var cut }, FirstPage: var start }:
                    Enter(cut, start);
                    break;
                default:
                    break;
            }

            break;
        }

        // Those that start here. A blank page is before them: it has their name, and is no page of theirs.
        for (; first is not null; first = BoxOpening.FirstIn(first))
        {
            if (isBlank)
            {
                name = BoxOpening.NameOf(first) ?? name;
            }
            else
            {
                Enter(first, number);
            }
        }

        return new PageTraits(name, number, side, isBlank, groups);

        void Enter(Box box, int firstPage)
        {
            name = BoxOpening.NameOf(box) ?? name;

            if (BoxOpening.StartsGroup(box, out var group))
            {
                groups.Add(new PageGroupPlace(group, number - firstPage + 1));
            }
        }
    }
}
