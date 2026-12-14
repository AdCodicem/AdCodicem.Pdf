using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' <c>/Extensions</c> (M06, *Catalog structures*): unioned, for each developer prefix the extension of the
/// highest level, the PDF 2.0 array form where a part writes a prefix in it (<see cref="PdfDeveloperExtensions.Combine"/>).
/// </summary>
/// <remarks>
/// Each extension's dictionary is carried as a direct value of the output's, the references it holds mapped. The version
/// written already counts each part's extensions (<see cref="PdfVersionRequirements"/>); an entry that names no extension
/// the model holds — no <c>/BaseVersion</c> written as a version, no integer <c>/ExtensionLevel</c> — is left out.
/// </remarks>
internal sealed class ExtensionsMerge : CatalogMerge
{
    private static readonly PdfName Extensions = PdfName.Get("Extensions");

    private PdfDeveloperExtensions _union = PdfDeveloperExtensions.Empty;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Extensions;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var read = PdfDeveloperExtensions.Read(part.Source.Catalog.GetDictionary(Extensions));

        if (read.Extensions.Count == 0)
        {
            return;
        }

        var carried = new List<PdfDeveloperExtension>(read.Extensions.Count);

        foreach (var extension in read.Extensions)
        {
            carried.Add(extension with { Dictionary = (PdfDictionary)part.Copier.Carry(extension.Dictionary, part.Buffer) });
        }

        _union = PdfDeveloperExtensions.Combine(_union, PdfDeveloperExtensions.Of(carried));
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_union.Extensions.Count > 0)
        {
            output.Catalog.Set(Extensions, _union.ToCatalogEntry());
        }
    }
}
