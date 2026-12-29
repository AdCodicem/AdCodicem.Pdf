using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>A font of a document, which <see cref="PdfContentWriter.SetFont"/> sets: an indirect reference said to lead to a font, and to nothing else.</summary>
/// <remarks>
/// For an object of an existing document, or one made by hand, <c>new PdfFontReference(reference)</c> says that
/// it is a font, which is not checked.
/// </remarks>
public sealed class PdfFontReference
{
    /// <summary>Says that <paramref name="reference"/> leads to a font.</summary>
    /// <param name="reference">The reference.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is null.</exception>
    public PdfFontReference(PdfReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        Reference = reference;
    }

    /// <summary>Gets the reference that leads to the font.</summary>
    public PdfReference Reference { get; }

    /// <inheritdoc/>
    public override string ToString() => Reference.ToString();
}
