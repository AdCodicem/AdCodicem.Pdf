namespace AdCodicem.Pdf.Html.Css;

/// <summary>The cascade layers of an origin, in the order they are first named, whatever names them (Cascade 5, section 6.4.3).</summary>
internal sealed class CssLayers
{
    private readonly Dictionary<(CssLayer Parent, string Name), CssLayer> _named = [];

    /// <summary>Gets what is in no layer.</summary>
    internal CssLayer None { get; } = new(null);

    /// <summary>Gives a layer, which is then named if it was not.</summary>
    /// <param name="parent">The layer around it.</param>
    /// <param name="name">Its name, one between two periods, its case kept.</param>
    /// <returns>The layer: the same for the same name in the same layer.</returns>
    internal CssLayer Named(CssLayer parent, string name)
    {
        if (!_named.TryGetValue((parent, name), out var layer))
        {
            layer = Anonymous(parent);
            _named.Add((parent, name), layer);
        }

        return layer;
    }

    /// <summary>Gives a layer that has no name, which no other rule can add to.</summary>
    /// <param name="parent">The layer around it.</param>
    /// <returns>A new layer.</returns>
    internal static CssLayer Anonymous(CssLayer parent) => parent.AddLayer();

    /// <summary>
    /// Ranks the layers named so far: each after those nested in it, since what a layer has in none of them wins over them. To call again once others are named.
    /// </summary>
    internal void Rank()
    {
        var rank = 0;
        var layer = Deepest(None);

        while (true)
        {
            layer.Rank = rank++;

            if (layer.Parent is not { } parent)
            {
                return;
            }

            layer = layer.Next is { } next ? Deepest(next) : parent;
        }
    }

    private static CssLayer Deepest(CssLayer layer)
    {
        while (layer.First is { } first)
        {
            layer = first;
        }

        return layer;
    }
}
