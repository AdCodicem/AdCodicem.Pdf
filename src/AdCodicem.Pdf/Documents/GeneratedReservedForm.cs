using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A form of a document under way that is drawn with before it is drawn.</summary>
/// <param name="document">The document.</param>
/// <param name="form">What draws it.</param>
/// <param name="box">What it shows, in its own coordinates.</param>
internal sealed class GeneratedReservedForm(GeneratedDocument document, PdfFormReference form, PdfRectangle box) : PdfReservedForm
{
    /// <inheritdoc/>
    public override PdfFormReference Form { get; } = form;

    /// <summary>Gets what the form shows, in its own coordinates.</summary>
    internal PdfRectangle Box { get; } = box;

    /// <summary>Gets or sets a value indicating whether it is drawn.</summary>
    internal bool IsFilled { get; set; }

    /// <inheritdoc/>
    public override void Fill(Action<IPdfCanvas> draw) => document.Fill(this, draw);
}
