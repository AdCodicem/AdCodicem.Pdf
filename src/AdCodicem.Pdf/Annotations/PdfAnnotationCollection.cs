using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The annotations of a document's pages (<see cref="IPdfAnnotationCollection"/>).</summary>
public sealed class PdfAnnotationCollection : IPdfAnnotationCollection
{
    private readonly PdfDocument _document;

    /// <summary>The pages whose <c>/Annots</c> was reported (<see cref="PdfDiagnosticCode.AnnotationEntryIgnored"/>).</summary>
    private readonly HashSet<int> _reported = new(SeededComparer.Instance);

    /// <summary>The names of the annotations of the page one was last added to, while no other edit is made: many are put on one page in a row.</summary>
    private (PdfObjectId Page, long State, HashSet<string> Names)? _names;

    /// <summary>
    /// The objects annotators added for the annotations they put — each annotation, what it looks like —, which alone a removal withdraws
    /// (<see cref="OrphanedAdditions"/>): an object the caller added stays the caller's.
    /// </summary>
    internal HashSet<PdfObjectId> Made { get; } = [];

    internal PdfAnnotationCollection(PdfDocument document) => _document = document;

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
        return On(_document.Pages[page]);
    }

    /// <summary>Gives the annotation <paramref name="entry"/> of a page's <c>/Annots</c> is; null for none.</summary>
    /// <param name="page">The page.</param>
    /// <param name="holder">The page's object; null for none.</param>
    /// <param name="entry">The entry, as the array has it.</param>
    /// <param name="position">Its place in the array.</param>
    internal PdfAnnotation? Read(PdfPageIndex page, PdfObjectId? holder, PdfObject entry, int position) =>
        entry.AsDictionary() is { } dictionary
            ? AnnotationReader.Read(dictionary) with
            {
                Page = page,
                Id = entry is PdfReference reference ? reference.Target() : null,
                Source = new AnnotationSource(this, holder, position),
            }
            : null;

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

            foreach (var annotation in dictionary.GetArray(AnnotationKeys.Annots) ?? [])
            {
                if (annotation.AsDictionary().GetText(AnnotationKeys.NM) is { } name)
                {
                    _ = names.Add(name);
                }
            }

            known = (id, _document.ChangeState, names);
            _names = known;
        }

        if (asked is { } given)
        {
            return known.Names.Contains(given.Value)
                ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Page {page} has an annotation known as {given.Value} already: give this one another name."))
                : given;
        }

        for (var again = 0; ; again++)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{page} {again} ")));
            Describe(hash, entries);
            var derived = Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 16));

            if (!known.Names.Contains(derived))
            {
                return PdfAnnotationName.Create(derived);
            }
        }
    }

    /// <summary>Notes that the page was given an annotation known as <paramref name="name"/>, the last edit made.</summary>
    internal void Named(PdfObjectId id, PdfAnnotationName name)
    {
        if (_names is { } known && known.Page == id)
        {
            _ = known.Names.Add(name.Value);
            _names = known with { State = _document.ChangeState };
        }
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
        var walked = new HashSet<PdfObjectId>();

        // By index, since what the caller does with an annotation may edit the document, whose pages are then listed anew.
        for (var i = 0; i < _document.Pages.Count; i++)
        {
            var page = _document.Pages[(PdfPageIndex)i];

            if (page.Id is { } id && !walked.Add(id))
            {
                continue;
            }

            foreach (var annotation in On(page))
            {
                yield return annotation;
            }
        }
    }

    private IEnumerable<PdfAnnotation> On(PdfPage page)
    {
        var held = page.Dictionary.Get(AnnotationKeys.Annots);

        if (held is not PdfArray annotations)
        {
            if (held is not (null or PdfNull))
            {
                Report(page.Index, "its /Annots is no array");
            }

            yield break;
        }

        for (var i = 0; i < annotations.Count; i++)
        {
            var entry = annotations[i];

            switch (entry.Resolve())
            {
                case PdfNull:
                    // A reference to nothing is null (ISO 32000-2, 7.3.10): what a removed annotation often leaves.
                    continue;
                case PdfStream:
                    Report(page.Index, "an entry of its /Annots is a stream, whose dictionary is read");
                    break;
                case not PdfDictionary:
                    Report(page.Index, "an entry of its /Annots is no dictionary, and is left out");
                    continue;
            }

            if (Read(page.Index, page.Id, entry, i) is { } annotation)
            {
                yield return annotation;
            }
        }
    }

    private void Report(PdfPageIndex page, string what)
    {
        if (_reported.Add(page.Value))
        {
            _document.Diagnostics.Record(
                PdfDiagnosticSeverity.Warning,
                PdfDiagnosticCode.AnnotationEntryIgnored,
                string.Create(CultureInfo.InvariantCulture, $"The page at index {page} has annotations that are not written as annotations are: {what}."));
        }
    }
}
