using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>What the annotations the pages list say of one another: what each answers (<c>/IRT</c>), and the window each opens (<c>/Popup</c>).</summary>
/// <remarks>
/// <para>
/// Each page is read once, whatever array it lists its annotations in, and each annotation once for each page that lists it, a popup once for each
/// annotation that names it. What is kept is a number for each annotation that answers another. The chains are followed over those numbers, each
/// annotation once, however many chains lead through it.
/// </para>
/// <para>
/// What a guard left out of the index, or cut, is not judged (ADR 34).
/// </para>
/// </remarks>
internal sealed class AnnotationThreads
{
    private static readonly PdfName Popup = PdfName.Get("Popup");

    private readonly PdfFileReader _reader;

    /// <summary>What each annotation that answers another answers, by the numbers of their objects.</summary>
    private readonly Dictionary<int, int> _answered = new(SeededComparer.Instance);

    private AnnotationThreads(PdfFileReader reader, int room)
    {
        _reader = reader;
        ReplyCycles = new(room);
        PopupParents = new(room);
    }

    /// <summary>Gets the circles of annotations that answer one another, one finding each.</summary>
    public ProbeFindings ReplyCycles { get; }

    /// <summary>Gets the popups that name as what opens them another annotation than the one that names them, one finding each.</summary>
    public ProbeFindings PopupParents { get; }

    /// <summary>Reads the annotations of <paramref name="document"/>, writing of each kind of fault the first <paramref name="room"/>.</summary>
    public static AnnotationThreads Run(PdfDocument document, PageTreeWalk pages, int room)
    {
        var threads = new AnnotationThreads(document.Reader, room);
        var listed = new List<int>();
        var arrays = new HashSet<int>(SeededComparer.Instance);
        var visited = new HashSet<int>(SeededComparer.Instance);
        var order = new List<KeyValuePair<int, int>>(pages.PageIndexes);
        order.Sort(static (a, b) => a.Value.CompareTo(b.Value));

        foreach (var (number, _) in order)
        {
            threads._reader.Monitor.Check();

            if (threads._reader.GetObject(new PdfObjectId(number)) is not PdfDictionary page || page.GetRaw(PdfName.Annots) is not { } held ||
                (held is PdfReference shared && (threads._reader.LeftByGuard(shared) || !arrays.Add(shared.Target().Number))) ||
                held.Resolve() is not PdfArray annotations)
            {
                continue;
            }

            foreach (var entry in annotations)
            {
                // An annotation written in the array is named by none, and answers without being answered.
                if (entry is PdfReference reference && !threads._reader.LeftByGuard(reference) && visited.Add(reference.Target().Number))
                {
                    threads._reader.Monitor.Check();
                    threads.Read(reference, listed);
                }
            }
        }

        threads.Follow(listed);
        return threads;
    }

    private void Read(PdfReference reference, List<int> listed)
    {
        if (reference.AsDictionary() is not { } annotation)
        {
            return;
        }

        var id = reference.Target();

        if (annotation.GetRaw(AnnotationKeys.IRT) is PdfReference answered)
        {
            _answered[id.Number] = answered.Target().Number;
            listed.Add(id.Number);
        }

        if (annotation.GetRaw(PdfName.Parent) is PdfReference own && own.Target() == id && annotation.GetName(PdfName.Subtype) == Popup)
        {
            Mismatched(id, "names itself as the annotation that opens it");
        }

        if (annotation.GetRaw(Popup) is PdfReference popup && !_reader.LeftByGuard(popup) && popup.AsDictionary() is { } window &&
            window.GetRaw(PdfName.Parent) is { } parent && (parent as PdfReference)?.Target() is var named && named != id && named != popup.Target())
        {
            Mismatched(popup.Target(), string.Create(
                CultureInfo.InvariantCulture,
                $"is opened by the annotation {id.Number} {id.Generation} R and names {(named is { } other ? $"{other.Number} {other.Generation} R" : "no object")} as what opens it"));
        }
    }

    private void Mismatched(PdfObjectId popup, string what)
    {
        if (PopupParents.Take())
        {
            PopupParents.Keep(new ProbeFinding(PdfValidationLocation.OfObject(popup), $"The popup annotation {what}: a viewer shows a text beside another annotation, or none."));
        }
    }

    /// <summary>Follows what each annotation answers until one that answers nothing, or one a chain passed already: where it is this chain, a circle closes.</summary>
    private void Follow(List<int> listed)
    {
        // The chain each annotation was passed on, by the annotation that began it.
        var passed = new Dictionary<int, int>(SeededComparer.Instance);

        foreach (var start in listed)
        {
            _reader.Monitor.Check();
            var at = start;

            while (_answered.TryGetValue(at, out var next) && passed.TryAdd(at, start))
            {
                at = next;
            }

            if (passed.TryGetValue(at, out var chain) && chain == start && ReplyCycles.Take())
            {
                ReplyCycles.Keep(new ProbeFinding(
                    PdfValidationLocation.OfObject(new PdfObjectId(at)),
                    "The annotation answers another that, from one to the next, answers it: no viewer can tell which began the thread."));
            }
        }
    }
}
