namespace AdCodicem.Pdf.Html.Style;

/// <summary>The computed values of the properties of a group, compared by what they are. Two that are equal are one in the styles of a document (<see cref="StyleInterner"/>).</summary>
internal sealed class StyleGroup : IEquatable<StyleGroup>
{
    private readonly StyleValue[] _values;
    private readonly int _hash;

    /// <summary>Makes a group.</summary>
    /// <param name="values">The values, in the order of its properties, which are the group's from then on.</param>
    internal StyleGroup(StyleValue[] values)
    {
        _values = values;
        var hash = default(HashCode);

        foreach (var value in values)
        {
            value.AddTo(ref hash);
        }

        _hash = hash.ToHashCode();
    }

    /// <summary>Gets a value.</summary>
    /// <param name="slot">The place of its property in the group.</param>
    /// <returns>The value.</returns>
    internal StyleValue this[int slot] => _values[slot];

    /// <summary>Gives a group with other values.</summary>
    /// <param name="values">The values, each of a longhand of the group.</param>
    /// <returns>The group.</returns>
    internal StyleGroup With(ReadOnlySpan<(PropertyId Property, StyleValue Value)> values)
    {
        var all = (StyleValue[])_values.Clone();

        foreach (var (property, value) in values)
        {
            all[PropertyTable.GetLonghand(property).Slot] = value;
        }

        return new StyleGroup(all);
    }

    /// <summary>Gives a value that is a keyword.</summary>
    /// <param name="slot">The place of its property in the group.</param>
    /// <returns>The keyword.</returns>
    internal Keyword KeywordAt(int slot) => ((KeywordValue)_values[slot]).Keyword;

    /// <summary>Gives a value that is a length.</summary>
    /// <param name="slot">The place of its property in the group.</param>
    /// <returns>The length, in CSS pixels.</returns>
    internal double PixelsAt(int slot) => ((LengthValue)_values[slot]).Pixels;

    /// <summary>Gives a value that is a number.</summary>
    /// <param name="slot">The place of its property in the group.</param>
    /// <returns>The number.</returns>
    internal double NumberAt(int slot) => ((NumberValue)_values[slot]).Number;

    /// <summary>Gives a value that is a number without a fraction.</summary>
    /// <param name="slot">The place of its property in the group.</param>
    /// <returns>The number.</returns>
    internal int IntegerAt(int slot) => (int)((NumberValue)_values[slot]).Number;

    /// <inheritdoc/>
    public bool Equals(StyleGroup? other) => ReferenceEquals(this, other) || (other is not null && _hash == other._hash && StyleValue.AreEqual(_values, other._values));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as StyleGroup);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;
}
