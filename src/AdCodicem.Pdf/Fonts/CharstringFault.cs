namespace AdCodicem.Pdf.Fonts;

/// <summary>Why a charstring was not run to its end.</summary>
internal enum CharstringFault
{
    /// <summary>It was.</summary>
    None,

    /// <summary>An operator has fewer operands than it takes, or more than 48 stand before one, or a number leaves what a font's can be.</summary>
    Operands,

    /// <summary>It ends within an operator or a number.</summary>
    Truncated,

    /// <summary>It calls a subroutine the font lacks, or nests more than 10 calls.</summary>
    Subroutine,

    /// <summary>It is composed of a glyph the font lacks, or of one itself composed.</summary>
    Component,

    /// <summary>It executes more operators than <see cref="Documents.PdfReaderLimits.MaxCharstringOperations"/>.</summary>
    Limit,

    /// <summary>The glyphs run for one subset are longer together than <see cref="CffSubroutineUse"/> lets them be: it says nothing of the glyph.</summary>
    Unfinished,
}
