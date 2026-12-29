using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>An image of a document, which <see cref="PdfContentWriter.DrawImage"/> draws: an indirect reference said to lead to an image, and to nothing else.</summary>
/// <remarks>
/// For an object of an existing document, or one made by hand, <c>new PdfImageReference(reference)</c> says that
/// it is an image, which is not checked.
/// </remarks>
public sealed class PdfImageReference
{
    /// <summary>Says that <paramref name="reference"/> leads to an image.</summary>
    /// <param name="reference">The reference.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is null.</exception>
    public PdfImageReference(PdfReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        Reference = reference;
    }

    /// <summary>Gets the reference that leads to the image.</summary>
    public PdfReference Reference { get; }

    /// <inheritdoc/>
    public override string ToString() => Reference.ToString();
}
