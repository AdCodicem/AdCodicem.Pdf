using System.Globalization;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamLengthWrong"/>: the <c>/Length</c> of every stream the document reads gives the
/// length of its data: those reachable from the trailer, the object streams its index uses, and its cross-reference streams.
/// </summary>
/// <remarks>
/// A <c>/Length</c> that is missing, is not an integer a stream can have, names an object that gives none, or gives another
/// length than the data's, where an <c>endstream</c> ends the data: the reader took the data up to that keyword, as every
/// reader does, and reads the stream as it was meant — a warning (ADR 45). One finding per stream, at its object and where
/// its data starts. A length a guard cut or left out of the index is the guard's, and judged by none of the stream rules.
/// The rule reads no stream data: the reader settled where each stream's data ends as it read the object
/// (<see cref="StreamLengthJudge"/>).
/// </remarks>
internal sealed class StreamLengthWrongRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamLengthWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var stream in context.JudgedStreams)
        {
            if (stream.LengthFault is { } fault && stream.Id is var id &&
                StreamLengthJudge.Judge(fault) == StreamLengthVerdict.LengthWrong &&
                context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    StreamLengthJudge.Locate(id, fault),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{StreamLengthJudge.DescribeLength(id, fault)}, but the endstream after it ends {IO.CountText.Bytes(fault.Found ?? fault.Taken)} of data; the reader took those."),
                    "Set /Length to the length of the data.");
            }
        }
    }
}
