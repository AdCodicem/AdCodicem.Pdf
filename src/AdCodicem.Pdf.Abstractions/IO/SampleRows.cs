namespace AdCodicem.Pdf.IO;

/// <summary>The shape of an image's plain samples: rows of pixels, one component after another, each row padded to a byte.</summary>
/// <param name="Columns">How many pixels a row holds.</param>
/// <param name="Colors">How many components a pixel has.</param>
/// <param name="BitsPerComponent">How many bits a component takes: 1, 2, 4, 8 or 16.</param>
/// <param name="Indexed">Whether a component is a palette's index, which its neighbors do not predict.</param>
internal readonly record struct SampleRows(int Columns, int Colors, int BitsPerComponent, bool Indexed = false)
{
    /// <summary>The longest row predicted: three of them are held to do it, and no real image's is a megabyte.</summary>
    private const int LongestPredicted = 1024 * 1024;

    /// <summary>
    /// Gets a value indicating whether a sample is predicted from its neighbors before it is compressed: quantities of a byte or
    /// two, in rows of a megabyte at most, longer ones being compressed as they are.
    /// </summary>
    public bool Predicted => BitsPerComponent >= 8 && !Indexed && Length <= LongestPredicted;

    /// <summary>Gets how many bytes a row takes.</summary>
    public long Length => (((long)Columns * Colors * BitsPerComponent) + 7) / 8;
}
