using System.Globalization;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamEndUnconfirmed"/>: the file confirms where the data of every stream the document
/// reads ends: those reachable from the trailer, the object streams its index uses, and its cross-reference streams.
/// </summary>
/// <remarks>
/// No <c>endstream</c> follows the data, and no declared length that its object's <c>endobj</c> follows says where it ends;
/// or the data ends short of the length that confirmed it, at an object an index places inside it. The reader took a length
/// it cannot vouch is the stream's — up to the next object, the end of the file, or a declared length nothing confirms —:
/// an error (ADR 45). A missing <c>endstream</c> is the file's fault even where a guard cut or left out the
/// <c>/Length</c>; the reader records the stream only where it is. One finding per stream, at its object and where its data
/// starts; the rule reads no stream data (<see cref="StreamLengthJudge"/>).
/// </remarks>
internal sealed class StreamEndUnconfirmedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamEndUnconfirmed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Error;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var stream in context.JudgedStreams)
        {
            if (stream.LengthFault is { } fault && stream.Id is var id &&
                StreamLengthJudge.Judge(fault) == StreamLengthVerdict.EndUnconfirmed &&
                context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    StreamLengthJudge.Locate(id, fault),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{StreamLengthJudge.DescribeLength(id, fault)}, and {StreamLengthJudge.DescribeEnd(fault)}; the reader took {IO.CountText.Bytes(fault.Taken)}, which nothing confirms."),
                    "Write the stream's data with its length and endstream.");
            }
        }
    }
}
