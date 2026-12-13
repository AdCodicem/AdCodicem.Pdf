using System.Globalization;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamKeywordEolWrong"/>: the <c>stream</c> keyword of every stream the document reads is
/// followed by its end of line alone.
/// </summary>
/// <remarks>
/// Spaces or tabs between the keyword and its end of line, the <c>/Length</c> counted from past the end of line ending before
/// the <c>endstream</c>: the reader took the data from there, as qpdf does, and reads the stream as it was meant — a warning
/// (ADR 45). Where the length is not confirmed from there either, the white space is the data's start, and the length is
/// judged as any other (<see cref="PdfValidationRuleId.StreamLengthWrong"/>). One finding per stream, at its object and
/// where its data starts; the rule reads no stream data: the reader settled where each stream's data starts as it read the
/// object (<see cref="ValidationContext.JudgedStreams"/>).
/// </remarks>
internal sealed class StreamKeywordEolWrongRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamKeywordEolWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var stream in context.JudgedStreams)
        {
            if (stream.AfterKeywordWhiteSpace && context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    PdfValidationLocation.OfObject(stream.Id, stream.DataStart),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The stream keyword of object {stream.Id.Number} {stream.Id.Generation} is followed by white space before its end of line; the reader took the data from past the end of line, where its /Length ends before endstream."),
                    "Write the end of line right after the stream keyword.");
            }
        }
    }
}
