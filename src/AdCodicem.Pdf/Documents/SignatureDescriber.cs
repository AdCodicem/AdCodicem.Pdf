using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Describes each signature <see cref="SignatureFinder"/> finds in a document's file: its kind, the names and text its
/// dictionary writes, its byte range as read, where its <c>/Contents</c> lies, and its coverage.
/// </summary>
internal static class SignatureDescriber
{
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");
    private static readonly PdfName SubFilter = PdfName.Get("SubFilter");
    private static readonly PdfName SigningTime = PdfName.Get("M");
    private static readonly PdfName DocTimeStamp = PdfName.Get("DocTimeStamp");
    private static readonly PdfName Rfc3161 = PdfName.Get("ETSI.RFC3161");

    /// <summary>
    /// Describes the signatures of <paramref name="document"/>'s file — read as the file holds it, the change set aside —,
    /// in the order <see cref="SignatureFinder.Search"/> finds them: a unit of the reader's monitor a node of the field tree,
    /// then a check a signature. An entry of <c>/Perms</c> under another key than <c>/DocMDP</c>, <c>/UR3</c> or <c>/UR</c>
    /// names no signature the specification defines, and is not described.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="revisions">Where each revision of its file ends.</param>
    /// <param name="nodes">The nodes of the field tree entered.</param>
    public static List<PdfSignatureInfo> Describe(PdfDocument document, RevisionBoundaries revisions, out long nodes)
    {
        using var sink = new DescribingSink(document.Reader, revisions);
        nodes = SignatureFinder.Search(document.Catalog, sink, document.Reader, document.Trailer.GetRaw(PdfName.Root) as PdfReference);
        return sink.Described;
    }

    /// <inheritdoc cref="Describe(PdfDocument, RevisionBoundaries, out long)"/>
    public static List<PdfSignatureInfo> Describe(PdfDocument document, RevisionBoundaries revisions) => Describe(document, revisions, out _);

    private static PdfSignatureInfo DescribeOne(
        PdfFileReader reader,
        FoundSignature signature,
        PdfDictionary dictionary,
        RevisionBoundaries revisions,
        SignaturePermissionReader permissions,
        RevisionViews views)
    {
        var encrypted = reader.IsEncrypted;
        var filter = dictionary.GetName(PdfName.Filter)?.Value;
        var subFilter = dictionary.GetName(SubFilter);
        var kind = KindOf(signature, dictionary, subFilter);
        var signingTime = encrypted ? null : dictionary.GetText(SigningTime);
        var form = ReadRange(dictionary.GetRaw(ByteRange), out var ranges);
        var id = signature.Reference?.Id;
        var written = signature.Reference ?? signature.Container;
        var place = PlaceOf(reader, written, out var position);

        if (place == SignaturePlace.InFile && form == SignatureRangeForm.Integers)
        {
            position = PlaceInSignedRevision(reader, revisions, views, ranges, written!.Id, position);
        }

        var bytes = place == SignaturePlace.InFile
            ? SignatureBytes.Locate(reader.Source, position, written!.Id, signature.Path, reader.Guard.Bound(PdfLimit.Object))
            : default;
        var coverage = SignatureCoverage.Decide(
            form, ranges, place, bytes, signature.IsLegacyUsageRights && kind == PdfSignatureKind.UsageRights, reader.Source, revisions, out var revision);

        return new PdfSignatureInfo(
            encrypted ? null : NameWithin(reader, signature, position),
            kind,
            filter,
            subFilter?.Value,
            signingTime,
            Array.AsReadOnly(ranges.Length <= PdfSignatureInfo.MaxByteRangeKept ? ranges : ranges[..PdfSignatureInfo.MaxByteRangeKept]),
            ranges.Length,
            bytes.Status == SignatureBytesStatus.Located ? bytes.Contents : null,
            coverage,
            revision,
            permissions.Read(signature, dictionary, position),
            id);
    }


    /// <summary>
    /// The name of the field a signature was found at, when its strings take no more bytes than one object may
    /// (<see cref="PdfReaderLimits.MaxObjectLength"/>): a tree whose fields share one long partial name could otherwise make
    /// one far longer than the file. Past the guard, it is reported and the name left out.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The guard was reached and the document opened to throw on one.</exception>
    private static FieldNameLink? NameWithin(PdfFileReader reader, FoundSignature signature, long position)
    {
        var name = signature.Name;
        var bound = reader.Guard.Bound(PdfLimit.Object);

        if (name is null || name.Weight <= bound)
        {
            return name;
        }

        reader.Guard.Reach(
            PdfLimit.Object,
            null,
            string.Create(CultureInfo.InvariantCulture, $"The qualified name of {signature.Describe()} takes {name.Weight} bytes, past the {bound} one object may take: it is left out of the signature's description."),
            position);
        return null;
    }

    /// <summary>
    /// The kind of a signature: a certification when <c>/Perms /DocMDP</c> names it, usage rights when <c>/Perms /UR3</c> or
    /// <c>/UR</c> does, a document time stamp when its dictionary says so by its type or its subfilter, an approval otherwise.
    /// </summary>
    private static PdfSignatureKind KindOf(FoundSignature signature, PdfDictionary dictionary, PdfName? subFilter)
    {
        if (signature.IsDocMdp)
        {
            return PdfSignatureKind.Certification;
        }

        if (signature.IsUsageRights || signature.IsLegacyUsageRights)
        {
            return PdfSignatureKind.UsageRights;
        }

        return DocTimeStamp.Equals(dictionary.GetName(PdfName.Type)) || Rfc3161.Equals(subFilter)
            ? PdfSignatureKind.DocumentTimestamp
            : PdfSignatureKind.Approval;
    }

    /// <summary>
    /// Reads a <c>/ByteRange</c> in one pass: its integers when it is a direct array of direct integers, nothing otherwise. Its
    /// count is what the parser admitted, under <see cref="PdfReaderLimits.MaxObjectLength"/>; no value read sizes anything.
    /// </summary>
    private static SignatureRangeForm ReadRange(PdfObject? value, out long[] ranges)
    {
        ranges = [];

        if (value is null or PdfNull)
        {
            return SignatureRangeForm.Absent;
        }

        if (value is not PdfArray array)
        {
            return SignatureRangeForm.Other;
        }

        var integers = new long[array.Count];
        var names = false;
        var others = false;

        for (var i = 0; i < array.Count; i++)
        {
            switch (array[i])
            {
                case PdfInteger integer:
                    integers[i] = integer.Value;
                    break;
                case PdfName:
                    names = true;
                    break;
                default:
                    others = true;
                    break;
            }
        }

        if (names)
        {
            return SignatureRangeForm.HoldsName;
        }

        if (others)
        {
            return SignatureRangeForm.Other;
        }

        ranges = integers;
        return SignatureRangeForm.Integers;
    }

    /// <summary>
    /// Where the object that holds the signature dictionary — the dictionary itself, or the object it is written direct in —
    /// is written: in the file at <paramref name="position"/>, the header's offset added, when the index places it there; in
    /// an object stream; or nowhere to lex — no such object, or one the index does not place.
    /// </summary>
    private static SignaturePlace PlaceOf(PdfFileReader reader, PdfReference? reference, out long position)
    {
        position = -1;

        if (reference is null || !reader.Index.TryGet(reference.Id.Number, out var entry))
        {
            return SignaturePlace.Direct;
        }

        switch (entry.Kind)
        {
            case XRefEntryKind.Regular:
                position = entry.Offset + reader.HeaderOffset;
                return SignaturePlace.InFile;
            case XRefEntryKind.Compressed:
                return SignaturePlace.InObjectStream;
            default:
                return SignaturePlace.Direct;
        }
    }

    /// <summary>
    /// Where the revision the range ends in places the object that holds the signature dictionary, when the newest definition,
    /// at <paramref name="newest"/>, lies past that revision's end: a later revision rewrote it, which ISO 32000 permits though
    /// it discourages it, and the signed revision's gap lies over the definition that revision held (#713). The newest
    /// otherwise, and where no revision ends past the covered bytes, its view cannot be opened, or its index does not place
    /// the object in the file.
    /// </summary>
    /// <remarks>
    /// The view reads that revision's sections alone, under the listing's token; it is opened only for such a rewrite, which
    /// no known producer writes, and once a listing for each revision (<paramref name="views"/>), so that the listing costs
    /// each revision's index once at most, however many signatures its ranges end in.
    /// </remarks>
    private static long PlaceInSignedRevision(
        PdfFileReader reader, RevisionBoundaries revisions, RevisionViews views, long[] ranges, PdfObjectId id, long newest)
    {
        var length = reader.Source.Length;

        if (ranges.Length < 2 || revisions.Revisions is not { } list || ranges[^2] < 0 || ranges[^1] < 0
            || ranges[^2] > length || ranges[^1] > length - ranges[^2])
        {
            return newest;
        }

        var covered = ranges[^2] + ranges[^1];

        for (var i = 0; i < revisions.Ends.Count && i < list.Count; i++)
        {
            var end = revisions.Ends[i];

            if (end < covered)
            {
                continue;
            }

            // The newest definition lies within the revision the range ends in: no later revision rewrote it.
            if (newest < end)
            {
                return newest;
            }

            return views.Get(i, list[i], reader.Monitor) is { } placed
                && placed.Index.TryGet(id.Number, out var entry) && entry.Kind == XRefEntryKind.Regular
                ? entry.Offset + placed.HeaderOffset
                : newest;
        }

        return newest;
    }

    /// <summary>
    /// The views of the revisions a listing opened, each opened once and disposed of with the listing: a revision whose view
    /// could not be opened is not tried again.
    /// </summary>
    private sealed class RevisionViews : IDisposable
    {
        private readonly Dictionary<int, PdfDocument?> _opened = new(SeededComparer.Instance);

        /// <summary>The view of <paramref name="revision"/>, the <paramref name="index"/>th, opened at its first request; null when it cannot be.</summary>
        public PdfFileReader? Get(int index, PdfRevision revision, OperationMonitor monitor)
        {
            if (!_opened.TryGetValue(index, out var view))
            {
                try
                {
                    view = revision.OpenUnder(monitor);
                }
                catch (Diagnostics.PdfFormatException)
                {
                    // The revision's own bytes hold no PDF object the view could open: the newest definition is all there is.
                    view = null;
                }

                _opened.Add(index, view);
            }

            return view?.Reader;
        }

        public void Dispose()
        {
            foreach (var view in _opened.Values)
            {
                view?.Dispose();
            }
        }
    }

    /// <summary>The sink that describes each signature as it is found.</summary>
    private sealed class DescribingSink(PdfFileReader reader, RevisionBoundaries revisions) : SignatureSink, IDisposable
    {
        private readonly SignaturePermissionReader _permissions = new(reader.IsEncrypted, reader.Guard);
        private readonly RevisionViews _views = new();

        public List<PdfSignatureInfo> Described { get; } = [];

        public override void Take(FoundSignature signature, PdfDictionary dictionary)
        {
            if (signature.InField || signature.IsDocMdp || signature.IsUsageRights || signature.IsLegacyUsageRights)
            {
                reader.Monitor.Check();
                Described.Add(DescribeOne(reader, signature, dictionary, revisions, _permissions, _views));
            }
        }

        public void Dispose() => _views.Dispose();
    }
}
