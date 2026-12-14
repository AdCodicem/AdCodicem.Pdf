using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' base URIs (<c>/URI</c>; M06, *Catalog structures*): the base's dictionary is the output's, carried as
/// it is; each other part's base, where it is another, is applied to that part's relative URI actions as its pages and
/// structures are copied (<see cref="UriBaseRewriter"/>), each made absolute and the part reported once
/// (<see cref="PdfOperationCode.UriBaseResolved"/>), and its dictionary then left out.
/// </summary>
/// <remarks>
/// A part whose <c>/URI</c> gives no base that resolves a reference (<see cref="UriBaseRewriter.BaseOf"/>) has nothing to
/// resolve against: its dictionary is left out and reported (<see cref="PdfOperationCode.CatalogEntryDropped"/>), its
/// relative URI actions carried as written. Where the output keeps a base string, one that resolves a reference or not, a part
/// with no base of its own has its relative URI actions counted and reported (<see cref="PdfOperationCode.UriBaseChanged"/>):
/// they read against the output's. A part whose base is the output's has nothing to change. The output's base is read as
/// the parts are analyzed, whichever part is the base; the reports are made once every part's structures are copied, so
/// that what a later merge carries is counted.
/// </remarks>
internal sealed class UriMerge : CatalogMerge
{
    private static readonly PdfName Key = PdfName.Get("URI");

    private readonly List<(int? Part, UriBaseRewriter Rewriter)> _rewriters = [];
    private string? _outputBase;
    private PdfString? _outputBaseString;
    private PdfObject? _kept;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Key;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (part.IsBase)
        {
            var uri = part.Catalog.GetRaw(Key);
            _outputBase = UriBaseRewriter.BaseOf(uri);
            _outputBaseString = UriBaseRewriter.BaseString(uri);
        }
    }

    /// <inheritdoc/>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.IsBase)
        {
            return;
        }

        var uri = part.Source.Catalog.GetRaw(Key);

        if (IsOutputBase(uri))
        {
            return;
        }

        var own = UriBaseRewriter.BaseOf(uri);

        // Nothing changes for links whose base is the output's, nor for those that have none where the output has none.
        if (own is null ? _outputBaseString is null : own == _outputBase)
        {
            return;
        }

        var rewriter = new UriBaseRewriter(own, part.Source.Document.Reader.Guard);
        part.Copier.Rewriters.Add(rewriter);
        _rewriters.Add((part.Source.Reported, rewriter));
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetRaw(Key) is not { } uri || uri.Resolve() is PdfNull)
        {
            return;
        }

        if (part.Source.IsBase)
        {
            _kept = part.Copier.Carry(uri, part.Buffer);
        }
        else if (UriBaseRewriter.BaseOf(uri) is null && !IsOutputBase(uri))
        {
            output.Report(
                PdfOperationCode.CatalogEntryDropped,
                "The part's /URI gives no base URI that resolves a reference: it was left out, the part's relative URI actions carried as written.",
                part.Source.Reported);
        }
    }

    /// <summary>Gets whether <paramref name="uri"/>, a later part's <c>/URI</c>, gives the base string the output keeps, byte for byte.</summary>
    private bool IsOutputBase(PdfObject? uri) =>
        UriBaseRewriter.BaseString(uri) is { } written && _outputBaseString is { } kept && written.Bytes.Span.SequenceEqual(kept.Bytes.Span);

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_kept is not (null or PdfNull))
        {
            output.Catalog.Set(Key, _kept);
        }

        foreach (var (part, rewriter) in _rewriters)
        {
            if (!rewriter.Resolves)
            {
                if (rewriter.Relative > 0)
                {
                    output.Report(
                        PdfOperationCode.UriBaseChanged,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The part's relative URI actions, {rewriter.Relative} of them, have no base URI of their own: carried as written, they read against the output's, the base part's (/URI /Base)."),
                        part);
                }
            }
            else if (rewriter.Relative > 0)
            {
                var rest = rewriter.Bounded
                    ? "; those after them, past PdfReaderLimits.MaxObjectLength, were carried as written"
                    : string.Empty;
                output.Report(
                    PdfOperationCode.UriBaseResolved,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The part's relative URI actions, {rewriter.Relative} of them, were made absolute against its own base URI (/URI /Base), which the output does not keep{rest}."),
                    part);
            }
            else if (rewriter.Bounded)
            {
                output.Report(
                    PdfOperationCode.UriBaseResolved,
                    "The part's relative URI actions were carried as written, though the output does not keep its base URI (/URI /Base): making the first absolute would pass PdfReaderLimits.MaxObjectLength.",
                    part);
            }
        }
    }
}
