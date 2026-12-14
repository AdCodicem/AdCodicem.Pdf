namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How the numeric portion of a page label is written (ISO 32000-1, 12.4.2, table 159, <c>/S</c>).
/// </summary>
public enum PdfPageLabelStyle
{
    /// <summary>No numeric portion: the label is its prefix alone, empty without one. A range with no <c>/S</c>.</summary>
    None = 0,

    /// <summary>Decimal Arabic numerals: 1, 2, 3 (<c>/S /D</c>).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "ISO 32000-1 names the style decimal Arabic numerals, and M06's design Decimal: it is the style, not the type.")]
    Decimal,

    /// <summary>Uppercase Roman numerals: I, II, III (<c>/S /R</c>).</summary>
    UpperRoman,

    /// <summary>Lowercase Roman numerals: i, ii, iii (<c>/S /r</c>).</summary>
    LowerRoman,

    /// <summary>Uppercase letters: A to Z, then AA to ZZ, then AAA (<c>/S /A</c>).</summary>
    UpperLetters,

    /// <summary>Lowercase letters: a to z, then aa to zz, then aaa (<c>/S /a</c>).</summary>
    LowerLetters,
}
