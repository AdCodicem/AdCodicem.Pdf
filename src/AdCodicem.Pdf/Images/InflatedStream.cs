using System.Buffers;
using System.IO.Compression;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Inflates the zlib data of an image file, forward, a block at a time: up to the byte its damage lies in, whatever the
/// size of the reads the file is read by.
/// </summary>
/// <remarks>
/// The zlib header is read here and the checksum after the data is not: a wrong one says that some byte changed, not which, and
/// the samples are there. It is not reported, no more than for data copied as it is. Damage in the data is told by the
/// platform's inflater with an exception, which loses what the same call had decoded: the data is then inflated again, three
/// times at most, a byte at a time near the damage. A read that throws is this inflater's last: where the data was read to is not kept.
/// </remarks>
/// <param name="open">Opens the compressed data from its start, the same each time.</param>
/// <param name="length">
/// The most bytes to give, past which nothing is decoded: damage a few bytes of samples do not reach would otherwise cost a whole
/// block, a byte at a time, for each strip of a file made of such.
/// </param>
internal sealed class InflatedStream(Func<Stream> open, long length) : ForwardStream
{
    private const int BlockLength = 32 * 1024;

    /// <summary>How many bytes at a time damage is come near by: the calls of a block are the fewest near its square root.</summary>
    private const int StepLength = 256;

    private byte[] _block = ArrayPool<byte>.Shared.Rent(BlockLength);
    private DeflateStream? _inflater;
    private int _at;
    private int _end;
    private long _decoded;
    private bool _ended;

    /// <summary>Gives the inflater of <paramref name="data"/>, pieces of <paramref name="file"/>, which it does not own, for <paramref name="length"/> bytes at most.</summary>
    public static InflatedStream Over(PdfFileSource file, ImagePieces data, long length) => new(() => new ImagePieceStream(file, data), length);

    /// <summary>Gives the next bytes the data decodes to, a part of <paramref name="buffer"/> at least; none once it ends, or is damaged.</summary>
    /// <exception cref="IOException">The image file cannot be read.</exception>
    public override int Read(Span<byte> buffer)
    {
        if (!Fill())
        {
            return 0;
        }

        var count = Math.Min(buffer.Length, _end - _at);
        _block.AsSpan(_at, count).CopyTo(buffer);
        _at += count;
        return count;
    }

    /// <summary>Goes past the next bytes the data decodes to, <paramref name="most"/> at most, and tells how many; none once it ends, or is damaged.</summary>
    /// <exception cref="IOException">The image file cannot be read.</exception>
    public int Skip(long most)
    {
        if (!Fill())
        {
            return 0;
        }

        var count = (int)Math.Min(most, _end - _at);
        _at += count;
        return count;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && _block.Length > 0)
        {
            _inflater?.Dispose();
            ArrayPool<byte>.Shared.Return(_block);
            _block = [];
            (_at, _end, _ended) = (0, 0, true);
        }

        base.Dispose(disposing);
    }

    /// <summary>Decodes the next block once the last is given, and tells whether there is anything to give.</summary>
    private bool Fill()
    {
        if (_at < _end)
        {
            return true;
        }

        if (_ended)
        {
            return false;
        }

        (_at, _end) = (0, 0);
        var most = (int)Math.Min(BlockLength, length - _decoded);

        if (most == 0)
        {
            _ended = true;
            return false;
        }

        if (_inflater is null && !Open())
        {
            _ended = true;
            return false;
        }

        try
        {
            _end = _inflater!.Read(_block, 0, most);
            _ended = _end == 0;
        }
        catch (InvalidDataException)
        {
            _end = DecodeToDamage(most);
            _ended = true;
        }

        _decoded += _end;
        return _end > 0;
    }

    /// <summary>Opens the data at its start; false where its header is none an image file has: deflate, and no preset dictionary.</summary>
    private bool Open()
    {
        var data = open();
        Span<byte> header = stackalloc byte[2];

        if (data.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || (header[0] & 0x0F) != 8 || header[0] >> 4 > 7 || ((header[0] << 8) | header[1]) % 31 != 0 || (header[1] & 0x20) != 0)
        {
            data.Dispose();
            return false;
        }

        _inflater = new DeflateStream(data, CompressionMode.Decompress);
        return true;
    }

    /// <summary>
    /// Decodes again what the call that found the damage lost, <paramref name="most"/> bytes at most, and gives how many that is:
    /// by steps first, to near the damage, then a byte at a time over the last step alone, a call of the inflater for each byte of
    /// a block being what costs.
    /// </summary>
    private int DecodeToDamage(int most)
    {
        var near = most > StepLength ? DecodeAgain(0, most, StepLength, 0, out _) : 0;
        var count = DecodeAgain(near, most, 1, 0, out var untold);

        // A zero is what the inflater decoded there or what lay there before: over another byte, the two differ.
        return untold ? Math.Max(count, DecodeAgain(count, count + 1, 1, 0xFF, out _)) : count;
    }

    /// <summary>
    /// Decodes the block again from the start of the data: its first <paramref name="sound"/> bytes, then <paramref name="step"/> at
    /// a time up to the damage or to <paramref name="most"/>. Gives how many bytes that is: none where the file no longer decodes as
    /// it did, another having changed it since.
    /// </summary>
    /// <param name="sound">How many bytes of the block are known to decode.</param>
    /// <param name="most">The most bytes to decode.</param>
    /// <param name="step">How many bytes to ask for at a time.</param>
    /// <param name="unwritten">What lies where the byte asked for goes, before it is.</param>
    /// <param name="untold">Whether the damage was met with that value there still, decoded or not.</param>
    private int DecodeAgain(int sound, int most, int step, byte unwritten, out bool untold)
    {
        untold = false;
        _inflater?.Dispose();
        _inflater = null;
        var (count, counting) = (0, false);

        try
        {
            if (!Open())
            {
                return 0;
            }

            for (var left = _decoded; left > 0;)
            {
                var read = _inflater!.Read(_block, 0, (int)Math.Min(BlockLength, left));

                if (read == 0)
                {
                    return 0;
                }

                left -= read;
            }

            counting = true;

            while (count < most)
            {
                _block[count] = unwritten;
                var read = _inflater!.Read(_block, count, count < sound ? sound - count : Math.Min(step, most - count));

                if (read == 0)
                {
                    break;
                }

                count += read;
            }
        }
        catch (InvalidDataException)
        {
            // The inflater may have written the byte asked for before it went on to the damage.
            if (counting && step == 1)
            {
                untold = _block[count] == unwritten;
                count += untold ? 0 : 1;
            }
        }

        return count;
    }
}
