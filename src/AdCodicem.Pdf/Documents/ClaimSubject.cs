namespace AdCodicem.Pdf.Documents;

/// <summary>What a <see cref="ClaimJudge"/> judges, as what it says names it.</summary>
/// <param name="Noun">The thing put on the document.</param>
/// <param name="Service">What puts it there.</param>
/// <param name="Drawing">What it draws.</param>
/// <param name="Opaque">What to do in place of transparency, where a claim forbids it.</param>
/// <param name="ClaimRemoved">What the report calls the taking out of a claim it breaks.</param>
internal sealed record ClaimSubject(string Noun, string Service, string Drawing, string Opaque, PdfOperationCode ClaimRemoved)
{
    /// <summary>Gets a mark, which a stamper puts.</summary>
    public static ClaimSubject Mark { get; } = new(
        "the mark", "the stamper", "the drawing", "draw it opaque, under the page or in a lighter color", PdfOperationCode.StampConformanceClaimRemoved);

    /// <summary>Gets an annotation, which an annotator puts.</summary>
    public static ClaimSubject Annotation { get; } = new(
        "the annotation", "the annotator", "the annotation", "draw it opaque, and underline a text rather than highlight it", PdfOperationCode.AnnotateConformanceClaimRemoved);
}
