namespace AdCodicem.Pdf.Html.Css;

/// <summary>A cascade layer of an origin, or what is in none (Cascade 5, section 6.4). <see cref="CssLayers"/> makes them.</summary>
internal sealed class CssLayer
{
    internal CssLayer(CssLayer? parent) => Parent = parent;

    /// <summary>Gets the layer it is nested in; null for what is in no layer.</summary>
    internal CssLayer? Parent { get; }

    /// <summary>
    /// Gets its rank among the origin's, from 0, once <see cref="CssLayers.Rank"/> ranked them: of two normal declarations the one of the higher rank wins, and
    /// of two important ones that of the lower. What is in no layer has the highest.
    /// </summary>
    internal int Rank { get; set; }

    /// <summary>Gets the layer nested in it that was named first; null where there is none.</summary>
    internal CssLayer? First { get; private set; }

    /// <summary>Gets the layer of the same parent that was named next; null for the last.</summary>
    internal CssLayer? Next { get; private set; }

    private CssLayer? Last { get; set; }

    /// <summary>Makes a layer nested in this one, after the others.</summary>
    /// <remarks>They are linked rather than in a list each: two characters of a stylesheet name one more.</remarks>
    internal CssLayer AddLayer()
    {
        var layer = new CssLayer(this);

        if (Last is null)
        {
            First = layer;
        }
        else
        {
            Last.Next = layer;
        }

        Last = layer;
        return layer;
    }
}
