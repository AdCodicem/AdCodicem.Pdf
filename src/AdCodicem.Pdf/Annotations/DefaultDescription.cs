using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// What the library writes as the text of an annotation put in a tagged document where the caller gives none: its kind, and the words a stamp shows. It tells
/// a reader who cannot see the page what is there, and nobody wrote it: a drawing that stands for the annotation loses nothing with it, and is not described by it.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="weigh">Weighs a form gone through, by its object and about how long its resources are: stamps may share them.</param>
internal sealed class DefaultDescription(PdfDocument document, Action<PdfObjectId, long> weigh)
{
    /// <summary>What comes before the words of a stamp.</summary>
    private const string StampPrefix = "Stamp: ";

    /// <summary>About how many bytes a form takes to be gone through, and each thing it names.</summary>
    private const int EntryCost = 16;

    /// <summary>The forms known to write with a font, or to draw none that does.</summary>
    private readonly Dictionary<PdfObjectId, bool> _writes = [];

    /// <summary>Gives the description of a stamp that shows <paramref name="words"/>; its kind alone where it shows none.</summary>
    public static string OfStamp(string? words) => words is null ? PdfAnnotationSubtype.Stamp.Value : StampPrefix + words;

    /// <summary>Gives the text someone gave <paramref name="annotation"/>; null where it has none, or the one the library writes: that of a page mark is always.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="dictionary">Its dictionary.</param>
    public string? WordsOf(PdfAnnotation annotation, PdfDictionary dictionary) =>
        string.IsNullOrEmpty(annotation.Contents) || annotation.Contents == annotation.Subtype?.Value || PageMarks.IsAnnotation(dictionary)
            || (annotation is PdfStampAnnotation && annotation.Contents.StartsWith(StampPrefix, StringComparison.Ordinal) && ShowsText(dictionary)) ? null : annotation.Contents;

    /// <summary>Gives what someone said the picture <paramref name="annotation"/> is a stamp of shows; null for none, and for a stamp that shows words, which are read themselves.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="dictionary">Its dictionary.</param>
    public string? OfPicture(PdfAnnotation annotation, PdfDictionary dictionary) =>
        annotation is PdfStampAnnotation && !ShowsText(dictionary) ? WordsOf(annotation, dictionary) : null;

    /// <summary>
    /// Tells whether what a stamp looks like has a font to write with, in its form or in one that draws, or a line, where the save is still to draw it. What a
    /// caller is to draw is not known before, and is the picture the caller said it is.
    /// </summary>
    private bool ShowsText(PdfDictionary dictionary)
    {
        if (AnnotationFlattener.FormOf(dictionary) is not { } form)
        {
            return false;
        }

        PendingAppearance? pending = null;
        _ = document.Changes?.TryGetAppearance(form.Target().Number, out pending);
        return pending is PendingAppearance.OfMark { Placed.Mark: PdfStamp stamp }
            ? stamp.Elements.Any(static element => element is PdfStampLine)
            : Writes(form.Target());
    }

    private bool Writes(PdfObjectId form)
    {
        // By the form that draws each: what writes below one has it write.
        var met = new Dictionary<PdfObjectId, PdfObjectId?> { [form] = null };
        var pending = new Stack<PdfObjectId>([form]);

        while (pending.TryPop(out var id))
        {
            if (_writes.TryGetValue(id, out var writes) && !writes)
            {
                continue;
            }

            var resources = (document.GetObject(id) as PdfStream)?.Dictionary.GetDictionary(PdfName.Resources);

            if (writes || resources.GetDictionary(PdfName.Font) is { Count: > 0 })
            {
                for (PdfObjectId? above = id; above is { } drawing; above = met[drawing])
                {
                    _writes[drawing] = true;
                }

                return true;
            }

            var drawn = resources.GetDictionary(PdfName.XObject);
            weigh(id, (1L + (drawn?.Count ?? 0)) * EntryCost);

            foreach (var (_, named) in drawn ?? [])
            {
                if (named is PdfReference below && met.TryAdd(below.Target(), id))
                {
                    pending.Push(below.Target());
                }
            }
        }

        // None of those gone through does, since each was gone through whole.
        foreach (var id in met.Keys)
        {
            _writes[id] = false;
        }

        return false;
    }
}
