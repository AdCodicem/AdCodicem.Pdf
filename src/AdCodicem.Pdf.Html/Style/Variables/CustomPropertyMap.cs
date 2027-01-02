namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The custom properties of an element: its own over its parent's, which it shares rather than copies. Immutable. One is found in a time that
/// grows as the logarithm of how many there are, whatever the depth of the document: a level has more than twice as many as the one over it.
/// </summary>
/// <remarks>
/// Those registered not to be inherited are apart (CSS Properties and Values 1, section 2.2): an element has its own, and the initial value of every other, which
/// is asked of what they are registered with rather than given to each element.
/// </remarks>
internal sealed class CustomPropertyMap : ICustomProperties
{
    /// <summary>No custom property.</summary>
    internal static readonly CustomPropertyMap Empty = new([], []);

    private static readonly Dictionary<CustomPropertyName, CustomPropertyValue?> None = [];

    private readonly CustomPropertyMap? _parent;
    private readonly Dictionary<CustomPropertyName, CustomPropertyValue?> _own;

    /// <summary>The initial value of each property that is not inherited, the same for every element.</summary>
    private readonly Dictionary<CustomPropertyName, CustomPropertyValue?> _initial;

    /// <summary>The values the element has of those, where they are others.</summary>
    private readonly Dictionary<CustomPropertyName, CustomPropertyValue?> _notInherited;

    /// <summary>Makes the map every element starts from.</summary>
    /// <param name="inherited">The initial values of the registered properties that are inherited.</param>
    /// <param name="notInherited">Those of the others.</param>
    internal CustomPropertyMap(Dictionary<CustomPropertyName, CustomPropertyValue?> inherited, Dictionary<CustomPropertyName, CustomPropertyValue?> notInherited)
        : this(null, inherited, notInherited)
    {
    }

    private CustomPropertyMap(CustomPropertyMap? parent, Dictionary<CustomPropertyName, CustomPropertyValue?> own, Dictionary<CustomPropertyName, CustomPropertyValue?> initial)
    {
        (_parent, _own, _initial, _notInherited) = (parent, own, initial, None);
        Inherited = this;
        Levels = parent is null ? 1 : parent.Levels + 1;
    }

    private CustomPropertyMap(CustomPropertyMap inherited, Dictionary<CustomPropertyName, CustomPropertyValue?> notInherited)
    {
        (_parent, _own, _initial, _notInherited) = (inherited._parent, inherited._own, inherited._initial, notInherited);
        Inherited = inherited;
        Levels = inherited.Levels;
    }

    /// <summary>Gets the custom properties of a child that declares none: the same where the element has none that is not inherited.</summary>
    internal CustomPropertyMap Inherited { get; }

    /// <summary>Gets how many maps a property is looked for in, where none has it.</summary>
    internal int Levels { get; }

    /// <summary>Gets how many inherited properties it holds itself, and does not share.</summary>
    internal int Count => _own.Count;

    /// <inheritdoc/>
    public CustomPropertyValue? Find(CustomPropertyName name)
    {
        if (_initial.TryGetValue(name, out var initial))
        {
            return _notInherited.TryGetValue(name, out var declared) ? declared : initial;
        }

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

    /// <summary>Gives the map of an element that declares properties that are not inherited, over this one, which is what its children have.</summary>
    /// <param name="values">Them, each with its value or with none, which are the map's from then on.</param>
    /// <returns>The map.</returns>
    internal CustomPropertyMap WithNotInherited(Dictionary<CustomPropertyName, CustomPropertyValue?> values) => values.Count == 0 ? Inherited : new CustomPropertyMap(Inherited, values);

    /// <summary>Gives the map of a child that has inherited properties of its own.</summary>
    /// <param name="own">Them, each with its value or with none, which are the map's from then on.</param>
    /// <returns>The map.</returns>
    internal CustomPropertyMap With(Dictionary<CustomPropertyName, CustomPropertyValue?> own)
    {
        if (own.Count == 0)
        {
            return Inherited;
        }

        CustomPropertyMap? parent = Inherited;

        while (parent is not null && parent._own.Count <= 2 * own.Count)
        {
            foreach (var (name, value) in parent._own)
            {
                own.TryAdd(name, value);
            }

            parent = parent._parent;
        }

        return new CustomPropertyMap(parent, own, _initial);
    }
}
