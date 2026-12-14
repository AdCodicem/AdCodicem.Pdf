using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfAttachmentCollection"/>
public sealed class PdfAttachmentCollection : IPdfAttachmentCollection
{
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName AFRelationship = PdfName.Get("AFRelationship");
    private static readonly PdfName Annots = PdfName.Annots;
    private static readonly PdfName CheckSum = PdfName.Get("CheckSum");
    private static readonly PdfName CreationDate = PdfName.Get("CreationDate");
    private static readonly PdfName Desc = PdfName.Get("Desc");
    private static readonly PdfName Dos = PdfName.Get("DOS");
    private static readonly PdfName EF = PdfName.Get("EF");
    private static readonly PdfName EmbeddedFile = PdfName.Get("EmbeddedFile");
    private static readonly PdfName EmbeddedFiles = PdfName.Get("EmbeddedFiles");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName FileAttachment = PdfName.Get("FileAttachment");
    private static readonly PdfName Filespec = PdfName.Get("Filespec");
    private static readonly PdfName FS = PdfName.Get("FS");
    private static readonly PdfName Mac = PdfName.Get("Mac");
    private static readonly PdfName ModDate = PdfName.Get("ModDate");
    private static readonly PdfName Params = PdfName.Get("Params");
    private static readonly PdfName RF = PdfName.Get("RF");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Unix = PdfName.Get("Unix");

    private readonly PdfDocument _document;

    /// <summary>The file specifications whose related files were reported, so that a listing made again reports none twice.</summary>
    private readonly FileSet _reportedRelated = new();

    /// <summary>The embedded files whose streamed decoding reported a fault, so that reading one again reports none twice.</summary>
    private readonly HashSet<PdfStreamData> _reportedFaults = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the entries the tree's walk left out were reported, so that a tree read again reports none twice.</summary>
    private bool _reportedTree;

    /// <summary>The objects holding the parameters of the files added, which their copy fills as it writes them.</summary>
    private readonly HashSet<PdfObjectId> _addedParameters = [];

    private List<PdfAttachment>? _listed;
    private Dictionary<PdfAttachment, Place>? _places;
    private int _version = -1;

    internal PdfAttachmentCollection(PdfDocument document) => _document = document;

    /// <summary>Gets how many attachments the document holds.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    public int Count => List().Count;

    /// <summary>Gives the attachments as the document lists them now; an edit made during the enumeration lists them anew for the next.</summary>
    /// <returns>An enumerator over the attachments.</returns>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    public IEnumerator<PdfAttachment> GetEnumerator() => List().GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public PdfAttachment? Find(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        foreach (var attachment in List())
        {
            if (attachment.Level == PdfAttachmentLevel.Document && string.Equals(attachment.Key, key, StringComparison.Ordinal))
            {
                return attachment;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var catalogId = CatalogId();
        var catalog = Catalog();
        var pairs = Tree(catalog);
        var key = Key(spec, pairs);

        return Edit(() =>
        {
            var file = WriteFile(spec, spec.Relationship);
            pairs.Add((key, file));
            pairs.Sort(static (left, right) => NameTreeWriter.Compare(left.Key, right.Key));
            WriteTree(catalogId, pairs);

            if (spec.Relationship is not null)
            {
                EditArray(new Place(catalogId), AF, array => array.Add(file));
            }

            return Listed(file.Id, PdfAttachmentLevel.Document);
        });
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfPageIndex page, PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var held = _document.Pages[page];

        if (held.Id is not { } id || _document.GetObject(id) is not PdfDictionary)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page {page} is no page object of its own, and holds no file: repair the document's page tree first."));
        }

        return Edit(() =>
        {
            var file = WriteFile(spec, spec.Relationship ?? PdfAssociatedFileRelationship.Unspecified);
            EditArray(new Place(id), AF, array => array.Add(file));
            return Listed(file.Id, PdfAttachmentLevel.Page);
        });
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfObjectId annotation, PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (!Annotated(annotation))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Object {annotation} is no annotation a page's /Annots lists."),
                nameof(annotation));
        }

        return Edit(() =>
        {
            var file = WriteFile(spec, spec.Relationship ?? PdfAssociatedFileRelationship.Unspecified);
            EditArray(new Place(annotation), AF, array => array.Add(file));
            return Listed(file.Id, PdfAttachmentLevel.Annotation);
        });
    }

    /// <inheritdoc/>
    public PdfAttachment Replace(PdfAttachment attachment, PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        ArgumentNullException.ThrowIfNull(spec);
        var (listed, place) = Locate(attachment);
        var relationship = spec.Relationship ?? listed.Relationship;

        if (listed.IsAssociated)
        {
            relationship ??= PdfAssociatedFileRelationship.Unspecified;
        }

        return Edit(() =>
        {
            var file = WriteFile(spec, relationship);

            if (listed.Level == PdfAttachmentLevel.Document && listed.Key is not null)
            {
                var catalogId = CatalogId();
                var pairs = Tree(Catalog());

                var at = Pair(pairs, listed);

                if (at >= 0)
                {
                    pairs[at] = (pairs[at].Key, file);
                }

                WriteTree(catalogId, pairs);
            }

            if (listed.IsAssociated)
            {
                EditArray(place, AF, array => Swap(array, listed, file));
            }
            else if (listed.Level == PdfAttachmentLevel.Page)
            {
                // A FileAttachment annotation: its object, or the page's /Annots that holds it directly.
                EditHolder(listed.Annotation is { } annotation ? new Place(annotation) : place, held => held.Set(FS, file));
            }

            return Listed(file.Id, listed.Level);
        });
    }

    /// <inheritdoc/>
    public void Remove(PdfAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        var (listed, place) = Locate(attachment);

        _ = Edit(() =>
        {
            if (listed.Level == PdfAttachmentLevel.Document && listed.Key is not null)
            {
                var pairs = Tree(Catalog());
                var at = Pair(pairs, listed);

                if (at >= 0)
                {
                    pairs.RemoveAt(at);
                }

                WriteTree(CatalogId(), pairs);
            }

            if (listed.IsAssociated)
            {
                EditArray(place, AF, array => Swap(array, listed, null));
            }
            else if (listed.Level == PdfAttachmentLevel.Page)
            {
                // A FileAttachment annotation: the page no longer lists it.
                EditArray(place with { Annotation = -1 }, Annots, array => array.RemoveAt(place.Annotation));
            }

            return listed;
        });
    }

    /// <summary>Gives the attachments, listed again when the document changed since they were.</summary>
    internal List<PdfAttachment> List()
    {
        _document.ThrowIfDisposed();

        if (_listed is not null && _version == _document.ChangeVersion)
        {
            return _listed;
        }

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: its attachments' names and bytes need the file key, which the library cannot use yet.");
        }

        var listing = new Listing(this);
        listing.Walk();
        _listed = listing.Attachments;
        _places = listing.Places;
        _version = _document.ChangeVersion;
        return _listed;
    }

    /// <summary>Finds in the listing the attachment the caller gave, whichever listing it came from, and where it is held.</summary>
    private (PdfAttachment Listed, Place Place) Locate(PdfAttachment attachment)
    {
        var list = List();

        if (!ReferenceEquals(attachment.Collection, this))
        {
            throw new ArgumentException("The attachment belongs to another document.", nameof(attachment));
        }

        // The attachment itself first; else one of an earlier listing, at the indexes it had where two are alike.
        PdfAttachment? found = null;
        var best = -1;

        foreach (var listed in list)
        {
            if (ReferenceEquals(listed, attachment))
            {
                return (listed, _places![listed]);
            }

            var score = (listed.Position == attachment.Position ? 1 : 0) + (listed.Slot == attachment.Slot ? 1 : 0);

            if (score > best && Same(listed, attachment))
            {
                found = listed;
                best = score;
            }
        }

        return found is not null
            ? (found, _places![found])
            : throw new ArgumentException("The document no longer lists the attachment: it was removed, or replaced.", nameof(attachment));
    }

    /// <summary>
    /// Tells whether an attachment of an earlier listing is <paramref name="listed"/>: the same level, owner and key — its
    /// bytes —, and the same file specification: the same object, or, for one written directly, the same name and embedded
    /// file in the same holder, the dictionary itself copied by any edit of what holds it. An annotation written directly
    /// in its page is known by its index there; one of its own by its object.
    /// </summary>
    private static bool Same(PdfAttachment listed, PdfAttachment earlier) =>
        listed.Level == earlier.Level && listed.Page == earlier.Page && listed.Annotation == earlier.Annotation
        && listed.IsAssociated == earlier.IsAssociated && SameKey(listed.TreeKey, earlier.TreeKey)
        && (listed.Id is { } id
            ? id == earlier.Id
            : earlier.Id is null && listed.Holder == earlier.Holder && (listed.Annotation is not null || listed.Slot == earlier.Slot)
                && string.Equals(listed.FileName, earlier.FileName, StringComparison.Ordinal)
                && EmbeddedId(listed.FileSpecification) == EmbeddedId(earlier.FileSpecification));

    private static bool SameKey(PdfString? left, PdfString? right) =>
        left is null ? right is null : right is not null && left.Bytes.Span.SequenceEqual(right.Bytes.Span);

    /// <summary>The object of the file a specification embeds, which tells two written directly under one name apart.</summary>
    private static PdfObjectId? EmbeddedId(PdfDictionary specification) =>
        specification.GetDictionary(EF) is { } embedded && (embedded.GetRaw(F) ?? embedded.GetRaw(UF)) is PdfReference stream
            ? stream.Id
            : null;

    /// <summary>Makes an edit of several objects one: undone whole when any part of it throws.</summary>
    private PdfAttachment Edit(Func<PdfAttachment> edit)
    {
        var mark = _document.MarkChanges();

        try
        {
            return edit();
        }
        catch
        {
            _document.RestoreChanges(mark);
            _listed = null;
            throw;
        }
    }

    /// <summary>
    /// Gives the attachment the listing made after an edit holds for file specification <paramref name="id"/>: at
    /// <paramref name="level"/>, or, for an array several holders name, listed at the first, at that one's.
    /// </summary>
    private PdfAttachment Listed(PdfObjectId id, PdfAttachmentLevel level)
    {
        PdfAttachment? elsewhere = null;

        foreach (var attachment in List())
        {
            if (attachment.Id == id)
            {
                if (attachment.Level == level)
                {
                    return attachment;
                }

                elsewhere ??= attachment;
            }
        }

        // Only an edit the listing cannot see ends here: a catalog no edit reached, an array of files a page names as its annotations.
        return elsewhere ?? throw new InvalidOperationException("The attachment written is not listed: the document's structure keeps it out of reach.");
    }

    /// <summary>The catalog's identifier, which an edit at the document's level writes; refused when the trailer holds it directly.</summary>
    private PdfObjectId CatalogId() =>
        _document.Trailer.GetRaw(PdfName.Root) is PdfReference root && _document.GetObject(root.Id) is PdfDictionary
            ? root.Id
            : throw new InvalidOperationException("The document's trailer gives no catalog object an edit can reach: repair the document first.");

    private PdfDictionary Catalog() => _document.Catalog ?? new PdfDictionary(0);

    /// <summary>
    /// Reads the <c>/EmbeddedFiles</c> name tree of <paramref name="catalog"/>, the document's, into its pairs: each key once,
    /// with the value it is first met with. What the walk left out is reported, once for the document
    /// (<see cref="PdfDiagnosticCode.AttachmentTreeEntriesIgnored"/>).
    /// </summary>
    /// <exception cref="OperationCanceledException">The document's operation was canceled.</exception>
    internal List<(PdfString Key, PdfObject Value)> Tree(PdfDictionary catalog)
    {
        var pairs = NameTreeReader.Read(_document, catalog.GetDictionary(PdfName.Names)?.GetRaw(EmbeddedFiles), out var faults);

        if (!faults.IsClean && !_reportedTree)
        {
            _reportedTree = true;
            _document.Diagnostics.Record(
                PdfDiagnosticSeverity.Warning,
                PdfDiagnosticCode.AttachmentTreeEntriesIgnored,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The embedded files' name tree holds {faults.Keys} key(s) met again, {faults.Pairs} pair(s) whose key is no string and {faults.Nodes} node(s) met again or no dictionary: the files they name are not listed, and a change to the tree writes them no more."));
        }

        return pairs;
    }

    /// <summary>Gives the key <paramref name="spec"/> takes, renamed or refused as it asks when the tree holds it.</summary>
    private static PdfString Key(PdfAttachmentSpec spec, List<(PdfString Key, PdfObject Value)> pairs)
    {
        var text = spec.Key ?? spec.FileName;
        var held = new HashSet<string>(pairs.Count, StringComparer.Ordinal);

        foreach (var (key, _) in pairs)
        {
            _ = held.Add(key.ToText());
        }

        if (!held.Contains(text))
        {
            return PdfString.FromText(text);
        }

        if (spec.Collision == PdfAttachmentCollision.Refuse)
        {
            throw new ArgumentException($"The document holds an attachment under the key {text} already.", nameof(spec));
        }

        // The tree's keys bound the search: past their count, one suffix at least names nothing.
        for (var suffix = 2; ; suffix++)
        {
            var renamed = string.Create(CultureInfo.InvariantCulture, $"{text}~{suffix}");

            if (!held.Contains(renamed))
            {
                return PdfString.FromText(renamed);
            }
        }
    }

    /// <summary>
    /// Adds the objects of an attached file — its stream, then its parameters, then its file specification — and gives the
    /// reference to the file specification. The stream is numbered below its parameters, which an incremental update writes
    /// after it, once the stream has counted their values (<see cref="AttachmentContent"/>).
    /// </summary>
    private PdfReference WriteFile(PdfAttachmentSpec spec, PdfAssociatedFileRelationship? relationship)
    {
        var parameters = new PdfDictionary(4);

        if (spec.CreationDate is { } created)
        {
            parameters.Set(CreationDate, Date(created));
        }

        if (spec.ModificationDate is { } modified)
        {
            parameters.Set(ModDate, Date(modified));
        }

        var content = new AttachmentContent(spec.Content, spec.Compress, parameters);
        var dictionary = new PdfDictionary(4);
        dictionary.Set(PdfName.Type, EmbeddedFile);

        if (spec.MimeType is { } mime)
        {
            dictionary.Set(PdfName.Subtype, PdfName.FromText(mime));
        }

        if (spec.Compress)
        {
            dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        }

        var stream = _document.AddObject(new PdfStream(new PdfDictionary(0), content));
        var parametersReference = _document.AddObject(parameters);
        _ = _addedParameters.Add(parametersReference.Id);
        dictionary.Set(Params, parametersReference);
        _document.SetObject(stream.Id, new PdfStream(dictionary, content));

        var name = PdfString.FromText(spec.FileName);
        var specification = new PdfDictionary(6);
        specification.Set(PdfName.Type, Filespec);
        specification.Set(F, name);
        specification.Set(UF, name);

        if (spec.Description is { } description)
        {
            specification.Set(Desc, PdfString.FromText(description));
        }

        var embedded = new PdfDictionary(2);
        embedded.Set(F, stream);
        embedded.Set(UF, stream);
        specification.Set(EF, embedded);

        if (relationship is { } related)
        {
            specification.Set(AFRelationship, PdfName.FromText(related.Value));
        }

        return _document.AddObject(specification);
    }

    /// <summary>Writes a date as ISO 32000 writes one, to the second, with its offset.</summary>
    private static PdfString Date(DateTimeOffset date)
    {
        var offset = (int)date.Offset.TotalMinutes;
        return new PdfString(System.Text.Encoding.ASCII.GetBytes(
            new MetadataDate(date.Year, date.Month, date.Day, date.Hour, date.Minute, date.Second, offset).ToPdf()));
    }

    /// <summary>Tells whether object <paramref name="id"/> holds the parameters of a file added, still empty until its copy.</summary>
    internal bool IsAddedParameters(PdfObjectId id) => _addedParameters.Contains(id);

    /// <summary>
    /// Writes the <c>/EmbeddedFiles</c> name tree anew over <paramref name="pairs"/>, sorted, into the catalog's <c>/Names</c>;
    /// an empty tree removes the key.
    /// </summary>
    private void WriteTree(PdfObjectId catalogId, List<(PdfString Key, PdfObject Value)> pairs)
    {
        PdfReference? root = null;

        if (pairs.Count > 0)
        {
            root = _document.AddObject(NameTreeWriter.Build(pairs, _document.AddObject));
        }

        var catalog = (PdfDictionary)_document.GetObject(catalogId);

        if (catalog.GetRaw(PdfName.Names) is PdfReference names && _document.GetObject(names.Id) is PdfDictionary shared)
        {
            var copy = shared.Clone();
            Place(copy, root);
            _document.SetObject(names.Id, copy);
            return;
        }

        var edited = catalog.Clone();
        var own = edited.GetRaw(PdfName.Names) as PdfDictionary ?? new PdfDictionary(1);
        Place(own, root);

        if (own.Count > 0)
        {
            edited.Set(PdfName.Names, own);
        }
        else
        {
            _ = edited.Remove(PdfName.Names);
        }

        _document.SetObject(catalogId, edited);

        static void Place(PdfDictionary names, PdfReference? root)
        {
            if (root is null)
            {
                _ = names.Remove(EmbeddedFiles);
            }
            else
            {
                names.Set(EmbeddedFiles, root);
            }
        }
    }

    /// <summary>
    /// Gives the index of the pair of <paramref name="pairs"/> that holds <paramref name="listed"/>: its key, the same bytes,
    /// which the tree holds once, and its file specification — the same object, or one written there directly; -1 where
    /// none does.
    /// </summary>
    private static int Pair(List<(PdfString Key, PdfObject Value)> pairs, PdfAttachment listed)
    {
        for (var i = 0; i < pairs.Count; i++)
        {
            var (key, value) = pairs[i];

            if (SameKey(key, listed.TreeKey)
                && (listed.Id is { } id ? value is PdfReference reference && reference.Id == id : value is not PdfReference))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Puts <paramref name="file"/> in place of every entry of <paramref name="array"/> that is <paramref name="listed"/>'s file
    /// — each reference to its object, or the one it was written as directly —, or removes them for null.
    /// </summary>
    private static void Swap(PdfArray array, PdfAttachment listed, PdfReference? file)
    {
        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (!(listed.Id is { } id ? array[i] is PdfReference reference && reference.Id == id : i == listed.Position))
            {
                continue;
            }

            if (file is null)
            {
                array.RemoveAt(i);
            }
            else
            {
                array.Set(i, file);
            }
        }
    }

    /// <summary>Tells whether a page's <c>/Annots</c> lists object <paramref name="annotation"/>.</summary>
    private bool Annotated(PdfObjectId annotation)
    {
        if (_document.GetObject(annotation) is not PdfDictionary)
        {
            return false;
        }

        // An array of annotations that is an object of its own is looked through once, however many pages name it.
        var walked = new HashSet<PdfObjectId>();

        foreach (var (page, _) in Pages())
        {
            var raw = page.Dictionary.GetRaw(Annots);

            if ((raw is PdfReference held && !walked.Add(held.Target())) || raw.AsArray() is not { } annotations)
            {
                continue;
            }

            for (var i = 0; i < annotations.Count; i++)
            {
                if (annotations[i] is PdfReference reference && reference.Target() == annotation)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Gives the pages that are objects of their own, each once, at the first index the page tree gives it, however many times
    /// it names it.
    /// </summary>
    private IEnumerable<(PdfPage Page, PdfObjectId Id)> Pages()
    {
        var pages = _document.Pages;
        var walked = new HashSet<PdfObjectId>();

        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[(PdfPageIndex)index];

            if (page.Id is { } id && !page.IsStandIn && walked.Add(id))
            {
                yield return (page, id);
            }
        }
    }

    /// <summary>Changes the dictionary at <paramref name="place"/> in a writable copy recorded in the change set.</summary>
    private void EditHolder(Place place, Action<PdfDictionary> change)
    {
        if (place.Annotation < 0)
        {
            var holder = ((PdfDictionary)_document.GetObject(place.Holder)).Clone();
            change(holder);
            _document.SetObject(place.Holder, holder);
            return;
        }

        // An annotation written directly in its page's /Annots: changed in a copy of the array that holds it.
        EditArray(place with { Annotation = -1 }, Annots, annotations => change((PdfDictionary)annotations[place.Annotation]));
    }

    /// <summary>
    /// Changes the array under <paramref name="key"/> of the dictionary at <paramref name="place"/> — an object of its own, or
    /// one the dictionary holds, made when there is none — in a writable copy recorded in the change set.
    /// </summary>
    private void EditArray(Place place, PdfName key, Action<PdfArray> change)
    {
        var holder = place.Annotation < 0
            ? (PdfDictionary)_document.GetObject(place.Holder)
            : (PdfDictionary)((PdfDictionary)_document.GetObject(place.Holder)).GetArray(Annots)!.Resolved(place.Annotation);

        // An array that is an object of its own, at the end of the chain of references the holder names, is edited there.
        if (holder.GetRaw(key) is PdfReference reference && reference.Target() is var target && _document.GetObject(target) is PdfArray shared)
        {
            var copy = shared.Clone();
            change(copy);
            _document.SetObject(target, copy);
            return;
        }

        // An array written in its holder that the change empties goes with its key.
        EditHolder(place, dictionary =>
        {
            var array = dictionary.GetRaw(key) as PdfArray ?? new PdfArray(1);
            change(array);

            if (array.Count > 0)
            {
                dictionary.Set(key, array);
            }
            else
            {
                _ = dictionary.Remove(key);
            }
        });
    }

    /// <summary>
    /// Where an attachment is held: the object whose dictionary holds it — the catalog, a page, an annotation of its own — or,
    /// for an annotation written directly in a page's <c>/Annots</c>, the page and the annotation's index there. For a
    /// <c>FileAttachment</c> annotation, the page, and the annotation's index in its <c>/Annots</c>.
    /// </summary>
    private readonly record struct Place(PdfObjectId Holder, int Annotation = -1);

    /// <summary>
    /// File specifications, each told from another by its object's identifier, or, for one written directly where it is held,
    /// by its dictionary's identity.
    /// </summary>
    private sealed class FileSet
    {
        private readonly HashSet<PdfObjectId> _objects = [];
        private readonly HashSet<PdfDictionary> _direct = new(ReferenceEqualityComparer.Instance);

        public bool Add(PdfObject value, PdfDictionary specification) =>
            value is PdfReference reference ? _objects.Add(reference.Id) : _direct.Add(specification);

        public bool Contains(PdfObject value, PdfDictionary specification) =>
            value is PdfReference reference ? _objects.Contains(reference.Id) : _direct.Contains(specification);
    }

    /// <summary>One walk over the document's attachments, in the order the collection gives them.</summary>
    private sealed class Listing(PdfAttachmentCollection collection)
    {
        private readonly PdfDocument _document = collection._document;

        /// <summary>The arrays of files or annotations that are objects of their own, each walked once, at its first holder.</summary>
        private readonly HashSet<PdfObjectId> _arrays = [];

        /// <summary>The annotations of their own, each listed once, at the first page that lists it.</summary>
        private readonly HashSet<PdfObjectId> _annotations = [];

        public List<PdfAttachment> Attachments { get; } = [];

        public Dictionary<PdfAttachment, Place> Places { get; } = new(ReferenceEqualityComparer.Instance);

        public void Walk()
        {
            Document();

            foreach (var (page, id) in collection.Pages())
            {
                Page(page, id);
            }
        }

        private void Document()
        {
            var catalog = _document.Catalog;

            if (catalog is null || _document.Trailer.GetRaw(PdfName.Root) is not PdfReference root)
            {
                return;
            }

            var place = new Place(root.Id);
            var tree = collection.Tree(catalog);
            var entries = Entries(catalog.GetRaw(AF));
            var associated = new FileSet();
            var keyed = new FileSet();

            foreach (var (value, specification, _) in entries)
            {
                _ = associated.Add(value, specification);
            }

            // Each key is listed, two keys naming one file specification as two attachments, as readers list them.
            foreach (var (key, value) in tree)
            {
                if (value.Resolve() is PdfDictionary specification)
                {
                    _ = keyed.Add(value, specification);
                    Add(value, specification, PdfAttachmentLevel.Document, null, null, key, associated.Contains(value, specification), place);
                }
            }

            foreach (var (value, specification, position) in entries)
            {
                if (!keyed.Contains(value, specification))
                {
                    Add(value, specification, PdfAttachmentLevel.Document, null, null, null, associated: true, place, position);
                }
            }
        }

        private void Page(PdfPage page, PdfObjectId id)
        {
            var place = new Place(id);

            foreach (var (value, specification, position) in Entries(page.Dictionary.GetRaw(AF)))
            {
                Add(value, specification, PdfAttachmentLevel.Page, page.Index, null, null, associated: true, place, position);
            }

            if (Walked(page.Dictionary.GetRaw(Annots)) is not { } annotations)
            {
                return;
            }

            for (var i = 0; i < annotations.Count; i++)
            {
                if (annotations.Resolved(i) is not PdfDictionary annotation)
                {
                    continue;
                }

                // An annotation of its own is known by the object its chain of references ends at, and listed once.
                var annotationId = annotations[i] is PdfReference reference ? reference.Target() : (PdfObjectId?)null;

                if (annotationId is { } own && !_annotations.Add(own))
                {
                    continue;
                }

                if (annotation.GetName(PdfName.Subtype) == FileAttachment && annotation.GetRaw(FS) is { } fileRaw
                    && fileRaw.Resolve() is PdfDictionary file)
                {
                    Add(fileRaw, file, PdfAttachmentLevel.Page, page.Index, annotationId, null, associated: false, new Place(id, i));
                }

                var held = annotationId is { } target ? new Place(target) : new Place(id, i);

                foreach (var (value, specification, position) in Entries(annotation.GetRaw(AF)))
                {
                    Add(value, specification, PdfAttachmentLevel.Annotation, page.Index, annotationId, null, associated: true, held, position);
                }
            }
        }

        /// <summary>
        /// Gives the file specifications an <c>/AF</c> array lists, each once, with its index there; none from an array of its
        /// own walked already.
        /// </summary>
        private List<(PdfObject Value, PdfDictionary Specification, int Position)> Entries(PdfObject? raw)
        {
            var entries = new List<(PdfObject, PdfDictionary, int)>();

            if (Walked(raw) is not { } array)
            {
                return entries;
            }

            var seen = new FileSet();

            for (var i = 0; i < array.Count; i++)
            {
                if (array[i].Resolve() is PdfDictionary specification && seen.Add(array[i], specification))
                {
                    entries.Add((array[i], specification, i));
                }
            }

            return entries;
        }

        /// <summary>
        /// Gives the array <paramref name="raw"/> names: written in its holder, or an object of its own — at the end of a chain
        /// of references — not walked yet, so that an array many holders name lists its entries once, not once a holder.
        /// </summary>
        private PdfArray? Walked(PdfObject? raw) =>
            raw is PdfReference reference && !_arrays.Add(reference.Target()) ? null : raw.AsArray();

        private void Add(
            PdfObject value,
            PdfDictionary specification,
            PdfAttachmentLevel level,
            PdfPageIndex? page,
            PdfObjectId? annotation,
            PdfString? key,
            bool associated,
            Place place,
            int position = -1)
        {
            var stream = Content(specification);
            var parameters = stream?.Dictionary.GetDictionary(Params);
            var text = key?.ToText();
            var relationship = specification.GetName(AFRelationship) is { } name && PdfAssociatedFileRelationship.TryCreate(name.Value, out var related)
                ? related
                : (PdfAssociatedFileRelationship?)null;

            if (specification.ContainsKey(RF) && collection._reportedRelated.Add(value, specification))
            {
                _document.Diagnostics.Record(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.AttachmentRelatedFilesIgnored,
                    $"The file specification of {Name(specification) ?? text ?? "an attachment"} gives related files (/RF), which are read as absent.");
            }

            var attachment = new PdfAttachment(specification, () => AttachmentReading.Open(_document, stream!, collection._reportedFaults))
            {
                Level = level,
                Page = page,
                Annotation = annotation,
                Key = text,
                TreeKey = key,
                Id = value is PdfReference reference ? reference.Id : null,
                IsAssociated = associated,
                FileName = Name(specification) ?? text ?? string.Empty,
                Description = specification.GetRaw(Desc).AsString()?.ToText(),
                MimeType = stream?.Dictionary.GetName(PdfName.Subtype)?.Value,
                Size = parameters.GetRaw(PdfName.Size).AsInteger() is >= 0 and var size ? size : null,
                CreationDate = DateOf(parameters, CreationDate),
                ModificationDate = DateOf(parameters, ModDate),
                CheckSum = parameters.GetRaw(CheckSum).AsString()?.Bytes ?? ReadOnlyMemory<byte>.Empty,
                Relationship = relationship,
                HasContent = stream is not null,
                Collection = collection,
                Holder = place.Holder,
                Slot = place.Annotation,
                Position = value is PdfReference ? -1 : position,
            };

            Attachments.Add(attachment);
            Places.Add(attachment, place);
        }

        /// <summary>The embedded file: <c>/EF</c>'s <c>/F</c>, which every reader takes, or its <c>/UF</c>.</summary>
        private static PdfStream? Content(PdfDictionary specification) =>
            specification.GetDictionary(EF) is { } embedded ? embedded.GetRaw(F).AsStream() ?? embedded.GetRaw(UF).AsStream() : null;

        private static string? Name(PdfDictionary specification)
        {
            foreach (var key in (ReadOnlySpan<PdfName>)[UF, F, Unix, Mac, Dos])
            {
                if (specification.GetRaw(key).AsString() is { } name)
                {
                    return name.ToText();
                }
            }

            return null;
        }

        private static DateTimeOffset? DateOf(PdfDictionary? parameters, PdfName key)
        {
            if (parameters.GetRaw(key).AsString() is not { } text || !MetadataDate.TryParsePdf(text.ToText(), out var date))
            {
                return null;
            }

            try
            {
                return new DateTimeOffset(
                    Math.Max(date.Year, 1),
                    Math.Max(date.Month, 1),
                    Math.Max(date.Day, 1),
                    Math.Max(date.Hour, 0),
                    Math.Max(date.Minute, 0),
                    Math.Max(date.Second, 0),
                    TimeSpan.FromMinutes(date.Offset ?? 0));
            }
            catch (ArgumentOutOfRangeException)
            {
                // A day the month does not have, an offset past 14 hours: no moment.
                return null;
            }
        }
    }
}
