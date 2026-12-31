using System.IO.Compression;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The data of a content stream an edit made of another content: made as it is asked for, from what the file holds and what the edit changed, and compressed with Flate,
/// so that a document edited holds the content of none of its pages.
/// </summary>
internal sealed class PatchedContent : PdfStreamData
{
    /// <summary>How many edits, each of what the one before made, are done again when the data is asked for: past them, it is kept as it is made.</summary>
    private const int MostDepth = 16;

    /// <summary>How large a patch is kept without looking whether the data it makes is smaller.</summary>
    private const int SmallPatch = 1 << 14;

    private static readonly PdfName FlateDecode = PdfName.Get("FlateDecode");

    /// <summary>The entries of a stream that say how its data is encoded, or where it is.</summary>
    private static readonly PdfName[] Encoding =
        [PdfName.Get("DecodeParms"), PdfName.Get("F"), PdfName.Get("FFilter"), PdfName.Get("FDecodeParms"), PdfName.Get("DL")];

    private readonly PdfObject _contents;
    private readonly PdfContentPatch _patch;
    private readonly PdfLimitGuard _guard;
    private readonly int _depth;
    private readonly WeakReference<byte[]?> _last = new(null);
    private int _length = -1;

    private PatchedContent(PdfObject contents, PdfContentPatch patch, PdfLimitGuard guard, int depth) => (_contents, _patch, _guard, _depth) = (contents, patch, guard, depth);

    /// <inheritdoc/>
    public override int Length => _length >= 0 ? _length : GetBytes().Length;

    /// <summary>Gives a stream of what <paramref name="stream"/> draws as the content of a page: nothing else its dictionary says is a content's, but that the library put it there.</summary>
    public static PdfStream Copy(PdfStream stream)
    {
        var dictionary = new PdfDictionary(2);

        foreach (var key in (ReadOnlySpan<PdfName>)[PdfName.Filter, .. Encoding, PageMarks.Key])
        {
            if (stream.Dictionary.GetRaw(key) is { } value)
            {
                dictionary.Set(key, value);
            }
        }

        return new PdfStream(dictionary, stream.Data);
    }

    /// <summary>Gives a stream of what an edit made of a content, with the entries of <paramref name="dictionary"/> but for those that say how its data was encoded.</summary>
    /// <param name="dictionary">The entries.</param>
    /// <param name="contents">The content edited: a stream, or an array of them, or a reference to either.</param>
    /// <param name="patch">What the edit made of it.</param>
    /// <param name="guard">The guards of the document it is read from.</param>
    public static PdfStream Stream(PdfDictionary dictionary, PdfObject contents, PdfContentPatch patch, PdfLimitGuard guard)
    {
        // The streams themselves, as they are now: a later edit may write another in the place of one.
        var edited = contents.Resolve() is PdfArray pieces ? new PdfArray(pieces.Select(static piece => piece.Resolve())) : contents.Resolve();
        var streams = edited as IEnumerable<PdfObject> ?? [edited];
        var made = new PatchedContent(edited, patch, guard, 1 + streams.Max(static piece => ((piece as PdfStream)?.Data as PatchedContent)?._depth ?? 0));
        PdfStreamData content = made;

        if (made._depth > MostDepth || patch.Size > SmallPatch)
        {
            var bytes = made.GetBytes();
            content = made._depth > MostDepth || bytes.Length < patch.Size ? FromMemory(bytes) : made;
        }

        var written = dictionary.Clone();

        foreach (var key in Encoding)
        {
            _ = written.Remove(key);
        }

        written.Set(PdfName.Filter, FlateDecode);
        return new PdfStream(written, content);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">The file changed since the edit.</exception>
    public override ReadOnlyMemory<byte> GetBytes()
    {
        // A save asks for the length, then for the bytes.
        if (_last.TryGetTarget(out var last))
        {
            return last;
        }

        using var encoded = new MemoryStream();

        using (var compressor = new ZLibStream(encoded, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(Decoded().Span);
        }

        last = encoded.ToArray();
        _length = last.Length;
        _last.SetTarget(last);
        return last;
    }

    /// <summary>Gives the content made: what an edit before this one made is not compressed, to be decoded at once. What decoding meets was reported as it was edited.</summary>
    private ReadOnlyMemory<byte> Decoded() =>
        _patch.Apply((_contents is PdfStream { Data: PatchedContent before }
            ? before.Decoded()
            : PdfContentSequence.JoinAndMeasure(_contents, _guard, reader: null, new PdfDiagnostics(), [], out _, out _)).Span);
}
