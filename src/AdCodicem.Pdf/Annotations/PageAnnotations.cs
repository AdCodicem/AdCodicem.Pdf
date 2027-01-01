using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The annotations of one page, and which of them an operation takes out: those chosen, and with each its popup and, where asked, what answers it
/// or is grouped with it, whoever wrote it, to the last answer to an answer.
/// </summary>
/// <remarks>
/// It keeps a few numbers for each annotation of the page, and reads one annotation at a time. Each is taken once, so that answers tied in a circle end.
/// </remarks>
internal sealed class PageAnnotations
{
    private readonly Listed[] _listed;
    private readonly Dictionary<PdfObjectId, int> _byId = [];
    private readonly HashSet<PdfObjectId> _removed = [];

    /// <summary>The annotations taken whose popup and answers are still to be.</summary>
    private readonly Stack<int> _pending = new();

    /// <summary>The first annotation that names each as what it answers or shows, and, for each, the next one that names the same.</summary>
    private readonly Dictionary<PdfObjectId, int> _tied = [];
    private readonly int[] _nextTied;

    private PageAnnotations(PdfPage page, PdfArray array)
    {
        // A page that is no object of its own is refused only where there is something to take out of it.
        (Index, Id, Page, Rotation, Array) = (page.Index, page.Id ?? default, page, page.Rotate, array);
        _listed = new Listed[array.Count];
        _nextTied = new int[array.Count];
    }

    /// <summary>What the choice needs of an annotation.</summary>
    /// <param name="Id">The object it is; null for one written in the page.</param>
    /// <param name="TiedTo">What it answers, or shows as its popup; null for nothing.</param>
    /// <param name="IsPopup">Whether it is a popup.</param>
    /// <param name="IsTaken">Whether it is taken out.</param>
    private record struct Listed(PdfObjectId? Id, PdfObjectId? TiedTo, bool IsPopup, bool IsTaken);

    /// <summary>Gets the page.</summary>
    public PdfPageIndex Index { get; }

    /// <summary>Gets the page's object.</summary>
    public PdfObjectId Id { get; }

    /// <summary>Gets the page, as it was when the annotations were chosen.</summary>
    public PdfPage Page { get; }

    /// <summary>Gets how the page is turned.</summary>
    public PdfPageRotation Rotation { get; }

    /// <summary>Gets the page's <c>/Annots</c>.</summary>
    public PdfArray Array { get; }

    /// <summary>Gets the annotations taken that are objects of their own, and their popups, listed by the page or not.</summary>
    public IReadOnlyCollection<PdfObjectId> Removed => _removed;

    /// <summary>Gets how many annotations are taken.</summary>
    public int Count { get; private set; }

    /// <summary>Gets how many of them are taken because they answer another.</summary>
    public int Replies { get; private set; }

    /// <summary>Tells whether the annotation at <paramref name="position"/> of the array is taken.</summary>
    public bool IsTaken(int position) => _listed[position].IsTaken;

    /// <summary>
    /// Chooses among the annotations of a page.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="pass">Reads them.</param>
    /// <param name="index">The page.</param>
    /// <param name="choice">Says whether an annotation is chosen. A popup it chooses that shows another annotation of the page goes with that one alone, unless <paramref name="takesPopups"/>.</param>
    /// <param name="takesPopups">Whether a popup is chosen as any other annotation.</param>
    /// <param name="goesAlong">Says whether what answers an annotation taken, or is grouped with it, is taken along, as its popup is; null where nothing is.</param>
    /// <returns>The page's annotations; null where none is taken.</returns>
    /// <exception cref="InvalidOperationException">One is taken, and the page is no object of its own.</exception>
    public static PageAnnotations? Of(PdfDocument document, AnnotationPass pass, int index, Func<PdfAnnotation, bool> choice, bool takesPopups, Func<PdfAnnotation, bool>? goesAlong)
    {
        var page = document.Pages[(PdfPageIndex)index];

        if (page.Dictionary.GetArray(AnnotationKeys.Annots) is not { } array)
        {
            return null;
        }

        var annotations = new PageAnnotations(page, array);
        annotations.Choose(pass, page.Id, choice, takesPopups, goesAlong);

        return annotations.Count == 0 ? null
            : page.Id is null || document.GetObject(annotations.Id) is not PdfDictionary ? throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {index} is no page object of its own, and its annotations stay: repair the document's page tree first."))
            : annotations;
    }

    private void Choose(AnnotationPass pass, PdfObjectId? holder, Func<PdfAnnotation, bool> choice, bool takesPopups, Func<PdfAnnotation, bool>? goesAlong)
    {
        List<int>? popups = null;

        for (var i = 0; i < _listed.Length; i++)
        {
            // One listed twice is one annotation, known by its first place, and leaves both.
            if (Array[i] is PdfReference listed && _byId.ContainsKey(listed.Target()))
            {
                _listed[i] = new Listed(listed.Target(), null, false, false);
                continue;
            }

            if (pass.Read(Index, holder, Array[i], i) is not { } annotation)
            {
                continue;
            }

            var isPopup = annotation is PdfPopupAnnotation;
            var tiedTo = annotation switch
            {
                PdfPopupAnnotation popup => popup.Parent,

                // A link and the face of a field are taken out where they are named alone.
                PdfLinkAnnotation or PdfWidgetAnnotation => null,
                _ => (Array[i].AsDictionary().GetRaw(AnnotationKeys.IRT) as PdfReference)?.Target(),
            };
            _listed[i] = new Listed(annotation.Id, tiedTo, isPopup, false);

            if (annotation.Id is { } id)
            {
                _byId.Add(id, i);
            }

            if (tiedTo is { } other && (isPopup || goesAlong?.Invoke(annotation) == true))
            {
                _nextTied[i] = _tied.TryGetValue(other, out var next) ? next : -1;
                _tied[other] = i;
            }

            if (!choice(annotation))
            {
                continue;
            }

            if (isPopup && !takesPopups && tiedTo is not null)
            {
                (popups ??= []).Add(i);
            }
            else
            {
                Take(i);
            }
        }

        foreach (var popup in popups ?? [])
        {
            // It shows nothing of the page: no other annotation takes it along.
            if (!_byId.ContainsKey(_listed[popup].TiedTo!.Value))
            {
                Take(popup);
            }
        }

        if (goesAlong is not null)
        {
            TakeAlong();
        }

        TakeListedAgain();
    }

    /// <summary>Takes the popup and the answers of each annotation taken, and theirs.</summary>
    private void TakeAlong()
    {
        while (_pending.TryPop(out var at))
        {
            var id = _listed[at].Id;

            if (id is { } own && _tied.TryGetValue(own, out var tied))
            {
                for (; tied >= 0; tied = _nextTied[tied])
                {
                    if (!IsGone(tied))
                    {
                        Replies += _listed[tied].IsPopup ? 0 : 1;
                        Take(tied);
                    }
                }
            }

            if (Array[at].AsDictionary()?.GetRaw(AnnotationKeys.Popup) is not PdfReference shown)
            {
                continue;
            }

            if (!_byId.TryGetValue(shown.Target(), out var popup))
            {
                // A popup the page does not list may be in the document's structure still.
                if (id is not null && shown.AsDictionary() is { } unlisted && unlisted.GetName(PdfName.Subtype) == AnnotationKeys.Popup
                    && (unlisted.GetRaw(PdfName.Parent) as PdfReference)?.Target() == id)
                {
                    _ = _removed.Add(shown.Target());
                }
            }
            else if (_listed[popup] is { IsPopup: true } window && !IsGone(popup) && (window.TiedTo is not { } parent || !_byId.ContainsKey(parent)))
            {
                // One that does not say what it shows, or says it wrong: one an annotation that stays has too, which it says, stays.
                Take(popup);
            }
        }
    }

    /// <summary>Takes the other places of the annotations taken that the page lists more than once.</summary>
    private void TakeListedAgain()
    {
        for (var i = 0; i < _listed.Length; i++)
        {
            if (!_listed[i].IsTaken && IsGone(i))
            {
                _listed[i].IsTaken = true;
            }
        }
    }

    private bool IsGone(int at) => _listed[at].IsTaken || (_listed[at].Id is { } id && _removed.Contains(id));

    /// <summary>Takes one that is not gone.</summary>
    private void Take(int at)
    {
        _listed[at].IsTaken = true;
        Count++;
        _pending.Push(at);

        if (_listed[at].Id is { } id)
        {
            _ = _removed.Add(id);
        }
    }
}
