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
    private const int DecodingCost = 1024;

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
    public static ReadOnlyMemory<byte> Join(PdfObject contents, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics)
    {
        switch (contents.Resolve())
        {
            case PdfStream stream:
                return stream.Decode(diagnostics);
            case PdfArray pieces:
                return JoinCounting(pieces, guard, reader, diagnostics);
            case PdfNull:
                return ReadOnlyMemory<byte>.Empty;
            default:
                diagnostics.Warn(PdfDiagnosticCode.SyntaxUnexpectedToken, "A page's content is neither a stream nor an array of them: it was read as empty.");
                return ReadOnlyMemory<byte>.Empty;
        }
    }

    /// <summary>Joins the streams with what is loaded again counted, unless whoever asked counts it already.</summary>
    private static ReadOnlyMemory<byte> JoinCounting(PdfArray pieces, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics)
    {
        if (reader is null or { CountsReloads: true })
        {
            return Join(pieces, guard, reader, diagnostics);
        }

        reader.CountReloads();

        try
        {
            return Join(pieces, guard, reader, diagnostics);
        }
        finally
        {
            reader.CountReloads(counting: false);
        }
    }

    private static ReadOnlyMemory<byte> Join(PdfArray pieces, PdfLimitGuard guard, PdfFileReader? reader, PdfDiagnostics diagnostics)
    {
        var joined = new ArrayBufferWriter<byte>();
        var most = guard.Bound(PdfLimit.DecodedStream);
        var budget = guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue ? bound : long.MaxValue;
        var reloaded = reader?.ReloadingCost ?? 0;
        var weighed = 0L;
        var strays = false;

        foreach (var element in pieces)
        {
            var piece = element.Resolve();
            var stream = piece as PdfStream;
            weighed += DecodingCost;

            if (stream is not null)
            {
                weighed += stream.Data.Length + (DecodingCost * (stream.Dictionary.Get(PdfName.Filter) is PdfArray filters ? (long)filters.Count : 1));
            }

            // What the filters give is weighed once they gave it: a stream begun within the bound is decoded whole.
            if (weighed + (reader?.ReloadingCost ?? 0) - reloaded >= budget)
            {
                guard.Reach(PdfLimit.ContentCheck, diagnostics, "The streams of a page's content were not all read.", stream?.Data.Position ?? -1);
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

            var data = Decode(stream, diagnostics, out var cost).Span;
            weighed += cost;
            var room = most - joined.WrittenCount;

            if (data.Length >= room)
            {
                joined.Write(data[..room]);
                guard.Reach(PdfLimit.DecodedStream, diagnostics, "The streams of a page's content, joined, were cut.", stream.Data.Position);
                break;
            }

            joined.Write(data);
            joined.Write("\n"u8);
        }

        return joined.WrittenMemory;
    }

    /// <summary>Decodes a stream, and gives what each of its filters produced, with what Flate's readings of its data again took.</summary>
    private static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics diagnostics, out long cost)
    {
        var guard = stream.Data.LimitGuard;
        var repeated = guard.Decodings?.Repeated ?? 0;
        var data = PdfFilterPipeline.Decode(
            stream, diagnostics, guard, endHidden: false, reachedBefore: false, discard: false, out _, out _, out _, out var produced);
        cost = produced + (guard.Decodings?.Repeated ?? 0) - repeated;
        return data;
    }
}
