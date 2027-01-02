namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Finds where the letters of something laid out stand.</summary>
internal static class Baselines
{
    /// <summary>Gives where the letters of the last line of a box stand, from its top; null where it has no line.</summary>
    /// <param name="fragment">The box.</param>
    /// <returns>The place.</returns>
    internal static LayoutUnit? LastOf(Fragment fragment)
    {
        var top = LayoutUnit.Zero;

        while (fragment.FirstLine is not null)
        {
            if (fragment is LineFragment { FirstLine: { } line })
            {
                return top + line.Baseline;
            }

            if (fragment is BoxFragment { LastBaseline: { } baseline })
            {
                return top + baseline;
            }

            var index = fragment.Children.Count - 1;

            while (index >= 0 && fragment.Children[index].Fragment.FirstLine is null)
            {
                index--;
            }

            if (index < 0)
            {
                break;
            }

            (top, fragment) = (top + fragment.Children[index].Top, fragment.Children[index].Fragment);
        }

        return null;
    }
}
