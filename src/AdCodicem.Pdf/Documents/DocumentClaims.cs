using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a document's metadata claims, with what its marks are judged by, read once until an edit changes either; and the taking out of a claim.</summary>
internal sealed class DocumentClaims(PdfDocument document)
{
    private static readonly PdfName OutputIntents = PdfName.Get("OutputIntents");
    private static readonly PdfName DestOutputProfile = PdfName.Get("DestOutputProfile");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName Lang = PdfName.Get("Lang");

    /// <summary>The output intents read past in search of PDF/A's: 64.</summary>
    /// <remarks>An internal bound: a file has one for each standard it holds to. A valid file whose PDF/A intent comes later reads as one without it, and a mark is refused, never let through.</remarks>
    private const int MaxIntents = 64;

    private readonly PdfDocument _document = document;
    private ((PdfObjectId?, PdfObject?) Key, ConformanceClaims Claims, bool Parses)? _read;

    /// <summary>What a document claims, and what its marks are judged by.</summary>
    /// <param name="Claims">The claims.</param>
    /// <param name="IntentComponents">How many components the colors of its PDF/A output intent's profile have; 0 where it has none.</param>
    /// <param name="StatesLanguage">Whether its catalog states the language of its text.</param>
    internal sealed record Found(ConformanceClaims Claims, int IntentComponents, bool StatesLanguage)
    {
        /// <summary>Gets what a document that claims nothing gives.</summary>
        public static Found None { get; } = new(ConformanceClaims.None, 0, false);

        /// <summary>Gets whether it claims anything.</summary>
        public bool Any => Claims.PdfAPart > 0 || Claims.PdfUAPart > 0;
    }

    /// <summary>Reads what the document claims.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A guard was reached decoding the metadata, and the document was opened to throw at one.</exception>
    public Found Read()
    {
        var catalog = _document.Catalog ?? new PdfDictionary(0);
        var claims = catalog.Get(PdfName.Metadata) is PdfStream stream ? Read(catalog, stream) : ConformanceClaims.None;
        return new Found(claims, claims.PdfAPart > 0 ? Intent(catalog) : 0, catalog.Get(Lang) is PdfString { Bytes.Length: > 0 });
    }

    /// <summary>
    /// Gives what tells <paramref name="document"/>'s metadata, <paramref name="stream"/>, from what an edit leaves of it: its object and the
    /// change the session recorded for it, which the reader's cache, giving another instance once it dropped one, leaves alike; one
    /// written directly in <paramref name="catalog"/>, by itself.
    /// </summary>
    public static (PdfObjectId? Id, PdfObject? Value) KeyOf(PdfDocument document, PdfDictionary catalog, PdfStream stream) =>
        catalog.GetRaw(PdfName.Metadata) is PdfReference reference && reference.Target() is var id
            ? (id, document.Changes is { } changes && changes.TryGet(id.Number, out var change) ? change.Value : null)
            : (null, stream);

    private ConformanceClaims Read(PdfDictionary catalog, PdfStream stream)
    {
        var key = KeyOf(_document, catalog, stream);

        if (_read is { } read && read.Key.Item1 == key.Id && ReferenceEquals(read.Key.Item2, key.Value))
        {
            return read.Claims;
        }

        // Most documents claim nothing, and pay the scan of their packet alone.
        var bytes = ConformanceClaims.Decode(stream, out var whole, _document.Diagnostics);
        var parses = false;
        var claims = new ConformanceClaims(PdfAClaim.Part(bytes.Span), PdfUAPart: PdfAClaim.Part(bytes.Span, PdfAClaim.PdfUANamespace));

        if (whole && claims != ConformanceClaims.None && XmpPacketReader.Read(bytes.Span, out _) is { } packet)
        {
            (claims, parses) = (ConformanceClaims.Of(packet), true);
        }

        _read = (key, claims, parses);
        return claims;
    }

    /// <summary>
    /// Gives what judges a mark by what the document claims, <see cref="ClaimJudge.None"/> where it claims nothing. It refuses what breaks a claim that cannot be taken out:
    /// one the catalog has to be written again for, where the trailer names no object that is the catalog.
    /// </summary>
    public ClaimJudge JudgeOf(PdfConformancePolicy policy) =>
        Read() is { Any: true } found
            ? new ClaimJudge(found, policy, isHeld: policy == PdfConformancePolicy.RemoveBrokenClaims && _document.Trailer.GetRaw(PdfName.Root) is not PdfReference && Late() is null)
            : ClaimJudge.None;

    /// <summary>
    /// Takes out the claims <paramref name="judge"/> found broken; and, where the mark <paramref name="draws"/> what the save alone knows, those a
    /// save could not take out (<see cref="Late"/>).
    /// </summary>
    public void Settle(ClaimJudge judge, bool draws)
    {
        if (draws && judge.Removes && Late() is null)
        {
            judge.Unforeseen();
        }

        if (judge.HasBroken)
        {
            Remove(judge);
        }
    }

    /// <summary>
    /// Gives the object of the metadata a save can write after the pages, without a claim one of them turned out to break: null where the
    /// catalog holds it directly, where its packet does not parse, or where it claims nothing.
    /// </summary>
    public PdfObjectId? Late() =>
        Read().Any && _read is { Parses: true } && _document.Catalog.GetRaw(PdfName.Metadata) is PdfReference reference ? reference.Target() : null;

    /// <summary>
    /// Takes out of the document's metadata the claims <paramref name="judge"/> found broken, and reports each; or the metadata out of the
    /// catalog, where its packet does not parse.
    /// </summary>
    private void Remove(ClaimJudge judge)
    {
        var catalog = _document.Catalog!;
        var held = catalog.GetRaw(PdfName.Metadata);
        var written = Without((PdfStream)held.Resolved()!, judge);

        if (written is not null && held is PdfReference reference)
        {
            _document.SetObject(reference.Target(), written);
        }
        else
        {
            var changed = catalog.Clone();

            if (written is null)
            {
                _ = changed.Remove(PdfName.Metadata);
            }
            else
            {
                changed.Set(PdfName.Metadata, written);
            }

            _document.SetObject(((PdfReference)_document.Trailer.GetRaw(PdfName.Root)!).Target(), changed);
        }

        foreach (var entry in judge.Entries(left: written is null))
        {
            _document.Report(entry);
        }
    }

    /// <summary>Gives <paramref name="stream"/>, metadata, without the claims <paramref name="judge"/> found broken; null where its packet does not parse.</summary>
    public PdfStream? Without(PdfStream stream, ClaimJudge judge)
    {
        if (MetadataMerge.Read.Of(_document, stream).Packet is not { } packet)
        {
            return null;
        }

        var removed = new List<XmpSpan>();

        if (judge.BrokenPdfA is not null)
        {
            MetadataMerge.AddClaims(packet, XmpPropertyInfo.PdfAIdentification, removed);
        }

        if (judge.BrokenPdfUA is not null)
        {
            MetadataMerge.AddClaims(packet, XmpPropertyInfo.PdfUAIdentification, removed);
        }

        return MetadataPlanner.Written(XmpPacketWriter.Edit(packet, removed, []), stream);
    }

    /// <summary>Gives how many components the profile of the catalog's first PDF/A output intent has: 1, 3 or 4, and 0 where there is none.</summary>
    private static int Intent(PdfDictionary catalog)
    {
        var intents = catalog.GetArray(OutputIntents);

        for (var i = 0; i < Math.Min(intents?.Count ?? 0, MaxIntents); i++)
        {
            if (intents![i].Resolve() is PdfDictionary intent && intent.Get(PdfName.Get("S")) is PdfName { Value: "GTS_PDFA1" }
                && intent.Get(DestOutputProfile) is PdfStream profile && profile.Dictionary.Get(N) is PdfInteger { Value: var components } && components is 1 or 3 or 4)
            {
                return (int)components;
            }
        }

        return 0;
    }
}
