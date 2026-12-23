namespace AdCodicem.Pdf.Images;

/// <summary>A pass of a PNG image: pixels a step apart, which the data holds as an image of its own.</summary>
/// <param name="X">The image's column of the pass's first.</param>
/// <param name="Y">The image's row of the pass's first.</param>
/// <param name="AcrossStep">How many columns of the image each of the pass's stands for.</param>
/// <param name="DownStep">How many rows of the image each of the pass's stands for.</param>
/// <param name="Columns">How many columns the pass has.</param>
/// <param name="Rows">How many rows it has.</param>
/// <param name="Start">Where its rows start in the decoded data.</param>
/// <param name="RowLength">How many bytes a row takes, without the byte that names its filter.</param>
internal readonly record struct PngPass(int X, int Y, int AcrossStep, int DownStep, int Columns, int Rows, long Start, long RowLength)
{
    /// <summary>Gets where the pass ends in the decoded data; saturated past what a file can hold.</summary>
    public long End => Rows > (long.MaxValue - Start) / (RowLength + 1) ? long.MaxValue : Start + (Rows * (RowLength + 1));
}
