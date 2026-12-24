using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Carries the base's metadata (<c>/Metadata</c>; M06, *Conformance claims*), or the caller's packet that stands in for it
/// (<see cref="AssemblySettings.Metadata"/>), with its PDF/A and PDF/UA claims kept only while they hold for the output,
/// each one removed otherwise and reported (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>); and settles the
/// output's document information dictionary with it (#1037).
/// </summary>
/// <remarks>
/// <para>
/// A claim — the <c>pdfaid</c> or the <c>pdfuaid</c> properties of the packet — is kept when every part makes the
/// same, its part and its level alike; for PDF/A, when the output intents did not conflict
/// (<see cref="OutputIntentsMerge.Conflicted"/>) and do not name two profiles from two parts
/// (<see cref="OutputIntentsMerge.ProfilesDiffer"/>); when the merged layers keep the standard's rules on optional content
/// where every part kept them (<see cref="OptionalContentMerge.PdfABreak"/>, <see cref="OptionalContentMerge.PdfUABreak"/>);
/// when the files the output attaches, a signed part's original among them, are ones the standard's part admits
/// (<see cref="AttachmentsMerge.OriginalsBreak"/>, <see cref="UnpackSettings.Breaks"/>);
/// for PDF/UA and PDF/A's level <c>a</c>, when every part is tagged — a
/// structure tree and <c>/MarkInfo /Marked true</c> — and the output carries a structure too, pages inserted in place
/// whose structure the policy leaves out counting as untagged, as the document keeps its own; when the version written is
/// one the standard's part admits: PDF 1.7 at most for PDF/A-1 to PDF/A-3 and for PDF/UA-1; for PDF/UA, when the
/// settling of the two forms leaves the packet the title it held; and for PDF/UA-2, when every destination a split made for
/// another part's links names an element, and no bookmark, opening nor link between parts the merge writes, its own or the caller's, lacks one (<see cref="DestinationsMerge.PdfUA2Break"/>). A claim removed takes all the properties of its schema
/// with it. M06 never repairs conformance: a claim the input already broke is kept while the merge breaks nothing more. A
/// standard the base claims and the caller's packet claims none of is not carried, reported alike — a claim a scan finds in
/// a base's packet that does not parse included.
/// </para>
/// <para>
/// The other parts' metadata is not carried: theirs are the claims the packet's are compared to, in plan order — a part before
/// the base, where the options name a later one (<see cref="AssemblySettings.BasePart"/>), keeps what it claims, as values,
/// until the base's claims are read. A packet that does not
/// decode whole or does not parse has claims none can compare: another part's breaks the packet's, and the base's own, where
/// no packet stands in for it and a scan of its bytes (<see cref="PdfAClaim"/>) finds a PDF/A or a PDF/UA part claimed, can
/// neither be checked nor taken out, so the metadata is left out. A base whose packet claims nothing, and that no settling
/// edits, has its metadata carried as it is; otherwise the packet, decoded once, is held until every merge has written, then
/// written unfiltered, as PDF/A asks, edited where a claim was removed or the settling changed it. What decoding meets is
/// the copy's affair, not the source's diagnostics: it is decoded aside.
/// </para>
/// <para>
/// The two forms of the output's metadata — the document information dictionary, which the writer copies
/// (<see cref="CatalogOutput.Information"/>), and the packet — are settled as a full rewrite settles a document's
/// (<see cref="MetadataPlanner.Settle"/>) where the output is written in PDF 2.0, or the caller gives either form
/// (<see cref="AssemblySettings.Information"/>, <see cref="AssemblySettings.Metadata"/>): the base's forms stand for the
/// file's, the caller's for their edits, and the settling is reported into the write's diagnostics. A base whose packet does
/// not parse, where no packet stands in for it, keeps the two forms as they are, reported. Under a PDF/A-4 claim the
/// packet makes and the parts leave standing, the dictionary is held until every part is written: where the claim then
/// holds, it keeps no more than PDF/A-4 admits (ISO 19005-4, 6.1.3) — none without <c>/PieceInfo</c> in the output's
/// catalog, its <c>/ModDate</c> alone beside it —, reported, the packet holding the dates; where it fell, it is written
/// whole. Otherwise the base's <c>/Info</c> is written as it is. A document pages are inserted into (<see cref="CatalogOutput.InPlace"/>) settles none:
/// its save does.
/// </para>
/// </remarks>
internal sealed class MetadataMerge(OutputIntentsMerge intents, OptionalContentMerge layers, AttachmentsMerge attachments, DestinationsMerge destinations, PdfStructurePolicy structure) : CatalogMerge
{
    private static readonly PdfName Marked = PdfName.Get("Marked");
    private static readonly PdfName Xml = PdfName.Get("XML");
    private static readonly PdfName PieceInfo = PdfName.Get("PieceInfo");
    private static readonly PdfName ModDate = PdfName.Get("ModDate");

    /// <summary>The claims of the packet the output's metadata is written from.</summary>
    private ConformanceClaims _claims = ConformanceClaims.None;

    /// <summary>What the base claims — none where it has no packet, null where its packet does not parse.</summary>
    private ConformanceClaims? _baseClaims = ConformanceClaims.None;

    /// <summary>The base's index in the report, where the parts are counted.</summary>
    private int? _baseReported;

    /// <summary>The bytes of the packet the output's metadata is written from, as they decoded or as the caller gave them.</summary>
    private ReadOnlyMemory<byte> _bytes;

    /// <summary>
    /// The packet the output's metadata is written from, as it reads: the caller's; or the base's, held while it claims
    /// something or the two forms are settled; null otherwise.
    /// </summary>
    private XmpPacket? _packet;

    /// <summary>Whether <see cref="_packet"/> is the caller's.</summary>
    private bool _given;

    /// <summary>The base's packet as it reads, where the caller's stands in for it: what tells the properties they changed.</summary>
    private XmpPacket? _basePacket;

    /// <summary>Why the base's packet does not parse; null where it parses, or where it has none.</summary>
    private string? _unparsed;

    /// <summary>What the settling of the two forms leaves to write, where they are settled.</summary>
    private MetadataSettlement? _settled;

    /// <summary>The base's metadata as it is carried, where it claims nothing.</summary>
    private PdfObject? _carried;

    /// <summary>The claim a scan finds in the base's packet that does not parse; null where it parses or claims nothing.</summary>
    private string? _unread;

    /// <summary>
    /// What a scan finds the base's packet that does not parse claims, where the caller's stands in for it: the claims it does
    /// not carry; null where the base's packet parses.
    /// </summary>
    private ConformanceClaims? _baseScanned;

    /// <summary>
    /// The document information dictionary held until the claims are settled, where a PDF/A-4 claim would trim it: as the
    /// base's copier carried it once every merge prepared the base, its references the output's.
    /// </summary>
    private PdfDictionary? _pendingInfo;

    /// <summary>Why the packet's PDF/A claim does not hold, and the part that broke it; null while it holds.</summary>
    private (string Reason, int? Part)? _pdfA;

    /// <summary>Why the packet's PDF/UA claim does not hold, and the part that broke it; null while it holds.</summary>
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
            else if (_claims != ConformanceClaims.None)
            {
                Check(ConformanceClaims.Read(catalog), Untagged(part), part.Reported, Name(part));
            }

            // Where the packet claims nothing, no part's claims matter.
            return;
        }

        _baseAnalyzed = true;
        _baseReported = part.Reported;
        var given = output.Settings.Metadata;

        if (catalog.Get(PdfName.Metadata) is PdfStream stream)
        {
            // The parts of a split are each a write of its own, of the one document: the first reads the packet for them all.
            var reads = output.Settings.Reads;

            if (reads?.Metadata is { } shared)
            {
                // Read once, and gone over again: a part settles the packet, and may write it anew.
                reads.CountData(shared.Bytes.Length);
            }

            var read = reads?.Metadata ?? Read.Of(part.Document, stream);
            reads?.Metadata = read;

            if (read.Packet is { } packet)
            {
                _baseClaims = ConformanceClaims.Of(packet);

                if (given is not null)
                {
                    _basePacket = packet;
                }
                else if (_baseClaims != ConformanceClaims.None || Settles(output))
                {
                    (_packet, _bytes, _claims) = (packet, read.Bytes, _baseClaims);
                }
            }
            else
            {
                _unparsed = read.Reason;
                _baseClaims = null;
                var scanned = read.Scanned;

                if (given is null)
                {
                    _unread = scanned.PdfA is { } pdfA && scanned.PdfUA is { } pdfUA ? $"{pdfA} and {pdfUA}" : scanned.PdfA ?? scanned.PdfUA;
                }
                else
                {
                    _baseScanned = scanned;
                }
            }
        }

        if (given is { } own)
        {
            (_packet, _bytes, _claims, _given) = (own.Packet, own.Bytes, ConformanceClaims.Of(own.Packet), true);
        }

        if (_claims == ConformanceClaims.None)
        {
            return;
        }

        // The parts before the base in plan order, then the base, so that the first part that breaks a claim is the one named.
        foreach (var (claims, untagged, reported, name) in _before)
        {
            Check(claims, untagged, reported, name);
        }

        _before.Clear();

        Check(_baseClaims, Untagged(part), part.Reported, Name(part));
    }

    /// <summary>
    /// Compares what a part claims with the packet's claims, and records the first reason one of them no longer holds: the part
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
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;

        if (!source.IsBase)
        {
            return;
        }

        var document = source.Document;

        if (!Settles(output))
        {
            output.Information = document.Info;
            return;
        }

        var pdf20 = output.Version >= 20;
        var baseInfo = MetadataPlanner.InfoOf(document.Trailer);
        var given = output.Settings.Information is { } information ? MetadataPlanner.Info(information) : null;
        var info = given ?? baseInfo;

        if (_packet is null && _unparsed is not null)
        {
            // The base's packet does not parse, and none stands in for it: the two forms stay as they are, as a save leaves them.
            MetadataPlanner.ReportUnread(info, pdf20, _unparsed, output.Diagnostics);
            output.Information = Written(info, given);
            return;
        }

        _settled = MetadataPlanner.Settle(pdf20, info, baseInfo, given is not null, _packet, _given ? _basePacket : _packet, _given, output.Diagnostics);
        var written = _settled.InfoReplaced ? _settled.Info : Written(info, given);
        _basePacket = null;

        if (!_given && !_settled.EditsPacket && _claims == ConformanceClaims.None)
        {
            // The base's packet, which neither a claim nor the settling edits, is carried as it is (Collect): it is let go.
            (_packet, _bytes) = (null, default);
        }

        if (pdf20 && _claims.PdfAPart >= 4 && _pdfA is null && written is not null)
        {
            // PDF/A-4, whose files are PDF 2.0, admits no more than TrimmedForPdfA4 keeps: the dictionary is held until every
            // part is written and the claim settled (Finish), carried once every merge prepared the base (Collect). It is
            // carried whole, as the claim may yet fall: an object an entry the trim leaves out names is written all the same,
            // unnamed — bytes alone, which no reader follows, as an entry of /Info seldom names one.
            _pendingInfo = written;
            return;
        }

        output.Information = written;
    }

    /// <summary>
    /// Gives what PDF/A-4 admits of <paramref name="info"/> (ISO 19005-4, 6.1.3): no document information dictionary unless
    /// the output's catalog carries <c>/PieceInfo</c>, as the base's carried it (<see cref="RemainingKeysMerge"/>), and then
    /// its <c>/ModDate</c> alone; each other entry left out is reported. The settling gave the packet the dates.
    /// </summary>
    private static PdfDictionary? TrimmedForPdfA4(PdfDictionary info, bool pieceInfo, PdfDiagnostics diagnostics)
    {
        PdfDictionary? kept = null;

        if (pieceInfo && info.GetRaw(ModDate) is { } modified)
        {
            kept = new PdfDictionary(1);
            kept.Set(ModDate, modified);
        }

        var left = new List<string>();
        var others = 0;

        foreach (var (key, _) in info)
        {
            if (kept?.ContainsKey(key) == true)
            {
                continue;
            }

            // The nine entries are named; the keys of the base's own, which a hostile dictionary may hold by the million, counted.
            if (Known(key))
            {
                left.Add($"/{key.Value}");
            }
            else
            {
                others++;
            }
        }

        if (others > 0)
        {
            left.Add(others == 1 ? "one entry of its own" : string.Create(CultureInfo.InvariantCulture, $"{others} entries of its own"));
        }

        if (left.Count > 0)
        {
            diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.WriteMetadataMovedToXmp,
                $"PDF/A-4 admits {(pieceInfo ? "no entry of /Info but /ModDate" : "no /Info without a /PieceInfo in the catalog")}: {(left.Count == 1 ? left[0] : $"{string.Join(", ", left[..^1])} and {left[^1]}")} {(left.Count == 1 && others <= 1 ? "was" : "were")} left out of it, the packet holding the dates.");
        }

        return kept;
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.IsBase && _pendingInfo is not null)
        {
            _pendingInfo = part.Copier.Carry(_pendingInfo, part.Buffer) as PdfDictionary;
        }

        if (part.Source.IsBase && !_given && _unread is null && _claims == ConformanceClaims.None && _settled?.EditsPacket != true
            && part.Source.Catalog.GetRaw(PdfName.Metadata) is { } metadata)
        {
            _carried = part.Copier.Carry(metadata, part.Buffer) is not PdfNull and var carried ? carried : null;
        }
    }

    /// <inheritdoc/>
    public override void Finish(CatalogOutput output)
    {
        if (_unread is not null)
        {
            output.ReportWhole(
                PdfOperationCode.ConformanceClaimRemoved,
                $"The base's metadata claims {_unread} in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.");
            return;
        }

        var removed = new List<XmpSpan>();
        IReadOnlyList<XmpEdit> added = [];

        if (_settled is { } settled)
        {
            removed.AddRange(settled.Removed);
            added = settled.Added;
        }

        if (_given)
        {
            NotCarried(output);
        }

        if (_packet is not { } packet)
        {
            if (added.Count > 0)
            {
                Write(output, XmpPacketWriter.Create(added));
            }
            else if (_carried is not null)
            {
                output.Catalog.Set(PdfName.Metadata, _carried);
            }

            return;
        }

        if (_claims != ConformanceClaims.None)
        {
            if (_claims.PdfAPart > 0 && output.Settings.Unpacking?.Breaks(_claims.PdfAPart, _claims.PdfAConformance) is { } files)
            {
                _pdfA ??= (files, null);
            }

            Settle(output, packet, removed, added);
            WritePendingInfo(output);
            Remove(output, packet, _claims.PdfA, _pdfA, XmpPropertyInfo.PdfAIdentification, removed);
            Remove(output, packet, _claims.PdfUA, _pdfUA, XmpPropertyInfo.PdfUAIdentification, removed);
        }

        if (removed.Count == 0 && added.Count == 0)
        {
            if (_carried is not null)
            {
                output.Catalog.Set(PdfName.Metadata, _carried);
            }
            else
            {
                Write(output, _bytes.Span);
            }

            return;
        }

        Write(output, XmpPacketWriter.Edit(packet, removed, added));
    }

    /// <summary>
    /// Records the first reason the packet's claims no longer hold for the output, where the parts left them standing: its
    /// output intents, its layers, its structure, its embedded files, a destination a split made, the version it is written in; for PDF/UA, the packet's title the settling
    /// of the two forms takes out (ISO 14289-1, 7.1), <paramref name="removed"/> and <paramref name="added"/> its edits.
    /// </summary>
    private void Settle(CatalogOutput output, XmpPacket packet, List<XmpSpan> removed, IReadOnlyList<XmpEdit> added)
    {
        // The output's structure tree is a reference to what a merge wrote, which only the output's numbers name.
        var tagged = output.Catalog.ContainsKey(PdfName.StructTreeRoot) && IsMarked(output.Catalog);

        if (_claims.PdfAPart > 0 && _pdfA is null)
        {
            _pdfA = intents.Conflicted ? ("the output intents conflict", intents.ConflictPart)
                : intents.ProfilesDiffer ? ("the output intents name two profiles", intents.ProfilesPart)
                : _claims.PdfAPart >= 2 && layers.PdfABreak is { } layered ? (layered, null)
                : _claims.PdfANeedsTags && !tagged ? ("the output carries no logical structure", null)
                : _claims is { PdfAPart: 4, PdfAConformance: "F" } && !attachments.HoldsFiles ? ("the output's name dictionary has no embedded files, which this level asks for (ISO 19005-4, 6.9)", null)
                : attachments.OriginalsBreak(_claims.PdfAPart, _claims.PdfAConformance) is { } original ? original
                : output.Version >= 20 && _claims.PdfAPart < 4 ? ("the output is written in PDF 2.0, which this part of PDF/A does not admit", null)
                : null;
        }

        if (_claims.PdfUAPart > 0 && _pdfUA is null)
        {
            _pdfUA = !tagged ? ("the output carries no logical structure", null)
                : layers.PdfUABreak is { } unnamed ? (unnamed, null)
                : _claims.PdfUAPart == 2 && destinations.PdfUA2Break is { } unstructured ? (unstructured, null)
                : output.Version >= 20 && _claims.PdfUAPart < 2 ? ("the output is written in PDF 2.0, which PDF/UA-1 does not admit", null)
                : _settled is not null && TitleTakenOut(packet, removed, added) ? ("the document information given takes out the title (dc:title), which PDF/UA asks for", null)
                : null;
        }
    }

    /// <summary>
    /// Whether the settling takes out the title <paramref name="packet"/> held, in whatever form and language: every place of
    /// it among <paramref name="removed"/>, and none given in <paramref name="added"/>. A packet whose title the settling
    /// leaves, empty or none, is the input's, whose claim M06 does not repair.
    /// </summary>
    private static bool TitleTakenOut(XmpPacket packet, List<XmpSpan> removed, IReadOnlyList<XmpEdit> added)
    {
        foreach (var edit in added)
        {
            if (edit.Property.Property == XmpProperty.Title)
            {
                return false;
            }
        }

        // The settling takes every place of a property out, or none: the first tells, a packet holding its title a million
        // times over searched once.
        var spans = packet.SpansOf(XmpProperty.Title);
        return spans.Count > 0 && removed.Contains(spans[0]);
    }

    /// <summary>
    /// Writes the document information dictionary held for a PDF/A-4 claim: trimmed to what PDF/A-4 admits where the claim
    /// holds, whole where it fell; its number given to the trailer (<see cref="CatalogOutput.InformationId"/>).
    /// </summary>
    private void WritePendingInfo(CatalogOutput output)
    {
        if (_pendingInfo is not { } info)
        {
            return;
        }

        _pendingInfo = null;

        if ((_pdfA is null ? TrimmedForPdfA4(info, output.Catalog.ContainsKey(PieceInfo), output.Diagnostics) : info) is { } written)
        {
            var id = output.Writer.Reserve();
            output.Writer.WriteObject(id, written, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
            output.InformationId = id;
        }
    }

    /// <summary>Reports each claim the base makes that the caller's packet, which stands in for the base's, does not.</summary>
    private void NotCarried(CatalogOutput output)
    {
        var claims = _baseClaims ?? _baseScanned;

        if (claims?.PdfA is { } pdfA && _claims.PdfAPart == 0)
        {
            output.Report(PdfOperationCode.ConformanceClaimRemoved, $"The base's {pdfA} claim was not carried: the metadata the options give stands in for the base's, and makes no PDF/A claim.", _baseReported);
        }

        if (claims?.PdfUA is { } pdfUA && _claims.PdfUAPart == 0)
        {
            output.Report(PdfOperationCode.ConformanceClaimRemoved, $"The base's {pdfUA} claim was not carried: the metadata the options give stands in for the base's, and makes no PDF/UA claim.", _baseReported);
        }
    }

    /// <summary>Writes <paramref name="data"/> as the output's metadata stream, unfiltered, as PDF/A asks.</summary>
    private static void Write(CatalogOutput output, ReadOnlySpan<byte> data)
    {
        var dictionary = new PdfDictionary(2);
        dictionary.Set(PdfName.Type, PdfName.Metadata);
        dictionary.Set(PdfName.Subtype, Xml);
        var id = output.Writer.Reserve();
        output.Writer.WriteStream(id, dictionary, data);
        output.Catalog.Set(PdfName.Metadata, PdfObjectCopier.Own(id));
    }

    /// <summary>
    /// Whether the output's two forms of metadata are settled: written in PDF 2.0, or either form the caller's — never in a
    /// document pages are inserted into, which its save settles.
    /// </summary>
    private static bool Settles(CatalogOutput output) =>
        !output.InPlace && (output.Version >= 20 || output.Settings.Information is not null || output.Settings.Metadata is not null);

    /// <summary>Whether <paramref name="key"/> is one of the nine entries the packet has an equivalent for.</summary>
    private static bool Known(PdfName key)
    {
        foreach (var property in XmpPropertyInfo.All)
        {
            if (property.Key == key)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The dictionary written where the settling changed none: <paramref name="info"/>, but the caller's left with nothing, which is none.</summary>
    private static PdfDictionary? Written(PdfDictionary? info, PdfDictionary? given) => given is { Count: 0 } ? null : info;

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

        AddClaims(packet, schema, removed);
    }

    /// <summary>Adds the places of the properties of <paramref name="schema"/>, an identification schema, to <paramref name="removed"/>.</summary>
    internal static void AddClaims(XmpPacket packet, string schema, List<XmpSpan> removed)
    {
        foreach (var property in packet.Claims)
        {
            if (property.Namespace == schema)
            {
                removed.Add(property.Span);
            }
        }
    }

    /// <summary>A document's metadata as it reads: what no write changes.</summary>
    /// <param name="Bytes">The packet's bytes, as they decoded.</param>
    /// <param name="Scanned">What a scan of the bytes finds they claim, where there is no packet.</param>
    /// <param name="Packet">The packet; null where its bytes do not parse, or did not decode whole.</param>
    /// <param name="Reason">Why there is no packet; null where there is one.</param>
    internal sealed record Read(ReadOnlyMemory<byte> Bytes, ConformanceClaims Scanned, XmpPacket? Packet = null, string? Reason = null)
    {
        /// <summary>
        /// Reads the metadata <paramref name="stream"/> holds, of <paramref name="document"/>'s catalog; <paramref name="guards"/>
        /// as <see cref="ConformanceClaims.Decode"/> takes them.
        /// </summary>
        public static Read Of(PdfDocument document, PdfStream stream, PdfDiagnostics? guards = null)
        {
            var bytes = ConformanceClaims.Decode(stream, out var whole, guards);
            document.SplitReads?.CountMetadata(bytes.Length);
            var reason = "its data does not decode whole";

            return (whole ? XmpPacketReader.Read(bytes.Span, out reason) : null) is { } packet
                ? new Read(bytes, ConformanceClaims.None, Packet: packet)
                : new Read(bytes, new ConformanceClaims(PdfAClaim.Part(bytes.Span), PdfUAPart: PdfAClaim.Part(bytes.Span, PdfAClaim.PdfUANamespace)), Reason: reason);
        }
    }
}
