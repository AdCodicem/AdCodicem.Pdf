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
        var sink = new DescribingSink(document.Reader, () => revisions);
        nodes = SignatureFinder.Search(document.Catalog, sink, document.Reader, document.Trailer.GetRaw(PdfName.Root) as PdfReference);
        sink.Finish();
        return sink.Described;
    }

    /// <inheritdoc cref="Describe(PdfDocument, RevisionBoundaries, out long)"/>
    public static List<PdfSignatureInfo> Describe(PdfDocument document, RevisionBoundaries revisions) => Describe(document, revisions, out _);

    /// <summary>
    /// Describes the signatures as <see cref="Describe(PdfDocument, RevisionBoundaries, out long)"/> does, reading where the
    /// revisions end only when a first signature is found: a validation of an unsigned document reads no history.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="revisions">Reads where each revision of its file ends; called once at most.</param>
    public static List<PdfSignatureInfo> Describe(PdfDocument document, Func<RevisionBoundaries> revisions)
    {
        var sink = new DescribingSink(document.Reader, revisions);
        SignatureFinder.Search(document.Catalog, sink, document.Reader, document.Trailer.GetRaw(PdfName.Root) as PdfReference);
        sink.Finish();
        return sink.Described;
    }

    private static PdfSignatureInfo DescribeOne(
        PdfFileReader reader,
        FoundSignature signature,
        PdfDictionary dictionary,
        RevisionBoundaries revisions,
        SignaturePermissionReader permissions,
        RevisionDefinitions definitions,
        out Revisit? revisit)
    {
        var encrypted = reader.IsEncrypted;
        var filter = dictionary.GetName(PdfName.Filter)?.Value;
        var subFilter = dictionary.GetName(SubFilter);
        var kind = KindOf(signature, dictionary, subFilter);
        var signingTime = encrypted ? null : dictionary.GetText(SigningTime);
        var form = ReadRange(dictionary.GetRaw(ByteRange), out var ranges);
        var id = signature.Reference?.Id;
        var written = signature.Reference ?? signature.Container;
        var place = PlaceOf(reader, written, out var position, out var objectStream);

        var legacy = signature.IsLegacyUsageRights && kind == PdfSignatureKind.UsageRights;

        var bytes = place == SignaturePlace.InFile
            ? SignatureBytes.Locate(reader.Source, position, written!.Id, signature.Path, reader.Guard.Bound(PdfLimit.Object))
            : default;

        // A dictionary a later revision wrote again is lexed where the revision its range ends with placed it (#713): asked
        // for now, found once the walk is done, in one reading of the sections every such signature needs.
        revisit = null;

        // The newest definition — of the object, or of the object that holds it written direct — lies past the end of that
        // revision when a later one wrote it: where its dictionary was lexed, past the white space and comments the reader
        // passes over before a header (#749), or where the object stream that holds it is written (#744).
        var newest = place switch
        {
            SignaturePlace.InFile => bytes.Dictionary.Length > 0 ? bytes.Dictionary.Offset : position,
            SignaturePlace.InObjectStream => ObjectStreamPosition(reader, objectStream),
            _ => -1,
        };

        // A newest definition placed in the file or in an object stream is that of an object written there; the revision a
        // range ends with is one whose end is known.
        if (newest >= 0 && form == SignatureRangeForm.Integers
            && SignatureCoverage.RevisionEnding(ranges, reader.Source, revisions) is { } ending
            && newest >= revisions.Ends[ending])
        {
            revisit = new Revisit(written!.Id, signature.Path, ranges, legacy, ending);
            definitions.Want(written!.Id, ending);
        }

        var coverage = SignatureCoverage.Decide(form, ranges, place, bytes, legacy, reader.Source, revisions, out var revision, out var defect);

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
            id)
        {
            Defect = defect,
            PlaceDefect = defect is SignatureCoverageDefect.InObjectStream or SignatureCoverageDefect.WrittenApart ? defect : SignatureCoverageDefect.None,
            Position = position,
            InField = signature.InField,
        };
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
    internal static PdfSignatureKind KindOf(FoundSignature signature, PdfDictionary dictionary, PdfName? subFilter) =>
        KindInPermissions(signature) ?? KindOf(dictionary.GetName(PdfName.Type), subFilter);

    /// <summary>
    /// The kind of a signature, as <see cref="KindOf(FoundSignature, PdfDictionary, PdfName?)"/> gives it, its dictionary's
    /// <c>/Type</c> given as <paramref name="type"/>, read as the caller reads names.
    /// </summary>
    internal static PdfSignatureKind KindOf(FoundSignature signature, PdfName? type, PdfName? subFilter) =>
        KindInPermissions(signature) ?? KindOf(type, subFilter);

    /// <summary>The kind the catalog's <c>/Perms</c> gives a signature, whatever its dictionary says; null when it names it as neither.</summary>
    private static PdfSignatureKind? KindInPermissions(FoundSignature signature) =>
        signature.IsDocMdp ? PdfSignatureKind.Certification
        : signature.IsUsageRights || signature.IsLegacyUsageRights ? PdfSignatureKind.UsageRights
        : null;

    /// <summary>The kind the entries of a signature's dictionary give it.</summary>
    private static PdfSignatureKind KindOf(PdfName? type, PdfName? subFilter) =>
        DocTimeStamp.Equals(type) || Rfc3161.Equals(subFilter)
            ? PdfSignatureKind.DocumentTimestamp
            : PdfSignatureKind.Approval;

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
    /// an object stream, numbered <paramref name="objectStream"/>; or nowhere to lex — no such object, or one the index does
    /// not place.
    /// </summary>
    private static SignaturePlace PlaceOf(PdfFileReader reader, PdfReference? reference, out long position, out int objectStream)
    {
        position = -1;
        objectStream = -1;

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
                objectStream = entry.ObjectStreamNumber;
                return SignaturePlace.InObjectStream;
            default:
                return SignaturePlace.Direct;
        }
    }

    /// <summary>
    /// Where object stream <paramref name="objectStream"/> is written in the file, the header's offset added, past the white
    /// space and comments the reader passes over before its header (#749) as far as one header's reach.
    /// </summary>
    /// <remarks>
    /// A stream the index places nowhere in the file — free, compressed or absent, its entry's offset 0 — lies at the header,
    /// before every revision's end: no object in it can be read, and none is placed past a signed revision.
    /// </remarks>
    private static long ObjectStreamPosition(PdfFileReader reader, int objectStream)
    {
        _ = reader.Index.TryGet(objectStream, out var stream);
        var position = stream.Offset + reader.HeaderOffset;
        using var window = reader.Source.GetWindow(position, PdfFileReader.HeaderNumberReach);
        return position + new PdfLexer(window.Memory.Span).Read().Start;
    }

    /// <summary>What a signature whose dictionary a later revision wrote again needs to be decided where its revision placed it.</summary>
    private readonly record struct Revisit(PdfObjectId Id, string[] Path, long[] Ranges, bool Legacy, int Ending);

    /// <summary>The sink that describes each signature as it is found.</summary>
    private sealed class DescribingSink(PdfFileReader reader, Func<RevisionBoundaries> revisions) : SignatureSink
    {
        private readonly SignaturePermissionReader _permissions = new(reader.IsEncrypted, reader.Guard);
        private RevisionBoundaries? _revisions;
        private RevisionDefinitions? _definitions;

        /// <summary>Gets where each revision ends, read when a first signature asks.</summary>
        private RevisionBoundaries Revisions => _revisions ??= revisions();

        /// <summary>Gets the definitions the signatures a later revision wrote again need, made when a first signature asks.</summary>
        private RevisionDefinitions Definitions => _definitions ??= new(reader, Revisions);

        /// <summary>The signatures whose dictionary a later revision wrote again, where they are in the list.</summary>
        private readonly List<(int Index, Revisit Revisit)> _revisits = [];

        /// <summary>
        /// Places each signature a later revision wrote again where the revision its range ends with placed it, and decides its
        /// coverage there: the sections all of them need are read once.
        /// </summary>
        public void Finish()
        {
            if (_revisits.Count == 0)
            {
                return;
            }

            Definitions.Resolve();

            foreach (var (index, revisit) in _revisits)
            {
                reader.Monitor.Check();

                if (!Definitions.TryGet(revisit.Id, revisit.Ending, out var entry))
                {
                    continue;
                }

                var (place, position) = entry.Kind == XRefEntryKind.Regular ? (SignaturePlace.InFile, entry.Offset) : (SignaturePlace.InObjectStream, -1L);
                var bytes = place == SignaturePlace.InFile
                    ? SignatureBytes.Locate(reader.Source, position, revisit.Id, revisit.Path, reader.Guard.Bound(PdfLimit.Object))
                    : default;
                // A definition there that cannot be lexed — a row a few bytes off, which the reader would have moved — leaves the
                // newest one's description.
                if (place == SignaturePlace.InFile && bytes.Status == SignatureBytesStatus.NotFound)
                {
                    continue;
                }

                var coverage = SignatureCoverage.Decide(
                    SignatureRangeForm.Integers, revisit.Ranges, place, bytes, revisit.Legacy, reader.Source, Revisions, out var revision, out var defect);
                Described[index] = Described[index].WithCoverage(
                    bytes.Status == SignatureBytesStatus.Located ? bytes.Contents : null, coverage, revision, defect, position);
            }
        }

        /// <summary>Each indirect signature described, by number: where it is in the list, and what the walk found of it.</summary>
        private readonly Dictionary<PdfObjectId, (int Index, FoundSignature Signature)> _indirect = [];

        public List<PdfSignatureInfo> Described { get; } = [];

        public override void Take(FoundSignature signature, PdfDictionary dictionary)
        {
            if (signature.InField || signature.IsDocMdp || signature.IsUsageRights || signature.IsLegacyUsageRights)
            {
                reader.Monitor.Check();
                Described.Add(DescribeOne(reader, signature, dictionary, Revisions, _permissions, Definitions, out var revisit));

                if (revisit is { } asked)
                {
                    _revisits.Add((Described.Count - 1, asked));
                }

                if (signature.Reference is { } reference)
                {
                    _indirect[reference.Id] = (Described.Count - 1, signature);
                }
            }
        }

        public override void TakeLock(PdfObjectId value, PdfObject fieldLock)
        {
            if (!_indirect.TryGetValue(value, out var described))
            {
                return;
            }

            // A lock already held — the same lock reached again, through another field or a node the walk enters again — gives
            // the permissions back unchanged: the reader keeps an indirect lock and a union it already made.
            reader.Monitor.Check();
            var info = Described[described.Index];
            var position = PlaceOf(reader, described.Signature.Reference, out var at, out _) == SignaturePlace.InFile ? at : -1;
            var permissions = _permissions.AddLock(info.Permissions, fieldLock, described.Signature, position);

            if (!ReferenceEquals(permissions, info.Permissions))
            {
                Described[described.Index] = info.WithPermissions(permissions);
            }
        }
    }
}
