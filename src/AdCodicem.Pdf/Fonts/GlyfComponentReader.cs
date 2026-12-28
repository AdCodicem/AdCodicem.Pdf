namespace AdCodicem.Pdf.Fonts;

/// <summary>Reads the glyphs a composite glyph of a <c>glyf</c> table is made of, one after the other.</summary>
/// <param name="glyph">The glyph's data; one that is no composite has none.</param>
internal ref struct GlyfComponentReader(ReadOnlySpan<byte> glyph)
{
    /// <summary>The length of what every glyph starts with: how many contours it has, and its box.</summary>
    public const int HeaderLength = 10;

    /// <summary>The flag of a component that another follows.</summary>
    public const int MoreComponents = 0x0020;

    /// <summary>The flag of a glyph whose instructions follow its components, their length before them.</summary>
    public const int Instructions = 0x0100;

    private const int WordArguments = 0x0001;
    private const int Scale = 0x0008;
    private const int TwoScales = 0x0040;
    private const int TwoByTwo = 0x0080;

    private readonly ReadOnlySpan<byte> _glyph = glyph;
    private int _at = HeaderLength;
    private bool _hasMore = glyph.Int16At(0) < 0;

    /// <summary>Gets whether the glyph's data ended before its components did.</summary>
    public bool IsTruncated { get; private set; }

    /// <summary>Gets whether a component read says that instructions follow the last.</summary>
    public bool HasInstructions { get; private set; }

    /// <summary>Gets where what follows the component last read starts.</summary>
    public readonly int Position => _at;

    /// <summary>Gets where the glyph's data ends once every component is read: its instructions, where it has some, are after them, their length first.</summary>
    public readonly int End => _at + (HasInstructions ? 2 + _glyph.UInt16At(_at) : 0);

    /// <summary>Reads the next component; false after the last.</summary>
    public bool Next(out GlyfComponent component)
    {
        component = default;

        if (!_hasMore)
        {
            return false;
        }

        var flags = _glyph.UInt16At(_at);
        var length = 4 + ((flags & WordArguments) != 0 ? 4 : 2) + ((flags & Scale) != 0 ? 2 : (flags & TwoScales) != 0 ? 4 : (flags & TwoByTwo) != 0 ? 8 : 0);

        if (!_glyph.Holds(_at, length))
        {
            _hasMore = false;
            IsTruncated = true;
            return false;
        }

        component = new GlyfComponent(_glyph.UInt16At(_at + 2), _at + 2);
        _at += length;
        HasInstructions |= (flags & Instructions) != 0;
        _hasMore = (flags & MoreComponents) != 0;
        return true;
    }
}
