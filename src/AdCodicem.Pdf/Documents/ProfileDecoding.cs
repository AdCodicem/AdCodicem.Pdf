using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Decodes the color profiles one operation keys (<see cref="StructuralKeys"/>), each encoding once and each document's within
/// its <see cref="PdfReaderLimits.MaxProfileDecodeLength"/>: what the keys keep of a profile is the digest of its decoded bytes,
/// remembered by the digest of its encoded bytes and its filters, so that the same profile written alike in many documents
/// decodes once.
/// </summary>
/// <remarks>
/// A profile is keyed on its decoded bytes to share two encodings of one profile; one this class does not decode is keyed as
/// encoded. A profile stored as it is, or compressed with Flate alone into zlib data whose checksum agrees, is hashed as its
/// bytes come out, never held whole; any other is decoded through the filter pipeline, as reading it would. An encoding met
/// again is given the digest it decoded to, past a document's bound too, so that the profile real case files repeat compares
/// equal throughout; one a bound cut is decoded again where a document leaves room. Past a bound, the profile is keyed as
/// encoded and the guard reported, in the diagnostics of the document the profile was read from.
/// </remarks>
internal sealed class ProfileDecoding
{
    /// <summary>The piece of encoded data, and of decoded bytes, a streamed decoding holds at once.</summary>
    private const int PieceLength = 64 * 1024;

    /// <summary>The length of a zlib header, which a streamed decoding reads past.</summary>
    private const int ZlibHeaderLength = 2;

    /// <summary>The deepest a profile's filter parameters are described to remember its encoding; deeper, it is not remembered.</summary>
    private const int MaxDescribedDepth = 4;

    /// <summary>The most entries a container of a profile's filter parameters holds to be described.</summary>
    private const int MaxDescribedCount = 64;

    /// <summary>
    /// The most a description holds in all, references resolved: <see cref="ValueSize"/> for each value, and a string's bytes
    /// or a name's characters. Real parameters hold a few names and numbers; a graph of shared containers, or a long value
    /// many paths reach, is not walked or hashed once for each path, so that a description costs no more than this.
    /// </summary>
    private const int MaxDescribedSize = 1024;

    /// <summary>What each value costs a description, besides its text.</summary>
    private const int ValueSize = 8;

    private static readonly PdfName Filter = PdfName.Get("Filter");
    private static readonly PdfName DecodeParms = PdfName.Get("DecodeParms");

    /// <summary>The digest each encoding decoded to, or null for one keyed as encoded, by the digest of the encoding.</summary>
    private readonly Dictionary<ObjectKey, ObjectKey?> _digests = new(SeededComparer.Instance);

    /// <summary>What is left of each document's bound, by the guards its streams carry.</summary>
    private readonly Dictionary<PdfLimitGuard, Budget> _budgets = new(ReferenceEqualityComparer.Instance);

    /// <summary>The data of the profiles <see cref="PdfReaderLimits.MaxDecodedStreamLength"/> cut, each reported once.</summary>
    private readonly HashSet<PdfStreamData> _cut = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets how many streams were decoded, for the tests: a profile with no filter is hashed, not decoded.</summary>
    internal int Decoded { get; private set; }

    /// <summary>Gets how many bytes were inflated, weighed as <see cref="PdfLimitGuard.DecodingCount.AddInflated"/> does, or hashed here, the filter pipeline counting its own (<see cref="PdfLimitGuard.Decoded"/>).</summary>
    internal long BytesTaken { get; private set; }

    /// <summary>Gives what is left of the bound of the document <paramref name="guard"/> belongs to, for the tests.</summary>
    internal long Left(PdfLimitGuard guard) => BudgetOf(guard).Left;

    /// <summary>
    /// Gives the digest of the decoded bytes of profile <paramref name="stream"/>: null where it is keyed as encoded — no
    /// profile, past a bound, an encoding first met where its document's bound is spent, filters that do not decode it whole,
    /// data a guard cut or whose end it hides, or parameters past what a description holds.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">
    /// The profile reaches a bound of its document, and the document was opened to throw when it does.
    /// </exception>
    public ObjectKey? DigestOf(PdfStream stream)
    {
        // Data a guard cut, or whose end it hides, decodes as this document's guards say, not as its encoding alone does.
        if (!StructuralKeys.IsProfile(stream.Dictionary) || stream.Data.CutByGuard || stream.Data.EndHidden)
        {
            return null;
        }

        ObjectKey? digest;
        PdfLimit? reached;

        try
        {
            var filter = stream.Dictionary.GetRaw(Filter)?.Resolve();

            // Data with no filter is its own decoding: hashed as it is read, it costs what a copy of it does.
            if (filter is null or PdfNull)
            {
                BytesTaken += stream.Data.Length;
                return Hash(stream.Data);
            }

            // An encoding no description holds is keyed as encoded, never decoded: decoded, it would be on each call.
            if (EncodingOf(stream) is not { } encoding)
            {
                return null;
            }

            if (_digests.TryGetValue(encoding, out digest))
            {
                return digest;
            }

            digest = Decode(stream, filter, out reached);

            // A verdict a bound gave is this document's, not the encoding's: another document may leave the room to decode it.
            if (reached is null && !stream.Data.CutByGuard)
            {
                _digests.Add(encoding, digest);
            }
        }
        catch (PdfLimitExceededException)
        {
            // A document opened to throw at a guard: the profile is keyed as encoded, which the copy needs no guard for.
            return null;
        }

        if (reached is { } limit)
        {
            Reach(stream, limit);
        }

        return digest;
    }

    /// <summary>
    /// Decodes <paramref name="stream"/> within what its document leaves, and gives the digest of its bytes; null with the
    /// bound <paramref name="reached"/> that cut it, or where the filters do not decode it whole.
    /// </summary>
    private ObjectKey? Decode(PdfStream stream, PdfObject filter, out PdfLimit? reached)
    {
        var guard = stream.Data.LimitGuard;
        var budget = BudgetOf(guard);
        var perStream = guard.Bound(PdfLimit.DecodedStream);
        reached = PdfLimit.ProfileDecode;

        // A stream one decoding found past MaxDecodedStreamLength is past it again: reported once, never decoded again.
        if (_cut.Contains(stream.Data))
        {
            reached = PdfLimit.DecodedStream;
            return null;
        }

        if (budget.Left <= 0)
        {
            return null;
        }

        Decoded++;
        var bound = Bound(budget, perStream, ref reached);
        var parameters = stream.Dictionary.GetRaw(DecodeParms)?.Resolve();
        var inflated = 0L;

        if (IsLoneFlate(filter) && parameters is null or PdfNull)
        {
            Span<byte> hash = stackalloc byte[ObjectKey.Length];
            var streamed = Inflate(stream.Data, bound, hash, out inflated);
            BytesTaken += PdfLimitGuard.DecodingCount.WeighInflated(stream.Data.Length, inflated);

            if (streamed != Streamed.Fault)
            {
                budget.Left -= inflated;

                if (streamed == Streamed.Past)
                {
                    return null;
                }

                reached = null;
                return ObjectKey.From(hash);
            }

            // Data the stream decoder does not take whole — no plain zlib header, damage, a checksum that disagrees — is
            // decoded as reading it would, its repairs included, under the same bound: a profile that fits is not cut for
            // having been tried twice.
        }

        // Decoded aside, under guards that neither throw nor report: what decoding meets is the copy's affair, not the source's.
        // Every filter's output is charged, a filter before the last included, which the last may decode to almost nothing;
        // after an inflation given up on, the larger of the two, so that the work stays within twice the bound.
        var decoded = PdfFilterPipeline.DecodeWithin(stream, bound, out var leftEncoded, out var cut, out var undecoded, out var produced);
        budget.Left -= Math.Max(produced, inflated);

        // Data past MaxStreamLength, which the pipeline reads in one piece, is cut there, and the reader reported it; other
        // than that, the data is neither cut by a guard nor of a hidden end (DigestOf): a cut is the bound's.
        if (cut)
        {
            if (stream.Data.CutByGuard)
            {
                reached = null;
            }

            return null;
        }

        reached = null;

        if (leftEncoded || undecoded)
        {
            return null;
        }

        Span<byte> digest = stackalloc byte[ObjectKey.Length];
        _ = SHA256.HashData(decoded.Span, digest);
        return ObjectKey.From(digest);
    }

    /// <summary>
    /// Gives the most a decoding may produce: what <paramref name="budget"/> leaves, or <paramref name="perStream"/> where
    /// that is less, the guard that bound stands for in <paramref name="reached"/>.
    /// </summary>
    private static int Bound(Budget budget, int perStream, ref PdfLimit? reached)
    {
        if (budget.Left < perStream)
        {
            reached = PdfLimit.ProfileDecode;
            return (int)budget.Left;
        }

        reached = PdfLimit.DecodedStream;
        return perStream;
    }

    /// <summary>
    /// Reports that <paramref name="limit"/> cut profile <paramref name="stream"/>: the document's bound once a document, a
    /// stream's once a stream.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The document was opened to throw at a guard.</exception>
    private void Reach(PdfStream stream, PdfLimit limit)
    {
        var guard = stream.Data.LimitGuard;
        string what;

        if (limit == PdfLimit.ProfileDecode)
        {
            var budget = BudgetOf(guard);

            if (budget.Reported)
            {
                return;
            }

            budget.Reported = true;
            what = $"The color profiles of a document decode past {PdfLimitGuard.FormatLength(guard.Bound(limit))} in all: each profile left whose encoding was not decoded yet is compared as encoded, and an output intent that names one may conflict with an intent that names the same profile encoded otherwise.";
        }
        else
        {
            if (!_cut.Add(stream.Data))
            {
                return;
            }

            what = $"A color profile decodes past {PdfLimitGuard.FormatLength(guard.Bound(limit))}: it is compared as encoded, and an output intent that names it may conflict with an intent that names the same profile encoded otherwise.";
        }

        guard.Reach(limit, diagnostics: null, what, stream.Data.Position);
    }

    private Budget BudgetOf(PdfLimitGuard guard)
    {
        if (!_budgets.TryGetValue(guard, out var budget))
        {
            var bound = guard.Bound(PdfLimit.ProfileDecode);
            budget = new Budget(bound == int.MaxValue ? long.MaxValue : bound);
            _budgets.Add(guard, budget);
        }

        return budget;
    }

    private static bool IsLoneFlate(PdfObject filter) =>
        filter is PdfName name
            ? name == PdfName.FlateDecode
            : filter is PdfArray { Count: 1 } array && array.Resolved(0) is PdfName only && only == PdfName.FlateDecode;

    /// <summary>Gives the digest of <paramref name="data"/>, read a piece at a time.</summary>
    private static ObjectKey Hash(PdfStreamData data)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, data);
        Span<byte> digest = stackalloc byte[ObjectKey.Length];
        _ = hash.GetHashAndReset(digest);
        return ObjectKey.From(digest);
    }

    /// <summary>
    /// Inflates zlib <paramref name="data"/> a piece at a time into <paramref name="digest"/>, the hash of what it decodes to:
    /// <see cref="Streamed.Whole"/> where its deflate data ends within <paramref name="bound"/> bytes and the checksum after
    /// it agrees, <see cref="Streamed.Past"/> where it decodes past the bound, <see cref="Streamed.Fault"/> otherwise.
    /// </summary>
    /// <param name="data">The data, compressed with Flate alone.</param>
    /// <param name="bound">The most bytes it may decode to.</param>
    /// <param name="digest">Where the hash of what it decodes to is written, when it decodes whole.</param>
    /// <param name="produced">How many bytes it decoded to, those past the bound included.</param>
    private static Streamed Inflate(PdfStreamData data, int bound, Span<byte> digest, out long produced)
    {
        produced = 0;
        var input = ArrayPool<byte>.Shared.Rent(PieceLength);
        var output = ArrayPool<byte>.Shared.Rent(PieceLength);

        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var decoder = new DeflateDecoder();
            var whole = ReadOnlyMemory<byte>.Empty;
            var adler = Adler32.Initial;
            var start = 0L;

            while (true)
            {
                var piece = data.ReadPiece(start, input, ref whole);

                // Data that runs out before its last block ends is not whole.
                if (piece.IsEmpty)
                {
                    return Streamed.Fault;
                }

                var span = piece.Span;

                if (start == 0 && !FlateFilter.HasPlainZlibHeader(span))
                {
                    return Streamed.Fault;
                }

                var skip = (int)Math.Max(0, ZlibHeaderLength - start);
                start += span.Length;
                span = span[Math.Min(skip, span.Length)..];
                OperationStatus status;

                // The decoder may hold output past what the buffer took: it is asked again, with no more input, until it says
                // it needs more.
                do
                {
                    status = decoder.Decompress(span, output, out var consumed, out var written);
                    span = span[consumed..];
                    produced += written;

                    if (produced > bound)
                    {
                        return Streamed.Past;
                    }

                    var decoded = output.AsSpan(0, written);
                    hash.AppendData(decoded);
                    adler = Adler32.Update(adler, decoded);

                    if (status == OperationStatus.InvalidData)
                    {
                        return Streamed.Fault;
                    }

                    if (status == OperationStatus.Done)
                    {
                        if (!ChecksumAgrees(data, input, ref whole, span, start, adler))
                        {
                            return Streamed.Fault;
                        }

                        _ = hash.GetHashAndReset(digest);
                        return Streamed.Whole;
                    }
                }
                while (status == OperationStatus.DestinationTooSmall || !span.IsEmpty);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(input);
            ArrayPool<byte>.Shared.Return(output);
        }
    }

    /// <summary>
    /// Whether the four bytes that follow the deflate data — <paramref name="rest"/> of the piece read, then the data from
    /// <paramref name="next"/> on — give <paramref name="adler"/>, the checksum of what it decoded to.
    /// </summary>
    private static bool ChecksumAgrees(PdfStreamData data, byte[] buffer, ref ReadOnlyMemory<byte> whole, ReadOnlySpan<byte> rest, long next, uint adler)
    {
        Span<byte> expected = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(expected, adler);
        var kept = Math.Min(expected.Length, rest.Length);

        if (!rest[..kept].SequenceEqual(expected[..kept]))
        {
            return false;
        }

        while (kept < expected.Length)
        {
            // What the piece held was compared before the next is read into the buffer it lies in.
            var piece = data.ReadPiece(next, buffer, ref whole).Span;

            if (piece.IsEmpty)
            {
                return false;
            }

            var length = Math.Min(expected.Length - kept, piece.Length);

            if (!piece[..length].SequenceEqual(expected.Slice(kept, length)))
            {
                return false;
            }

            kept += length;
            next += piece.Length;
        }

        return true;
    }

    /// <summary>
    /// Gives the digest of <paramref name="stream"/>'s encoding — its <c>/Filter</c>, its <c>/DecodeParms</c> and its data as
    /// encoded —; null where its parameters are deeper, wider or larger than a description holds.
    /// </summary>
    private static ObjectKey? EncodingOf(PdfStream stream)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var left = MaxDescribedSize;

        if (!Describe(hash, stream.Dictionary.GetRaw(Filter), 0, ref left) || !Describe(hash, stream.Dictionary.GetRaw(DecodeParms), 0, ref left))
        {
            return null;
        }

        // The data ends the description, which delimits itself: its length adds nothing.
        Append(hash, stream.Data);

        Span<byte> digest = stackalloc byte[ObjectKey.Length];
        _ = hash.GetHashAndReset(digest);
        return ObjectKey.From(digest);
    }

    /// <summary>Appends <paramref name="data"/>'s encoded bytes, read a piece at a time.</summary>
    private static void Append(IncrementalHash hash, PdfStreamData data)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);

        try
        {
            var whole = ReadOnlyMemory<byte>.Empty;
            var read = 0L;

            while (read < data.Length)
            {
                var piece = data.ReadPiece(read, buffer, ref whole);

                if (piece.IsEmpty)
                {
                    break;
                }

                hash.AppendData(piece.Span);
                read += piece.Length;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Appends a description of <paramref name="value"/>, each reference resolved; false past the depth, the width, or what
    /// is <paramref name="left"/> of <see cref="MaxDescribedSize"/>.
    /// </summary>
    private static bool Describe(IncrementalHash hash, PdfObject? value, int depth, ref int left)
    {
        left -= ValueSize;

        if (depth > MaxDescribedDepth || left < 0)
        {
            return false;
        }

        switch (value?.Resolve())
        {
            case null or PdfNull:
                Tag(hash, (byte)'0');
                return true;
            case PdfName name:
                Tag(hash, (byte)'N');
                left -= name.Value.Length;

                if (left < 0)
                {
                    return false;
                }

                Text(hash, name.Value);
                return true;
            case PdfInteger integer:
                Tag(hash, (byte)'I');
                Word(hash, integer.Value);
                return true;
            case PdfReal real:
                Tag(hash, (byte)'R');
                Word(hash, BitConverter.DoubleToInt64Bits(real.Value));
                return true;
            case PdfBoolean boolean:
                Tag(hash, boolean.Value ? (byte)'T' : (byte)'F');
                return true;
            case PdfString text when (left -= text.Length) >= 0:
                Tag(hash, (byte)'S');
                Word(hash, text.Length);
                hash.AppendData(text.Bytes.Span);
                return true;
            case PdfArray array when array.Count <= MaxDescribedCount:
                Tag(hash, (byte)'A');
                Word(hash, array.Count);

                foreach (var item in array)
                {
                    if (!Describe(hash, item, depth + 1, ref left))
                    {
                        return false;
                    }
                }

                return true;
            case PdfDictionary dictionary when dictionary.Count <= MaxDescribedCount:
                // Every key is charged before the keys are sorted, so that a sort compares no more than the budget holds.
                foreach (var key in dictionary.Keys)
                {
                    left -= key.Value.Length;
                }

                if (left < 0)
                {
                    return false;
                }

                Tag(hash, (byte)'D');
                Word(hash, dictionary.Count);
                var names = new PdfName[dictionary.Count];
                dictionary.Keys.CopyTo(names, 0);
                Array.Sort(names, static (a, b) => string.CompareOrdinal(a.Value, b.Value));

                foreach (var name in names)
                {
                    Text(hash, name.Value);

                    if (!Describe(hash, dictionary.GetRaw(name), depth + 1, ref left))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static void Tag(IncrementalHash hash, byte tag)
    {
        Span<byte> one = stackalloc byte[1];
        one[0] = tag;
        hash.AppendData(one);
    }

    /// <summary>Appends <paramref name="text"/>'s bytes and their count, its length charged already.</summary>
    private static void Text(IncrementalHash hash, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Word(hash, bytes.Length);
        hash.AppendData(bytes);
    }

    private static void Word(IncrementalHash hash, long word)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, word);
        hash.AppendData(bytes);
    }

    /// <summary>How a streamed decoding ended.</summary>
    private enum Streamed
    {
        /// <summary>The data decoded whole, its checksum agreeing.</summary>
        Whole,

        /// <summary>The data decoded past the bound.</summary>
        Past,

        /// <summary>The data is not zlib data the stream decoder takes whole.</summary>
        Fault,
    }

    /// <summary>What is left of one document's bound.</summary>
    private sealed class Budget(long left)
    {
        /// <summary>Gets or sets what is left: below zero once a decoding took more than was left.</summary>
        public long Left { get; set; } = left;

        /// <summary>Gets or sets a value indicating whether the bound was reported reached.</summary>
        public bool Reported { get; set; }
    }
}
