namespace AdCodicem.Pdf.Fonts;

/// <summary>A font file held in memory, every face of a collection: a case of <see cref="PdfFontSource"/>.</summary>
public sealed record PdfFontData : PdfFontSource
{
    /// <summary>Gives the font file whose bytes are <paramref name="bytes"/>.</summary>
    /// <param name="bytes">The file's bytes, which are not copied and must not change.</param>
    /// <param name="options">What the font is taken for; what it says of itself when null.</param>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> is empty.</exception>
    public PdfFontData(ReadOnlyMemory<byte> bytes, PdfFontOptions? options = null)
    {
        if (bytes.IsEmpty)
        {
            throw new ArgumentException("A font file has bytes.", nameof(bytes));
        }

        (Bytes, Options) = (bytes, options ?? PdfFontOptions.Default);
    }

    /// <summary>Gets the file's bytes.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>Gets what the font is taken for.</summary>
    public PdfFontOptions Options { get; }
}
