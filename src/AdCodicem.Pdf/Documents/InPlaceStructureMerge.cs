using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The logical structure of a document pages are inserted into (#1038): the document's <c>/StructTreeRoot</c>,
/// <c>/MarkInfo</c> and <c>/Lang</c> kept as they are, the pages inserted outside its structure.
/// </summary>
/// <remarks>
/// <para>
/// The pages inserted come from an untagged document: their content is outside the structure, which the document keeps,
/// and where the document is tagged they are reported as <see cref="StructureMerge"/> reports an untagged part
/// (<see cref="PdfOperationCode.UntaggedPart"/>). Their document's <c>/Lang</c>, where it names another language than the
/// document's, and its <c>/MarkInfo</c>, are reported left out.
/// </para>
/// <para>
/// The pages of a tagged document are refused, as <see cref="NotSupportedException"/>, before anything is written: carrying
/// their structure into the document's tree in place is the next step of #1038.
/// </para>
/// </remarks>
internal sealed class InPlaceStructureMerge : CatalogMerge
{
    private bool _tagged;
    private string? _language;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == PdfName.StructTreeRoot || key == PdfName.MarkInfo || key == PdfName.Lang;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The pages inserted come from a tagged document.</exception>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (part.InPlace)
        {
            _tagged = StructureMerge.Tagged(part.Catalog);
            _language = part.Catalog.GetText(PdfName.Lang);
        }
        else if (StructureMerge.Tagged(part.Catalog))
        {
            throw new NotSupportedException(
                "The document the pages come from is tagged: inserting pages carries no logical structure yet. Assemble the documents into a new one instead (IPdfAssembler), which merges their structure.");
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The pages inserted carry no structure: a key into a parent tree they kept from a structure their document no longer has
    /// would name one of this document's elements, and is left out, as an untagged part's are in an assembly.
    /// </remarks>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        if (!part.Source.InPlace)
        {
            part.Copier.UseStructureKeys(StructureMerge.NoKeys.Instance);
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var catalog = source.Catalog;

        if (source.InPlace)
        {
            output.Keep(catalog, PdfName.StructTreeRoot);
            output.Keep(catalog, PdfName.MarkInfo);
            output.Keep(catalog, PdfName.Lang);
            return;
        }

        if (_tagged)
        {
            output.Report(
                PdfOperationCode.UntaggedPart,
                "The part has no logical structure: its content is outside the structure of the document written, which other parts tag.",
                source.Reported);
        }

        if (catalog.ContainsKey(PdfName.MarkInfo))
        {
            output.Report(
                PdfOperationCode.CatalogEntryDropped,
                "The catalog's /MarkInfo is not carried: the pages inserted carry no structure for it to mark.",
                source.Reported);
        }

        if (catalog.GetText(PdfName.Lang) is { } own && !string.Equals(own, _language, StringComparison.OrdinalIgnoreCase))
        {
            output.Report(
                PdfOperationCode.CatalogEntryDropped,
                "The catalog's /Lang is not carried: the document written keeps its own, and no structure element carries the part's.",
                source.Reported);
        }
    }
}
