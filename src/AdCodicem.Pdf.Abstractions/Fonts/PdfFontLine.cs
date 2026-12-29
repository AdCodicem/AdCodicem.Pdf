namespace AdCodicem.Pdf.Fonts;

/// <summary>A line a face states for its text, under it or struck through it, in the face's own units.</summary>
public sealed record PdfFontLine
{
    internal PdfFontLine(int position, int thickness)
    {
        Position = position;
        Thickness = thickness;
    }

    /// <summary>Gets where the top of the line goes, upward from the baseline: negative for an underline, as a rule.</summary>
    public int Position { get; }

    /// <summary>Gets how thick the line is, above 0.</summary>
    public int Thickness { get; }
}
