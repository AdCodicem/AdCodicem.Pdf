namespace AdCodicem.Pdf.Documents;

/// <summary>A stream the caller opens, made by <see cref="PdfScratchStorage.From"/>.</summary>
public sealed record PdfStreamScratchStorage : PdfScratchStorage
{
    internal PdfStreamScratchStorage(Func<Stream> openStream) => OpenStream = openStream;

    /// <summary>Gets what opens a stream, called once for each plan that decodes a member.</summary>
    public Func<Stream> OpenStream { get; }
}
