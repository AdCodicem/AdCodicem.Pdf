using System.Buffers.Binary;
using System.Numerics;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// MD5 (RFC 1321), computed here rather than by the BCL, for an embedded file's <c>/CheckSum</c> (ISO 32000-1, table 46):
/// browser WebAssembly has no MD5 (M23 runs the core there), and an output must not depend on the platform it was written on
/// (invariant 6).
/// </summary>
/// <remarks>
/// The data is taken a piece at a time, held 64 bytes at most between pieces: memory does not follow the data. MD5 is broken
/// for security; the checksum ISO 32000 asks for detects accidents, which is all it is used for here.
/// </remarks>
internal sealed class Md5
{
    /// <summary>The length of a hash, in bytes.</summary>
    public const int HashLength = 16;

    private const int BlockLength = 64;

    private readonly byte[] _block = new byte[BlockLength];
    private uint _a = 0x67452301;
    private uint _b = 0xEFCDAB89;
    private uint _c = 0x98BADCFE;
    private uint _d = 0x10325476;
    private int _held;
    private long _length;
    private bool _finished;

    /// <summary>Gets how many bytes were appended.</summary>
    public long Length => _length;

    /// <summary>Gives the MD5 of <paramref name="data"/>.</summary>
    public static byte[] Hash(ReadOnlySpan<byte> data)
    {
        var md5 = new Md5();
        md5.Append(data);
        var hash = new byte[HashLength];
        md5.Finish(hash);
        return hash;
    }

    /// <summary>Takes the next bytes of the data.</summary>
    /// <exception cref="InvalidOperationException">The hash was finished.</exception>
    public void Append(ReadOnlySpan<byte> data)
    {
        if (_finished)
        {
            throw new InvalidOperationException("The hash was finished: an MD5 takes no byte after its padding.");
        }

        _length += data.Length;

        if (_held > 0)
        {
            var taken = Math.Min(BlockLength - _held, data.Length);
            data[..taken].CopyTo(_block.AsSpan(_held));
            _held += taken;
            data = data[taken..];

            if (_held < BlockLength)
            {
                return;
            }

            Transform(_block);
            _held = 0;
        }

        while (data.Length >= BlockLength)
        {
            Transform(data[..BlockLength]);
            data = data[BlockLength..];
        }

        data.CopyTo(_block);
        _held = data.Length;
    }

    /// <summary>Pads the data, as RFC 1321 says, and writes the hash into <paramref name="hash"/>.</summary>
    /// <param name="hash">Where the 16 bytes go.</param>
    /// <exception cref="ArgumentException"><paramref name="hash"/> holds fewer than 16 bytes.</exception>
    /// <exception cref="InvalidOperationException">The hash was finished already.</exception>
    public void Finish(Span<byte> hash)
    {
        if (hash.Length < HashLength)
        {
            throw new ArgumentException("An MD5 is 16 bytes long.", nameof(hash));
        }

        if (_finished)
        {
            throw new InvalidOperationException("The hash was finished already.");
        }

        _finished = true;
        var bits = (ulong)_length * 8;
        _block[_held++] = 0x80;

        if (_held > BlockLength - 8)
        {
            _block.AsSpan(_held).Clear();
            Transform(_block);
            _held = 0;
        }

        _block.AsSpan(_held, BlockLength - 8 - _held).Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(_block.AsSpan(BlockLength - 8), bits);
        Transform(_block);
        BinaryPrimitives.WriteUInt32LittleEndian(hash, _a);
        BinaryPrimitives.WriteUInt32LittleEndian(hash[4..], _b);
        BinaryPrimitives.WriteUInt32LittleEndian(hash[8..], _c);
        BinaryPrimitives.WriteUInt32LittleEndian(hash[12..], _d);
    }

    /// <summary>Runs the four rounds over one block of 64 bytes.</summary>
    private void Transform(ReadOnlySpan<byte> block)
    {
        Span<uint> x = stackalloc uint[16];

        for (var i = 0; i < 16; i++)
        {
            x[i] = BinaryPrimitives.ReadUInt32LittleEndian(block[(i * 4)..]);
        }

        var a = _a;
        var b = _b;
        var c = _c;
        var d = _d;
        var sines = Sines;

        for (var i = 0; i < 16; i++)
        {
            var f = (b & c) | (~b & d);
            Step(ref a, ref b, ref c, ref d, f + sines[i] + x[i], RoundOne[i & 3]);
        }

        for (var i = 16; i < 32; i++)
        {
            var f = (d & b) | (~d & c);
            Step(ref a, ref b, ref c, ref d, f + sines[i] + x[((5 * i) + 1) & 15], RoundTwo[i & 3]);
        }

        for (var i = 32; i < 48; i++)
        {
            var f = b ^ c ^ d;
            Step(ref a, ref b, ref c, ref d, f + sines[i] + x[((3 * i) + 5) & 15], RoundThree[i & 3]);
        }

        for (var i = 48; i < 64; i++)
        {
            var f = c ^ (b | ~d);
            Step(ref a, ref b, ref c, ref d, f + sines[i] + x[(7 * i) & 15], RoundFour[i & 3]);
        }

        _a += a;
        _b += b;
        _c += c;
        _d += d;
    }

    /// <summary>One operation: the four registers turn, the new <paramref name="b"/> made from the old <paramref name="a"/>.</summary>
    private static void Step(ref uint a, ref uint b, ref uint c, ref uint d, uint sum, int shift)
    {
        var rotated = b + BitOperations.RotateLeft(a + sum, shift);
        a = d;
        d = c;
        c = b;
        b = rotated;
    }

    private static ReadOnlySpan<int> RoundOne => [7, 12, 17, 22];

    private static ReadOnlySpan<int> RoundTwo => [5, 9, 14, 20];

    private static ReadOnlySpan<int> RoundThree => [4, 11, 16, 23];

    private static ReadOnlySpan<int> RoundFour => [6, 10, 15, 21];

    /// <summary>The integer part of 2^32 times the absolute sine of 1 to 64, radians (RFC 1321, 3.4).</summary>
    private static ReadOnlySpan<uint> Sines =>
    [
        0xD76AA478, 0xE8C7B756, 0x242070DB, 0xC1BDCEEE, 0xF57C0FAF, 0x4787C62A, 0xA8304613, 0xFD469501,
        0x698098D8, 0x8B44F7AF, 0xFFFF5BB1, 0x895CD7BE, 0x6B901122, 0xFD987193, 0xA679438E, 0x49B40821,
        0xF61E2562, 0xC040B340, 0x265E5A51, 0xE9B6C7AA, 0xD62F105D, 0x02441453, 0xD8A1E681, 0xE7D3FBC8,
        0x21E1CDE6, 0xC33707D6, 0xF4D50D87, 0x455A14ED, 0xA9E3E905, 0xFCEFA3F8, 0x676F02D9, 0x8D2A4C8A,
        0xFFFA3942, 0x8771F681, 0x6D9D6122, 0xFDE5380C, 0xA4BEEA44, 0x4BDECFA9, 0xF6BB4B60, 0xBEBFBC70,
        0x289B7EC6, 0xEAA127FA, 0xD4EF3085, 0x04881D05, 0xD9D4D039, 0xE6DB99E5, 0x1FA27CF8, 0xC4AC5665,
        0xF4292244, 0x432AFF97, 0xAB9423A7, 0xFC93A039, 0x655B59C3, 0x8F0CCC92, 0xFFEFF47D, 0x85845DD1,
        0x6FA87E4F, 0xFE2CE6E0, 0xA3014314, 0x4E0811A1, 0xF7537E82, 0xBD3AF235, 0x2AD7D2BB, 0xEB86D391,
    ];
}
