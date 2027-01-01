using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the drawings of the annotations of a page do not keep of them.</summary>
/// <param name="Silenced">How many had a text.</param>
/// <param name="Stilled">How many played something, or acted.</param>
/// <param name="Unapplied">How many were to take out what is under them, which is still there.</param>
internal readonly record struct Lost(int Silenced, int Stilled, int Unapplied)
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AA = PdfName.Get("AA");

    /// <summary>The kinds that play something, of which a drawing shows a still picture.</summary>
    private static readonly HashSet<PdfAnnotationSubtype> s_played =
        [PdfAnnotationSubtype.Sound, PdfAnnotationSubtype.Movie, PdfAnnotationSubtype.Screen, PdfAnnotationSubtype.ThreeD, PdfAnnotationSubtype.RichMedia];

    /// <summary>Counts <paramref name="annotation"/> too.</summary>
    /// <param name="descriptions">Tells the text someone wrote from the library's.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="dictionary">Its dictionary.</param>
    public Lost With(DefaultDescription descriptions, PdfAnnotation annotation, PdfDictionary dictionary) =>
        new(Silenced + (Says(descriptions, annotation, dictionary) ? 1 : 0), Stilled + (Plays(annotation, dictionary) ? 1 : 0), Unapplied + (annotation is PdfRedactAnnotation ? 1 : 0));

    /// <summary>The words a report says of it.</summary>
    public IEnumerable<(PdfOperationCode Code, string Message)> Entries()
    {
        if (Silenced > 0)
        {
            yield return (PdfOperationCode.FlattenContentsLost, string.Create(CultureInfo.InvariantCulture, $"{Silenced} annotation(s) taken out of the page held a text, or an answer, that their drawing does not show."));
        }

        if (Unapplied > 0)
        {
            yield return (PdfOperationCode.FlattenContentsLost, string.Create(CultureInfo.InvariantCulture, $"{Unapplied} redaction(s) taken out of the page were never applied: what they mark is still in the document, and nothing says any more that it was to go."));
        }

        if (Stilled > 0)
        {
            yield return (PdfOperationCode.FlattenActiveContentRemoved, string.Create(CultureInfo.InvariantCulture, $"{Stilled} annotation(s) taken out of the page played something, or acted when used: what they looked like alone stays."));
        }
    }

    /// <summary>Tells whether <paramref name="annotation"/> plays something, or acts when it is used.</summary>
    private static bool Plays(PdfAnnotation annotation, PdfDictionary dictionary) =>
        dictionary.ContainsKey(A) || dictionary.ContainsKey(AA) || (annotation.Subtype is { } subtype && s_played.Contains(subtype));

    /// <summary>Tells whether <paramref name="annotation"/> says what it does not show: free text shows what it says, and a line its caption.</summary>
    private static bool Says(DefaultDescription descriptions, PdfAnnotation annotation, PdfDictionary dictionary) => annotation is not (PdfFreeTextAnnotation or PdfLineAnnotation { IsCaptioned: true })
        && (descriptions.WordsOf(annotation, dictionary) is not null || annotation is PdfMarkupAnnotation { RichText: not null } or PdfMarkupAnnotation { State: not null });
}
