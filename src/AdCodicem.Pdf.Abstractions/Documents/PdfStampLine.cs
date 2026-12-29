using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A line of text in a stamp: one line whatever its length, a line break in it drawn as a space.</summary>
public sealed record PdfStampLine : PdfStampElement
{
    /// <summary>Initializes a line.</summary>
    /// <param name="text">What it says.</param>
    /// <param name="style">How it looks; <see cref="PdfTextStyle.Default"/> where none is given.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, or white space alone.</exception>
    public PdfStampLine(string text, PdfTextStyle? style = null)
    {
        Text = text;
        Style = style ?? PdfTextStyle.Default;
    }

    /// <summary>Gets what the line says.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty, or white space alone.</exception>
    public string Text
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(Text));
            field = value;
        }
    }

    /// <summary>Gets how the line looks.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfTextStyle Style
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Style));
            field = value;
        }
    }
}
