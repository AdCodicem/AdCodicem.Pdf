using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A form of a new document, while its caller draws it.</summary>
/// <param name="document">The document.</param>
/// <param name="form">The form, which the document writes.</param>
internal sealed class GeneratedForm(GeneratedDocument document, PdfFormWriter form) : GeneratedCanvas(document, "form", inherits: true)
{
    /// <inheritdoc/>
    protected override PdfContentWriter Writer { get; } = form.Content;
}
