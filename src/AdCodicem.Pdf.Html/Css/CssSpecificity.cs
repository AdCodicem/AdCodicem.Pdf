namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// How specific a selector is (Selectors 4, section 15): its ids, then its classes, attributes and pseudo-classes, then its types and
/// pseudo-elements, in one number, so that the greater is the more specific.
/// </summary>
/// <param name="Value">The three counts, of 20 bits each, held to the greatest there is rather than counted into the next.</param>
internal readonly record struct CssSpecificity(long Value) : IComparable<CssSpecificity>
{
    private const int Bits = 20;
    private const long Greatest = (1L << Bits) - 1;

    /// <summary>An id, or a page's name.</summary>
    internal static readonly CssSpecificity Id = new(1L << (2 * Bits));

    /// <summary>A class, an attribute or a pseudo-class.</summary>
    internal static readonly CssSpecificity Class = new(1L << Bits);

    /// <summary>A type or a pseudo-element.</summary>
    internal static readonly CssSpecificity Type = new(1);

    /// <summary>Gets how many ids there are.</summary>
    internal int Ids => (int)(Value >> (2 * Bits));

    /// <summary>Gets how many classes, attributes and pseudo-classes there are.</summary>
    internal int Classes => (int)((Value >> Bits) & Greatest);

    /// <summary>Gets how many types and pseudo-elements there are.</summary>
    internal int Types => (int)(Value & Greatest);

    /// <inheritdoc/>
    public int CompareTo(CssSpecificity other) => Value.CompareTo(other.Value);

    /// <summary>Adds the counts of two parts of a selector.</summary>
    /// <param name="left">A part.</param>
    /// <param name="right">Another.</param>
    /// <returns>Their specificity together.</returns>
    public static CssSpecificity operator +(CssSpecificity left, CssSpecificity right) => new(
        (Held(left.Ids + right.Ids) << (2 * Bits)) | (Held(left.Classes + right.Classes) << Bits) | Held(left.Types + right.Types));

    private static long Held(int count) => Math.Min(count, Greatest);
}
