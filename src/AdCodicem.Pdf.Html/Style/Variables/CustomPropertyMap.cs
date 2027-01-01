namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The custom properties of an element: its own over its parent's, which it shares rather than copies. Immutable. One is found in a time that
/// grows as the logarithm of how many there are, whatever the depth of the document: a level has more than twice as many as the one over it.
/// </summary>
internal sealed class CustomPropertyMap : ICustomProperties
{
    /// <summary>No custom property.</summary>
    internal static readonly CustomPropertyMap Empty = new(null, []);

    private readonly CustomPropertyMap? _parent;
    private readonly Dictionary<CustomPropertyName, CustomPropertyValue?> _own;

    private CustomPropertyMap(CustomPropertyMap? parent, Dictionary<CustomPropertyName, CustomPropertyValue?> own)
    {
        _parent = parent;
        _own = own;
        Levels = parent is null ? 1 : parent.Levels + 1;
    }

    /// <summary>Gets how many maps a property is looked for in, where none has it.</summary>
    internal int Levels { get; }

    /// <summary>Gets how many properties it holds itself, and does not share.</summary>
    internal int Count => _own.Count;

    /// <inheritdoc/>
    public CustomPropertyValue? Find(CustomPropertyName name)
    {
        for (var map = this; map is not null; map = map._parent)
        {
            if (map._own.TryGetValue(name, out var value))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Gives how many properties a map of an element would hold itself, before it is made.</summary>
    /// <param name="own">How many properties the element has of its own.</param>
    /// <returns>The most it would hold: a name that several levels have is counted for each.</returns>
    internal int CountWith(int own)
    {
        var count = (long)own;

        for (var parent = own == 0 ? null : this; parent is not null && parent._own.Count <= 2 * count; parent = parent._parent)
        {
            count += parent._own.Count;
        }

        return (int)Math.Min(count, int.MaxValue);
    }

    /// <summary>Gives the map of an element that has properties of its own.</summary>
    /// <param name="own">Them, each with its value or with none, which are the map's from then on.</param>
    /// <returns>The map.</returns>
    internal CustomPropertyMap With(Dictionary<CustomPropertyName, CustomPropertyValue?> own)
    {
        if (own.Count == 0)
        {
            return this;
        }

        var parent = this;

        while (parent is not null && parent._own.Count <= 2 * own.Count)
        {
            foreach (var (name, value) in parent._own)
            {
                own.TryAdd(name, value);
            }

            parent = parent._parent;
        }

        return new CustomPropertyMap(parent, own);
    }
}
