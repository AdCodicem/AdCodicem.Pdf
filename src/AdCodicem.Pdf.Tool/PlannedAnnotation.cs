using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The annotations a JSON file has a verb write, and what it says that is not written (<see cref="AnnotationList"/>).</summary>
/// <param name="Annotations">The annotations, page after page.</param>
/// <param name="LeftOut">What is left out, in the order of the file.</param>
internal sealed record PlannedAnnotations(IReadOnlyList<PlannedAnnotation> Annotations, IReadOnlyList<LeftOut> LeftOut);

/// <summary>An annotation to write.</summary>
/// <param name="Where">Its place in the file, as in <c>annotations[3]</c>.</param>
/// <param name="Page">The page it goes on.</param>
/// <param name="Annotation">What it is.</param>
/// <param name="Answers">What answers it.</param>
internal sealed record PlannedAnnotation(string Where, PdfPageIndex Page, PdfAnnotationSpec Annotation, IReadOnlyList<PlannedAnswer> Answers);

/// <summary>An answer to an annotation, or to another answer.</summary>
/// <param name="Where">Its place in the file, as in <c>annotations[3].replies[0]</c>.</param>
/// <param name="Reply">What it says.</param>
/// <param name="Answers">What answers it.</param>
internal closed record PlannedAnswer(string Where, PdfReply Reply, IReadOnlyList<PlannedAnswer> Answers);

/// <summary>An answer in words.</summary>
internal sealed record PlannedReply(string Where, PdfReply Reply, IReadOnlyList<PlannedAnswer> Answers) : PlannedAnswer(Where, Reply, Answers);

/// <summary>An answer that gives a state to what it answers.</summary>
/// <param name="State">The state.</param>
internal sealed record PlannedReview(string Where, PdfReply Reply, PdfReviewState State, IReadOnlyList<PlannedAnswer> Answers) : PlannedAnswer(Where, Reply, Answers);

/// <summary>What a file says and the library does not write.</summary>
/// <param name="Where">An annotation with its answers, or a member of one, by its place in the file.</param>
/// <param name="Reason">Why, in words that are the same wherever the reason is.</param>
internal sealed record LeftOut(string Where, string Reason);
