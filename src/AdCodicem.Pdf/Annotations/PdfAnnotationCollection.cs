using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The annotations of a document's pages (<see cref="IPdfAnnotationCollection"/>).</summary>
public sealed class PdfAnnotationCollection : IPdfAnnotationCollection
{
    /// <summary>How many annotations <see cref="ToJson"/> indents: more, and what indents them outweighs what they say.</summary>
    private const int IndentedCount = 10_000;

    /// <summary>What a name is long from: one hashed again costs more than telling that it was.</summary>
    private const int LongName = 64;

    private readonly PdfDocument _document;

    /// <summary>The pages whose <c>/Annots</c> was reported (<see cref="PdfDiagnosticCode.AnnotationEntryIgnored"/>).</summary>
    private readonly HashSet<int> _reported = new(SeededComparer.Instance);

    /// <summary>The pages a rich text of which was reported, under the same code.</summary>
    private readonly HashSet<int> _illFormed = new(SeededComparer.Instance);

    /// <summary>The names of the annotations of the page one was last added to, while no other edit is made: many are put on one page in a row.</summary>
    private (PdfObjectId Page, long State, HashSet<string> Names, Dictionary<string, int> Tries)? _names;

    /// <summary>What placing annotations in the structure asks of the pages, while nothing but annotations changes.</summary>
    private (StructuredPages Pages, long State, bool Rebuilt)? _structured;

    /// <summary>What reads where links lead, while nothing they lead to changes.</summary>
    private (OutlineReader Reader, long State, bool Rebuilt)? _targets;

    /// <summary>
    /// The objects annotators added for the annotations they put — each annotation, what it looks like —, which alone a removal withdraws
    /// (<see cref="OrphanedAdditions"/>): an object the caller added stays the caller's.
    /// </summary>
    internal HashSet<PdfObjectId> Made { get; } = [];

    /// <summary>The layers annotations were put in, by name, while nothing but annotations changes.</summary>
    private (Dictionary<string, PdfReference> Named, long State, bool Rebuilt)? _layers;

    internal PdfAnnotationCollection(PdfDocument document) => _document = document;

    /// <summary>Gives what reads the values that annotations share, for an edit that reads several annotations.</summary>
    internal AnnotationValues ValuesToEdit() => new(_document, AnnotationUse.Edited);

    /// <summary>Gives the annotations of every page, read one at a time.</summary>
    /// <returns>An enumerator over the annotations.</returns>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public IEnumerator<PdfAnnotation> GetEnumerator()
    {
        ThrowIfUnreadable();
        return All().GetEnumerator();
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public IEnumerable<PdfAnnotation> OnPage(PdfPageIndex page)
    {
        ThrowIfUnreadable();
        return On(_document.Pages[page], new AnnotationValues(_document, AnnotationUse.Listed));
    }

    /// <inheritdoc/>
    public void WriteJson(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ThrowIfUnreadable();
        AnnotationJson.Write(this, Pages(), new AnnotationValues(_document, AnnotationUse.Written), writer);
        writer.Flush();
    }

    /// <inheritdoc/>
    public string ToJson()
    {
        ThrowIfUnreadable();
        var count = 0L;

        foreach (var page in Pages())
        {
            count += page.Dictionary.GetArray(AnnotationKeys.Annots)?.Count ?? 0;
        }

        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer, ValidationReportJson.Options with { Indented = count <= IndentedCount }))
        {
            WriteJson(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Gives the annotation <paramref name="entry"/> of a page's <c>/Annots</c> is; null for none, and once there is no room to read it whole.</summary>
    /// <param name="page">The page.</param>
    /// <param name="holder">The page's object; null for none.</param>
    /// <param name="entry">The entry, as the array has it.</param>
    /// <param name="position">Its place in the array.</param>
    /// <param name="values">What reads the values annotations of the page may share.</param>
    /// <param name="isAdded">Whether it was put on the page just now.</param>
    internal PdfAnnotation? Read(PdfPageIndex page, PdfObjectId? holder, PdfObject entry, int position, AnnotationValues values, bool isAdded = false)
    {
        var loaded = _document.Reader.LoadingCost;
        var annotation = values.TakeAnnotation() && entry.AsDictionary() is { } dictionary ? Read(page, holder, entry, position, dictionary, values, isAdded) : null;

        if (values.HasIllFormedText)
        {
            values.HasIllFormedText = false;
            Report(_illFormed, page, "the rich text of one is not well-formed XML, or declares a document type, and is left out");
        }

        return values.TakeLoaded(loaded) ? annotation : null;
    }

    private PdfAnnotation Read(PdfPageIndex page, PdfObjectId? holder, PdfObject entry, int position, PdfDictionary dictionary, AnnotationValues values, bool isAdded)
    {
        var annotation = AnnotationReader.Read(dictionary, values) with
        {
            Page = page,
            Id = entry is PdfReference reference ? reference.Target() : null,
            Source = new AnnotationSource(this, holder, position),
        };

        return annotation is PdfLinkAnnotation link
            && Targets().TargetOf(dictionary, link.Id, holder is { } listing ? (listing, position) : null, isAdded) is { } target
            && values.TakeTarget(target)
                ? link with { Target = target }
                : annotation;
    }

    /// <summary>Gives what placing an annotation in the document's structure asks of its pages, as they stand.</summary>
    internal StructuredPages Structured()
    {
        if (_structured is not { } known || known.State != _document.ChangeState || known.Rebuilt != _document.Reader.IndexRebuilt)
        {
            known = (new StructuredPages(_document), _document.ChangeState, _document.Reader.IndexRebuilt);
            _structured = known;
        }

        return known.Pages;
    }

    /// <summary>Notes that an annotation was put on a page, the only edit made since the document was at <paramref name="before"/>: what it asks of all of them stands.</summary>
    internal void Placed(long before)
    {
        if (_structured is { } structured && structured.State == before)
        {
            _structured = structured with { State = _document.ChangeState };
        }
    }

    /// <summary>Gives what reads where the document's links lead, as it stands.</summary>
    internal OutlineReader Targets()
    {
        if (_targets is not { } known || known.State != _document.ChangeState || known.Rebuilt != _document.Reader.IndexRebuilt)
        {
            known = (OutlineReader.OfLinks(_document), _document.ChangeState, _document.Reader.IndexRebuilt);
            _targets = known;
        }

        return known.Reader;
    }

    /// <summary>
    /// Gives the layer known as <paramref name="name"/> where an annotation was put in it and nothing but annotations changed since; null where it is to be looked for. Many are put
    /// in one layer in a row, and a document may have any number of layers.
    /// </summary>
    internal PdfReference? LayerKnownAs(string name) =>
        _layers is { } known && known.State == _document.ChangeState && known.Rebuilt == _document.Reader.IndexRebuilt ? known.Named.GetValueOrDefault(name) : null;

    /// <summary>
    /// Finds <paramref name="annotation"/>, which this collection gave, on its page as the edits made since leave it: by its object, or, for one written
    /// in its page, by all it says, the place it was read at first.
    /// </summary>
    /// <exception cref="ArgumentException">Another document gave it, or its page has it no more.</exception>
    internal AnnotationPlace Locate(PdfAnnotation annotation, [CallerArgumentExpression(nameof(annotation))] string? name = null)
    {
        ThrowIfUnreadable();

        if (annotation.Source is not { } source || !ReferenceEquals(source.Collection, this))
        {
            throw new ArgumentException("The annotation is not one this document gave: take it from the document's annotations, or from what added it.", name);
        }

        if (PageOf(annotation.Page, source.Holder) is { } page && page.Dictionary.GetArray(AnnotationKeys.Annots) is { } annotations)
        {
            var values = new AnnotationValues(_document, AnnotationUse.Edited);

            for (var i = -1; i < annotations.Count; i++)
            {
                var position = i < 0 ? source.Position : i;

                if (position < annotations.Count && Is(annotation, page, annotations[position], position, values, out var id))
                {
                    return new AnnotationPlace(page, position, id);
                }
            }
        }

        throw new ArgumentException("The document no longer has the annotation: read its annotations again.", name);
    }

    /// <summary>
    /// Gives what an annotation about to be added is known by: <paramref name="asked"/>, or a name derived from the page and from
    /// <paramref name="entries"/>, what the annotation is, that no other of the page has.
    /// </summary>
    /// <exception cref="InvalidOperationException">An annotation of the page has the name asked.</exception>
    internal PdfAnnotationName NameOf(PdfPageIndex page, PdfObjectId id, PdfDictionary dictionary, PdfAnnotationName? asked, PdfDictionary entries)
    {
        if (_names is not { } known || known.Page != id || known.State != _document.ChangeState)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var values = new AnnotationValues(_document, AnnotationUse.Edited);
            var shared = new HashSet<string>(ReferenceEqualityComparer.Instance);

            foreach (var annotation in dictionary.GetArray(AnnotationKeys.Annots) ?? [])
            {
                // An annotation listed again has the same name, and a long name many share is the same string for each: it is looked at once.
                if (annotation is PdfReference reference && !values.IsNew(reference.Target(), "annotation"))
                {
                    continue;
                }

                if (values.Text(annotation.AsDictionary(), AnnotationKeys.NM) is { } name && (name.Length < LongName || shared.Add(name)))
                {
                    _ = names.Add(name);
                }
            }

            known = (id, _document.ChangeState, names, new Dictionary<string, int>(StringComparer.Ordinal));
            _names = known;
        }

        if (asked is { } given)
        {
            return known.Names.Contains(given.Value)
                ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Page {page} has an annotation known as {given.Value} already: give this one another name."))
                : given;
        }

        // The same annotation put many times is numbered from where the last was.
        var first = Derived(0);

        for (var again = known.Tries.GetValueOrDefault(first); ; again++)
        {
            var derived = again == 0 ? first : Derived(again);

            if (!known.Names.Contains(derived))
            {
                known.Tries[first] = again;
                return PdfAnnotationName.Create(derived);
            }
        }

        string Derived(int again)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{page} {again} ")));
            Describe(hash, entries);
            return Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 16));
        }
    }

    /// <summary>
    /// Notes that the page was given an annotation known as <paramref name="name"/>, in <paramref name="layer"/> where it is in one: the only edit made since the document was at
    /// <paramref name="before"/>.
    /// </summary>
    internal void Named(PdfObjectId id, PdfAnnotationName name, (string Name, PdfReference Group)? layer, long before)
    {
        Placed(before);
        _document.Pages.Stand(before);
        var rebuilt = _document.Reader.IndexRebuilt;

        if (_layers is { } layers && layers.State == before && layers.Rebuilt == rebuilt)
        {
            _layers = layers with { State = _document.ChangeState };
        }
        else
        {
            _layers = layer is null ? null : (new Dictionary<string, PdfReference>(StringComparer.Ordinal), _document.ChangeState, rebuilt);
        }

        if (layer is { } put)
        {
            _layers!.Value.Named[put.Name] = put.Group;
        }

        if (_targets is { } targets && targets.State == before)
        {
            // No link leads to an annotation: the many that are put in a row are led by names read once.
            _targets = targets with { State = _document.ChangeState };
        }

        if (_names is { } known && known.Page == id)
        {
            _ = known.Names.Add(name.Value);
            _names = known with { State = _document.ChangeState };
        }
    }

    /// <summary>Gives the page whose object is <paramref name="holder"/>, looked for first where it was; null where the document has it no more.</summary>
    private PdfPage? PageOf(PdfPageIndex index, PdfObjectId? holder)
    {
        var pages = _document.Pages;

        if (index.Value < pages.Count && pages[index] is var there && there.Id == holder)
        {
            return there;
        }

        for (var i = 0; holder is not null && i < pages.Count; i++)
        {
            if (pages[(PdfPageIndex)i] is var page && page.Id == holder)
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>
    /// Says whether <paramref name="entry"/> of a page's <c>/Annots</c> is <paramref name="annotation"/>. One that was written in its page is it once made
    /// an object too, which an answer makes it.
    /// </summary>
    private bool Is(PdfAnnotation annotation, PdfPage page, PdfObject entry, int position, AnnotationValues values, out PdfObjectId? id)
    {
        id = entry is PdfReference reference ? reference.Target() : null;
        return annotation.Id is { } known
            ? id == known && entry.AsDictionary() is not null
            : Read(annotation.Page, page.Id, entry, position, values) is { } read && read with { Id = null, Source = annotation.Source } == annotation;
    }

    /// <summary>Hashes what the writer made of an annotation: a few levels of its own, that name no object.</summary>
    private static void Describe(IncrementalHash hash, PdfObject value)
    {
        switch (value)
        {
            case PdfDictionary dictionary:
                hash.AppendData("<<"u8);

                foreach (var (key, entry) in dictionary)
                {
                    Describe(hash, key);
                    Describe(hash, entry);
                }

                hash.AppendData(">>"u8);
                break;
            case PdfArray array:
                hash.AppendData("["u8);

                foreach (var item in array)
                {
                    Describe(hash, item);
                }

                hash.AppendData("]"u8);
                break;
            case PdfString text:
                hash.AppendData(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"({text.Length} ")));
                hash.AppendData(text.Bytes.Span);
                break;
            default:
                hash.AppendData(Encoding.UTF8.GetBytes($"{value} "));
                break;
        }
    }

    /// <summary>Forgets the objects of <see cref="Made"/> an edit undone added, whose numbers the next objects added take, the caller's among them.</summary>
    internal void ForgetUnmade() =>
        Made.RemoveWhere(id => _document.Changes is not { } changes || !changes.TryGet(id.Number, out var change) || change.Kind != PdfChangeKind.Added);

    private void ThrowIfUnreadable()
    {
        _document.ThrowIfDisposed();

        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: what its annotations say needs the file key, which the library cannot use yet.");
        }
    }

    private IEnumerable<PdfAnnotation> All()
    {
        var values = new AnnotationValues(_document, AnnotationUse.Listed);

        foreach (var page in Pages())
        {
            foreach (var annotation in On(page, values))
            {
                yield return annotation;
            }

            if (values.IsSpent)
            {
                yield break;
            }
        }
    }

    /// <summary>Gets a value indicating whether one of the reader's limits kept pages, or part of one, from the document.</summary>
    internal bool LacksPages => _document.Pages.Listed().CutByGuard;

    /// <summary>Gives the pages, each once: by index, since what the caller does with an annotation may edit the document, whose pages are then listed anew.</summary>
    private IEnumerable<PdfPage> Pages()
    {
        var walked = new HashSet<PdfObjectId>();

        for (var i = 0; i < _document.Pages.Count; i++)
        {
            var page = _document.Pages[(PdfPageIndex)i];

            if (page.Id is not { } id || walked.Add(id))
            {
                yield return page;
            }
        }
    }

    private IEnumerable<PdfAnnotation> On(PdfPage page, AnnotationValues values)
    {
        values.Clear();

        foreach (var (position, entry) in EntriesOf(page, values))
        {
            if (Read(page.Index, page.Id, entry, position, values) is { } annotation)
            {
                yield return annotation;
            }
        }
    }

    /// <summary>Gives the entries of a page's <c>/Annots</c> that are annotations, each with its place in the array, and reports the others.</summary>
    /// <param name="page">The page.</param>
    /// <param name="values">What weighs them: many pages may name one array, or the same annotations.</param>
    internal IEnumerable<(int Position, PdfObject Entry)> EntriesOf(PdfPage page, AnnotationValues values)
    {
        var held = page.Dictionary.Get(AnnotationKeys.Annots);
        values.Note(page.Dictionary.GetRaw(AnnotationKeys.Annots));

        if (held is not PdfArray annotations)
        {
            if (held is not (null or PdfNull))
            {
                Report(page.Index, "its /Annots is no array");
            }

            yield break;
        }

        var listed = new HashSet<PdfObjectId>();

        for (var i = 0; i < annotations.Count; i++)
        {
            var entry = annotations[i];
            var loaded = _document.Reader.LoadingCost;
            var found = entry.Resolve();

            if (!values.TakeEntry() || !values.TakeLoaded(loaded))
            {
                yield break;
            }

            switch (found)
            {
                case PdfNull:
                    // A reference to nothing is null (ISO 32000-2, 7.3.10): what a removed annotation often leaves.
                    values.Note(entry);
                    continue;
                case PdfStream:
                    Report(page.Index, "an entry of its /Annots is a stream, whose dictionary is read");
                    break;
                case not PdfDictionary:
                    Report(page.Index, "an entry of its /Annots is no dictionary, and is left out");
                    continue;
            }

            if (entry is PdfReference reference && !listed.Add(reference.Target()))
            {
                Report(page.Index, "an entry of its /Annots is an annotation listed already, and is left out");
                continue;
            }

            yield return (i, entry);
        }
    }

    private void Report(PdfPageIndex page, string what) => Report(_reported, page, what);

    private void Report(HashSet<int> reported, PdfPageIndex page, string what)
    {
        if (reported.Add(page.Value))
        {
            _document.Diagnostics.Record(
                PdfDiagnosticSeverity.Warning,
                PdfDiagnosticCode.AnnotationEntryIgnored,
                string.Create(CultureInfo.InvariantCulture, $"The page at index {page} has annotations that are not written as annotations are: {what}."));
        }
    }
}
