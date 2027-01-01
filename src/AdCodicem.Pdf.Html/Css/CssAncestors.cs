namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The marks of a set of names, types, ids and classes, in 128 bits — a Bloom filter: an element's ancestors leave theirs, and a selector
/// whose names left of a descendant or a child combinator have a mark they have not matches nothing there, which needs no walk to know.
/// </summary>
/// <param name="Low">The first 64 bits.</param>
/// <param name="High">The last 64 bits.</param>
internal readonly record struct CssAncestors(ulong Low, ulong High)
{
    /// <summary>Adds the marks of a name.</summary>
    /// <param name="kind">Whether it is a type, an id or a class.</param>
    /// <param name="name">The name.</param>
    /// <returns>The marks with the name's.</returns>
    internal CssAncestors With(CssSimpleKind kind, int name)
    {
        // Two bits of a product by 2^32 over the golden ratio, which spreads numbers that follow each other.
        var hash = ((uint)name * 4u + (uint)kind) * 2654435769u;

        return new CssAncestors(Low | (1UL << (int)(hash >> 26)), High | (1UL << (int)((hash >> 20) & 63)));
    }

    /// <summary>Gives the marks two sets have together.</summary>
    /// <param name="left">A set.</param>
    /// <param name="right">Another.</param>
    /// <returns>The marks of either.</returns>
    public static CssAncestors operator |(CssAncestors left, CssAncestors right) => new(left.Low | right.Low, left.High | right.High);

    /// <summary>Gives whether the set may have every name of another.</summary>
    /// <param name="other">The other.</param>
    /// <returns>Whether it may: where it does not, it has not.</returns>
    internal bool MayHave(CssAncestors other) => (other.Low & ~Low) == 0 && (other.High & ~High) == 0;
}
