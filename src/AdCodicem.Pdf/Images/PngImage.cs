using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>What the headers of a PNG file say its data decodes to: what reading its samples takes.</summary>
/// <param name="Width">How many columns the image has.</param>
/// <param name="Height">How many rows.</param>
/// <param name="Bits">How many bits a sample takes: 1, 2, 4, 8 or 16.</param>
/// <param name="Channels">How many samples a pixel takes, its opacity among them.</param>
/// <param name="Interlaced">Whether the rows are those of Adam7's seven passes.</param>
/// <param name="Data">The compressed data, across the file's <c>IDAT</c> chunks.</param>
internal sealed record PngImage(int Width, int Height, int Bits, int Channels, bool Interlaced, ImagePieces Data)
{
    /// <summary>The passes of an interlaced image (PNG, 8.2): the first column and row of each, then how far apart they are.</summary>
    private static readonly (int X, int Y, int AcrossStep, int DownStep)[] Adam7 =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    /// <summary>Gets the image's passes, in the order the data holds them: one alone, the whole image, where it is not interlaced.</summary>
    public PngPass[] Passes { get; } = Interlaced
        ? [.. PassesOf(Width, Height, Bits * Channels)]
        : [new PngPass(0, 0, 1, 1, Width, Height, 0, RowLength(Width, Bits * Channels))];

    /// <summary>Gets how many bytes the data decodes to, the byte that names each row's filter among them.</summary>
    public long DecodedLength => Passes[^1].End;

    /// <summary>Gets how many bytes a row of the image takes, its samples packed.</summary>
    public long Row => RowLength(Width, Bits * Channels);

    /// <summary>Gets how many bytes before it the filters predict a byte from: a pixel's, or one.</summary>
    public int BytesPerPixel => Math.Max(1, Bits * Channels / 8);

    private static long RowLength(int width, int bitsPerPixel) => (((long)width * bitsPerPixel) + 7) / 8;

    private static IEnumerable<PngPass> PassesOf(int width, int height, int bitsPerPixel)
    {
        var start = 0L;

        foreach (var (x, y, across, down) in Adam7)
        {
            // A pass with no column or no row is not in the data at all.
            if (width > x && height > y)
            {
                var columns = (int)(((long)width - x + across - 1) / across);
                var rows = (int)(((long)height - y + down - 1) / down);
                var pass = new PngPass(x, y, across, down, columns, rows, start, RowLength(columns, bitsPerPixel));
                yield return pass;
                start = pass.End;
            }
        }
    }
}
