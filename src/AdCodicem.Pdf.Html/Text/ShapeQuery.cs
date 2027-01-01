namespace AdCodicem.Pdf.Html.Text;

/// <summary>What the glyphs of a text depend on.</summary>
/// <param name="text">The text, with what is around it that its letters may join.</param>
/// <param name="start">Where what is shaped starts in it.</param>
/// <param name="length">How long it is.</param>
internal readonly ref struct ShapeQuery(ReadOnlySpan<char> text, int start, int length)
{
    /// <summary>Gets the text, with what is around it that its letters may join.</summary>
    public ReadOnlySpan<char> Text { get; } = text;

    /// <summary>Gets where what is shaped starts in it.</summary>
    public int Start { get; } = start;

    /// <summary>Gets how long it is.</summary>
    public int Length { get; } = length;

    /// <summary>Gets the face and how it is asked to draw.</summary>
    public required ShapeSettings Settings { get; init; }
}
