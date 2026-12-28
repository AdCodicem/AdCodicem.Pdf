namespace AdCodicem.Pdf.Content;

/// <summary>What an operand of a content stream is.</summary>
internal enum PdfContentOperandKind : byte
{
    /// <summary>Null, or a number too large for a double.</summary>
    Null,

    /// <summary>A boolean, <see cref="PdfContentOperand.Number"/> being 1 for true.</summary>
    Boolean,

    /// <summary>An integer.</summary>
    Integer,

    /// <summary>A real.</summary>
    Real,

    /// <summary>A name.</summary>
    Name,

    /// <summary>A string, literal or hexadecimal.</summary>
    String,

    /// <summary>An array.</summary>
    Array,

    /// <summary>A dictionary.</summary>
    Dictionary,
}
