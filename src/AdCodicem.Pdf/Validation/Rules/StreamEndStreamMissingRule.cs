using System.Globalization;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamEndStreamMissing"/>: the data of every stream the document reads is followed by
/// <c>endstream</c>: those reachable from the trailer, the object streams its index uses, and its cross-reference streams.
/// </summary>
/// <remarks>
/// A stream whose <c>endstream</c> is missing, but whose declared length its object's <c>endobj</c> follows: the reader took
/// that length, which the file confirms, and reads the stream as it was meant — a warning (ADR 45). Where nothing confirms
/// the length, <see cref="PdfValidationRuleId.StreamEndUnconfirmed"/> reports the stream instead. One finding per stream,
/// at its object and where its data starts; the rule reads no stream data (<see cref="StreamLengthJudge"/>).
/// </remarks>
internal sealed class StreamEndStreamMissingRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamEndStreamMissing;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var stream in context.JudgedStreams)
        {
            if (stream.LengthFault is { } fault && stream.Id is var id &&
                StreamLengthJudge.Judge(fault) == StreamLengthVerdict.EndStreamMissing &&
                context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    StreamLengthJudge.Locate(id, fault),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{StreamLengthJudge.DescribeLength(id, fault)}, which its object's endobj follows, but no endstream; the reader took the declared length."),
                    "Write endstream after the stream's data.");
            }
        }
    }
}
