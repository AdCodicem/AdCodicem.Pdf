using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>Applies the chain of filters declared by a stream.</summary>
internal static class PdfFilterPipeline
{
    /// <summary>
    /// Decodes a stream's data, stopping at an image filter, at a filter it does not know, and past the most filters the
    /// reader's guard lets data pass through.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Image filters are left in place on purpose: a JPEG inside a PDF is already a JPEG, and decoding it
    /// to pixels only to encode it again is both slow and lossy. Callers that want pixels ask for them. A filter
    /// the library does not know leaves the data as the filters before it decoded it: the filters after it would
    /// decode what it encoded, and meet a fault of their own, or none, in data they cannot read.
    /// </para>
    /// <para>
    /// The chain is read as other readers read what ISO 32000-1 does not allow, and what was read so is reported before any
    /// filter runs, at the stream's data (<see cref="FilterChain.Report"/>): a filter named by its abbreviation is the
    /// filter it abbreviates, and a parameter's value ISO 32000-1 does not allow is replaced (#162, #250). A predictor's
    /// rows are undone at 1, 2, 4, 8 and 16 bits a component, a PNG row whose filter type PNG does not define is read as
    /// unfiltered and reported as the predictor's fault, and a last row the data holds in part is kept and undone as far as
    /// it goes, reported so where nothing else accounts for it.
    /// </para>
    /// </remarks>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="diagnostics">Receives what decoding met; when none are supplied, the stream's document does.</param>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding reaches one of its document's guards, and the document was opened to throw when it does.
    /// </exception>
    public static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics? diagnostics = null) =>
        Decode(stream, diagnostics, stream.Data.LimitGuard);

    /// <summary>Decodes a stream's data under the guards given, rather than those of its document.</summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="diagnostics">
    /// Receives what decoding met; when none are supplied, the guard's document does, so that a stream read
    /// from a document is never decoded in silence.
    /// </param>
    /// <param name="guard">Bounds what each filter's output may be and how many filters run, and says what reaching either does.</param>
    public static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics? diagnostics, PdfLimitGuard guard) =>
        Decode(stream, diagnostics, guard, endHidden: false, reachedBefore: false, discard: false, out _, out _, out _, out _, out _);

    /// <summary>
    /// Decodes a stream's data under its document's guards, and says whether one of them ended decoding — the most filters
    /// the reader lets data pass through, or a value the filters read that a guard cut or left out of the index: what comes
    /// back is then the data still encoded by the filters past it, no part of what the stream decodes to —, and whether one
    /// cut the data, as a reader of its rows or its objects must know. Data a proven <c>endstream</c> ended past white space
    /// and comments that only a hidden length says are the data's or not (<see cref="PdfStreamData.EndHidden"/>) decodes up
    /// to where that run starts, the first filter's running out there saying nothing of the file, and the data cut by a
    /// guard where its output may lack what the run holds; Flate data whose deflate body ends in the data as taken is
    /// whole.
    /// </summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="diagnostics">Receives what decoding met; when none are supplied, the stream's document does.</param>
    /// <param name="leftEncoded">
    /// Whether <see cref="Documents.PdfReaderLimits.MaxFilterChainLength"/> ended decoding, or a value the filters read that
    /// a guard cut or left out of the index did (#263).
    /// </param>
    /// <param name="cutByGuard">
    /// Whether the data decoded is cut by a guard: the stream's own data, which the reader read in part, or what a filter
    /// stopped at <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/>, or what a first filter that ran out where
    /// a guard hides the data's end decoded to. A guard that loading a value the filters read reaches is that value's, and
    /// does not cut the data.
    /// </param>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding reaches one of its document's guards, and the document was opened to throw when it does.
    /// </exception>
    public static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics? diagnostics, out bool leftEncoded, out bool cutByGuard) =>
        Decode(stream, diagnostics, stream.Data.LimitGuard, endHidden: false, reachedBefore: false, discard: false, out leftEncoded, out cutByGuard, out _, out _, out _);

    /// <summary>
    /// Decodes a stream's data as <see cref="Decode(PdfStream, PdfDiagnostics?, out bool, out bool)"/> does, its end, with
    /// <paramref name="endHidden"/>, one a guard hides: a filter that runs out there says nothing of the file, as for data a
    /// guard cut, while a fault in what it read is the file's still. It says, too, whether the filters left the data
    /// undecoded, as a reader of a cross-reference stream's rows must know (#221).
    /// </summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="diagnostics">Receives what decoding met; when none are supplied, the stream's document does.</param>
    /// <param name="endHidden">
    /// Whether where the data ends is the guard's to hide: data a search took up to an <c>endstream</c> nothing confirmed,
    /// where the length that would say is one a guard cut, or a guard on decoding kept the data from being taken again to
    /// it. The data decodes as data a guard cut does — a last group a filter holds in part, which the hidden end may have
    /// parted, is dropped, and a predictor's last row undone as far as it goes —, though it is not counted as cut by it: a
    /// group dropped so counts against <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/> all the same, and
    /// against what the filters before the last share, the whole data holding at least as much; a Flate step whose deflate
    /// body ends in the data decodes whole, its own predictor and the filters after it given data whose end is the file's.
    /// A filter after it is given less, and may stay within the bound where the whole data would not: a decoding of data whose end is hidden that a
    /// decoding of it reached the bound before keeps that verdict, with <paramref name="reachedBefore"/>.
    /// </param>
    /// <param name="reachedBefore">
    /// Whether a decoding of the same data stopped at <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/> before,
    /// and reported it: the data comes back cut by the guard, and no filter reports it again.
    /// </param>
    /// <param name="leftEncoded">As the other overload gives it.</param>
    /// <param name="cutByGuard">As the other overload gives it.</param>
    /// <param name="undecoded">
    /// Whether what comes back is not what the stream's filters decode it to, though no guard ended decoding: a filter the
    /// library does not know, an element of <c>/Filter</c> that names no filter, or a <c>/Filter</c> that is neither a name
    /// nor an array, was left data to decode, or Flate data was corrupt before its first byte decodes — the one fault of a
    /// filter that leaves the data as it was given —, with filters before it that decoded the data or none. What comes
    /// back is then the data as the filters before that one left it, which a reader of the rows the stream decodes to cannot
    /// read as such (#221). A filter that decoded part of its data before a fault gives what it decoded, and any other
    /// filter that decodes none of its data — LZW whose first code is undefined, ASCIIHex or ASCII85 data that encodes
    /// nothing —, or is given none, gives none: this says neither; an image filter leaves the image on purpose, which this
    /// does not say either; a guard that ended decoding is <paramref name="leftEncoded"/>'s.
    /// </param>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding reaches one of its document's guards, and the document was opened to throw when it does.
    /// </exception>
    public static ReadOnlyMemory<byte> Decode(
        PdfStream stream,
        PdfDiagnostics? diagnostics,
        bool endHidden,
        bool reachedBefore,
        out bool leftEncoded,
        out bool cutByGuard,
        out bool undecoded) =>
        Decode(stream, diagnostics, stream.Data.LimitGuard, endHidden, reachedBefore, discard: false, out leftEncoded, out cutByGuard, out undecoded, out _, out _);

    /// <summary>
    /// Decodes a stream's data as the validator's content rules check it (ADR 57): into <paramref name="diagnostics"/>, which
    /// receive what this decoding met whatever an earlier one reported, the output of a last Flate step without a predictor
    /// counted rather than kept, so that checking a document's streams holds none of what they decode to.
    /// </summary>
    /// <param name="stream">The stream to check.</param>
    /// <param name="diagnostics">Receives what decoding met: the caller's own, never the document's.</param>
    /// <param name="leftEncoded">As <see cref="Decode(PdfStream, PdfDiagnostics?, out bool, out bool)"/> gives it.</param>
    /// <param name="cutByGuard">As <see cref="Decode(PdfStream, PdfDiagnostics?, out bool, out bool)"/> gives it.</param>
    /// <returns>
    /// How many bytes the decoding produced, every filter's output counted, kept or not — what a filter before the last
    /// passes along included, which the last may decode to nothing —, as the content rules weigh it against
    /// <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/>.
    /// </returns>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding reaches one of its document's guards, and the document was opened to throw when it does.
    /// </exception>
    public static long Check(PdfStream stream, PdfDiagnostics diagnostics, out bool leftEncoded, out bool cutByGuard)
    {
        _ = Decode(
            stream, diagnostics, stream.Data.LimitGuard, endHidden: false, reachedBefore: false, discard: true, out leftEncoded, out cutByGuard, out _, out _, out var produced);
        return produced;
    }

    /// <summary>Decodes a stream's data, and says how much of <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/> that takes.</summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="diagnostics">Receives what decoding met.</param>
    /// <param name="produced">How many bytes the decoding produced, as <see cref="Check"/> gives it.</param>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding reaches one of its document's guards, and the document was opened to throw when it does.
    /// </exception>
    public static ReadOnlyMemory<byte> Decode(PdfStream stream, PdfDiagnostics diagnostics, out long produced) =>
        Decode(stream, diagnostics, stream.Data.LimitGuard, endHidden: false, reachedBefore: false, discard: false, out _, out _, out _, out _, out produced);

    /// <summary>
    /// Decodes a stream's data as <see cref="Decode(PdfStream, PdfDiagnostics?, bool, bool, out bool, out bool, out bool)"/> does, and says how many bytes that
    /// produced, as <see cref="Check"/> gives it.
    /// </summary>
    internal static ReadOnlyMemory<byte> Decode(
        PdfStream stream, PdfDiagnostics diagnostics, bool endHidden, bool reachedBefore, out bool leftEncoded, out bool cutByGuard, out bool undecoded, out long produced) =>
        Decode(stream, diagnostics, stream.Data.LimitGuard, endHidden, reachedBefore, discard: false, out leftEncoded, out cutByGuard, out undecoded, out _, out produced);

    /// <summary>
    /// Decodes a stream's data apart, as <see cref="Decode(PdfStream, PdfDiagnostics?, bool, bool, out bool, out bool, out bool)"/>
    /// does but under guards that neither throw nor report (<see cref="PdfLimitGuard.Apart"/>), what it meets reported
    /// nowhere: for a reading that only learns what the data holds, which a load of the stream reports.
    /// </summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="leftEncoded">Whether a guard, or a value the filters read, ended decoding.</param>
    /// <param name="undecoded">Whether the filters left the data undecoded.</param>
    internal static ReadOnlyMemory<byte> DecodeApart(PdfStream stream, out bool leftEncoded, out bool undecoded) =>
        Decode(
            stream,
            new PdfDiagnostics { Capacity = int.MaxValue },
            stream.Data.LimitGuard.Apart(),
            endHidden: false,
            reachedBefore: false,
            discard: false,
            out leftEncoded,
            out _,
            out undecoded,
            out _,
            out _);

    /// <summary>
    /// Decodes a stream's data apart, as <see cref="DecodeApart"/> does, and says whether that is all it holds: false where a
    /// guard cut it, where the filters left it encoded — an image filter among them —, or where one of them met damage and
    /// kept what came before. Data whose checksum alone disagrees is whole: every reader decodes the same bytes.
    /// </summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="data">What it decodes to, as far as it does.</param>
    /// <param name="cost">How many bytes the filters produced, every filter's output counted, with what Flate's readings of its data again took.</param>
    internal static bool TryDecodeWhole(PdfStream stream, out ReadOnlyMemory<byte> data, out long cost)
    {
        var diagnostics = new PdfDiagnostics();
        var count = stream.Data.LimitGuard.Decodings ?? new PdfLimitGuard.DecodingCount();
        var before = count.Repeated;
        data = Decode(
            stream,
            diagnostics,
            stream.Data.LimitGuard.Apart(count),
            endHidden: false,
            reachedBefore: false,
            discard: false,
            out var leftEncoded,
            out var cutByGuard,
            out var undecoded,
            out _,
            out var produced);
        cost = produced + count.Repeated - before;

        if (leftEncoded || cutByGuard || undecoded || stream.HasImageFilter())
        {
            return false;
        }

        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.FilterFailed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Decodes a stream's data apart, as <see cref="DecodeApart"/> does, each filter's output bounded by
    /// <paramref name="maxDecodedLength"/> where that is below the document's own bound: for a decoding the caller budgets.
    /// </summary>
    /// <param name="stream">The stream to decode.</param>
    /// <param name="maxDecodedLength">The most bytes a filter may produce.</param>
    /// <param name="leftEncoded">Whether a guard, or a value the filters read, ended decoding.</param>
    /// <param name="cutByGuard">Whether the data decoded is cut by a guard, the bound given included.</param>
    /// <param name="undecoded">Whether the filters left the data undecoded.</param>
    /// <param name="produced">How many bytes the filters produced, every filter's output counted.</param>
    internal static ReadOnlyMemory<byte> DecodeWithin(
        PdfStream stream, int maxDecodedLength, out bool leftEncoded, out bool cutByGuard, out bool undecoded, out long produced) =>
        Decode(
            stream,
            new PdfDiagnostics(),
            stream.Data.LimitGuard.Within(maxDecodedLength),
            endHidden: false,
            reachedBefore: false,
            discard: false,
            out leftEncoded,
            out cutByGuard,
            out undecoded,
            out _,
            out produced);

    /// <summary>
    /// Decodes a stream's data, and counts what the filters read and produced among the document's decodings
    /// (<see cref="PdfLimitGuard.Decodings"/>), a decoding a guard threw out of included. Flate counts its own work besides, which
    /// may be far more than what it read and produced. <paramref name="damaged"/> says whether a filter met a fault in the data it
    /// read, or a checksum that disagrees, restored or not: data that only ends early, or whose predictor's rows are wrong, has none.
    /// </summary>
    internal static ReadOnlyMemory<byte> Decode(
        PdfStream stream,
        PdfDiagnostics? diagnostics,
        PdfLimitGuard guard,
        bool endHidden,
        bool reachedBefore,
        bool discard,
        out bool leftEncoded,
        out bool cutByGuard,
        out bool undecoded,
        out bool damaged,
        out long produced)
    {
        produced = 0;

        try
        {
            return DecodeReporting(stream, diagnostics, guard, endHidden, reachedBefore, discard, out leftEncoded, out cutByGuard, out undecoded, out damaged, out produced);
        }
        catch (PdfLimitExceededException limit) when (limit.Code == PdfDiagnosticCode.LimitDecodedStream)
        {
            // The filter that reached the bound produced as much before it threw.
            guard.Decodings?.Add(limit.Limit);
            throw;
        }
        finally
        {
            guard.Decodings?.Add(produced);
        }
    }

    private static ReadOnlyMemory<byte> DecodeReporting(
        PdfStream stream,
        PdfDiagnostics? diagnostics,
        PdfLimitGuard guard,
        bool endHidden,
        bool reachedBefore,
        bool discard,
        out bool leftEncoded,
        out bool cutByGuard,
        out bool undecoded,
        out bool damaged,
        out long produced)
    {
        diagnostics ??= guard.DocumentDiagnostics;

        // Every value the filters are decoded with is resolved before any of the data is read: one an object stream holds
        // decodes that stream while this one holds nothing decoded (#165).
        var chain = FilterChain.Resolve(stream.Dictionary, guard.Bound(PdfLimit.FilterChain));
        var data = stream.GetRawBytes();
        guard.Decodings?.Add(data.Length);

        // The document's own diagnostics hold what decoding a stream of the document met once, however often the stream is
        // decoded: the reader decodes an object stream again once its budget let it go, a rebuild and the validator decode
        // it once more, and a caller who passes those diagnostics, or none, as often as it likes (#144). The decoding reports
        // apart, and what the document holds already is not moved in, so that a repeat takes no room there. Diagnostics a
        // caller passes of its own hold every decoding's reports. The values the filters read decoded before, each moving
        // its own reports in.
        if (diagnostics is null || !ReferenceEquals(diagnostics, guard.DocumentDiagnostics))
        {
            // Data MaxStreamLength cut is reported once in the document's diagnostics, as the reader reads it; diagnostics of
            // a caller's own receive it with each decoding, as they receive what decoding meets.
            if (diagnostics is not null && stream.Data.CutByGuard && stream.Data.Length > guard.Bound(PdfLimit.StreamLength))
            {
                guard.Reach(PdfLimit.StreamLength, diagnostics, guard.DescribeStreamLengthCut(), stream.Data.Position);
            }

            return DecodeChain(stream, chain, data, diagnostics, guard, endHidden, reachedBefore, discard, out leftEncoded, out cutByGuard, out undecoded, out damaged, out produced);
        }

        var decodings = diagnostics.Decodings;
        var mark = decodings.GetMark();

        try
        {
            return DecodeChain(stream, chain, data, decodings, guard, endHidden, reachedBefore, discard, out leftEncoded, out cutByGuard, out undecoded, out damaged, out produced);
        }
        finally
        {
            // Thrown at a guard or not, what the decoding met before is moved in.
            decodings.MoveDecodingReportsTo(diagnostics, mark);
        }
    }

    /// <summary>Decodes <paramref name="data"/> through the filters of <paramref name="chain"/>, reporting into <paramref name="diagnostics"/>.</summary>
    private static ReadOnlyMemory<byte> DecodeChain(
        PdfStream stream,
        FilterChain chain,
        ReadOnlyMemory<byte> data,
        PdfDiagnostics? diagnostics,
        PdfLimitGuard guard,
        bool endHidden,
        bool reachedBefore,
        bool discard,
        out bool leftEncoded,
        out bool cutByGuard,
        out bool undecoded,
        out bool damaged,
        out long produced)
    {
        leftEncoded = false;
        damaged = false;

        // What every filter decoded, kept or counted, and what a hidden end had decoded again (Check).
        produced = 0;

        // Whether the data a filter is given ends where the file's may not: data the reader cut at one of its limits —
        // MaxStreamLength, or the window a guard stopped at, cut the stream's data, or a filter before it stopped at
        // MaxDecodedStreamLength —, or data whose end the caller says a guard hides, or what a first filter that ran out
        // where a guard hides the data's end decoded. Every filter after it is given such data — but past a Flate step whose
        // deflate body ended in it, which decoded whole —, and a cut is reported once, by the guard that made it. A filter drops a last group such data holds in part, and counts it against the bound
        // all the same (Ascii85Filter, AsciiHexFilter), and against what the filters before the last share.
        var cut = stream.Data.CutByGuard || endHidden;

        // Data whose endstream is proven its own past white space and comments only a hidden length says are the data's or
        // not (#224): the first filter decodes it up to where that run starts. What it meets before is the file's, its
        // running out there says nothing of the file, and where its output may lack what the run holds — Flate that lost
        // its tail, LZW or RunLength data without its end marker —, the output's end is the guard's, as of data a guard
        // cut, for the filters after it and the reader of what the stream decodes to. Flate data whose deflate body ends
        // in the data as the search took it is whole however the run reads, its checksum alone reaching into it. White
        // space decodes to nothing in ASCII85 or ASCIIHex data, whose output is whole, and so does a comment in ASCIIHex,
        // which no valid hexadecimal data holds; in ASCII85 a % is a digit, and no comment ends the data.
        var hidden = stream.Data.EndHidden && !cut;
        var endCut = false;

        // A guard a decoding of the same data reached before was reported then: its verdict stands, whatever this one meets.
        var limitReported = reachedBefore;

        // The filters before the last share one bound for what they pass along together, and the last keeps its own: a
        // stream of one or two filters decodes as each filter alone would, and a chain however long holds, and fills, no
        // more than twice the bound (#166). A /Crypt filter is no step: it passes its data along as it is, holds nothing
        // more, and is never the last. Under a bound the reader cannot raise, the filters share none either.
        var bound = guard.Bound(PdfLimit.DecodedStream);
        var shared = bound >= Array.MaxLength ? long.MaxValue : bound;
        chain.Report(diagnostics, stream.Data);

        foreach (var step in chain)
        {
            // Every filter decodes nothing to nothing, and says nothing of it: the filters left would only cost their
            // number, which the file chooses.
            if (data.IsEmpty)
            {
                break;
            }

            var last = step.Index == chain.LastIndex;
            var maxLength = last ? bound : (int)Math.Clamp(shared, 0, bound);
            var given = data;
            var silenced = false;
            var checksumHidden = false;
            FlateDecoding? decodedBefore = null;

            if (hidden)
            {
                hidden = false;
                silenced = true;
                var run = HiddenRunStart(data.Span, comments: step.Name != PdfName.ASCII85Decode);
                var first = new FlateDecoding([], Repaired: false, FlateEnding.Whole, FaultAt: 0, LineEndingEdit.None, Limited: false);
                var clean = false;

                var bodyEnds = step.Name == PdfName.FlateDecode && FlateBodyEnds(data, maxLength, guard.Decodings, out first, out clean);

                if (bodyEnds)
                {
                    if (clean)
                    {
                        produced += first.Decoded.Length;
                        data = ApplyPredictor(first.Decoded, step, diagnostics, stream.Data.Position, cut: false, ended: true);
                        shared -= data.Length;
                        continue;
                    }

                    // A checksum that disagrees only where it reaches into the run says nothing of the file. Only one that
                    // disagrees over the data as taken, and that no end-of-line edit repaired, is asked about: raw deflate
                    // has none, and a short one that agrees as far as it goes, or is missing, disagrees with nothing, so
                    // their data is not decoded a third time for an answer nothing reads.
                    var asked = first.Ending == FlateEnding.ChecksumMismatch && run < data.Length;
                    checksumHidden = asked && !ChecksumDisagrees(data[..run], maxLength, guard.Decodings);

                    // That decoding again decodes about as much as the first. The step is given the data the first decoded,
                    // whose outcome it takes rather than decoding it again — the line-ending search the first ran, up to
                    // 64 decodings, run once (#828) —, and its output is counted as the step's.
                    produced += asked ? first.Decoded.Length : 0;
                    decodedBefore = first;
                }
                else
                {
                    produced += first.Decoded.Length;
                    data = data[..run];

                    // Data that is all the run decodes to nothing, which may lack all the run holds, but in ASCII85 or
                    // ASCIIHex data.
                    if (data.IsEmpty)
                    {
                        endCut = step.Name != PdfName.ASCII85Decode && step.Name != PdfName.ASCIIHexDecode;
                        break;
                    }
                }
            }

            data = ApplyOne(
                step,
                data,
                new Bounds(maxLength, Shared: maxLength < bound),
                diagnostics,
                stream.Data.Position,
                guard,
                ref cut,
                silenced,
                checksumHidden,
                decodedBefore,
                discard && last,
                ref limitReported,
                out var dropped,
                out var failed,
                out var ranOut,
                out var faulty,
                out var discarded);

            damaged |= faulty;

            // Data a filter could not decode at all comes back as the filters before it left it, as it does at a filter the
            // library does not know: the filters after it would read what it encoded, and each fail on it again.
            if (failed)
            {
                cutByGuard = stream.Data.CutByGuard || limitReported || endCut;
                undecoded = true;
                return given;
            }

            if (silenced && ranOut)
            {
                cut = true;
                endCut = true;
            }

            // A group the filter dropped at the cut is data the whole would decode to, and leaves the filters after it no
            // more room than the whole data would.
            shared -= data.Length + dropped;
            produced += (long)data.Length + dropped + discarded;
        }

        ReportEnd(chain, diagnostics, stream.Data.Position, guard);

        // A value a guard cut or left out of the index was reported where the guard was reached: the chain ends there in
        // silence.
        leftEncoded = chain.End is FilterChainEnd.Limit or FilterChainEnd.Guard;
        cutByGuard = stream.Data.CutByGuard || limitReported || endCut;

        // A filter the library does not know, an element that names none, or a /Filter that is neither a name nor an array,
        // leaves the data as the filters before it decoded it, but for none, which every filter decodes to none. An image
        // filter leaves the image it encodes, on purpose.
        undecoded = !data.IsEmpty && chain.End is FilterChainEnd.Unsupported or FilterChainEnd.NotAName or FilterChainEnd.NotAFilterEntry;
        return data;
    }

    /// <summary>
    /// Gives where the run of white space, and with <paramref name="comments"/> of comments, that ends
    /// <paramref name="data"/> starts: the bytes only a hidden length says are the data's or not, as the gap between a
    /// length and its <c>endstream</c> may hold them (#174), a comment there starting past white space within the data, at
    /// the first <c>%</c> its line holds so — one the data starts with is data.
    /// </summary>
    /// <remarks>Each line is read twice at most: the run is found in time linear in the data.</remarks>
    private static int HiddenRunStart(ReadOnlySpan<byte> data, bool comments)
    {
        var start = data.Length;

        while (true)
        {
            while (start > 0 && PdfCharacters.IsWhitespace(data[start - 1]))
            {
                start--;
            }

            if (!comments)
            {
                return start;
            }

            // A comment runs to the end of its line, which the white space passed ends, or the data's end does: it starts at
            // the first % its line holds past white space, the end-of-line before the line's start among it.
            var line = start;

            while (line > 0 && data[line - 1] is not ((byte)'\r' or (byte)'\n'))
            {
                line--;
            }

            var comment = -1;

            for (var i = line; i < start && comment < 0; i++)
            {
                if (data[i] == (byte)'%' && i > 0 && PdfCharacters.IsWhitespace(data[i - 1]))
                {
                    comment = i;
                }
            }

            if (comment < 0)
            {
                return start;
            }

            start = comment;
        }
    }

    /// <summary>
    /// Decodes Flate data whose end a guard hides as the search took it, and determines whether its deflate body ends in it
    /// — its checksum whole, disagreeing, repaired or short —, the bound not reached: what it decoded to is then whole, and
    /// <paramref name="clean"/> says whether it is zlib data whose checksum agrees, with nothing to report;
    /// <paramref name="decoding"/> holds what the decoding gave, how the data ended among it.
    /// </summary>
    private static bool FlateBodyEnds(
        ReadOnlyMemory<byte> data, int maxLength, PdfLimitGuard.DecodingCount? count, out FlateDecoding decoding, out bool clean)
    {
        var decoded = FlateFilter.TryDecode(
            data, discard: false, out var output, out _, out var repaired, out var ending, out var faultAt, out var edit, out var limited, maxLength,
            count);
        decoding = new FlateDecoding(output, repaired, ending, faultAt, edit, limited);
        var ended = decoded && !limited && ending is FlateEnding.Whole or FlateEnding.ChecksumMismatch or FlateEnding.ChecksumMissing
            or FlateEnding.ChecksumPartial or FlateEnding.LineEndingRepaired;
        clean = ended && !repaired && ending == FlateEnding.Whole;
        return ended;
    }

    /// <summary>
    /// Determines whether the checksum of Flate data <paramref name="data"/> disagrees with what it decodes to, as the data
    /// holds it: one an end-of-line edit makes agree disagreed first.
    /// </summary>
    private static bool ChecksumDisagrees(ReadOnlyMemory<byte> data, int maxLength, PdfLimitGuard.DecodingCount? count) =>
        FlateFilter.TryDecode(data, discard: false, out _, out _, out _, out var ending, out _, out _, out _, maxLength, count) &&
        ending is FlateEnding.ChecksumMismatch or FlateEnding.LineEndingRepaired;

    /// <summary>
    /// Determines whether a filter produces an image format that should be left encoded.
    /// </summary>
    public static bool IsImageFilter(PdfName name) =>
        name == PdfName.DCTDecode || name == PdfName.JPXDecode ||
        name == PdfName.JBIG2Decode || name == PdfName.CCITTFaxDecode;

    /// <summary>Decodes the data one filter of the chain is given.</summary>
    /// <param name="step">The filter, and the values of its parameters.</param>
    /// <param name="data">What the filters before it decoded.</param>
    /// <param name="bounds">The most the filter's output may hold, and whether it is what the filters before the last share.</param>
    /// <param name="diagnostics">Receives what decoding met.</param>
    /// <param name="position">Where the stream's data starts, where every report is placed.</param>
    /// <param name="guard">Says what reaching the bound does.</param>
    /// <param name="cut">
    /// Whether <paramref name="data"/> is data the reader cut; set when this filter stops at the bound too.
    /// </param>
    /// <param name="silenced">
    /// Whether where the data ends says nothing of the file, though it is no cut — data whose end a guard hides, up to the
    /// white space and comments only the hidden length says are the data's or not —: a filter that runs out there reports
    /// nothing, drops no group the end parts, and undoes a predictor's last row as far as it goes only where it ran out.
    /// </param>
    /// <param name="checksumHidden">
    /// Whether a Flate checksum that disagrees does so only where it reaches into what a hidden length says is the data's
    /// or not, which says nothing of the file.
    /// </param>
    /// <param name="decodedBefore">
    /// What a Flate step's own data decoded to, as a hidden end's search decoded it (<see cref="FlateBodyEnds"/>), which
    /// the step takes rather than decoding the same data again; null to decode it.
    /// </param>
    /// <param name="discard">
    /// Whether the step is the last of a check's decoding (<see cref="Check"/>): Flate output that no predictor reads is then
    /// counted, not kept.
    /// </param>
    /// <param name="limitReported">Whether the stream reported a filter that stopped at the bound already.</param>
    /// <param name="dropped">How many bytes a last group the cut parted would decode to, which the filter did not write.</param>
    /// <param name="failed">Whether the filter could decode nothing, which ends the chain.</param>
    /// <param name="ranOut">
    /// Whether the filter ran out at the end of its data where its output may lack what more data would decode to: Flate
    /// that lost its tail, LZW or RunLength data without its end marker. White space, which decodes to nothing in ASCII85
    /// and ASCIIHex data, is no more data for them, nor a comment, which no ASCIIHex data holds, and which ends no ASCII85
    /// data.
    /// </param>
    /// <param name="faulty">Whether the filter met a fault in the data it read, or a checksum that disagrees, rather than its end alone.</param>
    /// <param name="discarded">How many bytes a step whose output was counted, not kept, decoded to; 0 otherwise.</param>
    private static ReadOnlyMemory<byte> ApplyOne(
        in FilterStep step,
        ReadOnlyMemory<byte> data,
        Bounds bounds,
        PdfDiagnostics? diagnostics,
        long position,
        PdfLimitGuard guard,
        ref bool cut,
        bool silenced,
        bool checksumHidden,
        FlateDecoding? decodedBefore,
        bool discard,
        ref bool limitReported,
        out int dropped,
        out bool failed,
        out bool ranOut,
        out bool faulty,
        out int discarded)
    {
        var name = step.Name;
        var maxLength = bounds.MaxLength;
        var given = cut;
        var quiet = given || silenced;
        dropped = 0;
        failed = false;
        ranOut = false;
        faulty = false;
        discarded = 0;

        if (name == PdfName.FlateDecode)
        {
            // Only a last step's output that no predictor reads is counted rather than kept: a predictor's rows are judged on
            // what the filter decoded.
            var counted = discard && step.Parameters.Predictor <= 1;
            byte[] decoded;
            int length;
            bool repaired;
            FlateEnding ending;
            int faultAt;
            LineEndingEdit edit;
            bool limited;

            if (decodedBefore is { } before)
            {
                (decoded, repaired, ending, faultAt, edit, limited) = before;
                length = decoded.Length;
            }
            else if (!FlateFilter.TryDecode(data, counted, out decoded, out length, out repaired, out ending, out faultAt, out edit, out limited, maxLength, guard.Decodings))
            {
                diagnostics?.RecordWarning(PdfDiagnosticCode.FilterFailed, "A Flate stream could not be decoded.", position);
                failed = true;
                faulty = true;
                return data;
            }

            if (repaired)
            {
                diagnostics?.RecordRepair(PdfDiagnosticCode.FilterFailed, "A Flate stream was not valid zlib data.", position);
            }

            // Data a guard of the reader's cut ends early because the reader stopped reading it, or a filter before
            // this one stopped decoding it, which the guard reported, and data whose end a guard hides ends where the guard
            // may: that it ran out says nothing of the file. A fault, or a checksum that disagrees, lies in bytes the reader
            // did read, and the whole data would meet it at the same point: it is the file's.
            var endHidden = (quiet && ending is FlateEnding.TailLost or FlateEnding.ChecksumMissing or FlateEnding.ChecksumPartial) ||
                (checksumHidden && ending == FlateEnding.ChecksumMismatch);
            faulty = !endHidden && ending is FlateEnding.Corrupt or FlateEnding.ChecksumMismatch or FlateEnding.LineEndingRepaired;
            ReportEnding(endHidden ? FlateEnding.Whole : ending, length, faultAt, edit, data.Length, quiet, diagnostics, position);
            Reached(limited, name, bounds.Shared, diagnostics, position, guard, ref cut, ref limitReported);

            // Data that ran out where a guard hides its end may have lost the end of its last row there: it is undone as far
            // as it goes, as of data a guard cut.
            ranOut = ending == FlateEnding.TailLost;
            var ended = !limited && ending is FlateEnding.Whole or FlateEnding.ChecksumMissing or FlateEnding.ChecksumPartial
                or FlateEnding.ChecksumMismatch or FlateEnding.LineEndingRepaired;

            // A deflate body that ended in the data decoded whole, however its end was cut or hidden: its predictor and the
            // filters after it are given data whose end is the file's (#401).
            cut &= !ended;

            if (counted)
            {
                discarded = length;
                return ReadOnlyMemory<byte>.Empty;
            }

            return ApplyPredictor(decoded, step, diagnostics, position, cut || (silenced && ranOut), ended);
        }

        if (name == PdfName.LZWDecode)
        {
            var decoded = LzwFilter.Decode(
                data.Span, step.Parameters.EarlyChange, out var limited, out var undefinedCode, out var ending, maxLength);

            if (undefinedCode >= 0)
            {
                diagnostics?.RecordWarning(
                    PdfDiagnosticCode.FilterFailed,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"An LZW stream uses code {undefinedCode}, which it has not defined; what decoded before it was kept."),
                    position);
            }
            else if (ending == DataEnding.Unmarked && !quiet)
            {
                // Data the reader cut ends early because the reader stopped reading it, and data whose end a guard hides
                // ends where the guard may: that no code ends it says nothing of the file.
                diagnostics?.RecordRepair(
                    PdfDiagnosticCode.FilterFailed,
                    "An LZW stream ends without its end-of-data code; it decoded to the end of its data.",
                    position);
            }
            else if (ending == DataEnding.UnmarkedInsideCode && !quiet)
            {
                diagnostics?.RecordWarning(
                    PdfDiagnosticCode.FilterFailed,
                    "An LZW stream ends without its end-of-data code, inside a code, whose bits were dropped; data may have been lost.",
                    position);
            }

            Reached(limited, name, bounds.Shared, diagnostics, position, guard, ref cut, ref limitReported);
            faulty = undefinedCode >= 0;
            ranOut = undefinedCode < 0 && ending is DataEnding.Unmarked or DataEnding.UnmarkedInsideCode;
            var ended = !limited && undefinedCode < 0 && ending != DataEnding.UnmarkedInsideCode;
            return ApplyPredictor(decoded, step, diagnostics, position, cut || (silenced && ranOut), ended);
        }

        byte[] text;
        bool textLimited;
        DataFaults faults;

        if (name == PdfName.ASCII85Decode)
        {
            text = Ascii85Filter.Decode(data.Span, out textLimited, out faults, maxLength, given);
        }
        else if (name == PdfName.ASCIIHexDecode)
        {
            text = AsciiHexFilter.Decode(data.Span, out textLimited, out faults, maxLength, given);
        }
        else
        {
            // The chain runs no other step (FilterChain.Steps).
            text = RunLengthFilter.Decode(data.Span, out textLimited, out faults, maxLength);
        }

        // The end of data the reader cut, or whose end a guard hides, or of data the filter stopped decoding at the bound, is
        // the reader's: only what the filter read is the file's.
        ReportFaults(faults, name, data.Length, textLimited, quiet, ended: !quiet && !textLimited, diagnostics, position);
        Reached(textLimited, name, bounds.Shared, diagnostics, position, guard, ref cut, ref limitReported);
        dropped = faults.Dropped;
        faulty = faults.Passed > 0 || faults.Overflowing > 0 || faults.BrokenMarker > 0 || faults.LoneDigit;
        ranOut = name == PdfName.RunLengthDecode && faults.Ending != DataEnding.Marked;
        return text;
    }

    /// <summary>
    /// Reports what an ASCII85, ASCIIHex or RunLength filter met that its format does not allow: a fault of the data the
    /// filter read once for each kind, at the byte where the first lies, and how the data ended when it ended without its
    /// end marker. Nothing lost is a repair, and data that may have been lost or decoded wrong a warning.
    /// </summary>
    /// <param name="faults">What the filter met.</param>
    /// <param name="name">The filter.</param>
    /// <param name="encoded">How many bytes the filter was given.</param>
    /// <param name="stopped">Whether the filter stopped at the bound, the faults it counts being those of the part it read.</param>
    /// <param name="lengthUnknown">
    /// Whether the data ends where a guard cut it or hides its end, the faults the filter counts being those of the part
    /// read, and the data's length unknown.
    /// </param>
    /// <param name="ended">
    /// Whether the filter read its data to the end the file gave it, which its end then says something of: an end marker
    /// missing, or a <c>~</c> no <c>&gt;</c> follows, where the reader cut the data, a guard hides its end, or the filter
    /// stopped is the cut's.
    /// </param>
    /// <param name="diagnostics">Receives the reports.</param>
    /// <param name="position">Where the stream's data starts.</param>
    private static void ReportFaults(
        in DataFaults faults, PdfName name, int encoded, bool stopped, bool lengthUnknown, bool ended, PdfDiagnostics? diagnostics, long position)
    {
        if (diagnostics is null)
        {
            return;
        }

        var subject = name == PdfName.ASCII85Decode ? "An ASCII85 stream" : name == PdfName.ASCIIHexDecode ? "An ASCIIHex stream" : "A RunLength stream";
        var read = stopped ? " before decoding stopped at the bound" : lengthUnknown ? " in the part of its data read" : string.Empty;
        var unsized = stopped || lengthUnknown;

        if (faults.Introducer)
        {
            diagnostics.RecordRepair(
                PdfDiagnosticCode.FilterFailed,
                $"{subject} starts with the <~ PostScript writes and PDF does not; it was passed over.",
                position);
        }

        if (faults.Passed > 0)
        {
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                faults.Passed == 1
                    ? Invariant($"{subject} holds a byte that encodes nothing{read}, at byte {faults.FirstPassed}{Size(encoded, unsized)}; it was passed over.")
                    : Invariant($"{subject} holds {faults.Passed} bytes that encode nothing{read}, the first at byte {faults.FirstPassed}{Size(encoded, unsized)}; they were passed over."),
                position);
        }

        if (faults.Overflowing > 0)
        {
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                faults.Overflowing == 1
                    ? Invariant($"{subject} holds a group whose value does not fit in four bytes{read}, ending at byte {faults.FirstOverflowing}{Size(encoded, unsized)}; it was decoded to the four low-order bytes of its value, which may be wrong.")
                    : Invariant($"{subject} holds {faults.Overflowing} groups whose values do not fit in four bytes{read}, the first ending at byte {faults.FirstOverflowing}{Size(encoded, unsized)}; each was decoded to the four low-order bytes of its value, which may be wrong."),
                position);
        }

        if (faults.BrokenMarker > 0)
        {
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                Invariant($"{subject} holds a ~ that no > follows, at byte {faults.BrokenMarker}{Size(encoded, unsized)}; decoding stopped there, and what follows was not decoded."),
                position);
        }

        if (faults.LoneDigit)
        {
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                $"{subject} ends, before the ~ that closes it, with a group of a single digit, which encodes no byte; it was dropped.",
                position);
        }

        if (!ended)
        {
            return;
        }

        if (faults.UnfinishedMarker)
        {
            diagnostics.RecordRepair(
                PdfDiagnosticCode.FilterFailed,
                $"{subject} ends on a ~ that no > follows; it decoded to the end of its data.",
                position);
        }

        if (faults.Ending == DataEnding.Marked)
        {
            return;
        }

        var marker = name == PdfName.ASCII85Decode ? "its ~> end marker" : name == PdfName.ASCIIHexDecode ? "its > end marker" : "its end-of-data byte";

        if (faults.Ending == DataEnding.Unmarked)
        {
            diagnostics.RecordRepair(PdfDiagnosticCode.FilterFailed, $"{subject} ends without {marker}; it decoded to the end of its data.", position);
            return;
        }

        var message = faults.Ending switch
        {
            DataEnding.UnmarkedInsideUnit when name == PdfName.ASCII85Decode =>
                Invariant($"{subject} ends without {marker}, inside a group of {faults.UnitLength} digits; the group was completed as a last one is, and data may have been lost."),
            DataEnding.UnmarkedInsideUnit =>
                $"{subject} ends without {marker}, after a digit without its pair; it was completed with a 0 as a last one is, and data may have been lost.",
            DataEnding.UnmarkedAfterLoneDigit =>
                $"{subject} ends without {marker}, after a group of a single digit, which encodes no byte; it was dropped, and data may have been lost.",
            DataEnding.UnmarkedInsideRun when faults.UnitLength == 1 =>
                $"{subject} ends after the length of a run of 1 byte, without that byte; data may have been lost.",
            DataEnding.UnmarkedInsideRun when faults.UnitHeld == 0 =>
                Invariant($"{subject} ends after the length of a run of {faults.UnitLength} bytes, without any of them; data may have been lost."),
            DataEnding.UnmarkedInsideRun =>
                Invariant($"{subject} ends inside a run of {faults.UnitLength} bytes, of which it holds {faults.UnitHeld}; {(faults.UnitHeld == 1 ? "it was" : "they were")} kept, and data may have been lost."),
            _ => $"{subject} ends after the length of a run, without the byte the run repeats; data may have been lost.",
        };

        diagnostics.RecordWarning(PdfDiagnosticCode.FilterFailed, message, position);
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gives how many bytes the data a filter was given holds, for a report that places a fault in it, or nothing with
    /// <paramref name="unknown"/>: the length of data a guard cut or hid the end of is the guard's, and a filter that
    /// stopped at the bound counts what it met in the part it read, whatever the data's length. Built only for a report,
    /// so that a clean decoding allocates nothing for it.
    /// </summary>
    private static string Size(int encoded, bool unknown) => unknown ? string.Empty : Invariant($" of its {encoded}");

    /// <summary>Reports what ended the chain before its last element, when it is no image filter.</summary>
    /// <exception cref="PdfLimitExceededException">
    /// The guard ended the chain, and the document was opened to throw when it does.
    /// </exception>
    private static void ReportEnd(FilterChain chain, PdfDiagnostics? diagnostics, long position, PdfLimitGuard guard)
    {
        if (chain.End == FilterChainEnd.Limit)
        {
            guard.Reach(
                PdfLimit.FilterChain,
                diagnostics,
                chain.EndIndex == 1
                    ? "The /Filter entry names more than 1 filter; decoding stopped after the first."
                    : string.Create(
                        CultureInfo.InvariantCulture,
                        $"The /Filter entry names more than {chain.EndIndex} filters; decoding stopped after the first {chain.EndIndex}."),
                position);
            return;
        }

        var message = chain.End switch
        {
            FilterChainEnd.Unsupported => $"The filter {FileQuote.Name((PdfName)chain.EndValue!)} is not supported; decoding stopped there.",
            FilterChainEnd.NotAName => string.Create(
                CultureInfo.InvariantCulture,
                $"Element {chain.EndIndex} of the /Filter entry is {PdfObjectParser.KindOf(chain.EndValue)}, which names no filter; decoding stopped there."),
            FilterChainEnd.NotAFilterEntry =>
                $"The /Filter entry is {PdfObjectParser.KindOf(chain.EndValue)}, neither a name nor an array; the data was left as it is.",
            _ => null,
        };

        if (message is not null)
        {
            diagnostics?.RecordWarning(PdfDiagnosticCode.FilterUnsupported, message, position);
        }
    }

    /// <summary>
    /// Reports a Flate stream whose data did not end where its format says it does, or whose checksum disagrees
    /// with it. Whatever decoded was kept; the report says whether any of the data was lost, and where.
    /// </summary>
    /// <param name="ending">How the data ended.</param>
    /// <param name="decoded">How many bytes were kept, before any predictor.</param>
    /// <param name="faultAt">
    /// For corrupt data, where in it, counted from 1, lies the byte the inflater met the fault in; for data an end-of-line
    /// edit repaired, the byte the edit was made at.
    /// </param>
    /// <param name="edit">For data an end-of-line edit repaired, the edit.</param>
    /// <param name="encoded">How many bytes of encoded data the filter was given.</param>
    /// <param name="lengthUnknown">Whether the data ends where a guard cut it or hides its end, its length unknown.</param>
    /// <param name="diagnostics">Receives the report.</param>
    /// <param name="position">Where the stream's data starts.</param>
    private static void ReportEnding(
        FlateEnding ending,
        int decoded,
        int faultAt,
        LineEndingEdit edit,
        int encoded,
        bool lengthUnknown,
        PdfDiagnostics? diagnostics,
        long position)
    {
        switch (ending)
        {
            case FlateEnding.ChecksumMissing:
                diagnostics?.RecordRepair(
                    PdfDiagnosticCode.FilterFailed,
                    "A Flate stream ends before its checksum does; its data decoded whole, unchecked.",
                    position);
                break;

            case FlateEnding.ChecksumPartial:
                diagnostics?.RecordRepair(
                    PdfDiagnosticCode.FilterFailed,
                    "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it.",
                    position);
                break;

            case FlateEnding.LineEndingRepaired:
                diagnostics?.RecordRepair(
                    PdfDiagnosticCode.FilterChecksumMismatch,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"A Flate stream's checksum disagreed with its data, and agrees once {EditText(edit, faultAt, encoded, lengthUnknown)}, undoing a conversion of its line endings; the {CountText.Bytes(decoded)} it then decodes to {(decoded == 1 ? "was" : "were")} kept."),
                    position);
                break;

            case FlateEnding.ChecksumMismatch:
                // Data that decoded to nothing kept nothing that could be wrong: the report says only that it decoded so.
                diagnostics?.RecordWarning(
                    PdfDiagnosticCode.FilterChecksumMismatch,
                    decoded == 0
                        ? "A Flate stream's checksum disagrees with its data, which decoded to nothing."
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"A Flate stream's checksum disagrees with the {CountText.Bytes(decoded)} its data decoded to; {(decoded == 1 ? "it was kept, and may be wrong" : "all were kept, and some may be wrong")}."),
                    position);
                break;

            case FlateEnding.TailLost:
                diagnostics?.RecordWarning(
                    PdfDiagnosticCode.FilterFailed,
                    "A Flate stream ends before its data does; what decoded before the end was kept.",
                    position);
                break;

            case FlateEnding.Corrupt:
                diagnostics?.RecordWarning(
                    PdfDiagnosticCode.FilterFailed,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"A Flate stream is corrupt at byte {faultAt} of {(lengthUnknown ? "the part of its data read" : Invariant($"its {encoded}"))}; the {CountText.Bytes(decoded)} decoded before the fault was found {(decoded == 1 ? "was" : "were")} kept."),
                    position);
                break;
        }
    }

    /// <summary>Says what an end-of-line edit did to the byte at <paramref name="at"/>, counted from 1, of a filter's data.</summary>
    private static string EditText(LineEndingEdit edit, int at, int encoded, bool lengthUnknown)
    {
        var where = lengthUnknown
            ? Invariant($"byte {at} of the part of its data read")
            : Invariant($"byte {at} of its {encoded}");

        return edit switch
        {
            LineEndingEdit.CarriageReturnInserted => $"a carriage return is inserted before the line feed at {where}",
            LineEndingEdit.LineFeedReplaced => $"the line feed at {where} is read as a carriage return",
            LineEndingEdit.CarriageReturnDropped => $"the carriage return at {where}, before a line feed, is dropped",
            _ => $"a line feed is inserted after the carriage return at {where}",
        };
    }

    /// <summary>
    /// Takes the data a filter that stopped at the bound gives the next as data the reader cut, and reports the first
    /// filter of the stream that did: a guard of the reader's, which the file may well be within its rights to exceed,
    /// and not damage in it.
    /// </summary>
    private static void Reached(
        bool limited, PdfName name, bool shared, PdfDiagnostics? diagnostics, long position, PdfLimitGuard guard, ref bool cut, ref bool limitReported)
    {
        if (!limited)
        {
            return;
        }

        cut = true;

        if (limitReported)
        {
            return;
        }

        limitReported = true;
        var bound = PdfLimitGuard.FormatLength(guard.Bound(PdfLimit.DecodedStream));
        guard.Reach(
            PdfLimit.DecodedStream,
            diagnostics,
            shared
                ? $"The filters before the last decode to more than {bound} together; decoding stopped in the {FileQuote.Name(name)} data."
                : $"The {FileQuote.Name(name)} data decodes to more than {bound}; decoding stopped there.",
            position);
    }

    /// <summary>The most a filter's output may hold, and whether it is what the filters before the last have left of their bound.</summary>
    /// <param name="MaxLength">The most the output may hold.</param>
    /// <param name="Shared">Whether the bound the filters before the last share holds it to less than the bound itself.</param>
    private readonly record struct Bounds(int MaxLength, bool Shared);

    /// <summary>What <see cref="FlateFilter.TryDecode(ReadOnlyMemory{byte}, bool, out byte[], out int, out bool, out FlateEnding, out int, out LineEndingEdit, out bool, int, PdfLimitGuard.DecodingCount)"/> gave for data it decoded and kept.</summary>
    /// <param name="Decoded">What the data decoded to.</param>
    /// <param name="Repaired">Whether the data was not valid zlib data.</param>
    /// <param name="Ending">How the data ended.</param>
    /// <param name="FaultAt">Where the fault that ended it lies, for an ending that is one.</param>
    /// <param name="Edit">The end-of-line edit that repaired the data, for that ending.</param>
    /// <param name="Limited">Whether decoding stopped at the bound.</param>
    private readonly record struct FlateDecoding(byte[] Decoded, bool Repaired, FlateEnding Ending, int FaultAt, LineEndingEdit Edit, bool Limited);

    /// <summary>
    /// Undoes the predictor of a Flate or LZW step, and reports what its data holds that the predictor's format does not
    /// allow (<see cref="PdfDiagnosticCode.FilterFailed"/>).
    /// </summary>
    /// <param name="decoded">What the step's filter decoded.</param>
    /// <param name="step">The step, and the values of its parameters.</param>
    /// <param name="diagnostics">Receives the reports.</param>
    /// <param name="position">Where the stream's data starts.</param>
    /// <param name="cut">Whether the data ends where the file's may not, a last row it holds in part the cut's.</param>
    /// <param name="ended">
    /// Whether the filter decoded its data to an end that loses nothing: a last row the data holds in part is then the
    /// file's, and reported. Data that ran out or turned corrupt before its end, or that a guard stopped, is reported so
    /// already, which accounts for a row it ends inside.
    /// </param>
    private static ReadOnlyMemory<byte> ApplyPredictor(
        byte[] decoded, in FilterStep step, PdfDiagnostics? diagnostics, long position, bool cut, bool ended)
    {
        var parameters = step.Parameters;

        if (parameters.Predictor <= 1)
        {
            return decoded;
        }

        if (!PredictorTransform.TryApply(
                decoded, parameters.Predictor, parameters.Colors, parameters.BitsPerComponent, parameters.Columns, cut, out var result, out var faults))
        {
            diagnostics?.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                "The predictor's parameters describe rows longer than the decoded data; the data was left as decoded.",
                position);
            return result;
        }

        if (diagnostics is null)
        {
            return result;
        }

        if (faults.UnknownTags > 0)
        {
            // Of data whose end is a guard's, the rows are those of the part read, and how many the data holds is the
            // guard's: the report gives no total, and reads the same however much of the data was taken.
            var total = cut ? "the" : Invariant($"{faults.Rows}");
            var of = cut ? string.Empty : Invariant($" of {faults.Rows}");
            var read = cut ? " in the part of the data read" : string.Empty;
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                faults.UnknownTags == 1
                    ? Invariant($"Row {faults.FirstUnknownRow} of {total} PNG-predicted rows{read} names filter type {faults.FirstUnknownTag}, which PNG does not define; it was read as unfiltered.")
                    : Invariant($"{faults.UnknownTags}{of} PNG-predicted rows{read} name a filter type PNG does not define, the first row {faults.FirstUnknownRow} type {faults.FirstUnknownTag}; they were read as unfiltered."),
                position);
        }

        if (faults.Partial > 0 && ended)
        {
            // A PNG row of which the data holds only the byte that names its filter type has nothing to undo or keep.
            diagnostics.RecordWarning(
                PdfDiagnosticCode.FilterFailed,
                faults.Partial == 1 && parameters.Predictor != 2
                    ? "The predicted data ends with the byte that names a row's filter type, and none of the row's bytes; nothing of it was kept."
                    : Invariant($"The predicted data ends inside a row, with {CountText.Bytes(faults.Partial)} of its {faults.Stride}; what the row holds was kept, undone as far as it goes."),
                position);
        }

        return result;
    }
}
