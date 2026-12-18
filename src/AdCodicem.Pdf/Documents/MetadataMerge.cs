using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Carries the base's metadata (<c>/Metadata</c>; M06, *Conformance claims*) with its PDF/A and PDF/UA claims kept only
/// while they hold for the output, each one removed otherwise and reported
/// (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>).
/// </summary>
/// <remarks>
/// <para>
/// A claim — the <c>pdfaid</c> or the <c>pdfuaid</c> properties of the base's packet — is kept when every part makes the
/// same, its part and its level alike; for PDF/A, when the output intents did not conflict
/// (<see cref="OutputIntentsMerge.Conflicted"/>) and do not name two profiles from two parts
/// (<see cref="OutputIntentsMerge.ProfilesDiffer"/>); when the merged layers keep the standard's rules on optional content
/// where every part kept them (<see cref="OptionalContentMerge.PdfABreak"/>, <see cref="OptionalContentMerge.PdfUABreak"/>);
/// for PDF/UA and PDF/A's level <c>a</c>, when every part is tagged — a
/// structure tree and <c>/MarkInfo /Marked true</c> — and the output carries a structure too, pages inserted in place
/// whose structure the policy leaves out counting as untagged, as the document keeps its own; and when the version written
/// is one the standard's part admits: PDF 1.7 at most for PDF/A-1 to PDF/A-3 and for PDF/UA-1. A claim removed takes all
/// the properties of its schema with it. M06 never repairs conformance: a claim the input already broke is kept while
/// the merge breaks nothing more.
/// </para>
/// <para>
/// The other parts' metadata is not carried: theirs are the claims the base's are compared to, in plan order — a part before
/// the base, where the options name a later one (<see cref="AssemblySettings.BasePart"/>), keeps what it claims, as values,
/// until the base's claims are read. A packet that does not
/// decode whole or does not parse has claims none can compare: another part's breaks the base's, and the base's own, where
/// a scan of its bytes (<see cref="PdfAClaim"/>) finds a PDF/A or a PDF/UA part claimed, can neither be checked nor taken out, so the metadata is
/// left out. A base whose packet claims nothing has its metadata carried as it is; one that claims something has its
/// packet, decoded once, held until every merge has written, then written unfiltered, as PDF/A asks, edited where a claim
/// was removed. What decoding meets is the copy's affair, not the source's diagnostics: it is decoded aside.
/// </para>
/// </remarks>
internal sealed class MetadataMerge(OutputIntentsMerge intents, OptionalContentMerge layers, PdfStructurePolicy structure) : CatalogMerge
{
    private static readonly PdfName Marked = PdfName.Get("Marked");
    private static readonly PdfName Xml = PdfName.Get("XML");

    /// <summary>The base's claims.</summary>
    private ConformanceClaims _claims = ConformanceClaims.None;

    /// <summary>The base's packet as it decoded, held while it claims something, to be written when the claims are settled.</summary>
    private ReadOnlyMemory<byte> _bytes;

    /// <summary>The base's packet as it reads, held while it claims something; null while it claims nothing.</summary>
    private XmpPacket? _packet;

    /// <summary>The base's metadata as it is carried, where it claims nothing.</summary>
    private PdfObject? _carried;

    /// <summary>The claim a scan finds in the base's packet that does not parse; null where it parses or claims nothing.</summary>
    private string? _unread;

    /// <summary>Why the base's PDF/A claim does not hold, and the part that broke it; null while it holds.</summary>
    private (string Reason, int? Part)? _pdfA;

    /// <summary>Why the base's PDF/UA claim does not hold, and the part that broke it; null while it holds.</summary>
    private (string Reason, int? Part)? _pdfUA;

    /// <summary>What the parts analyzed before the base claim, in plan order, compared to the base's claims once those are read.</summary>
    private readonly List<(ConformanceClaims? Claims, string? Untagged, int? Part, string Name)> _before = [];

    /// <summary>Whether the base was analyzed: a part analyzed after it is compared at once.</summary>
    private bool _baseAnalyzed;

    /// <summary>Whether the base is the document pages are inserted into, in place.</summary>
    private bool _inPlace;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == PdfName.Metadata;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        var catalog = part.Catalog;
        _inPlace |= part.InPlace;

        if (!part.IsBase)
        {
            if (!_baseAnalyzed)
            {
                // A part before the base: what it claims is kept, as values, until the base's claims are read.
                _before.Add((ConformanceClaims.Read(catalog), Untagged(part), part.Reported, Name(part)));
            }
            else if (_packet is not null)
            {
                Check(ConformanceClaims.Read(catalog), Untagged(part), part.Reported, Name(part));
            }

            // Where the base claims nothing, no part's claims matter.
            return;
        }

        _baseAnalyzed = true;

        if (catalog.Get(PdfName.Metadata) is not PdfStream stream)
        {
            return;
        }

        var bytes = ConformanceClaims.Decode(stream, out var whole);

        if ((whole ? XmpPacketReader.Read(bytes.Span, out _) : null) is { } packet)
        {
            _claims = ConformanceClaims.Of(packet);

            if (_claims != ConformanceClaims.None)
            {
                _packet = packet;
                _bytes = bytes;
            }
        }
        else
        {
            var scanned = new ConformanceClaims(PdfAClaim.Part(bytes.Span), null, PdfAClaim.Part(bytes.Span, PdfAClaim.PdfUANamespace));
            _unread = scanned.PdfA is { } pdfA && scanned.PdfUA is { } pdfUA ? $"{pdfA} and {pdfUA}" : scanned.PdfA ?? scanned.PdfUA;
        }

        if (_packet is null)
        {
            return;
        }

        // The parts before the base in plan order, then the base, so that the first part that breaks a claim is the one named.
        foreach (var (claims, untagged, reported, name) in _before)
        {
            Check(claims, untagged, reported, name);
        }

        _before.Clear();

        Check(_claims, Untagged(part), part.Reported, Name(part));
    }

    /// <summary>
    /// Compares what a part claims with the base's claims, and records the first reason one of them no longer holds: the part
    /// claims another, its packet does not parse, or it is not tagged where the claim asks for tags, for
    /// <paramref name="untagged"/>'s reason, null where it is.
    /// </summary>
    private void Check(ConformanceClaims? claims, string? untagged, int? part, string name)
    {
        if (_claims.PdfAPart > 0 && _pdfA is null)
        {
            _pdfA = claims is null ? (Unread(name), part)
                : claims.PdfAPart != _claims.PdfAPart || claims.PdfAConformance != _claims.PdfAConformance ? ($"{name} claims {claims.PdfA ?? "none"}", part)
                : _claims.PdfANeedsTags && untagged is not null ? (untagged, part)
                : null;
        }

        if (_claims.PdfUAPart > 0 && _pdfUA is null)
        {
            _pdfUA = claims is null ? (Unread(name), part)
                : claims.PdfUAPart != _claims.PdfUAPart ? ($"{name} claims {claims.PdfUA ?? "none"}", part)
                : untagged is not null ? (untagged, part)
                : null;
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.IsBase && _packet is null && _unread is null && part.Source.Catalog.GetRaw(PdfName.Metadata) is { } metadata)
        {
            _carried = part.Copier.Carry(metadata, part.Buffer) is not PdfNull and var carried ? carried : null;
        }
    }

    /// <inheritdoc/>
    public override void Finish(CatalogOutput output)
    {
        if (_unread is not null)
        {
            output.Report(
                PdfOperationCode.ConformanceClaimRemoved,
                $"The base's metadata claims {_unread} in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.",
                null);
            return;
        }

        if (_packet is not { } packet)
        {
            if (_carried is not null)
            {
                output.Catalog.Set(PdfName.Metadata, _carried);
            }

            return;
        }

        // The output's structure tree is a reference to what a merge wrote, which only the output's numbers name.
        var tagged = output.Catalog.ContainsKey(PdfName.StructTreeRoot) && IsMarked(output.Catalog);

        if (_claims.PdfAPart > 0 && _pdfA is null)
        {
            _pdfA = intents.Conflicted ? ("the output intents conflict", intents.ConflictPart)
                : intents.ProfilesDiffer ? ("the output intents name two profiles", intents.ProfilesPart)
                : _claims.PdfAPart >= 2 && layers.PdfABreak is { } layered ? (layered, null)
                : _claims.PdfANeedsTags && !tagged ? ("the output carries no logical structure", null)
                : output.Version >= 20 && _claims.PdfAPart < 4 ? ("the output is written in PDF 2.0, which this part of PDF/A does not admit", null)
                : null;
        }

        if (_claims.PdfUAPart > 0 && _pdfUA is null)
        {
            _pdfUA = !tagged ? ("the output carries no logical structure", null)
                : layers.PdfUABreak is { } unnamed ? (unnamed, null)
                : output.Version >= 20 && _claims.PdfUAPart < 2 ? ("the output is written in PDF 2.0, which PDF/UA-1 does not admit", null)
                : null;
        }

        var data = _bytes;

        if (_pdfA is not null || _pdfUA is not null)
        {
            var removed = new List<XmpSpan>();
            Remove(output, packet, _claims.PdfA, _pdfA, XmpPropertyInfo.PdfAIdentification, removed);
            Remove(output, packet, _claims.PdfUA, _pdfUA, XmpPropertyInfo.PdfUAIdentification, removed);
            data = XmpPacketWriter.Edit(packet, removed, []);
        }

        var dictionary = new PdfDictionary(2);
        dictionary.Set(PdfName.Type, PdfName.Metadata);
        dictionary.Set(PdfName.Subtype, Xml);
        var id = output.Writer.Reserve();
        output.Writer.WriteStream(id, dictionary, data.Span);
        output.Catalog.Set(PdfName.Metadata, PdfObjectCopier.Own(id));
    }

    /// <summary>Whether <paramref name="catalog"/>'s <c>/MarkInfo</c> says it is tagged: <c>/Marked true</c>, in the output's catalog written in it.</summary>
    private static bool IsMarked(PdfDictionary catalog) => catalog.GetDictionary(PdfName.MarkInfo).GetBoolean(Marked, false);

    /// <summary>
    /// Gives why <paramref name="part"/> counts as untagged: its catalog holds no structure tree or no
    /// <c>/MarkInfo /Marked true</c>, or, inserted in place under <see cref="PdfStructurePolicy.Drop"/>, its structure is left
    /// out while the document keeps its own, which the output's then says nothing of; null where it is tagged.
    /// </summary>
    private string? Untagged(in CatalogSource part) =>
        part.Catalog.Get(PdfName.StructTreeRoot) is not PdfDictionary || !IsMarked(part.Catalog) ? $"{Name(part)} is not tagged"
        : _inPlace && !part.IsBase && structure == PdfStructurePolicy.Drop ? $"the logical structure of {Name(part)} is left out"
        : null;

    private static string Name(in CatalogSource part) => part.Reported is { } index ? $"part {index}" : "the document";

    private static string Unread(string name) => $"the metadata of {name} does not parse";

    /// <summary>Reports <paramref name="claim"/> removed for <paramref name="broken"/>'s reason, and adds the places of its schema's properties to <paramref name="removed"/>.</summary>
    private static void Remove(CatalogOutput output, XmpPacket packet, string? claim, (string Reason, int? Part)? broken, string schema, List<XmpSpan> removed)
    {
        if (broken is not { } why)
        {
            return;
        }

        output.Report(PdfOperationCode.ConformanceClaimRemoved, $"The {claim} claim was removed: {why.Reason}.", why.Part);

        foreach (var property in packet.Claims)
        {
            if (property.Namespace == schema)
            {
                removed.Add(property.Span);
            }
        }
    }
}
