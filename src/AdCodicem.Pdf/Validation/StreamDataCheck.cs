using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// What decoding the data of each stream reachable from the trailer found: data lost, data malformed, and data the reader's
/// limits left unchecked — the analysis the content rules share (ADR 57).
/// </summary>
/// <remarks>
/// <para>
/// The streams are those the object graph walked (<see cref="ObjectGraph.Streams"/>), checked in the order of their
/// numbers, each decoded once through the filter pipeline's check (<see cref="PdfFilterPipeline.Check"/>): into
/// diagnostics of its own, so that what decoding meets is judged whatever an earlier decoding reported in the document's
/// (#144), and with the output of a last Flate step that no predictor reads counted rather than kept, so that checking a
/// document's streams holds none of what they decode to. What the pipeline reports says what each decoding met: a warning
/// of <see cref="PdfDiagnosticCodes.FilterFailed"/> is data lost or decoded to what may be wrong; a repair of it, a
/// checksum that disagrees with whole data, or a filter no reader decodes, data malformed; a <c>limit.*</c> report, or a
/// value of the chain a guard cut, a decoding the reader stopped. The filters' parameters are the
/// <see cref="PdfValidationRuleIds.StreamDecodeParmsMismatch"/> rule's, which reads them without decoding, and an
/// abbreviated filter name is read as the filter it names, as every reader does: neither is judged here.
/// </para>
/// <para>
/// What the checks read and decode is weighed against <see cref="PdfReaderLimits.MaxContentCheckLength"/> before each
/// stream: once it is spent, the streams left are not decoded, the guard is reported once, and one finding says from which
/// stream on the data was not checked. The data of an encrypted document's streams waits for decryption (M16): it is not
/// decoded, and one finding says how many streams were left so, from which object on (#591).
/// </para>
/// </remarks>
internal sealed class StreamDataCheck
{
    private readonly PdfDocument _document;
    private readonly ObjectGraph _graph;
    private readonly ContentBudget _budget;

    private StreamDataCheck(PdfDocument document, ObjectGraph graph, int room, ContentBudget budget)
    {
        _document = document;
        _graph = graph;
        _budget = budget;
        Lost = new(room);
        Malformed = new(room);
        CheckedInPart = new(room);
    }

    /// <summary>Gets the streams, one finding each, whose data does not decode whole.</summary>
    public ProbeFindings Lost { get; }

    /// <summary>Gets the streams, one finding each, whose data decodes whole but not as its filters write it.</summary>
    public ProbeFindings Malformed { get; }

    /// <summary>Gets the streams whose decoding a limit stopped, and the streams left once the check's bound was spent.</summary>
    public ProbeFindings CheckedInPart { get; }

    /// <summary>Gets how many bytes the checks read and decoded, which <see cref="PdfReaderLimits.MaxContentCheckLength"/> bounds.</summary>
    internal long Weighed => _budget.Weighed;

    /// <summary>
    /// Checks the data of the streams <paramref name="graph"/> walked, writing of each kind of finding the first
    /// <paramref name="room"/> and counting the rest.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="graph">The walk of its object graph, whose streams are checked.</param>
    /// <param name="room">How many findings of each kind are written.</param>
    /// <param name="budget">What the content rules may read and decode across the document, which the change rules spend after.</param>
    /// <exception cref="PdfLimitExceededException">
    /// A decoding, or the check's bound, reached one of the document's guards, and the document was opened with
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/>.
    /// </exception>
    public static StreamDataCheck Run(PdfDocument document, ObjectGraph graph, int room, ContentBudget budget)
    {
        var check = new StreamDataCheck(document, graph, room, budget);
        check.CheckAll();
        return check;
    }

    private void CheckAll()
    {
        var reader = _document.Reader;
        var guard = reader.Guard;
        var bound = guard.Bound(PdfLimit.ContentCheck);
        var streams = _graph.Streams;
        var encrypted = 0;
        var first = default(PdfObjectId);
        long? position = null;

        for (var index = 0; index < streams.Count; index++)
        {
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            reader.Monitor.Check();
            var id = streams[index];

            if (reader.GetObject(id) is not PdfStream stream)
            {
                continue;
            }

            if (stream.Data.MayBeEncrypted)
            {
                if (encrypted++ == 0)
                {
                    first = id;
                    position = stream.Data.Position >= 0 ? stream.Data.Position : null;
                }

                continue;
            }

            // A bound at int.MaxValue bounds nothing (PdfReaderLimits.MaxContentCheckLength).
            if (bound < int.MaxValue && Weighed >= bound)
            {
                LeaveRest(guard, id, stream, streams.Count - index);
                break;
            }

            CheckOne(id, stream);
        }

        LeaveEncrypted(encrypted, first, position);
    }

    /// <summary>
    /// Says, once a validation, that the data of the <paramref name="count"/> streams of an encrypted document the checks
    /// met, the first in <paramref name="first"/> at <paramref name="position"/>, was not checked: it waits for decryption, and a report never passes for a check it did not
    /// make (ADR 57).
    /// </summary>
    private void LeaveEncrypted(int count, PdfObjectId first, long? position)
    {
        if (count > 0 && CheckedInPart.Take())
        {
            CheckedInPart.Keep(new ProbeFinding(
                PdfValidationLocation.OfObject(first, position),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The document is encrypted, and the content rules do not decrypt: the data of {CountText.Of(count, "stream", "streams")}, the first in object {first.Number} {first.Generation}, was not checked.")));
        }
    }

    /// <summary>Decodes the data of one stream, and records what the decoding met.</summary>
    private void CheckOne(PdfObjectId id, PdfStream stream)
    {
        var diagnostics = new PdfDiagnostics { Capacity = int.MaxValue };
        var decoded = PdfFilterPipeline.Check(stream, diagnostics, out var leftEncoded, out var cutByGuard);
        _budget.Spend(Math.Min(stream.Data.Length, stream.Data.LimitGuard.Bound(PdfLimit.StreamLength)) + decoded);

        PdfDiagnostic? lost = null;
        PdfDiagnostic? malformed = null;
        PdfDiagnostic? limit = null;

        foreach (var report in diagnostics)
        {
            if (report.Code == PdfDiagnosticCodes.FilterFailed && report.Severity == PdfDiagnosticSeverity.Warning)
            {
                lost ??= report;
            }
            else if (report.Code is PdfDiagnosticCodes.FilterFailed or PdfDiagnosticCodes.FilterChecksumMismatch or PdfDiagnosticCodes.FilterUnsupported)
            {
                malformed ??= report;
            }
            else if (report.Code.StartsWith("limit.", StringComparison.Ordinal))
            {
                limit ??= report;
            }
        }

        var location = PdfValidationLocation.OfObject(id, stream.Data.Position >= 0 ? stream.Data.Position : null);

        if (lost is { } lostReport && Lost.Take())
        {
            Lost.Keep(new ProbeFinding(location, Describe(id, lostReport)));
        }

        if (malformed is { } malformedReport && Malformed.Take())
        {
            Malformed.Keep(new ProbeFinding(location, Describe(id, malformedReport)));
        }

        if ((limit is not null || leftEncoded || cutByGuard) && CheckedInPart.Take())
        {
            CheckedInPart.Keep(new ProbeFinding(
                location,
                limit is { } limitReport
                    ? string.Create(CultureInfo.InvariantCulture, $"The data of the stream in object {id.Number} {id.Generation} was not decoded whole: {limitReport.Message}")
                    : string.Create(CultureInfo.InvariantCulture, $"The data of the stream in object {id.Number} {id.Generation} was not decoded whole: a value its filters read is one of the reader's limits cut, which the reader reported.")));
        }
    }

    /// <summary>
    /// Reports the check's bound reached at stream <paramref name="id"/>, and the <paramref name="left"/> streams from it on
    /// not checked.
    /// </summary>
    private void LeaveRest(PdfLimitGuard guard, PdfObjectId id, PdfStream stream, int left)
    {
        var position = Math.Max(stream.Data.Position, 0);
        _budget.Reported = true;
        guard.Reach(
            PdfLimit.ContentCheck,
            diagnostics: null,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The validation's content rules read and decoded {CountText.Bytes(Weighed)} of the document's streams; the {CountText.Of(left, "stream", "streams")} from object {id.Number} on {(left == 1 ? "was" : "were")} not checked."),
            position);

        if (CheckedInPart.Take())
        {
            CheckedInPart.Keep(new ProbeFinding(
                PdfValidationLocation.OfObject(id, stream.Data.Position >= 0 ? stream.Data.Position : null),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The content rules read and decoded {CountText.Bytes(Weighed)} of the document's streams, as much as PdfReaderLimits.MaxContentCheckLength lets them: the data of the {CountText.Of(left, "stream", "streams")} from object {id.Number} {id.Generation} on was not checked.")));
        }
    }

    private static string Describe(PdfObjectId id, PdfDiagnostic report) =>
        string.Create(CultureInfo.InvariantCulture, $"The data of the stream in object {id.Number} {id.Generation}: {report.Message}");
}
