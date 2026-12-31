using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfAttachmentCollection"/>
public sealed class PdfAttachmentCollection : IPdfAttachmentCollection
{
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName AFRelationship = PdfName.Get("AFRelationship");
    private static readonly PdfName Annot = PdfName.Get("Annot");
    private static readonly PdfName Annots = PdfName.Annots;
    private static readonly PdfName CheckSum = PdfName.Get("CheckSum");
    private static readonly PdfName Contents = PdfName.Get("Contents");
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
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName RC = PdfName.Get("RC");
    private static readonly PdfName RF = PdfName.Get("RF");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Unix = PdfName.Get("Unix");

    private readonly PdfDocument _document;

    /// <summary>The file specifications whose related files were reported, so that a listing made again reports none twice.</summary>
    /// <remarks>
    /// One written directly is known by what an edit of its holder keeps — the holder's object, its embedded file and its
    /// name —, its dictionary being copied by each (#1020).
    /// </remarks>
    private readonly HashSet<(PdfObjectId Specification, PdfObjectId? Embedded, string? Name)> _reportedRelated = [];

    /// <summary>The embedded files whose streamed decoding reported a fault, so that reading one again reports none twice.</summary>
    private readonly HashSet<PdfStreamData> _reportedFaults = new(ReferenceEqualityComparer.Instance);

    /// <summary>The objects holding the parameters of the files added, which their copy fills as it writes them.</summary>
    private readonly HashSet<PdfObjectId> _addedParameters = [];

    /// <summary>
    /// What the edit under way took out of the document — the entries it removed or replaced, the root of a tree it wrote
    /// anew —, whose objects added in the session it withdraws before it ends (<see cref="OrphanedAdditions"/>).
    /// </summary>
    private readonly List<PdfObject> _letGo = [];

    /// <summary>
    /// The objects of the file the edit under way took out whose values the session changed — an annotation off its page, the
    /// array of associated files it holds —, whose additions it withdraws too (<see cref="OrphanedAdditions"/>).
    /// </summary>
    private readonly List<PdfObjectId> _released = [];

    /// <summary>
    /// The objects the collection added for the files it wrote — their specifications, embedded files and parameters, the
    /// annotations it pinned —, which alone a removal withdraws (<see cref="OrphanedAdditions"/>): an object the caller
    /// added stays the caller's.
    /// </summary>
    private readonly HashSet<PdfObjectId> _made = [];

    /// <summary>The objects the edit under way added to <see cref="_made"/>, taken out again where it fails.</summary>
    private readonly List<PdfObjectId> _madeNow = [];

    /// <summary>
    /// The objects of the document the collection changed, each with the value it recorded last: an annotation, or an array
    /// of associated files, whose change is still that value is the collection's own to release.
    /// </summary>
    private readonly Dictionary<PdfObjectId, PdfObject> _edited = [];

    /// <summary>
    /// The <c>FileAttachment</c> annotations of their own whose file the collection replaced, each with what its first
    /// replacement over another's file took the place of — the file, the text and the rich text, null for none — and the text
    /// the collection wrote last: what a release puts back once the file it gave is withdrawn.
    /// </summary>
    private readonly Dictionary<PdfObjectId, Replacement> _replaced = [];

    /// <summary>
    /// The entries of <see cref="_edited"/> and <see cref="_replaced"/> the edit under way replaced, in order, each with what it
    /// held — none: null —, put back where it fails.
    /// </summary>
    private readonly List<(PdfObjectId Id, PdfObject? Edited, Replacement? Replaced)> _changedNow = [];

    /// <summary>
    /// The nodes of the <c>/EmbeddedFiles</c> tree the collection wrote last, each with the value it was added with, the root
    /// last: the collection's own, which its next edit of the tree withdraws with no walk (<see cref="WithdrawTree"/>).
    /// </summary>
    private (PdfObjectId Id, PdfObject Node)[] _treeNodes = [];

    /// <summary>
    /// The metadata stream whose claims were read last — its object and the change the session recorded for it, or the stream
    /// written directly —, and what it claims: read again only once the catalog names another, or the session changed it, so
    /// that many files added to a document decode its packet once.
    /// </summary>
    private ((PdfObjectId? Id, PdfObject? Value) Key, ConformanceClaims Claims)? _claimed;

    private List<PdfAttachment>? _listed;
    private Dictionary<PdfAttachment, Place>? _places;
    private HashSet<PdfObjectId>? _annotated;
    private HashSet<PdfObjectId>? _arrays;
    private long _state = -1;
    private bool _rebuilt;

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
        return Add([spec], nameof(spec))[0];
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfAttachment> AddRange(IEnumerable<PdfAttachmentSpec> specs)
    {
        ArgumentNullException.ThrowIfNull(specs);

        // Read whole first: what the sequence does as it is read, an edit of the document among it, comes before the edit.
        PdfAttachmentSpec[] files = [.. specs];

        foreach (var spec in files)
        {
            if (spec is null)
            {
                throw new ArgumentException("The files hold a null specification.", nameof(specs));
            }
        }

        _document.ThrowIfDisposed();
        return files.Length == 0 ? [] : Add(files, nameof(specs));
    }

    /// <summary>
    /// Attaches <paramref name="specs"/>, one at least, to the document in one edit: the tree is written, the attachments listed
    /// and the change set marked once, whatever their number (#1005).
    /// </summary>
    private PdfAttachment[] Add(PdfAttachmentSpec[] specs, string parameter)
    {
        _document.SettleIndex();
        var catalogId = CatalogId();
        var catalog = Catalog();

        foreach (var spec in specs)
        {
            ThrowIfClaimBroken(spec, spec.Relationship, associated: spec.Relationship is not null);
        }

        var pairs = Tree(catalog);
        var keys = Keys(specs, pairs, parameter);
        var added = new PdfAttachment[specs.Length];

        _ = Edit(() =>
        {
            var files = new Dictionary<PdfObjectId, int>(specs.Length);
            var associated = new List<PdfReference>();

            for (var i = 0; i < specs.Length; i++)
            {
                var file = WriteFile(specs[i], specs[i].Relationship);
                files.Add(file.Id, i);
                pairs.Add((keys[i], file));

                if (specs[i].Relationship is not null)
                {
                    associated.Add(file);
                }
            }

            WriteTree(catalogId, pairs);

            if (associated.Count > 0)
            {
                EditArray(new Place(catalogId), AF, array =>
                {
                    foreach (var file in associated)
                    {
                        array.Add(file);
                    }
                });
            }

            Withdraw();

            // The tree lists each file once at the document's level; a page that names the catalog as an annotation lists the
            // catalog's /AF again, at another.
            var listed = 0;

            foreach (var attachment in List())
            {
                if (attachment.Level == PdfAttachmentLevel.Document && attachment.Id is { } id && files.TryGetValue(id, out var at))
                {
                    added[at] = attachment;
                    listed++;
                }
            }

            if (listed < added.Length)
            {
                throw Unlisted();
            }

            return added[0];
        });

        return added;
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfPageIndex page, PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var id = PageId(page);
        ThrowIfClaimBroken(spec, spec.Relationship ?? PdfAssociatedFileRelationship.Unspecified, associated: true);

        return Edit(() =>
        {
            var file = WriteFile(spec, spec.Relationship ?? PdfAssociatedFileRelationship.Unspecified);
            EditArray(new Place(id), AF, array => array.Add(file));
            return Listed(file.Id, PdfAttachmentLevel.Page);
        });
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfPageIndex page, PdfRectangle area, PdfAttachmentSpec spec, PdfAttachmentIcon? icon = null)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (icon is { } given && string.IsNullOrEmpty(given.Value))
        {
            throw new ArgumentException("The value names no icon.", nameof(icon));
        }

        var id = PageId(page);
        ThrowIfPinBreaks();

        // PDF/A-3 asks of an embedded file that something say what it is associated with: the annotation does, which leaves its page with it.
        var associates = PdfAClaimed().PdfAPart == 3;
        ThrowIfClaimBroken(spec, spec.Relationship, associated: true);
        var shown = icon ?? PdfAttachmentIcon.PushPin;
        var appearance = PinAppearance.Of(shown, area, _document.Pages[page].Rotate);

        var tag = AnnotationTag.For(_document, id, (PdfDictionary)_document.GetObject(id));
        var before = _document.ChangeState;

        return Edit(() =>
        {
            // PDF/UA-2 (ISO 14289-2, 8.9.2.4.10) asks what the file is to the document.
            var file = WriteFile(spec, spec.Relationship ?? (tag is not null && _document.Claims.Read().Claims.PdfUAPart == 2 ? PdfAssociatedFileRelationship.Unspecified : null));
            var annotation = new PdfDictionary(10);
            annotation.Set(PdfName.Type, Annot);
            annotation.Set(PdfName.Subtype, FileAttachment);
            annotation.Set(Rect, new PdfArray([
                PdfPageCollection.Number(area.Left), PdfPageCollection.Number(area.Bottom), PdfPageCollection.Number(area.Right), PdfPageCollection.Number(area.Top)]));
            annotation.Set(AnnotationKeys.F, PdfInteger.Create((int)PdfAnnotationFlags.Print));
            annotation.Set(AnnotationKeys.Name, PdfName.Get(shown.Value));
            annotation.Set(FS, file);
            annotation.Set(Contents, Describe(spec));
            tag?.Mark(annotation);

            if (associates)
            {
                annotation.Set(AF, new PdfArray([file]));
            }

            if (appearance is not null)
            {
                var appearances = new PdfDictionary(1);
                appearances.Set(AnnotationKeys.N, Make(appearance));
                annotation.Set(AnnotationKeys.AP, appearances);
            }

            var added = Make(annotation);

            // The page's own /Annots, written in it: an array another page shares would put the annotation on that page too.
            EditHolder(new Place(id), held =>
            {
                var annotations = held.GetArray(Annots)?.Clone() ?? new PdfArray(1);
                annotations.Add(added);
                held.Set(Annots, annotations);
                tag?.Order(held);
            });

            tag?.Put(page, added, isLink: false);
            _document.Annotations.Placed(before);
            return Listed(file.Id, PdfAttachmentLevel.Page);
        });
    }

    /// <inheritdoc/>
    public PdfAttachment Add(PdfObjectId annotation, PdfAttachmentSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        _document.SettleIndex();

        if (!Annotated(annotation))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Object {annotation} is no annotation a page's /Annots lists."),
                nameof(annotation));
        }

        ThrowIfClaimBroken(spec, spec.Relationship ?? PdfAssociatedFileRelationship.Unspecified, associated: true);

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
        _document.SettleIndex();
        var (listed, place) = Locate(attachment);
        var relationship = spec.Relationship ?? listed.Relationship;

        if (listed.IsAssociated)
        {
            relationship ??= PdfAssociatedFileRelationship.Unspecified;
        }

        ThrowIfClaimBroken(spec, relationship, listed.IsAssociated);
        var associated = Associated();

        return Edit(() =>
        {
            var file = WriteFile(spec, relationship);

            if (listed.Level == PdfAttachmentLevel.Document && listed.Key is not null)
            {
                var catalogId = CatalogId();
                var pairs = Tree(Catalog());
                var at = Pair(pairs, listed);
                _letGo.Add(pairs[at].Value);
                pairs[at] = (pairs[at].Key, file);
                WriteTree(catalogId, pairs);
            }

            if (listed.IsAssociated)
            {
                EditArray(place, AF, array => Swap(array, listed, file, _letGo));
            }
            else if (listed.Level == PdfAttachmentLevel.Page)
            {
                // A FileAttachment annotation: its object, or the page's /Annots that holds it directly.
                EditHolder(listed.Annotation is { } annotation ? new Place(annotation) : place, held =>
                {
                    var previous = held.GetRaw(FS);

                    if (previous is not null)
                    {
                        _letGo.Add(previous);
                    }

                    // The text the library writes follows the file; an author's stays, unless a description takes its place.
                    var written = !string.IsNullOrEmpty(spec.Description) || Describes(held, listed) ? Describe(spec) : null;

                    if (listed.Annotation is { } own)
                    {
                        Replacing(own, held, written);
                    }

                    held.Set(FS, file);

                    if (written is not null)
                    {
                        held.Set(Contents, written);
                        _ = held.Remove(RC);
                    }
                });
            }

            ThrowIfLeftUnassociated(associated);
            Withdraw();
            return Listed(file.Id, listed.Level);
        });
    }

    /// <inheritdoc/>
    public void Remove(PdfAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        _document.SettleIndex();
        var (listed, place) = Locate(attachment);
        var associated = Associated();

        _ = Edit(() =>
        {
            if (listed.Level == PdfAttachmentLevel.Document && listed.Key is not null)
            {
                var pairs = Tree(Catalog());
                var at = Pair(pairs, listed);
                _letGo.Add(pairs[at].Value);
                pairs.RemoveAt(at);

                if (pairs.Count == 0 && PdfAClaimed() is { PdfAPart: 4, PdfAConformance: "F" } claims)
                {
                    throw new PdfConformanceException(
                        $"The document claims {claims.PdfA}, which asks its name dictionary for embedded files (ISO 19005-4, 6.9): removing the last one would leave the document's metadata claiming a conformance it no longer has.");
                }

                WriteTree(CatalogId(), pairs);
            }

            if (listed.IsAssociated)
            {
                EditArray(place, AF, array => Unlist(array, listed, _letGo));
            }
            else if (listed.Level == PdfAttachmentLevel.Page)
            {
                // A FileAttachment annotation: the page no longer lists it.
                PdfObject? taken = null;

                EditArray(place with { Annotation = -1 }, Annots, array =>
                {
                    taken = array[place.Annotation];
                    _letGo.Add(taken);
                    array.RemoveAt(place.Annotation);
                });

                if (listed.Annotation is { } pin && !Annotated(pin))
                {
                    TakeWithIt(pin, place.Holder);
                }

                Release(listed.Annotation, taken);
            }

            ThrowIfLeftUnassociated(associated);
            Withdraw();
            return listed;
        });
    }

    /// <summary>
    /// Takes what else holds the annotation <paramref name="pin"/>, which no page lists any more, and its file with it: its windows, off the page
    /// <paramref name="holder"/>, and its element of the structure, or its place in one that holds something else.
    /// </summary>
    private void TakeWithIt(PdfObjectId pin, PdfObjectId holder)
    {
        var windows = new List<PdfObjectId>();

        // A window no page lists may be in the structure still.
        if (_document.GetObject(pin).AsDictionary().GetRaw(AnnotationKeys.Popup) is PdfReference named && IsWindow(named))
        {
            windows.Add(named.Target());
        }

        if (((PdfDictionary)_document.GetObject(holder)).GetArray(Annots) is { } annotations && annotations.Any(IsWindow))
        {
            EditArray(new Place(holder), Annots, array =>
            {
                for (var at = array.Count - 1; at >= 0; at--)
                {
                    if (!IsWindow(array[at]))
                    {
                        continue;
                    }

                    if (array[at] is PdfReference window)
                    {
                        windows.Add(window.Target());
                    }

                    array.RemoveAt(at);
                }
            });
        }

        // An element of the session leaves nothing; one of the file's, whoever wrote it, is found from the root, as is what holds a window.
        if (windows.Count > 0 || !AnnotationTag.Take(_document, pin))
        {
            // A window another page lists too is in the structure for it.
            AnnotationStructure.Remove(_document, [pin, .. windows.Where(window => !Annotated(window))]);
        }

        bool IsWindow(PdfObject entry) =>
            entry.AsDictionary() is { } annotation && annotation.GetName(PdfName.Subtype) == AnnotationKeys.Popup
            && (annotation.GetRaw(PdfName.Parent) as PdfReference)?.Target() == pin;
    }

    /// <summary>
    /// Gives the attachments, listed again when the document changed since they were, or its index was rebuilt, which may find
    /// the files it had none for.
    /// </summary>
    internal List<PdfAttachment> List()
    {
        _document.ThrowIfDisposed();

        if (_listed is not null && _state == _document.ChangeState && _rebuilt == _document.Reader.IndexRebuilt)
        {
            return _listed;
        }

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: its attachments' names and bytes need the file key, which the library cannot use yet.");
        }

        // Taken before the walk, which may set the rebuild off half-way.
        var rebuilt = _document.Reader.IndexRebuilt;
        var listing = new Listing(this);
        listing.Walk();
        _listed = listing.Attachments;
        _places = listing.Places;
        _annotated = listing.Annotations;
        _arrays = listing.Arrays;
        _state = _document.ChangeState;
        _rebuilt = rebuilt;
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
            : throw new ArgumentException("The document no longer lists the attachment: it was removed, or replaced, or the index was rebuilt since, which may list it otherwise.", nameof(attachment));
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
        var tree = _treeNodes;

        try
        {
            return edit();
        }
        catch
        {
            _document.RestoreChanges(mark);
            _treeNodes = tree;
            _listed = null;

            // The numbers the edit gave are given again to the next object added, which may be the caller's.
            foreach (var id in _madeNow)
            {
                _ = _made.Remove(id);
            }

            // The changes the edit recorded are undone: those before it are the collection's again, or not.
            for (var i = _changedNow.Count - 1; i >= 0; i--)
            {
                var (id, edited, replaced) = _changedNow[i];
                Put(_edited, id, edited);
                Put(_replaced, id, replaced);
            }

            throw;
        }
        finally
        {
            _letGo.Clear();
            _released.Clear();
            _madeNow.Clear();
            _changedNow.Clear();
        }

        static void Put<T>(Dictionary<PdfObjectId, T> values, PdfObjectId id, T? value)
            where T : class
        {
            if (value is null)
            {
                _ = values.Remove(id);
            }
            else
            {
                values[id] = value;
            }
        }
    }

    /// <summary>
    /// Withdraws the objects added in the session that what the edit let go reaches and nothing else does, so that an
    /// incremental update writes none of them (#958).
    /// </summary>
    private void Withdraw() => OrphanedAdditions.Withdraw(_document, _letGo, _released, _made, Still, TakeOut);

    /// <summary>Adds <paramref name="value"/> to the document as an object the collection made (<see cref="_made"/>).</summary>
    private PdfReference Make(PdfObject value)
    {
        var added = _document.AddObject(value);
        _ = _made.Add(added.Id);
        _madeNow.Add(added.Id);
        return added;
    }

    /// <summary>Records <paramref name="value"/> as object <paramref name="id"/>, a change of the collection's (<see cref="_edited"/>).</summary>
    private void Change(PdfObjectId id, PdfObject value)
    {
        _changedNow.Add((id, _edited.GetValueOrDefault(id), _replaced.GetValueOrDefault(id)));
        _document.SetObject(id, value);
        _edited[id] = value;
    }

    /// <summary>
    /// Notes that the edit gives the <c>FileAttachment</c> annotation <paramref name="annotation"/>, as <paramref name="held"/>
    /// holds it before, another file: what that file takes the place of, unless it takes the place of one the collection
    /// gave — then what that one took the place of stays, and so does the text it took the place of, unless the annotation
    /// holds another than the collection wrote, the caller's —, and the text <paramref name="written"/>, where the edit
    /// writes one.
    /// </summary>
    private void Replacing(PdfObjectId annotation, PdfDictionary held, PdfObject? written)
    {
        _changedNow.Add((annotation, _edited.GetValueOrDefault(annotation), _replaced.GetValueOrDefault(annotation)));

        var contents = held.GetRaw(Contents);
        var replacement = _replaced.TryGetValue(annotation, out var earlier) && held.GetRaw(FS) is PdfReference file && _made.Contains(file.Id)
            ? ReferenceEquals(contents, earlier.Written)
                ? earlier with { Written = written ?? earlier.Written }
                : earlier with { Contents = contents, RichText = held.GetRaw(RC), Written = written }
            : new Replacement(held.GetRaw(FS), contents, held.GetRaw(RC), written);
        _replaced[annotation] = replacement;
    }

    /// <summary>
    /// Takes out of object <paramref name="id"/>, which an edit released and nothing the document lists holds, the files of
    /// <paramref name="withdrawn"/> it names: an entry of an array of associated files — the object, or the annotation's
    /// <c>/AF</c> written in it —, and the file a replacement gave a <c>FileAttachment</c> annotation, which gives its place back
    /// to what it replaced, with the text it wrote.
    /// </summary>
    private void TakeOut(PdfObjectId id, HashSet<PdfObjectId> withdrawn)
    {
        switch (_document.GetObject(id))
        {
            case PdfArray array when Named(array, withdrawn):
                Change(id, Without(array, withdrawn));
                break;
            case PdfDictionary annotation when annotation.GetRaw(FS) is PdfReference file && withdrawn.Contains(file.Id)
                || annotation.GetRaw(AF) is PdfArray direct && Named(direct, withdrawn):
                var taken = annotation.Clone();

                if (taken.GetRaw(AF) is PdfArray files && Named(files, withdrawn))
                {
                    // An array emptied goes, as an edit that empties it leaves none (EditArray).
                    Put(taken, AF, Without(files, withdrawn) is { Count: > 0 } kept ? kept : null);
                }

                if (taken.GetRaw(FS) is PdfReference given && withdrawn.Contains(given.Id) && _replaced.TryGetValue(id, out var replaced))
                {
                    Put(taken, FS, replaced.File);

                    // The text the collection wrote with the file goes with it; an author's written since stays.
                    if (replaced.Written is not null && ReferenceEquals(taken.GetRaw(Contents), replaced.Written))
                    {
                        Put(taken, Contents, replaced.Contents);

                        if (!taken.ContainsKey(RC))
                        {
                            Put(taken, RC, replaced.RichText);
                        }
                    }
                }

                Change(id, taken);
                break;
        }

        static bool Named(PdfArray array, HashSet<PdfObjectId> withdrawn)
        {
            foreach (var item in array)
            {
                if (item is PdfReference reference && withdrawn.Contains(reference.Id))
                {
                    return true;
                }
            }

            return false;
        }

        static PdfArray Without(PdfArray array, HashSet<PdfObjectId> withdrawn)
        {
            var kept = new PdfArray(array.Count);

            foreach (var item in array)
            {
                if (item is not PdfReference reference || !withdrawn.Contains(reference.Id))
                {
                    kept.Add(item);
                }
            }

            return kept;
        }

        static void Put(PdfDictionary dictionary, PdfName key, PdfObject? value)
        {
            if (value is null)
            {
                _ = dictionary.Remove(key);
            }
            else
            {
                dictionary.Set(key, value);
            }
        }
    }

    /// <summary>
    /// Names released the annotation <paramref name="annotation"/> — <paramref name="taken"/>, the entry the edit took off its
    /// page, where it is written there —, where the collection changed it and nothing did since, and so the array of
    /// associated files it names as an object of its own, at the end of a chain of references: what the collection gave them
    /// goes with them, unless the document still holds them, and is taken out of them (<see cref="OrphanedAdditions"/>,
    /// <see cref="TakeOut"/>).
    /// </summary>
    private void Release(PdfObjectId? annotation, PdfObject? taken)
    {
        if (annotation is { } own && Edited(own))
        {
            _released.Add(own);
        }

        // The array at the end of the chain, which the collection changes (EditArray); one an annotation written in its page
        // names too, the annotation itself gone with the entry taken out.
        var held = annotation is { } id ? _document.GetObject(id) : taken;

        if (held is PdfDictionary dictionary && dictionary.GetRaw(AF) is PdfReference files && files.Target() is var array && Edited(array))
        {
            _released.Add(array);
        }
    }

    /// <summary>Tells whether the change the document records for object <paramref name="id"/> is the one the collection made last.</summary>
    private bool Edited(PdfObjectId id) =>
        _document.Changes is { } changes && changes.TryGet(id.Number, out var change) && change.Id == id
        && _edited.TryGetValue(id, out var value) && ReferenceEquals(change.Value, value);

    /// <summary>
    /// Gives what the document holds after the edit, which stays whatever object it released: each file
    /// specification it lists — a reference to one of its own, one written directly —, each annotation of its own its pages
    /// list, and each array of its own the listing walked — an <c>/AF</c>, an <c>/Annots</c> —, each once.
    /// </summary>
    private List<PdfObject> Still()
    {
        var list = List();
        var still = new List<PdfObject>(list.Count + _annotated!.Count + _arrays!.Count);

        foreach (var attachment in list)
        {
            still.Add(attachment.Id is { } id ? new PdfReference(id) : attachment.FileSpecification);
        }

        foreach (var id in _annotated)
        {
            still.Add(new PdfReference(id));
        }

        foreach (var id in _arrays)
        {
            still.Add(new PdfReference(id));
        }

        return still;
    }

    /// <summary>
    /// Gives the files of their own the listing associates, where the document claims PDF/A-3, which asks every embedded file
    /// to be associated (ISO 19005-3, 6.8); null otherwise. Taken before an edit, for <see cref="ThrowIfLeftUnassociated"/>.
    /// </summary>
    private HashSet<PdfObjectId>? Associated()
    {
        if (PdfAClaimed() is not { PdfAPart: 3 })
        {
            return null;
        }

        var associated = new HashSet<PdfObjectId>();

        foreach (var attachment in List())
        {
            if (attachment.IsAssociated && attachment.Id is { } id)
            {
                _ = associated.Add(id);
            }
        }

        return associated;
    }

    /// <summary>
    /// Refuses an edit that leaves a file of <paramref name="associated"/> listed — in the name tree, or as a
    /// <c>FileAttachment</c> annotation's — and associated nowhere the listing walks: what PDF/A-3 asks of every embedded file.
    /// </summary>
    private void ThrowIfLeftUnassociated(HashSet<PdfObjectId>? associated)
    {
        if (associated is null || associated.Count == 0)
        {
            return;
        }

        var listed = new HashSet<PdfObjectId>();
        var still = new HashSet<PdfObjectId>();

        foreach (var attachment in List())
        {
            if (attachment.Id is { } id && associated.Contains(id))
            {
                _ = listed.Add(id);

                if (attachment.IsAssociated)
                {
                    _ = still.Add(id);
                }
            }
        }

        if (listed.Count > still.Count)
        {
            throw new PdfConformanceException(
                $"The document claims {PdfAClaimed().PdfA}, which asks every embedded file to be associated through /AF (ISO 19005-3, 6.8): the document would still embed a file this edit leaves associated nowhere. Remove the file where it is still listed too, or associate it elsewhere first.");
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

        return elsewhere ?? throw Unlisted();
    }

    /// <summary>
    /// What an edit the listing cannot see throws, undone: a catalog no edit reached, an array of files a page names as its
    /// annotations.
    /// </summary>
    private static InvalidOperationException Unlisted() =>
        new("The attachment written is not listed: the document's structure keeps it out of reach.");

    /// <summary>
    /// Refuses, before anything changes, a <c>FileAttachment</c> annotation on a document that claims what it breaks: PDF/UA, where it has no place in
    /// the structure or no language to be described in, and PDF/A without the output intent that says how to show the icon's gray.
    /// </summary>
    /// <exception cref="PdfConformanceException">It does.</exception>
    private void ThrowIfPinBreaks()
    {
        var claimed = _document.Claims.Read();
        var reason = claimed.Claims switch
        {
            { PdfUA: { } u } when !AnnotationTag.Places(_document) =>
                $"claims {u}, which asks every annotation for a place in the logical structure, and has no structure, or keeps it as it was certified",
            { PdfUA: { } u } when _document.Catalog.Get(PdfName.Get("Lang")) is not PdfString { Bytes.Length: > 0 } =>
                $"claims {u}, which asks for the language of the text that describes an annotation, and its catalog states none",
            { PdfA: { } a, PdfAPart: 4, PdfAConformance: not "F" } =>
                $"claims {a}, which has a file pinned on a page at conformance level F alone (ISO 19005-4, 6.3.1)",
            { PdfA: { } a, PdfAPart: > 1 } when claimed.IntentComponents == 0 =>
                $"claims {a}, which asks for an output intent that says how to show the icon's gray, and has none",
            _ => null,
        };

        if (reason is not null)
        {
            throw new PdfConformanceException(
                $"The document {reason}: a file pinned on a page would break the claim. Add(page, spec) associates the file with the page instead, where the document admits associated files.");
        }
    }

    /// <summary>
    /// Refuses, before anything changes, a file whose writing would break the PDF/A claim of the document's metadata (#957), as
    /// <see cref="IPdfAttachmentCollection"/> says: <paramref name="relationship"/> is the one its file specification would be
    /// written with, and <paramref name="associated"/> whether an <c>/AF</c> array would list it.
    /// </summary>
    /// <exception cref="PdfConformanceException">The file breaks the claim.</exception>
    private void ThrowIfClaimBroken(PdfAttachmentSpec spec, PdfAssociatedFileRelationship? relationship, bool associated)
    {
        var claims = PdfAClaimed();
        var reason = claims.PdfAPart switch
        {
            1 => "forbids embedded files (ISO 19005-1, 6.1.11)",
            2 when !spec.IsPdfA =>
                "admits an embedded file only where it is itself PDF/A-1 or PDF/A-2 (ISO 19005-2, 6.8): set PdfAttachmentSpec.IsPdfA where it is one",
            3 or 4 when spec.MimeType is null =>
                "asks an embedded file for its media type (ISO 19005-3, 6.8; ISO 19005-4, 6.9): set PdfAttachmentSpec.MimeType, application/octet-stream where it is not known",
            3 or 4 when relationship is null =>
                "asks an embedded file for its relationship (ISO 19005-3, 6.8; ISO 19005-4, 6.9): set PdfAttachmentSpec.Relationship",
            3 when !associated =>
                "asks an embedded file to be associated with the document or a part of it through /AF (ISO 19005-3, 6.8), which this attachment is not: remove it, and add the file with a relationship",
            4 when claims.PdfAConformance is not ("E" or "F") && !spec.IsPdfA =>
                "admits an embedded file only where it is itself PDF/A-1, PDF/A-2 or PDF/A-4 (ISO 19005-4, 6.9): set PdfAttachmentSpec.IsPdfA where it is one",
            _ => null,
        };

        if (reason is not null)
        {
            throw new PdfConformanceException($"The document claims {claims.PdfA}, which {reason}. Attached as it is, the file would leave the document's metadata claiming a conformance it no longer has.");
        }
    }

    /// <summary>
    /// Reads the PDF/A claim of the document's metadata: its part, as <see cref="PdfAClaim"/> scans the packet, and, where the
    /// packet parses, its level, which tells PDF/A-4 from PDF/A-4e and PDF/A-4f; none where the scan finds no part.
    /// </summary>
    private ConformanceClaims PdfAClaimed()
    {
        var catalog = Catalog();

        if (catalog.Get(PdfName.Metadata) is not PdfStream stream)
        {
            return ConformanceClaims.None;
        }

        var key = DocumentClaims.KeyOf(_document, catalog, stream);

        if (_claimed is { } claimed && claimed.Key.Id == key.Id && ReferenceEquals(claimed.Key.Value, key.Value))
        {
            return claimed.Claims;
        }

        var bytes = ConformanceClaims.Decode(stream, out var whole, _document.Diagnostics);

        // The packet is parsed only where the scan finds a claim of PDF/A-4, whose level the rules read: most documents make
        // none, and pay the scan alone; another part's rules read no level. Only the levels PDF/A-4 defines are kept, so that
        // no other text of the file reaches a message.
        var claims = PdfAClaim.Part(bytes.Span) switch
        {
            not > 0 => ConformanceClaims.None,
            4 when whole && XmpPacketReader.Read(bytes.Span, out _) is { } packet && ConformanceClaims.Of(packet) is { PdfAPart: 4 } read =>
                new ConformanceClaims(4, read.PdfAConformance is "E" or "F" ? read.PdfAConformance : null, 0),
            var part => new ConformanceClaims(part),
        };
        _claimed = (key, claims);
        return claims;
    }

    /// <summary>The identifier of page <paramref name="page"/>'s object, which an edit at the page's level writes.</summary>
    /// <exception cref="InvalidOperationException">The page is no page object of its own.</exception>
    private PdfObjectId PageId(PdfPageIndex page)
    {
        _document.SettleIndex();
        var held = _document.Pages[page];

        if (held.Id is not { } id || _document.GetObject(id) is not PdfDictionary)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page {page} is no page object of its own, and holds no file: repair the document's page tree first."));
        }

        return id;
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

        NameTreeReader.Report(
            _document,
            EmbeddedFiles,
            faults,
            PdfDiagnosticCode.AttachmentTreeEntriesIgnored,
            "The embedded files' name tree",
            "the files they name are not listed, and a change to the tree writes them no more.");

        return pairs;
    }

    /// <summary>
    /// Gives the key each file of <paramref name="specs"/> takes, in order, renamed or refused as it asks when the tree, or a
    /// file before it, holds it: two keys are one where they read alike, a language escape left out.
    /// </summary>
    private static PdfString[] Keys(PdfAttachmentSpec[] specs, List<(PdfString Key, PdfObject Value)> pairs, string parameter)
    {
        var held = new HashSet<string>(pairs.Count + specs.Length, StringComparer.Ordinal);

        foreach (var (own, _) in pairs)
        {
            _ = held.Add(own.ToText());
        }

        var keys = new PdfString[specs.Length];

        // The suffix each text was last renamed with: those below it are held, so that many files of one name search once.
        var suffixes = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < specs.Length; i++)
        {
            var text = specs[i].Key ?? specs[i].FileName;
            var key = PdfString.FromText(text);
            var read = key.ToText();

            if (!held.Add(read))
            {
                if (specs[i].Collision == PdfAttachmentCollision.Refuse)
                {
                    throw new ArgumentException($"The document holds an attachment under the key {text} already.", parameter);
                }

                // The keys held bound the search: past their count, one suffix at least names nothing.
                var suffix = suffixes.GetValueOrDefault(read, 1);

                do
                {
                    suffix++;
                    key = PdfString.FromText(string.Create(CultureInfo.InvariantCulture, $"{text}~{suffix}"));
                }
                while (!held.Add(key.ToText()));

                suffixes[read] = suffix;
            }

            keys[i] = key;
        }

        return keys;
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

        var stream = Make(new PdfStream(new PdfDictionary(0), content));
        var parametersReference = Make(parameters);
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

        return Make(specification);
    }

    /// <summary>The text a <c>FileAttachment</c> annotation gives its file: the file's description, or its name where that says nothing.</summary>
    private static PdfString Describe(PdfAttachmentSpec spec) => PdfString.FromText(string.IsNullOrEmpty(spec.Description) ? spec.FileName : spec.Description);

    /// <summary>
    /// Says whether <paramref name="annotation"/>'s <c>/Contents</c> is what <see cref="Describe"/> wrote for
    /// <paramref name="file"/> — its description or its name — or says nothing: text an author wrote is neither.
    /// </summary>
    private static bool Describes(PdfDictionary annotation, PdfAttachment file) => annotation[Contents] switch
    {
        null => true,
        PdfString text => text.ToText() is var written && (written.Length == 0 || written == file.Description || written == file.FileName),
        _ => false,
    };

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
    /// Writes the <c>/EmbeddedFiles</c> name tree anew over <paramref name="pairs"/>, sorted first, into the catalog's
    /// <c>/Names</c>; an empty tree removes the key.
    /// </summary>
    /// <remarks>
    /// The pairs are sorted here, whatever order the file wrote them in: a tree sorted by its keys' bytes, as ISO 32000 asks,
    /// is not sorted by their text once its keys mix encodings, nor is a damaged file's.
    /// </remarks>
    private void WriteTree(PdfObjectId catalogId, List<(PdfString Key, PdfObject Value)> pairs)
    {
        NameTreeWriter.Sort(pairs);
        var catalog = (PdfDictionary)_document.GetObject(catalogId);
        var previous = catalog.GetDictionary(PdfName.Names)?.GetRaw(EmbeddedFiles);
        var written = _treeNodes;
        PdfReference? root = null;
        _treeNodes = [];

        if (pairs.Count > 0)
        {
            var nodes = new List<(PdfObjectId, PdfObject)>();
            var built = NameTreeWriter.Build(pairs, node =>
            {
                var added = _document.AddObject(node);
                nodes.Add((added.Id, node));
                return added;
            });
            root = _document.AddObject(built);
            nodes.Add((root.Id, built));
            _treeNodes = [.. nodes];
        }

        WithdrawTree(previous, written);
        catalog = (PdfDictionary)_document.GetObject(catalogId);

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
    /// Lets go the tree <paramref name="previous"/>, which the catalog named before the edit wrote the tree anew. One the
    /// collection wrote, <paramref name="written"/> — the nodes its last edit of the tree added, still the change set's —, is
    /// withdrawn node by node, its values left to the edit: the pairs the new tree holds again, and the one it let go. Any other
    /// is let go whole (<see cref="OrphanedAdditions"/>): a tree of the file's holds nothing the session added, and one of the
    /// caller's is walked.
    /// </summary>
    private void WithdrawTree(PdfObject? previous, (PdfObjectId Id, PdfObject Node)[] written)
    {
        if (previous is null)
        {
            return;
        }

        // The root was added last: the catalog names it while no other edit of the tree has replaced it.
        if (written.Length == 0 || previous is not PdfReference reference || reference.Id != written[^1].Id)
        {
            _letGo.Add(previous);
            return;
        }

        var changes = _document.Changes!;

        foreach (var (id, node) in written)
        {
            // A number a failed edit gave back and another object took since is not the node's.
            if (changes.TryGet(id.Number, out var change) && change.Kind == PdfChangeKind.Added && change.Id == id && ReferenceEquals(change.Value, node))
            {
                _document.RemoveObject(id);
            }
        }
    }

    /// <summary>
    /// Gives the index of the pair of <paramref name="pairs"/> that holds <paramref name="listed"/>: its key, the same bytes,
    /// which the tree holds once, and its file specification — the same object, or one written there directly. The listing
    /// read the same tree, so the pair is there.
    /// </summary>
    private static int Pair(List<(PdfString Key, PdfObject Value)> pairs, PdfAttachment listed) =>
        pairs.FindIndex(pair => SameKey(pair.Key, listed.TreeKey)
            && (listed.Id is { } id ? pair.Value is PdfReference reference && reference.Id == id : pair.Value is not PdfReference));

    /// <summary>
    /// Puts <paramref name="file"/> in place of every entry of <paramref name="array"/> that is <paramref name="listed"/>'s file
    /// — each reference to its object, or the one it was written as directly —; adds each entry replaced to
    /// <paramref name="letGo"/>.
    /// </summary>
    private static void Swap(PdfArray array, PdfAttachment listed, PdfReference file, List<PdfObject> letGo)
    {
        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (Holds(array, i, listed))
            {
                letGo.Add(array[i]);
                array.Set(i, file);
            }
        }
    }

    /// <summary>
    /// Removes every entry of <paramref name="array"/> that is <paramref name="listed"/>'s file, as <see cref="Swap"/> finds
    /// them; adds each to <paramref name="letGo"/>.
    /// </summary>
    private static void Unlist(PdfArray array, PdfAttachment listed, List<PdfObject> letGo)
    {
        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (Holds(array, i, listed))
            {
                letGo.Add(array[i]);
                array.RemoveAt(i);
            }
        }
    }

    private static bool Holds(PdfArray array, int index, PdfAttachment listed) =>
        listed.Id is { } id ? array[index] is PdfReference reference && reference.Id == id : index == listed.Position;

    /// <summary>
    /// Tells whether a page's <c>/Annots</c> lists object <paramref name="annotation"/>, as the listing walks them: each array of
    /// its own once, at the first page that names it.
    /// </summary>
    private bool Annotated(PdfObjectId annotation)
    {
        _ = List();
        return _annotated!.Contains(annotation);
    }

    /// <summary>
    /// Gives the pages that are objects of their own, each once, at the first index the page tree gives it, however many times
    /// it names it.
    /// </summary>
    private IEnumerable<(PdfPage Page, PdfObjectId Id)> Pages()
    {
        var walked = new HashSet<PdfObjectId>();

        // Enumerated, not counted then read by index: reading one could rebuild the index, and leave fewer. The next listing is read from that index.
        foreach (var page in _document.Pages)
        {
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
            Change(place.Holder, holder);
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
            Change(target, copy);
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

    /// <summary>What a replacement of a <c>FileAttachment</c> annotation's file took the place of, and the text it wrote (<see cref="_replaced"/>).</summary>
    private sealed record Replacement(PdfObject? File, PdfObject? Contents, PdfObject? RichText, PdfObject? Written);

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


        /// <summary>The annotations of their own the pages list, each walked once, at the first page that lists it.</summary>
        public HashSet<PdfObjectId> Annotations { get; } = [];

        /// <summary>The arrays of files or annotations that are objects of their own, each walked once, at its first holder.</summary>
        public HashSet<PdfObjectId> Arrays { get; } = [];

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
                    Add(value, specification, PdfAttachmentLevel.Document, associated.Contains(value, specification), place, key: key);
                }
            }

            foreach (var (value, specification, position) in entries)
            {
                if (!keyed.Contains(value, specification))
                {
                    Add(value, specification, PdfAttachmentLevel.Document, associated: true, place, position);
                }
            }
        }

        private void Page(PdfPage page, PdfObjectId id)
        {
            var place = new Place(id);

            foreach (var (value, specification, position) in Entries(page.Dictionary.GetRaw(AF)))
            {
                Add(value, specification, PdfAttachmentLevel.Page, associated: true, place, position, page.Index);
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

                if (annotationId is { } own && !Annotations.Add(own))
                {
                    continue;
                }

                if (annotation.GetName(PdfName.Subtype) == FileAttachment && annotation.GetRaw(FS) is { } fileRaw
                    && fileRaw.Resolve() is PdfDictionary file)
                {
                    Add(fileRaw, file, PdfAttachmentLevel.Page, associated: false, new Place(id, i), page: page.Index, annotation: annotationId);
                }

                var held = annotationId is { } target ? new Place(target) : new Place(id, i);

                foreach (var (value, specification, position) in Entries(annotation.GetRaw(AF)))
                {
                    Add(value, specification, PdfAttachmentLevel.Annotation, associated: true, held, position, page.Index, annotationId);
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
            raw is PdfReference reference && !Arrays.Add(reference.Target()) ? null : raw.AsArray();

        private void Add(
            PdfObject value,
            PdfDictionary specification,
            PdfAttachmentLevel level,
            bool associated,
            Place place,
            int position = -1,
            PdfPageIndex? page = null,
            PdfObjectId? annotation = null,
            PdfString? key = null)
        {
            var stream = Content(specification);
            var parameters = stream?.Dictionary.GetDictionary(Params);
            var text = key?.ToText();
            var relationship = specification.GetName(AFRelationship) is { } relation && PdfAssociatedFileRelationship.TryCreate(relation.Value, out var related)
                ? related
                : (PdfAssociatedFileRelationship?)null;

            var name = Name(specification) ?? text;

            if (specification.ContainsKey(RF)
                && collection._reportedRelated.Add(value is PdfReference own ? (own.Id, null, null) : (place.Holder, EmbeddedId(specification), name ?? string.Empty)))
            {
                _document.Diagnostics.Record(
                    PdfDiagnosticSeverity.Information,
                    PdfDiagnosticCode.AttachmentRelatedFilesIgnored,
                    $"The file specification of {name ?? "an attachment"} gives related files (/RF), which are read as absent.");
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
                FileName = name ?? string.Empty,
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

        private static DateTimeOffset? DateOf(PdfDictionary? parameters, PdfName key) =>
            parameters.GetRaw(key).AsString() is { } text ? PdfAttachmentCollection.DateOf(text.ToText()) : null;
    }

    /// <summary>The file a specification embeds: <c>/EF</c>'s <c>/F</c>, which every reader takes, or its <c>/UF</c>.</summary>
    internal static PdfStream? Content(PdfDictionary specification) =>
        specification.GetDictionary(EF) is { } embedded ? embedded.GetRaw(F).AsStream() ?? embedded.GetRaw(UF).AsStream() : null;

    /// <summary>Gives the object that holds the file <see cref="Content"/> gives; null for one that is no object of its own.</summary>
    internal static PdfObjectId? ContentId(PdfDictionary specification) =>
        specification.GetDictionary(EF) is { } embedded && (embedded.GetRaw(F).AsStream() is null ? embedded.GetRaw(UF) : embedded.GetRaw(F)) is PdfReference reference
            ? reference.Target()
            : null;

    /// <summary>Gives the moment a PDF date names, its parts left out taken as their first; null for a text that names none.</summary>
    internal static DateTimeOffset? DateOf(string text)
    {
        if (!MetadataDate.TryParsePdf(text, out var date))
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
