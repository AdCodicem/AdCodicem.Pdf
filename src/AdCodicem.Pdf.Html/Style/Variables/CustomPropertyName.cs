namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The name of a custom property, its dashes included, compared by case. Its hash is found once, and so is what it is equal to: a stylesheet may give it any
/// length, and each element looks it up, or has it copied with those of its parent.
/// </summary>
/// <param name="text">The name.</param>
internal sealed class CustomPropertyName(string text) : IEquatable<CustomPropertyName>
{
    private readonly KeptText _text = new(text);

    /// <summary>Gives the name a text is.</summary>
    /// <param name="text">The text.</param>
    public static implicit operator CustomPropertyName(string text) => new(text);

    /// <inheritdoc/>
    public bool Equals(CustomPropertyName? other) => ReferenceEquals(this, other) || (other is not null && _text.Equals(other._text));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as CustomPropertyName);

    /// <inheritdoc/>
    public override int GetHashCode() => _text.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() => _text.ToString();
}
