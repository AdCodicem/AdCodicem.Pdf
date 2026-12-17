using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Decodes the color profiles one operation keys (<see cref="StructuralKeys"/>), each encoding once and all of them within one
/// budget: what the keys keep of a profile is the digest of its decoded bytes, remembered by the digest of its encoded bytes
/// and its filters, so that the same profile written alike in many documents decodes once.
/// </summary>
/// <remarks>
/// A profile is keyed on its decoded bytes to share two encodings of one profile; one this class does not decode is keyed as
/// encoded. An encoding met again is given the digest it decoded to, past the budget too, so that the profile real case files
/// repeat compares equal throughout; only two encodings of one profile both met past the budget no longer compare equal,
/// which a merge of output intents reports as a conflict. Both bounds are internal constants (ADR 34): sixty-four distinct
/// encodings of the largest real profile fit, and nothing past them is lost silently.
/// </remarks>
internal sealed class ProfileDecoding
{
    /// <summary>
    /// The most bytes one profile decodes to before it is keyed as encoded: 8 MB. ICC profiles run from a few kilobytes to about
    /// 1 MB, the largest device links to a few megabytes; a stream past this bound is a bomb shaped like a profile.
    /// </summary>
    internal const int MaxDecodedLength = 8 * 1024 * 1024;

    /// <summary>
    /// The most bytes the filters of all the profiles of one operation produce, each filter's output counted: 64 MB. Past it,
    /// every encoding not decoded yet is keyed as encoded.
    /// </summary>
    internal const long Budget = 64L * 1024 * 1024;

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

    /// <summary>Gets what the budget has left, for the tests: below zero once a decoding took more than was left.</summary>
    internal long Left { get; private set; } = Budget;

    /// <summary>Gets how many streams were decoded, for the tests.</summary>
    internal int Decoded { get; private set; }

    /// <summary>
    /// Gives the digest of the decoded bytes of profile <paramref name="stream"/>: null where it is keyed as encoded — no
    /// profile, larger than <see cref="StructuralKeys.MaxProfileLength"/> encoded, past <see cref="MaxDecodedLength"/>
    /// decoded, an encoding first met past the budget, filters that do not decode it whole, data a guard cut or whose end it
    /// hides, or parameters past what a description holds.
    /// </summary>
    public ObjectKey? DigestOf(PdfStream stream)
    {
        // A profile larger than MaxProfileLength encoded is keyed as encoded: the copy never decodes, and keying one must not
        // cost what a small bomb shaped like a profile would.
        // Data a guard cut, or whose end it hides, decodes as this document's guards say, not as its encoding alone does.
        if (!StructuralKeys.IsProfile(stream.Dictionary)
            || stream.Data.Length > StructuralKeys.MaxProfileLength
            || stream.Data.CutByGuard
            || stream.Data.EndHidden)
        {
            return null;
        }

        try
        {
            // An encoding no description holds is keyed as encoded, never decoded: decoded, it would be on each call.
            if (EncodingOf(stream) is not { } encoding)
            {
                return null;
            }

            if (!_digests.TryGetValue(encoding, out var digest))
            {
                digest = Decode(stream);
                _digests.Add(encoding, digest);
            }

            return digest;
        }
        catch (PdfLimitExceededException)
        {
            // A document opened to throw at a guard: the profile is keyed as encoded, which the copy needs no guard for.
            return null;
        }
    }

    private ObjectKey? Decode(PdfStream stream)
    {
        if (Left <= 0)
        {
            return null;
        }

        var bound = (int)Math.Min(MaxDecodedLength, Left);

        // Decoded aside, under guards that neither throw nor report: what decoding meets is the copy's affair, not the source's.
        // Every filter's output is charged, a filter before the last included, which the last may decode to almost nothing.
        var decoded = PdfFilterPipeline.DecodeWithin(stream, bound, out var leftEncoded, out var cut, out var undecoded, out var produced);
        Decoded++;
        Left -= produced;

        if (leftEncoded || cut || undecoded)
        {
            return null;
        }

        Span<byte> hash = stackalloc byte[ObjectKey.Length];
        _ = SHA256.HashData(decoded.Span, hash);
        return ObjectKey.From(hash);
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
        var data = stream.Data;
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

        Span<byte> digest = stackalloc byte[ObjectKey.Length];
        _ = hash.GetHashAndReset(digest);
        return ObjectKey.From(digest);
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
}
