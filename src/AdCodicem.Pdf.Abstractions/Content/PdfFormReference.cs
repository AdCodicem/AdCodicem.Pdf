using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>A form of a document, which <see cref="PdfContentWriter.DrawForm"/> draws: an indirect reference said to lead to a form, and to nothing else.</summary>
/// <remarks>
/// A document being generated gives one for each form it is given (<see cref="Documents.IPdfDocumentWriter.AddForm(PdfFormWriter)"/>).
/// For an object of an existing document, or one made by hand, <c>new PdfFormReference(reference)</c> says that
/// it is a form, which is not checked.
/// </remarks>
public sealed class PdfFormReference
{
    /// <summary>Says that <paramref name="reference"/> leads to a form.</summary>
    /// <param name="reference">The reference.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is null.</exception>
    public PdfFormReference(PdfReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        Reference = reference;
    }

    /// <summary>Gets the reference that leads to the form.</summary>
    public PdfReference Reference { get; }

    /// <inheritdoc/>
    public override string ToString() => Reference.ToString();
}
