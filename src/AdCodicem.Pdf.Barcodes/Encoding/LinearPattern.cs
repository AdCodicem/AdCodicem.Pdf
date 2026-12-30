namespace AdCodicem.Pdf.Barcodes;

/// <summary>The bars and the spaces of a linear code, in turn from its first bar to its last, by their widths in modules.</summary>
internal sealed class LinearPattern : IEquatable<LinearPattern>
{
    private readonly byte[] _elements;

    /// <summary>Initializes a pattern.</summary>
    /// <param name="elements">The widths, those of the bars at the even places; the pattern keeps the array.</param>
    public LinearPattern(byte[] elements)
    {
        _elements = elements;

        foreach (var element in elements)
        {
            Width += element;
        }
    }

    /// <summary>Gets the widths, those of the bars at the even places.</summary>
    public ReadOnlySpan<byte> Elements => _elements;

    /// <summary>Gets how many modules wide it is.</summary>
    public int Width { get; }

    /// <inheritdoc/>
    public bool Equals(LinearPattern? other) => other is not null && Elements.SequenceEqual(other.Elements);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as LinearPattern);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(_elements);
        return hash.ToHashCode();
    }
}
