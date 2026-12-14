using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges what the parts require of a reader (<c>/Requirements</c>; M06, *Catalog structures*): unioned, one requirement
/// for each type (<c>/S</c>, such as <c>/EnableJavaScripts</c>), the first met kept.
/// </summary>
internal sealed class RequirementsMerge : CatalogMerge
{
    private static readonly PdfName Requirements = PdfName.Get("Requirements");
    private static readonly PdfName S = PdfName.Get("S");

    private readonly PdfArray _kept = new();
    private readonly HashSet<PdfName> _types = [];

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Requirements;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetArray(Requirements) is not { } requirements)
        {
            return;
        }

        for (var i = 0; i < requirements.Count; i++)
        {
            if (requirements.Resolved(i) is PdfDictionary requirement && requirement.GetName(S) is { } type && _types.Add(type))
            {
                _kept.Add(part.Copier.Carry(requirements[i], part.Buffer));
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_kept.Count > 0)
        {
            output.Catalog.Set(Requirements, _kept);
        }
    }
}
