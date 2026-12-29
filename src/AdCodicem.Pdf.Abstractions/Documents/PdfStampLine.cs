using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A line of text in a stamp: one line whatever its length, a line break in it drawn as a space.</summary>
public sealed record PdfStampLine : PdfStampElement
{
    /// <summary>Initializes a line.</summary>
    /// <param name="text">What it says, with fields each page fills: <c>(PdfStampText)"Page {page}"</c>.</param>
    /// <param name="style">How it looks; as the rest of the stamp (<see cref="PdfStamp.Style"/>) where none is given.</param>
    /// <exception cref="ArgumentException"><paramref name="text"/> is white space alone, or its type's default.</exception>
    public PdfStampLine(PdfStampText text, PdfTextStyle? style = null)
    {
        Text = text;
        Style = style;
    }

    /// <summary>Gets what the line says.</summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default.</exception>
    public PdfStampText Text
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value.Value)
            ? throw new ArgumentException("A line of a stamp says something.", nameof(Text))
            : value;
    }

    /// <summary>Gets how the line looks; null for the stamp's own style (<see cref="PdfStamp.Style"/>).</summary>
    public PdfTextStyle? Style { get; init; }
}
