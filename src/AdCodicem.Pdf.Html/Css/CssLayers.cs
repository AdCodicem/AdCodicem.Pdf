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

    /// <summary>Gives layers of the same names in the same order, which others can be added to without these having them.</summary>
    /// <param name="copies">Receives each of these layers, and what it is there.</param>
    /// <returns>The layers.</returns>
    internal CssLayers Copy(out Dictionary<CssLayer, CssLayer> copies)
    {
        var copy = new CssLayers();
        copies = new Dictionary<CssLayer, CssLayer> { [None] = copy.None };

        for (var layer = Following(None); layer is not null; layer = Following(layer))
        {
            copies.Add(layer, copies[layer.Parent!].AddLayer());
        }

        foreach (var ((parent, name), layer) in _named)
        {
            copy._named.Add((copies[parent], name), copies[layer]);
        }

        return copy;
    }

    /// <summary>Gives the layer after another, each being before those nested in it; null after the last. A stylesheet chooses how deep they are nested.</summary>
    private static CssLayer? Following(CssLayer layer)
    {
        if (layer.First is { } first)
        {
            return first;
        }

        var around = layer;

        while (around is { Next: null })
        {
            around = around.Parent;
        }

        return around?.Next;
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
