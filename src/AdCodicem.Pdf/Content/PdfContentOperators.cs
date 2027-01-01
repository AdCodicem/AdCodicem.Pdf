namespace AdCodicem.Pdf.Content;

/// <summary>The operators of content streams, and what each does (ISO 32000-1, Annex A).</summary>
internal static class PdfContentOperators
{
    /// <summary>The most components of a color (ISO 32000-1, Annex C), which the name of a pattern may follow.</summary>
    private const int MostComponents = 32;

    /// <summary>Tells what <paramref name="name"/> does.</summary>
    public static PdfContentOperatorKind KindOf(ReadOnlySpan<byte> name)
    {
        var packed = name.Length switch
        {
            1 => name[0],
            2 => name[0] | (name[1] << 8),
            3 => name[0] | (name[1] << 8) | (name[2] << 16),
            _ => 0,
        };

        return packed switch
        {
            'q' => PdfContentOperatorKind.Save,
            'Q' => PdfContentOperatorKind.Restore,
            'm' or 'l' or 'c' or 'v' or 'y' or 'h' or ('r' | ('e' << 8)) => PdfContentOperatorKind.PathConstruction,
            'W' or ('W' | ('*' << 8)) => PdfContentOperatorKind.Clip,
            'S' or 's' or 'f' or 'F' or ('f' | ('*' << 8)) or 'B' or ('B' | ('*' << 8)) or 'b' or ('b' | ('*' << 8)) => PdfContentOperatorKind.PathPainting,
            'n' => PdfContentOperatorKind.PathEnd,
            ('B' | ('T' << 8)) => PdfContentOperatorKind.TextBegin,
            ('E' | ('T' << 8)) => PdfContentOperatorKind.TextEnd,
            ('T' | ('f' << 8)) => PdfContentOperatorKind.TextFont,
            ('T' | ('c' << 8)) => PdfContentOperatorKind.CharacterSpacing,
            ('T' | ('w' << 8)) => PdfContentOperatorKind.WordSpacing,
            ('T' | ('z' << 8)) => PdfContentOperatorKind.HorizontalScaling,
            ('T' | ('r' << 8)) => PdfContentOperatorKind.TextRendering,
            ('T' | ('d' << 8)) or ('T' | ('D' << 8)) or ('T' | ('m' << 8)) or ('T' | ('*' << 8)) => PdfContentOperatorKind.TextPosition,
            ('T' | ('j' << 8)) => PdfContentOperatorKind.TextShow,
            ('T' | ('J' << 8)) => PdfContentOperatorKind.TextShowAdjusted,
            '\'' => PdfContentOperatorKind.TextNextLineShow,
            '"' => PdfContentOperatorKind.TextSpacedNextLineShow,
            ('g' | ('s' << 8)) => PdfContentOperatorKind.ExtendedState,
            ('c' | ('m' << 8)) or 'w' or 'J' or 'j' or 'M' or 'd' or 'i' or ('r' | ('i' << 8)) or ('T' | ('L' << 8)) or ('T' | ('s' << 8))
                or 'g' or 'G' or 'k' or 'K' or ('r' | ('g' << 8)) or ('R' | ('G' << 8)) or ('c' | ('s' << 8)) or ('C' | ('S' << 8))
                or ('s' | ('c' << 8)) or ('S' | ('C' << 8)) or ('s' | ('c' << 8) | ('n' << 16)) or ('S' | ('C' << 8) | ('N' << 16)) => PdfContentOperatorKind.State,
            ('s' | ('h' << 8)) => PdfContentOperatorKind.Shading,
            ('D' | ('o' << 8)) => PdfContentOperatorKind.XObject,
            ('B' | ('I' << 8)) => PdfContentOperatorKind.InlineImage,
            ('B' | ('M' << 8) | ('C' << 16)) => PdfContentOperatorKind.MarkedContentBegin,
            ('B' | ('D' << 8) | ('C' << 16)) => PdfContentOperatorKind.MarkedContentBeginWithProperties,
            ('E' | ('M' << 8) | ('C' << 16)) => PdfContentOperatorKind.MarkedContentEnd,
            ('M' | ('P' << 8)) or ('D' | ('P' << 8)) => PdfContentOperatorKind.MarkedPoint,
            ('B' | ('X' << 8)) or ('E' | ('X' << 8)) => PdfContentOperatorKind.Compatibility,
            ('d' | ('0' << 8)) or ('d' | ('1' << 8)) => PdfContentOperatorKind.GlyphMetrics,
            _ => PdfContentOperatorKind.Unknown,
        };
    }

    /// <summary>Gives how many operands the operator <paramref name="name"/>, one that sets a state or builds a path, takes at most (ISO 32000-1, Annex A).</summary>
    public static int OperandsOf(ReadOnlySpan<byte> name) => name switch
    {
        [(byte)'w' or (byte)'J' or (byte)'j' or (byte)'M' or (byte)'i' or (byte)'g' or (byte)'G'] => 1,
        [(byte)'r', (byte)'i'] or [(byte)'g', (byte)'s'] or [(byte)'c', (byte)'s'] or [(byte)'C', (byte)'S'] => 1,
        [(byte)'T', (byte)'c' or (byte)'w' or (byte)'z' or (byte)'L' or (byte)'r' or (byte)'s'] => 1,
        [(byte)'m' or (byte)'l' or (byte)'d'] or [(byte)'T', (byte)'d' or (byte)'D' or (byte)'f'] or [(byte)'d', (byte)'0'] => 2,
        [(byte)'r', (byte)'g'] or [(byte)'R', (byte)'G'] => 3,
        [(byte)'v' or (byte)'y' or (byte)'k' or (byte)'K'] or [(byte)'r', (byte)'e'] => 4,
        [(byte)'c'] or [(byte)'c', (byte)'m'] or [(byte)'T', (byte)'m'] or [(byte)'d', (byte)'1'] => 6,
        [(byte)'s' or (byte)'S', (byte)'c' or (byte)'C', ..] => MostComponents + 1,
        _ => 0,
    };
}
