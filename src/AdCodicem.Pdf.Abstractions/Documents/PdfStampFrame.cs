namespace AdCodicem.Pdf.Documents;

/// <summary>What is around a stamp: nothing (<see cref="PdfNoFrame"/>), or lines (<see cref="PdfLineFrame"/>). Immutable, and safe to share.</summary>
public closed record PdfStampFrame
{
    private protected PdfStampFrame()
    {
    }

    /// <summary>Gets the absence of a frame, which is the default.</summary>
    public static PdfStampFrame None { get; } = new PdfNoFrame();
}
