namespace AdCodicem.Pdf.Content;

/// <summary>What a block of text took of its rectangle, and what of the text did not fit.</summary>
/// <param name="Height">The height of the lines drawn, from the rectangle's top, in points; 0 where none was.</param>
/// <param name="Remaining">The text left over, from the start of the first line that did not fit; empty where all of it did. It is the end of the text
/// given, not a copy: a text laid over any number of pages costs its length once.</param>
/// <remarks>Two are equal where their heights are, and the characters left over: not only where these are the same part of the same text.</remarks>
public sealed record PdfTextFit(double Height, ReadOnlyMemory<char> Remaining)
{
    /// <summary>Gets a value indicating whether the whole text was drawn.</summary>
    public bool IsComplete => Remaining.IsEmpty;

    /// <inheritdoc/>
    public bool Equals(PdfTextFit? other) => other is not null && Height.Equals(other.Height) && Remaining.Span.SequenceEqual(other.Remaining.Span);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Height, string.GetHashCode(Remaining.Span));
}
