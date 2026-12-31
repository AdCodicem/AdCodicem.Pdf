namespace AdCodicem.Pdf.Content;

/// <summary>What an operator of a content stream does (ISO 32000-1, Annex A), as far as an edit of the content has to tell operators apart.</summary>
internal enum PdfContentOperatorKind : byte
{
    /// <summary>None ISO 32000 has: a viewer passes over it.</summary>
    Unknown,

    /// <summary>Sets a parameter of the graphics state an edit does not follow: <c>cm</c>, <c>w</c>, a color.</summary>
    State,

    /// <summary><c>gs</c>, which may set a font among others.</summary>
    ExtendedState,

    /// <summary><c>q</c>.</summary>
    Save,

    /// <summary><c>Q</c>.</summary>
    Restore,

    /// <summary>Adds to the path being built: <c>m</c>, <c>l</c>, <c>c</c>, <c>v</c>, <c>y</c>, <c>h</c>, <c>re</c>.</summary>
    PathConstruction,

    /// <summary>Makes the path a clip once it is ended: <c>W</c>, <c>W*</c>.</summary>
    Clip,

    /// <summary>Paints the path, and ends it.</summary>
    PathPainting,

    /// <summary><c>n</c>, which ends the path and paints nothing.</summary>
    PathEnd,

    /// <summary><c>sh</c>.</summary>
    Shading,

    /// <summary><c>Do</c>.</summary>
    XObject,

    /// <summary>An inline image, <c>BI</c> to <c>EI</c>.</summary>
    InlineImage,

    /// <summary><c>BT</c>.</summary>
    TextBegin,

    /// <summary><c>ET</c>.</summary>
    TextEnd,

    /// <summary><c>Tf</c>.</summary>
    TextFont,

    /// <summary><c>Tc</c>.</summary>
    CharacterSpacing,

    /// <summary><c>Tw</c>.</summary>
    WordSpacing,

    /// <summary><c>Tz</c>.</summary>
    HorizontalScaling,

    /// <summary><c>Tr</c>.</summary>
    TextRendering,

    /// <summary>Moves to a place no text shown before it moves: <c>Td</c>, <c>TD</c>, <c>Tm</c>, <c>T*</c>.</summary>
    TextPosition,

    /// <summary><c>Tj</c>.</summary>
    TextShow,

    /// <summary><c>TJ</c>.</summary>
    TextShowAdjusted,

    /// <summary><c>'</c>: moves to the next line, and shows a string.</summary>
    TextNextLineShow,

    /// <summary><c>"</c>: sets both spacings, moves to the next line, and shows a string.</summary>
    TextSpacedNextLineShow,

    /// <summary><c>BMC</c>.</summary>
    MarkedContentBegin,

    /// <summary><c>BDC</c>.</summary>
    MarkedContentBeginWithProperties,

    /// <summary><c>EMC</c>.</summary>
    MarkedContentEnd,

    /// <summary><c>MP</c> and <c>DP</c>.</summary>
    MarkedPoint,

    /// <summary><c>BX</c> and <c>EX</c>.</summary>
    Compatibility,

    /// <summary><c>d0</c> and <c>d1</c>, which open the description of a Type 3 font's glyph.</summary>
    GlyphMetrics,
}
