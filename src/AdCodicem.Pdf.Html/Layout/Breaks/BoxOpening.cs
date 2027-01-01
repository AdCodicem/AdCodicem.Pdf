using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a block asks of the place above it, for itself and for the first blocks in it, whose place that is too (CSS Fragmentation 3, section 3.1.1; CSS Paged Media 3, section 8.1).</summary>
/// <param name="Break">What is asked.</param>
/// <param name="Page">The name of the page it starts on; null where that is the one of what is around.</param>
internal readonly record struct BoxOpening(BreakValue Break, string? Page)
{
    /// <summary>Reads what a block asks of the place above it.</summary>
    /// <param name="box">The block.</param>
    /// <param name="isRightToLeft">Whether the pages go from right to left.</param>
    /// <returns>What it asks.</returns>
    internal static BoxOpening Of(Box box, bool isRightToLeft)
    {
        // On a stack of its own: they are as many as the document is deep. Each block is gone through for the one place that is above it, and no other.
        var boxes = new Stack<Box>();

        for (var at = box; at is not null; at = FirstIn(at))
        {
            boxes.Push(at);
        }

        var opening = default(BoxOpening);

        while (boxes.TryPop(out var one))
        {
            opening = Applies(one)
                ? new BoxOpening(BreakValues.Combine(BreakValues.Of(one.Style.Page.BreakBefore, isRightToLeft), opening.Break), opening.Page ?? NameOf(one))
                : default;
        }

        return opening;
    }

    /// <summary>Gives the name of the page a box asks for; null where it asks for none.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The name.</returns>
    internal static string? NameOf(Box box) => Applies(box) && box.Style.Page.Page is IdentValue { Name: var name } ? name : null;

    /// <summary>Gives the first block in the flow of a block, where pages can end around it.</summary>
    /// <param name="box">The block.</param>
    /// <returns>The first; null where there is none.</returns>
    internal static Box? FirstIn(Box box)
    {
        if (!IsWhole(box) && box is BlockBox { Content: BlockChildren children })
        {
            foreach (var child in children)
            {
                if (Applies(child))
                {
                    return child;
                }
            }
        }

        return null;
    }

    /// <summary>Gives whether a box starts a group of pages: it asks for a page by its name, and for a break (CSS GCPM 3, section 3.2).</summary>
    /// <param name="box">The box.</param>
    /// <param name="name">The name of the group.</param>
    /// <returns>Whether it does.</returns>
    internal static bool StartsGroup(Box box, [NotNullWhen(true)] out string? name)
    {
        name = NameOf(box);

        return name is not null
            && (BreakValues.Of(box.Style.Page.BreakBefore, isRightToLeft: false) >= BreakValue.Page || BreakValues.Of(box.Style.Page.BreakAfter, isRightToLeft: false) >= BreakValue.Page);
    }

    /// <summary>
    /// Gives whether a box is never cut between two pages where it fits in one (CSS Fragmentation 3, section 4.1): an image, and a block of some height whose
    /// content is cut to it. One that is as high as what it holds is no such block, or a listing of many pages would be cut through its lines.
    /// </summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsWhole(Box box) => box is not BlockBox { IsHeightGiven: false } and not BlockBox { IsClipped: false } && (box is not BlockBox || box.Style.Box.OverflowY != Keyword.Visible);

    /// <summary>Gives whether what is said of breaks and of pages is said of a box: it is not of one that is out of the flow.</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it is.</returns>
    internal static bool Applies(Box box) => box.Style.Box.Position is not KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed };
}

/// <summary>What a block asks of the place under it, for itself and for the last blocks in it, and the name of the page it ends on.</summary>
/// <param name="Break">What is asked.</param>
/// <param name="Page">The name.</param>
internal readonly record struct BoxEnding(BreakValue Break, string Page);
