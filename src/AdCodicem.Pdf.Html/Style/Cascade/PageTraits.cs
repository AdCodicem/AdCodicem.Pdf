using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What the selectors of <c>@page</c> ask of a page, as the pagination has it: what makes a group, and which page is on the right, are its to say.</summary>
/// <param name="Name">The name of the page, that of the <c>page</c> property; nothing where it has none.</param>
/// <param name="Number">Its place in the document, from 1.</param>
/// <param name="Side">Which side of a spread it is on.</param>
/// <param name="IsBlank">Whether a break left it empty.</param>
/// <param name="Groups">The groups it is in, of which there may be several, one in another (CSS GCPM 3, section 3.2).</param>
internal sealed record PageTraits(string Name, int Number, PageSide Side, bool IsBlank, IReadOnlyList<PageGroupPlace> Groups)
{
    /// <summary>Gets what its pseudo-classes are.</summary>
    private CssPageSides Sides =>
        (Side == PageSide.Left ? CssPageSides.Left : CssPageSides.Right) | (Number == 1 ? CssPageSides.First : CssPageSides.None) | (IsBlank ? CssPageSides.Blank : CssPageSides.None);

    /// <summary>Gives whether a selector is one of this page (CSS Paged Media 3, section 4.3).</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>Whether it is.</returns>
    internal bool Matches(CssPageSelector selector)
    {
        if ((selector.Sides & ~Sides) != CssPageSides.None || (selector.Name.Length > 0 && !IsNamed(selector.Name, Name)))
        {
            return false;
        }

        for (var index = 0; index < selector.Places.Count; index++)
        {
            var place = selector.Places[index];

            // Of a page of some name, the place is that in its group (CSS GCPM 3, section 3.2); of any page, it is that in the document.
            if (!Has(place.Nth, place.Group.Length > 0 ? place.Group : selector.Name))
            {
                return false;
            }
        }

        return true;
    }

    private bool Has(CssNth nth, string group)
    {
        if (group.Length == 0)
        {
            return nth.Includes(Number);
        }

        for (var index = 0; index < Groups.Count; index++)
        {
            var (name, place) = Groups[index];

            if (IsNamed(group, name) && nth.Includes(place))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives whether a name a selector has is a page's: <c>auto</c>, which says that a page has none, is no name of it.</summary>
    private static bool IsNamed(string asked, string name) => asked == name && !asked.Equals("auto", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A side of a spread.</summary>
internal enum PageSide
{
    /// <summary>The right, where the first page is unless a break says otherwise, in a document read from left to right.</summary>
    Right,

    /// <summary>The left.</summary>
    Left,
}

/// <summary>The place of a page in a group of pages.</summary>
/// <param name="Name">The name of the pages of the group.</param>
/// <param name="Place">The place, from 1.</param>
internal readonly record struct PageGroupPlace(string Name, int Place);
