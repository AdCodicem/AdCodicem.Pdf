namespace AdCodicem.Pdf.Documents;

/// <summary>The fields of a stamp filled for one page before the save: whatever becomes of the page since, it says what it said then.</summary>
/// <param name="texts">What each text that has fields says.</param>
/// <param name="page">The page, as a drawing that knows it was given it.</param>
internal sealed class SettledFields(IReadOnlyDictionary<string, string> texts, PdfMarkPage page) : IMarkFields
{
    private readonly IReadOnlyDictionary<string, string> _texts = texts;
    private readonly PdfMarkPage _page = page;

    /// <inheritdoc/>
    public string Fill(PdfStampText text, PdfPageIndex index, PiecePlace piece) => _texts[text.Value];

    /// <inheritdoc/>
    public PdfMarkPage PageOf(PdfPageIndex index) => _page;
}
