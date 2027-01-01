namespace AdCodicem.Pdf.Html.Style;

/// <summary>A text that may be long and is compared for each element: it is hashed once, and compared but once with each that is equal.</summary>
/// <param name="text">The text.</param>
internal sealed class KeptText(string text) : IEquatable<KeptText>
{
    private readonly int _hash = text.GetHashCode(StringComparison.Ordinal);

    private EqualityMark Mark => field ??= new EqualityMark();

    /// <inheritdoc/>
    public bool Equals(KeptText? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || _hash != other._hash)
        {
            return false;
        }

        if (EqualityMark.AreUnited(Mark, other.Mark))
        {
            return true;
        }

        if (!string.Equals(text, other.ToString(), StringComparison.Ordinal))
        {
            return false;
        }

        Mark.Unite(other.Mark);

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as KeptText);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <inheritdoc/>
    public override string ToString() => text;
}
