using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The signatures of a document whose pages an assembly copies, found before a byte is written (M06, slice 10): what the
/// copy leaves out, what the policies refuse, and what the report names.
/// </summary>
/// <remarks>
/// <para>
/// Found by M04's walk (<see cref="SignatureFinder.Search"/>), which needs no cryptography and reads no revision: the values of
/// the signature fields, and what <c>/Perms</c> names. A signature covers the bytes of the file it was made in, and a document
/// made of copied pages is new bytes, so every value found is left out of the copy, whether it signed bytes or is a
/// placeholder a signing tool has not filled: a value written as an object of its own by its number — every reference to
/// it is then written as nothing, its field's <c>/V</c> and any other —, one written direct in its field by that field's
/// <c>/V</c>. A value written direct in a field itself written direct, which ISO 32000 forbids twice — a signature field's
/// value and a kid are both indirect references (ISO 32000-1, 12.7.3.1 and 12.7.4.5) —, has no object the copy could
/// rebuild: the copy leaves it out where the field writes its own <c>/FT</c> as the name <c>/Sig</c>, as it leaves out every
/// such field's value (<see cref="PdfObjectCopier"/>); where the field inherits its type, the value stays, covering no byte
/// of the document written, and its entry says so (<see cref="Signature.Removed"/>).
/// </para>
/// <para>
/// The form's field tree is the document's, found once for every part that gives it (<see cref="Find"/>). The signature
/// widgets a part's pages hold that the tree does not reach — the widgets of a signed contract whose pages an earlier tool
/// split or merged, dropping the form — are the part's own (<see cref="OnPages"/>): a widget whose <c>/FT</c>, its own or
/// one a field above it gives, is <c>/Sig</c>, and that holds a value, its own or one such a field hands down, left out and
/// reported as a field's is.
/// </para>
/// <para>
/// A part is signed when one of its signature fields or widgets holds a value that signed bytes (<see cref="SignedRanges"/>),
/// and certified when <c>/Perms /DocMDP</c> names one that did: a placeholder signs nothing a copy could void.
/// </para>
/// </remarks>
internal sealed class PartSignatures : SignatureSink
{
    private static readonly PdfName SubFilter = PdfName.Get("SubFilter");
    private static readonly PdfName FieldType = PdfName.Get("FT");
    private static readonly PdfName SignatureType = PdfName.Get("Sig");
    private static readonly PdfName Value = PdfName.Get("V");
    private static readonly PdfName PartialName = PdfName.Get("T");

    /// <summary>What the scan knows of a widget's value: in a field, named by no <c>/Perms</c> entry.</summary>
    private static readonly FoundSignature Widget = new(inField: true, PermissionKeys.None);

    /// <summary>
    /// The bytes of a field's qualified name, or of a widget's partial name, a message quotes, decoded: 1 KB, an even count. An
    /// internal bound, as it changes no object read or written, only how much of a longer name a report entry quotes.
    /// </summary>
    internal const int MaxQuotedNameBytes = 1024;

    /// <summary>What the field walk reads its values through, for the walk alone (<see cref="Find"/>); null otherwise.</summary>
    private Reads? _search;

    /// <summary>
    /// Gets the signatures of a part none of which the copy leaves out: the document pages are inserted into (#1038), whose
    /// signatures stay where they are.
    /// </summary>
    public static PartSignatures None { get; } = new();

    private PartSignatures()
    {
        Values = [];
        DirectHolders = [];
        Fields = [];
    }

    /// <summary>Gives a part the signatures <paramref name="document"/>'s catalog holds, shared, and widgets of its own.</summary>
    private PartSignatures(PartSignatures document, PartSignatures? widgets = null)
    {
        Values = document.Values;
        DirectHolders = document.DirectHolders;
        Fields = document.Fields;
        Certification = document.Certification;
        Widgets = widgets?.Widgets ?? [];
        WidgetValues = widgets?.WidgetValues ?? [];
        WidgetHolders = widgets?.WidgetHolders ?? [];
    }

    /// <summary>Gets the signature dictionaries written as objects of their own: every reference to one is written as nothing.</summary>
    public List<PdfObjectId> Values { get; }

    /// <summary>Gets the fields whose <c>/V</c> is a signature dictionary written direct in them: their <c>/V</c> is left out.</summary>
    public List<PdfObjectId> DirectHolders { get; }

    /// <summary>Gets the values the signature fields hold, in the order of the field tree.</summary>
    public List<Signature> Fields { get; }

    /// <summary>Gets the certification — the signature <c>/Perms /DocMDP</c> names, when it signed bytes —, or null.</summary>
    public Signature? Certification { get; private set; }

    /// <summary>
    /// Gets the values the signature widgets of the part's pages hold that the field tree does not reach, in the order of the
    /// pages and their annotations.
    /// </summary>
    public List<Signature> Widgets { get; } = [];

    /// <summary>Gets the values of those widgets written as objects of their own: every reference to one is written as nothing.</summary>
    public List<PdfObjectId> WidgetValues { get; } = [];

    /// <summary>Gets those widgets written as objects of their own whose value is written direct in them: their <c>/V</c> is left out.</summary>
    public List<PdfObjectId> WidgetHolders { get; } = [];

    /// <summary>Gets a value indicating whether a signature field or widget holds a value that signed bytes.</summary>
    public bool IsSigned => FirstSigned() is not null;

    /// <summary>
    /// Finds the signatures <paramref name="document"/>'s catalog holds, as a copy of its pages reads them: under the walk
    /// and the operation already begun on its reader, its token checked as each node of the field tree is entered, and no
    /// progress reported.
    /// </summary>
    /// <param name="document">The document, its index settled.</param>
    /// <param name="reads">What the search of the document reads, shared by its parts and kept by none (<see cref="Reads"/>).</param>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A guard cut a read: a signature could have been missed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PartSignatures Find(PdfDocument document, Reads reads)
    {
        var found = new PartSignatures { _search = reads };
        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        var monitor = reader.Monitor;
        reader.Monitor = monitor.WithoutProgress();

        try
        {
            _ = SignatureFinder.Search(document.Catalog, found, reader, document.Trailer.GetRaw(PdfName.Root) as PdfReference);
        }
        finally
        {
            found._search = null;
            Restore(reader, monitor);
        }

        // A field the guard read as null may have held a signature the copy would then carry.
        DocumentRewriter.ThrowIfCut(reader, cuts);
        return found;
    }

    /// <summary>
    /// Gives the signatures of a part that copies <paramref name="pages"/> of <paramref name="document"/>, whose catalog's
    /// these are: the catalog's, shared, and the signature widgets the pages hold that the field tree does not reach, found
    /// under the walk and the operation already begun on the reader, its token checked as each page and each annotation is
    /// taken, and no progress reported.
    /// </summary>
    /// <remarks>
    /// An array of annotations pages share, an annotation arrays share, a value widgets share and a field above many widgets
    /// are read once, by the object their chain of references ends at: what is read follows the objects the file writes, not
    /// the pages or the widgets that name them.
    /// </remarks>
    /// <param name="document">The document, its index settled.</param>
    /// <param name="pages">The pages the part copies, counted from 0, each a page of the document.</param>
    /// <param name="reads">What the search of the document reads, shared by its parts and kept by none (<see cref="Reads"/>).</param>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A guard cut a read: a signature could have been missed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public PartSignatures OnPages(PdfDocument document, int[] pages, Reads reads)
    {
        var part = new PartSignatures(this);
        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        var monitor = reader.Monitor;
        reader.Monitor = monitor.WithoutProgress();

        try
        {
            var scan = new Scan(reader, reads);

            foreach (var index in pages)
            {
                reader.Monitor.Check();
                var page = document.Pages[(PdfPageIndex)index];

                if (page.IsStandIn || page.Dictionary.GetRaw(PdfName.Annots) is not { } raw ||
                    raw is PdfReference shared && !scan.Arrays.Add(reads.Ends.Of(shared)) || raw.Resolve() is not PdfArray annotations)
                {
                    continue;
                }

                for (var i = 0; i < annotations.Count; i++)
                {
                    reader.Monitor.Check();
                    var item = annotations[i];
                    var id = item is PdfReference reference ? reads.Ends.Of(reference) : default;

                    if ((id == default || scan.Annotations.Add(id)) && item.Resolve() is PdfDictionary annotation)
                    {
                        part.TakeWidget(annotation, id, scan);
                    }
                }
            }
        }
        finally
        {
            Restore(reader, monitor);
        }

        document.SplitReads?.CountSignatures(part.Widgets.Count);

        // An annotation the guard read as null may have been a widget whose value the copy would then carry.
        DocumentRewriter.ThrowIfCut(reader, cuts);
        return part;
    }

    /// <summary>
    /// Gives this document's signatures with the widgets <paramref name="part"/> found on its own pages: what a later part
    /// of a document held throughout takes, the catalog's being the first part's.
    /// </summary>
    public PartSignatures WithWidgetsOf(PartSignatures part) => ReferenceEquals(part, this) ? this : new PartSignatures(this, part);

    /// <inheritdoc/>
    public override void Take(FoundSignature signature, PdfDictionary dictionary)
    {
        var reads = _search!;
        var removed = true;

        if (signature.Reference is { } reference)
        {
            Values.Add(reference.Id);

            // Only what the form holds is the form's: a value /Perms alone names leaves a widget that holds it the part's own.
            if (signature.InField)
            {
                _ = reads.Known.Add(reference.Id);
            }
        }
        else if (signature.InField && signature.Container is { } field)
        {
            // The object the chain of references to the field ends at, which the copy writes with the value (#925).
            DirectHolders.Add(field.Target());
        }
        else
        {
            // A direct entry of /Perms goes with the catalog key, which no copy carries; a direct value in a direct field goes
            // where the field writes its type for the copy to see.
            removed = !signature.InField || signature.TypedByName;
        }

        if (signature.Holder is { } holder)
        {
            _ = reads.Known.Add(holder.Target());
        }

        var found = new Signature(
            signature.Name?.ToQualifiedName(FormFieldTree.QuotedLevels, MaxQuotedNameBytes),
            signature.Holder?.Id ?? signature.Reference?.Id,
            SignatureDescriber.KindOf(signature, reads.NameOf(dictionary.GetRaw(PdfName.Type)), reads.NameOf(dictionary.GetRaw(SubFilter))),
            reads.Ranges.IsSigned(dictionary),
            removed,
            signature.Describe());

        if (signature.InField)
        {
            Fields.Add(found);
        }

        if (signature.IsDocMdp && found.Signed && Certification is null)
        {
            Certification = found;
        }
    }

    /// <summary>Gives the first signature field or widget that holds a value that signed bytes, the fields first; null for none.</summary>
    public Signature? FirstSigned()
    {
        foreach (var found in Fields)
        {
            if (found.Signed)
            {
                return found;
            }
        }

        foreach (var found in Widgets)
        {
            if (found.Signed)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Takes <paramref name="annotation"/>, the object <paramref name="id"/> of the document or one written direct (default),
    /// when it is a signature widget the field tree does not reach: its <c>/FT</c> <c>/Sig</c>, its own or a field's above it,
    /// and its <c>/V</c> — its own, or, where it has none, one a field above it holds as an object of its own, as the field
    /// walk hands a value down — a dictionary no widget of the part took before.
    /// </summary>
    private void TakeWidget(PdfDictionary annotation, PdfObjectId id, Scan scan)
    {
        var reads = scan.Reads;
        var ownType = reads.NameOf(annotation.GetRaw(FieldType));

        if (id != default && reads.Known.Contains(id) || ownType is not null && !SignatureType.Equals(ownType))
        {
            return;
        }

        var own = reads.ValueOf(annotation.GetRaw(Value), out var hasValue);
        var above = annotation.GetRaw(PdfName.Parent) is { } parent ? scan.Above(parent) : default;
        var value = hasValue ? own : above.Value;

        if ((ownType ?? above.Type) is not { } type || !SignatureType.Equals(type) || value is null)
        {
            return;
        }

        var valueReference = value as PdfReference;
        var valueId = valueReference is null ? default : reads.Ends.Of(valueReference);

        // A value the field walk found is the form's, left out and reported there; one an earlier widget holds, or inherits,
        // was taken with it; one that is no dictionary is no value.
        if (valueReference is not null && (reads.Known.Contains(valueId) || !scan.Values.Add(valueId)) ||
            reads.Facts(value, valueId) is not var (kind, signed))
        {
            return;
        }

        var removed = true;

        if (valueReference is not null)
        {
            WidgetValues.Add(valueId);
        }
        else if (id != default)
        {
            WidgetHolders.Add(id);
        }
        else
        {
            // A direct value in a direct widget, which no object holds: the copy leaves it out where the widget writes its type.
            removed = PdfObjectCopier.HoldsSignatureValue(annotation);
        }

        var name = annotation.GetRaw(PartialName) is { } partial ? new FieldNameLink(reads.Partial(partial), above.Name) : above.Name;
        Widgets.Add(new Signature(
            name?.ToQualifiedName(FormFieldTree.QuotedLevels, MaxQuotedNameBytes),
            id != default ? id : valueReference is null ? null : valueId,
            kind,
            signed,
            removed,
            id != default ? $"the signature widget {id}" : "a signature widget written direct"));
    }

    /// <summary>Gives <paramref name="reader"/> back its <paramref name="monitor"/>, counting the checks made under the quiet one.</summary>
    private static void Restore(PdfFileReader reader, OperationMonitor monitor)
    {
        var checks = reader.Monitor.Checks;
        reader.Monitor = monitor;
        reader.Monitor.CountOn(checks);
    }

    /// <summary>
    /// What a field gives the widgets under it, its own entries or those of the fields above it: its field type, the value it
    /// hands down — one written as an object of its own, as the field walk hands one down (<see cref="SignatureFinder"/>) —,
    /// and its fully qualified name, each partial name kept cut past <see cref="MaxQuotedNameBytes"/> bytes.
    /// </summary>
    internal readonly record struct Inherited(PdfName? Type, PdfReference? Value, FieldNameLink? Name);

    /// <summary>
    /// What a field writes itself: its field type, the value it hands down and whether it writes one — a value written direct
    /// hands none down, and hides those above it —, and its partial name, when it writes one.
    /// </summary>
    internal readonly record struct Own(PdfName? Type, PdfReference? Value, bool HasValue, bool HasName, PdfString? Partial);

    /// <summary>
    /// What the search reads of a document, shared by its parts, each object read once by the one its chain of references
    /// ends at, so that what a value of the file many dictionaries name costs follows the file, not them: the names, the
    /// partial names, the values and what a value is, and what each field above a widget gives it. The caller that searches
    /// a document's parts holds it for the search alone: no signature found keeps it, nor a plan or a write that keeps them.
    /// </summary>
    internal sealed class Reads
    {
        private const byte Nothing = 0;
        private const byte Other = 1;

        private readonly Dictionary<PdfObjectId, PdfName?> _names = [];
        private readonly Dictionary<PdfObjectId, PdfString?> _partials = [];
        private readonly Dictionary<PdfObjectId, byte> _values = [];
        private readonly Dictionary<PdfObjectId, (PdfSignatureKind Kind, bool Signed)?> _facts = [];

        /// <summary>What each field climbed through gives the widgets under it; nothing for one whose climb is under way.</summary>
        private readonly Dictionary<PdfObjectId, Inherited> _fields = [];

        /// <summary>The fields one climb went through, each given what it gives once the climb ends.</summary>
        private readonly List<(PdfObjectId Id, Own Own)> _path = [];

        public ChainEnds Ends { get; } = new();

        /// <summary>Gets what tells a value that signed bytes from a placeholder, each range and integer read once.</summary>
        public SignedRanges Ranges { get; } = new();

        /// <summary>
        /// Gets the objects the field walk found — each field that holds a value and each value, by the object its chain of
        /// references ends at —: a widget a page lists that is one of them, or whose value is, is the form's.
        /// </summary>
        public HashSet<PdfObjectId> Known { get; } = [];

        /// <summary>Gives the name <paramref name="raw"/> is, or the one it refers to; null for none.</summary>
        public PdfName? NameOf(PdfObject? raw)
        {
            if (raw is not PdfReference reference)
            {
                return raw as PdfName;
            }

            var id = Ends.Of(reference);

            if (!_names.TryGetValue(id, out var name))
            {
                name = reference.Resolve() as PdfName;
                _names.Add(id, name);
            }

            return name;
        }

        /// <summary>
        /// Gives the string a partial name written as <paramref name="raw"/> is, as a message keeps it
        /// (<see cref="FieldNameLink.Kept"/>); null where it is no string.
        /// </summary>
        public PdfString? Partial(PdfObject raw)
        {
            if (raw is not PdfReference reference)
            {
                return raw is PdfString direct ? FieldNameLink.Kept(direct, MaxQuotedNameBytes) : null;
            }

            var id = Ends.Of(reference);

            if (!_partials.TryGetValue(id, out var text))
            {
                text = reference.Resolve() is PdfString read ? FieldNameLink.Kept(read, MaxQuotedNameBytes) : null;
                _partials.Add(id, text);
            }

            return text;
        }

        /// <summary>
        /// Gives the value a <c>/V</c> written as <paramref name="raw"/> gives, as the field walk reads one: null for none —
        /// absent, <c>null</c>, or a reference that reads as null, <paramref name="present"/> then false —, the value as written
        /// otherwise. An indirect one is read once to know it.
        /// </summary>
        public PdfObject? ValueOf(PdfObject? raw, out bool present)
        {
            present = false;

            if (raw is null or PdfNull)
            {
                return null;
            }

            if (raw is PdfReference reference)
            {
                var id = Ends.Of(reference);

                if (!_values.TryGetValue(id, out var known))
                {
                    known = reference.Resolve() is null or PdfNull ? Nothing : Other;
                    _values.Add(id, known);
                }

                if (known == Nothing)
                {
                    return null;
                }
            }

            present = true;
            return raw;
        }

        /// <summary>
        /// Gives what <paramref name="value"/>, the object <paramref name="id"/> or one written direct (default), is as a
        /// widget's signature: its kind and whether it signed bytes; null where it is no dictionary. An indirect one is read once.
        /// </summary>
        public (PdfSignatureKind Kind, bool Signed)? Facts(PdfObject value, PdfObjectId id)
        {
            if (id != default && _facts.TryGetValue(id, out var known))
            {
                return known;
            }

            known = value.Resolve() is PdfDictionary dictionary
                ? (SignatureDescriber.KindOf(Widget, NameOf(dictionary.GetRaw(PdfName.Type)), NameOf(dictionary.GetRaw(SubFilter))), Ranges.IsSigned(dictionary))
                : null;

            if (id != default)
            {
                _facts.Add(id, known);
            }

            return known;
        }

        /// <summary>
        /// Gives what the field <paramref name="reference"/> names gives the widgets under it, and the fields above it through
        /// <c>/Parent</c>: each climbed through once in the document, the token checked at each step; a direct
        /// <c>/Parent</c>, which ISO 32000 forbids, read for its own entries alone.
        /// </summary>
        public Inherited Field(PdfReference reference, ref OperationMonitor monitor)
        {
            PdfObject? above = reference;
            var top = default(Inherited);
            _path.Clear();

            while (above is PdfReference link)
            {
                monitor.Check();
                var id = Ends.Of(link);

                // A field climbed through before gives what it found; one under way closes a loop, which gives nothing.
                if (_fields.TryGetValue(id, out top))
                {
                    above = null;
                    break;
                }

                _fields.Add(id, default);
                var field = link.Resolve() as PdfDictionary;
                _path.Add((id, field is null ? default : Read(field)));
                above = field?.GetRaw(PdfName.Parent);
            }

            if (above is PdfDictionary direct)
            {
                top = Over(Read(direct), default);
            }

            for (var i = _path.Count - 1; i >= 0; i--)
            {
                var (id, own) = _path[i];
                top = Over(own, top);
                _fields[id] = top;
            }

            _path.Clear();
            return top;
        }

        /// <summary>Gives what <paramref name="field"/> writes itself, keeping none of its objects but a reference and a name cut.</summary>
        public Own Read(PdfDictionary field)
        {
            var value = ValueOf(field.GetRaw(Value), out var hasValue);
            var name = field.GetRaw(PartialName);
            return new Own(NameOf(field.GetRaw(FieldType)), value as PdfReference, hasValue, name is not null, name is null ? null : Partial(name));
        }

        /// <summary>Gives what a field that writes <paramref name="own"/> gives under the fields above it, which give <paramref name="above"/>.</summary>
        public static Inherited Over(Own own, Inherited above) => new(
            own.Type ?? above.Type,
            own.HasValue ? own.Value : above.Value,
            own.HasName ? new FieldNameLink(own.Partial, above.Name) : above.Name);
    }

    /// <summary>What the scan of a part's pages has read, each object by the one its chain of references ends at.</summary>
    private sealed class Scan(PdfFileReader reader, Reads reads)
    {
        /// <summary>Gets what the search of the document reads.</summary>
        public Reads Reads => reads;

        /// <summary>Gets the arrays of annotations read.</summary>
        public HashSet<PdfObjectId> Arrays { get; } = [];

        /// <summary>Gets the annotations read.</summary>
        public HashSet<PdfObjectId> Annotations { get; } = [];

        /// <summary>Gets the values the part's widgets hold that were taken.</summary>
        public HashSet<PdfObjectId> Values { get; } = [];

        /// <summary>
        /// Gives what a widget's <c>/Parent</c>, written as <paramref name="parent"/>, gives it: a field written as an object
        /// of its own and those above it, climbed through once in the document; a direct one, which ISO 32000 forbids, read for
        /// its own entries alone.
        /// </summary>
        public Inherited Above(PdfObject parent)
        {
            if (parent is PdfReference reference)
            {
                return reads.Field(reference, ref reader.Monitor);
            }

            return parent is PdfDictionary direct ? Reads.Over(reads.Read(direct), default) : default;
        }
    }

    /// <summary>A signature found.</summary>
    /// <param name="Name">The fully qualified name of its field or widget, cut as a message quotes it; null for none.</param>
    /// <param name="Object">Its field or widget, when indirect, else its dictionary, when indirect; null otherwise.</param>
    /// <param name="Kind">What it is for.</param>
    /// <param name="Signed">Whether it signed bytes, rather than being a placeholder.</param>
    /// <param name="Removed">Whether the copy leaves it out: all but a value written direct in a field or widget written direct the copy does not see as one.</param>
    /// <param name="Where">Where it stands, for a message that names no string of the file: <c>the signature field 4 0 R</c>.</param>
    internal readonly record struct Signature(string? Name, PdfObjectId? Object, PdfSignatureKind Kind, bool Signed, bool Removed, string Where);
}
