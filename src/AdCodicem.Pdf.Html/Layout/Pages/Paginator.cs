using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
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
/// <param name="fixedBoxes">What is at the same place of each page.</param>
internal sealed class Paginator(BlockLayout blocks, IPageSheets sheets, BreakReport report, LimitGuard guard, Func<IElement, HtmlLocation> locate, FixedBoxes fixedBoxes)
{
    private bool _isOverAgain;

    /// <summary>Lays out a document.</summary>
    /// <param name="root">Its box.</param>
    /// <returns>Its pages.</returns>
    internal IEnumerable<LaidOutPage> Paginate(Box root)
    {
        using var stack = new StackThread();
        var course = new Course(stack);

        while (TryLayOutNext(root, course, sections: null, out var page))
        {
            yield return page;
        }
    }

    /// <summary>Lays out a document given in sections, which are asked for as pages come to them, and no farther than the page under way takes.</summary>
    /// <param name="root">Its box.</param>
    /// <param name="sections">What is known of the sections.</param>
    /// <param name="readNext">Adds the next section, or says there is none.</param>
    /// <param name="write">Takes each page, which nothing here keeps once it has.</param>
    /// <remarks>
    /// A page whose layout came to the end of the sections there are is made again once there are more. Twice as many are added each time, so that a page of a
    /// thousand short ones is laid out ten times, and in all takes twice the time of one.
    /// </remarks>
    internal async ValueTask PaginateAsync(Box root, SectionBlocks sections, Func<ValueTask> readNext, Func<LaidOutPage, ValueTask> write)
    {
        using var stack = new StackThread();
        var course = new Course(stack);

        for (var more = 1; ;)
        {
            sections.ReadAgain();

            if (TryLayOutNext(root, course, sections, out var page))
            {
                more = 1;
                await write(page).ConfigureAwait(false);
            }
            else if (!sections.IsShort)
            {
                return;
            }
            else
            {
                for (var count = 0; count < more && !sections.IsComplete; count++)
                {
                    await readNext().ConfigureAwait(false);
                }

                more *= 2;
            }
        }
    }

    /// <summary>Lays out the next page.</summary>
    /// <returns>Whether there is one: none where the document has ended, where it may have no more, and where sections are missing, which leaves all as it was.</returns>
    private bool TryLayOutNext(Box root, Course course, SectionBlocks? sections, [NotNullWhen(true)] out LaidOutPage? page)
    {
        page = null;

        if (course.IsOver)
        {
            return false;
        }

        var (number, from) = (course.Number + 1, course.Next);

        if (number > guard.Limits.MaxPages)
        {
            course.IsOver = true;
            guard.Report(
                PdfDiagnosticCode.LimitPages,
                nameof(PdfRenderLimits.MaxPages),
                guard.Limits.MaxPages,
                string.Create(CultureInfo.InvariantCulture, $"The document has more than {guard.Limits.MaxPages} pages: what comes after is left out."),
                locate(course.Last is null ? SourceAt(root, from) : root.Source.Element));

            return false;
        }

        var isRightToLeft = course.IsRightToLeft ?? IsRightToLeft(root);
        var side = course.Side ?? FirstSideOf(root, isRightToLeft);
        var isBlank = (course.Turn, side) is (BreakValue.Left, PageSide.Right) or (BreakValue.Right, PageSide.Left);

        // Past the end of the document, pages only have what its last ones leave of what is out of the flow.
        var traits = course.Last is { } last ? After(last, side) : TraitsOf(root, from, number, side, isBlank);
        var sheet = sections?.IsShort == true ? null : sheets.Of(traits, course.Last is null ? BoxAt(root, from).Source.Element : root.Source.Element);

        if (sheet is null)
        {
            return false;
        }

        if (isBlank)
        {
            page = new LaidOutPage(traits, sheet, Root: null, FixedOn(from));
            course.Turn = BreakValue.Auto;
        }
        else
        {
            var run = new PageRun(number, course.IsForced, isRightToLeft, LayoutUnit.Longer(LayoutUnit.Of(sheet.Content.Height), LayoutUnit.Pixel));
            var (content, next) = course.Last is null ? blocks.LayOutPage(root, LayoutUnit.Of(sheet.Content.Width), run, from, course.Stack) : default;

            if (sections?.IsShort == true)
            {
                // Before anything is taken of what the pages above left: the page is made again.
                return false;
            }

            content = blocks.AddRests(course.Rests.TakeOf(run.Height), root, content, run);
            course.Rests.EndPage(content, run);
            ReportAgain();

            if (run is { IsOver: true, End: { } end })
            {
                report.Tell(end, number);
            }

            if (next is not null)
            {
                next.LetGo();
                sheets.LetGoBefore(SourceAt(root, next));
            }

            page = new LaidOutPage(traits, sheet, content, FixedOn(run.IsOver ? next : null, isOver: !run.IsOver));
            (course.Next, course.Turn, course.IsForced, course.Last) = (next, run.Turn, run.Turn >= BreakValue.Page, run.IsOver ? null : traits);
            course.IsOver = !run.IsOver && course.Rests.Count == 0;
        }

        (course.Number, course.Side, course.IsRightToLeft) = (number, side == PageSide.Left ? PageSide.Right : PageSide.Left, isRightToLeft);

        return true;

        IReadOnlyList<FixedPart> FixedOn(BreakToken? next, bool isOver = false)
        {
            var started = isOver || sections is null ? int.MaxValue : next?.StartedOf(sections) ?? 0;

            return fixedBoxes.On(sheet, isRightToLeft, started, blocks, box => TellIfLate(box, number));
        }
    }

    private void ReportAgain()
    {
        if (blocks.IsOverAgain && !_isOverAgain)
        {
            _isOverAgain = true;
            guard.Report(
                PdfDiagnosticCode.LimitNodes,
                nameof(PdfRenderLimits.MaxNodes),
                guard.Limits.MaxNodes,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The floats and the positioned elements that go on from a page to the next have more than {guard.Limits.MaxNodes} elements to lay out again there, each page counted: what is left of them is left out."),
                location: null);
        }
    }

    private void TellIfLate(FixedBox box, int number)
    {
        if (number > 1)
        {
            report.TellLate(box.Location, number);
        }
    }

    /// <summary>Gives the side of the first page. One asked for before all there is changes it, and puts no page before it (CSS Paged Media 3, section 3.3).</summary>
    private static PageSide FirstSideOf(Box root, bool isRightToLeft) => BoxOpening.Of(root, isRightToLeft).Break switch
    {
        BreakValue.Left => PageSide.Left,
        BreakValue.Right => PageSide.Right,
        _ => isRightToLeft ? PageSide.Left : PageSide.Right,
    };

    /// <summary>Gives whether the document is read from right to left: what <c>body</c> says goes before what the root does (CSS Writing Modes 3, section 8).</summary>
    private static bool IsRightToLeft(Box root) =>
        (root is BlockBox { Content: BlockChildren children } && children.FirstOrDefault() is { Source.Element.LocalName: "body" } body ? body : root).Style.IsRightToLeft;

    /// <summary>Gives the element of what comes first on a page, as deep as it starts there: that of a text, where a line does.</summary>
    private static IElement SourceAt(Box root, BreakToken? from)
    {
        var box = DeepestIn(BoxAt(root, from));

        if (box is BlockBox { Content: InlineContent content })
        {
            while (from is { Place: InChild { Child: var child } })
            {
                from = child;
            }

            var start = from is { Box: var around, Place: NextLine line } && around == box ? line.Place.Text : 0;

            // From the item the line starts in, where its lines are known: a text may have as many as a document, and each page asks.
            for (var index = content.Lines is { } lines ? lines.ItemAt(lines.Find(start)) : 0; index < content.Items.Count; index++)
            {
                switch (content.Items[index])
                {
                    case InlineText text when text.Start + text.Length > start:
                        return text.Source.Element;
                    case InlineAtomic atomic when atomic.Start >= start:
                        return atomic.Box.Source.Element;
                    case InlineText or InlineAtomic or InlineStart or InlineEnd:
                        break;
                }
            }
        }

        return box.Source.Element;
    }

    /// <summary>Gives what comes first in a box, as deep as it goes: in some rows, what does in their first cell.</summary>
    private static Box DeepestIn(Box box)
    {
        while ((BoxOpening.FirstIn(box) ?? FirstCellIn(box)) is { } inside)
        {
            box = inside;
        }

        return box;
    }

    private static BlockBox? FirstCellIn(Box box) => box is BlockBox { Content: TableBand { Grid: var grid, Start: var start } } && grid.Rows[start].Cells is [var cell, ..] ? cell.Box : null;

    /// <summary>Gives the box that a page starts with, or goes on with.</summary>
    private static Box BoxAt(Box root, BreakToken? from)
    {
        while (from is { Place: InChild { Child: var child } })
        {
            from = child;
        }

        return from switch
        {
            null => DeepestIn(root),
            { Place: NextChild { Index: var index }, Children: { } children } when children.TryRead(index, out var next) => next,
            _ => from.Box,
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

    /// <summary>Where the pages have come to. It holds nothing of them.</summary>
    private sealed class Course(StackThread stack)
    {
        /// <summary>Gets where each is laid out.</summary>
        internal StackThread Stack => stack;

        /// <summary>Gets or sets how many there are.</summary>
        internal int Number { get; set; }

        /// <summary>Gets or sets where the next goes on from; null where the document starts on it.</summary>
        internal BreakToken? Next { get; set; }

        /// <summary>Gets or sets the side of the next; null for the first, until it is known.</summary>
        internal PageSide? Side { get; set; }

        /// <summary>Gets or sets whether pages go from right to left; null until it is known.</summary>
        internal bool? IsRightToLeft { get; set; }

        /// <summary>Gets or sets what the break above the next asks for, until a blank page gives it.</summary>
        internal BreakValue Turn { get; set; }

        /// <summary>Gets or sets whether a break that was asked for is above the next.</summary>
        internal bool IsForced { get; set; } = true;

        /// <summary>Gets or sets what the last page was, once the document has ended; null until then.</summary>
        internal PageTraits? Last { get; set; }

        /// <summary>Gets what the pages above leave of what is out of the flow.</summary>
        internal AbsoluteRests Rests { get; } = new();

        /// <summary>Gets or sets whether no other comes.</summary>
        internal bool IsOver { get; set; }
    }
}
