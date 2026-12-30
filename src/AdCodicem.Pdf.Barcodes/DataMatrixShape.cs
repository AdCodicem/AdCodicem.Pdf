namespace AdCodicem.Pdf.Barcodes;

/// <summary>The shape of a <see cref="DataMatrix"/>, within which it has the smallest size that holds its content.</summary>
public enum DataMatrixShape
{
    /// <summary>A square, from 10 to 144 modules a side: up to 3,116 digits, 2,335 capitals and digits, or 1,556 bytes.</summary>
    Square,

    /// <summary>A rectangle, from 8 by 18 modules to 16 by 48, for a place that is low: up to 98 digits, 72 capitals and digits, or 47 bytes.</summary>
    Rectangle,
}
