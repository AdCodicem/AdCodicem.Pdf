using System.Buffers;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Joins the streams a page's <c>/Contents</c> gives into the one sequence they are (ISO 32000-1, 7.8.2), white space between
/// them: an operator's operands may lie in two of them, a token in one alone.
/// </summary>
internal static class PdfContentSequence
{
    /// <summary>What an element weighs beside its data, and each filter of a stream: a million references to an empty one end.</summary>
    internal const int DecodingCost = 1024;

    /// <summary>
    /// How many times its encoded data what is read for a stream may be before it weighs, the first time: content deflates to a
    /// tenth or so, and Flate alone gives a thousand times its data at most, which filters one after the other multiply.
    /// </summary>
    private const long Expansion = 64;

    /// <summary>Decodes and joins what <paramref name="contents"/> gives: a stream, or an array of them.</summary>
    /// <param name="contents">The value of <c>/Contents</c>, or a stream of content.</param>
    /// <param name="guard">
    /// The document's guards. The sequence is held to what one stream may decode to
    /// (<see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/>), and what is read and decoded for it to what the content
    /// checks may (<see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/>): an array may name one stream any number of times.
    /// </param>
    /// <param name="reader">
    /// What loads the streams, whose loading again what an array names again and again weighs; null where the document is built in
    /// memory, which loads none.
    /// </param>
    /// <param name="diagnostics">Receives what decoding meets, and the guards reached.</param>
    /// <returns>The content, as far as it was read; empty where there is none.</returns>
    /// <exception cref="PdfLimitExceededException">A guard was reached, and the document asked to throw there.</exception>
    public static ReadOnlyMemory<byte> Join(PdfObject contents, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics) =>
        JoinAndMeasure(contents, guard, reader, diagnostics, [], out _, out _);

    /// <summary>
    /// Decodes and joins what <paramref name="contents"/> gives, as
    /// <see cref="Join(PdfObject, PdfLimitGuard, PdfFileReader?, PdfDiagnostics)"/> does, and says how much of it that is and what it took.
    /// </summary>
    /// <param name="contents">The value of <c>/Contents</c>, or a stream of content.</param>
    /// <param name="guard">The document's guards.</param>
    /// <param name="reader">What loads the streams, or null.</param>
    /// <param name="diagnostics">Receives what decoding meets, and the guards reached.</param>
    /// <param name="read">The streams read before, by where their data is; those read now are added.</param>
    /// <param name="extent">How much of the content was read.</param>
    /// <param name="weight">
    /// What reading and decoding it weighs, past what a stream read for the first time gives of itself, in proportion to the data
    /// the file holds for it (<see cref="Expansion"/>).
    /// </param>
    /// <returns>The content, as far as it was read; empty where there is none.</returns>
    /// <exception cref="PdfLimitExceededException">A guard was reached, and the document asked to throw there.</exception>
    public static ReadOnlyMemory<byte> JoinAndMeasure(
        PdfObject contents, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics, HashSet<StreamPlace> read, out PdfContentExtent extent, out long weight)
    {
        extent = PdfContentExtent.Whole;
        weight = DecodingCost;

        switch (contents.Resolve())
        {
            case PdfStream stream:
                var reloaded = reader?.ReloadingCost ?? 0;
                var data = Decode(stream, diagnostics, ref extent, out var cost);
                weight += WeightOf(stream) + cost + (reader?.ReloadingCost ?? 0) - reloaded - AllowanceOf(stream, read);
                return data;
            case PdfArray pieces:
                return JoinCounting(pieces, guard, reader, diagnostics, read, ref extent, ref weight);
            case PdfNull:
                return ReadOnlyMemory<byte>.Empty;
            default:
                diagnostics.Warn(PdfDiagnosticCode.SyntaxUnexpectedToken, "A page's content is neither a stream nor an array of them: it was read as empty.");
                return ReadOnlyMemory<byte>.Empty;
        }
    }

    /// <summary>Joins the streams with what is loaded again counted, unless whoever asked counts it already.</summary>
    private static ReadOnlyMemory<byte> JoinCounting(
        PdfArray pieces, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics, HashSet<StreamPlace> read, ref PdfContentExtent extent, ref long weight)
    {
        if (reader is null or { CountsReloads: true })
        {
            return Join(pieces, guard, reader, diagnostics, read, ref extent, ref weight);
        }

        reader.CountReloads();

        try
        {
            return Join(pieces, guard, reader, diagnostics, read, ref extent, ref weight);
        }
        finally
        {
            reader.CountReloads(counting: false);
        }
    }

    private static ReadOnlyMemory<byte> Join(
        PdfArray pieces, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics, HashSet<StreamPlace> read, ref PdfContentExtent extent, ref long weight)
    {
        var joined = new ArrayBufferWriter<byte>();
        var most = guard.Bound(PdfLimit.DecodedStream);
        var budget = guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue ? bound : long.MaxValue;
        var reloaded = reader?.ReloadingCost ?? 0;
        var weighed = 0L;
        var allowed = 0L;
        var strays = false;

        foreach (var element in pieces)
        {
            var piece = element.Resolve();
            var stream = piece as PdfStream;
            weighed += DecodingCost;

            if (stream is not null)
            {
                weighed += WeightOf(stream);
            }

            // What the filters give is weighed once they gave it: a stream begun within the bound is decoded whole.
            if (weighed + (reader?.ReloadingCost ?? 0) - reloaded >= budget)
            {
                guard.Reach(PdfLimit.ContentCheck, diagnostics, "The streams of a page's content were not all read.", stream?.Data.Position ?? -1);
                extent = PdfContentExtent.Cut;
                break;
            }

            if (stream is null)
            {
                if (piece is not PdfNull && !strays)
                {
                    strays = true;
                    diagnostics.Warn(PdfDiagnosticCode.SyntaxUnexpectedToken, "A page's array of content streams holds a value that is no stream, which is passed over.");
                }

                continue;
            }

            var data = Decode(stream, diagnostics, ref extent, out var cost).Span;
            weighed += cost;
            allowed += AllowanceOf(stream, read);
            var room = most - joined.WrittenCount;

            if (data.Length >= room)
            {
                joined.Write(data[..room]);
                guard.Reach(PdfLimit.DecodedStream, diagnostics, "The streams of a page's content, joined, were cut.", stream.Data.Position);
                extent = PdfContentExtent.Cut;
                break;
            }

            joined.Write(data);
            joined.Write("\n"u8);
        }

        weight += weighed + (reader?.ReloadingCost ?? 0) - reloaded - allowed;
        return joined.WrittenMemory;
    }

    /// <summary>Gives what <paramref name="stream"/> weighs before it is decoded: its data, and each of its filters.</summary>
    private static long WeightOf(PdfStream stream) =>
        stream.Data.Length + (DecodingCost * (stream.Dictionary.Get(PdfName.Filter) is PdfArray filters ? (long)filters.Count : 1));

    /// <summary>Gives what of a stream's weight is the file's own, the first time the stream is read; none after.</summary>
    private static long AllowanceOf(PdfStream stream, HashSet<StreamPlace> read) =>
        read.Add(StreamPlace.Of(stream.Data)) ? (4 * DecodingCost) + (Expansion * stream.Data.Length) : 0;

    /// <summary>
    /// Decodes a stream, gives what each of its filters produced, with what Flate's readings of its data again took, and lowers
    /// <paramref name="extent"/> where that is not all it holds.
    /// </summary>
    private static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics diagnostics, ref PdfContentExtent extent, out long cost)
    {
        var guard = stream.Data.LimitGuard;
        var repeated = guard.Decodings?.Repeated ?? 0;
        var before = diagnostics.Count;
        var data = PdfFilterPipeline.Decode(
            stream, diagnostics, guard, endHidden: false, reachedBefore: false, discard: false, out var leftEncoded, out var cutByGuard, out var undecoded, out var damaged, out var produced);
        cost = produced + (guard.Decodings?.Repeated ?? 0) - repeated;

        // A checksum that disagrees is damage though the data decodes to its end, and though the library restored it, as a viewer does
        // not: every page of the corpus whose content viewers stop in has one, or data no filter reads on, and no other has. Data
        // that only ends early, viewers draw to its end, and go on.
        var met = damaged ? PdfContentExtent.Damaged : HasFailed(diagnostics, before) ? PdfContentExtent.Doubtful : PdfContentExtent.Whole;

        if (leftEncoded || cutByGuard || stream.HasImageFilter() || (undecoded && !damaged))
        {
            met = PdfContentExtent.Cut;
        }

        extent = met > extent ? met : extent;

        // Data corrupt from its first byte comes back as it was given, and says nothing.
        return undecoded && met == PdfContentExtent.Damaged ? ReadOnlyMemory<byte>.Empty : data;
    }

    /// <summary>
    /// Where a stream's data is, which tells it whatever object leads to it: a file, by the guard of its reader, and an offset in it;
    /// or the data itself where no file holds it.
    /// </summary>
    internal readonly record struct StreamPlace(object Source, long Position)
    {
        /// <summary>Gives where <paramref name="data"/> is.</summary>
        public static StreamPlace Of(PdfStreamData data) => data.Position >= 0 ? new(data.LimitGuard, data.Position) : new(data, -1);

        /// <summary>Hashes through the process's seed: a file chooses its offsets.</summary>
        public override int GetHashCode() => HashCode.Combine(Source, Position);
    }

    /// <summary>Determines whether a filter reported, from <paramref name="from"/> on, that its data is not as it should be.</summary>
    private static bool HasFailed(PdfDiagnostics diagnostics, int from)
    {
        for (var i = from; i < diagnostics.Count; i++)
        {
            if (diagnostics[i].Code == PdfDiagnosticCode.FilterFailed)
            {
                return true;
            }
        }

        return false;
    }
}
