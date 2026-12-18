using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The interactive form of a document pages are inserted into (#1038): the document's <c>/AcroForm</c> kept as it is.
/// </summary>
/// <remarks>
/// The pages inserted come from a document whose form has no field: its <c>/AcroForm</c>, where it has one, is reported left
/// out. The pages of a document whose form has fields are refused, as <see cref="NotSupportedException"/>, before anything is
/// written: merging its fields into the document's form in place is the next step of #1038.
/// </remarks>
internal sealed class InPlaceFormMerge : CatalogMerge
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == AcroForm;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The pages inserted come from a document whose form has fields.</exception>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (!part.InPlace && part.Catalog.GetDictionary(AcroForm)?.GetArray(Fields) is { Count: > 0 })
        {
            throw new NotSupportedException(
                "The document the pages come from has a form with fields: inserting pages merges no form yet. Assemble the documents into a new one instead (IPdfAssembler), which merges their forms.");
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;

        if (source.InPlace)
        {
            output.Keep(source.Catalog, AcroForm);
        }
        else if (source.Catalog.ContainsKey(AcroForm))
        {
            output.Report(
                PdfOperationCode.CatalogEntryDropped,
                "The catalog's /AcroForm is not carried: its form has no field, and the document written keeps its own.",
                source.Reported);
        }
    }
}
