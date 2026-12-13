namespace AdCodicem.Pdf.Documents;

/// <summary>A run of bytes of a file: where it starts, counted from the file's first byte, and how many bytes it holds.</summary>
/// <param name="Offset">Where the run starts, counted from the file's first byte.</param>
/// <param name="Length">How many bytes the run holds.</param>
public readonly record struct PdfFileRange(long Offset, long Length)
{
    /// <summary>Gets where the run ends: the offset of the first byte past it.</summary>
    public long End => Offset + Length;
}
