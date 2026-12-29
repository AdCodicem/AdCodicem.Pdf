using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The pages a change of geometry is for.</summary>
internal closed record ChangedPages
{
    /// <summary>Every page the document has when it changes.</summary>
    internal sealed record Every : ChangedPages;

    /// <summary>The pages a selection named, whatever their order became since.</summary>
    /// <param name="Ids">Their objects.</param>
    internal sealed record Named(PdfObjectId[] Ids) : ChangedPages;
}
