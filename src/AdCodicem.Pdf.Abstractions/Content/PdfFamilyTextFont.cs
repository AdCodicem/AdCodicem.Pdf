using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>A font chosen among those registered, by its family: a case of <see cref="PdfTextFont"/>.</summary>
public sealed record PdfFamilyTextFont : PdfTextFont
{
    private readonly PdfFontFamily[] _families;

    /// <summary>Names the families, which it copies.</summary>
    /// <param name="families">The families, the preferred one first, generic ones included.</param>
    /// <exception cref="ArgumentException">No family is given, or one is the default value.</exception>
    public PdfFamilyTextFont(params ReadOnlySpan<PdfFontFamily> families)
    {
        if (families.IsEmpty)
        {
            throw new ArgumentException("A text's font names one family at least.", nameof(families));
        }

        foreach (var family in families)
        {
            if (family.Value.Length == 0)
            {
                throw new ArgumentException("A family is the default value, which names none.", nameof(families));
            }
        }

        _families = families.ToArray();
    }

    /// <summary>Gets the families, the preferred one first.</summary>
    public IReadOnlyList<PdfFontFamily> Families => Array.AsReadOnly(_families);

    /// <summary>Determines whether two fonts name the same families in the same order.</summary>
    /// <param name="other">The other font.</param>
    /// <returns>Whether they do.</returns>
    public bool Equals(PdfFamilyTextFont? other) => other is not null && _families.AsSpan().SequenceEqual(other._families);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var family in _families)
        {
            hash.Add(family);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gives the families' names, separated by commas.</summary>
    /// <returns>The names.</returns>
    public override string ToString() => string.Join(", ", _families);
}
