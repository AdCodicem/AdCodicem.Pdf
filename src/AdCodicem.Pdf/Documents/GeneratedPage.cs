using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A page of a new document, until the next one or the document's end finishes it.</summary>
internal sealed class GeneratedPage(GeneratedDocument document, IBufferWriter<byte> output, PdfPageSize size, PdfPageRotation rotation) : GeneratedCanvas(document, "page"), IPdfPageWriter
{
    private readonly PdfResourceScope _resources = new();
    private PdfContentWriter? _content;

    /// <inheritdoc/>
    public PdfPageSize Size { get; } = size;

    /// <summary>Gets how the page is turned once it is shown.</summary>
    public PdfPageRotation Rotation { get; } = rotation;

    /// <summary>Gets the resources the content names.</summary>
    public PdfDictionary Resources => _resources.ToResources();

    /// <inheritdoc/>
    protected override PdfContentWriter Writer => _content ??= new PdfContentWriter(output, _resources);

    /// <summary>Finishes the content, unless the caller did.</summary>
    /// <exception cref="InvalidOperationException">Something is left open in it.</exception>
    public void Complete()
    {
        if (!Writer.IsFinished)
        {
            Writer.Finish();
        }

        Close();
    }
}
