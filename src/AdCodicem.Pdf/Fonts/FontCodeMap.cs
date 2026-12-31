using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// A CMap a file embeds as a Type 0 font's <c>/Encoding</c> (ISO 32000-1, 9.7.5.3): how many bytes a code has, and the character
/// it shows.
/// </summary>
/// <remarks>
/// A CMap is a program; what is read of it is the operators that give ranges, whatever stands between them. How long a code is, its
/// first two bytes tell: no two code spaces that a viewer could tell apart start with the same two and have another length.
/// </remarks>
internal sealed class FontCodeMap
{
    /// <summary>The corners of the ranges of a byte, one past the last.</summary>
    private const int Side = 257;

    private static readonly PdfName WMode = PdfName.Get("WMode");
    private static readonly PdfName UseCMap = PdfName.Get("UseCMap");

    /// <summary>How many bytes a code has, by its first two; none where no code space has it. Null where they all have <see cref="_every"/>, as most CMaps have it.</summary>
    private byte[]? _lengths;
    private byte _every;

    /// <summary>The characters, by the code with its length above it.</summary>
    private readonly CodeRangeMap _characters = new();

    /// <summary>The code spaces, of each length.</summary>
    private readonly List<(uint First, uint Last)>[] _spaces = [[], [], [], []];

    private int _shortest = 1;

    /// <summary>Whether another CMap gives the codes this one does not.</summary>
    private bool _isPartial;

    private FontCodeMap()
    {
    }

    /// <summary>Gets whether it writes down.</summary>
    public bool IsVertical { get; private set; }

    /// <summary>Gets what reading it weighs, in bytes read and made.</summary>
    public long Weight { get; private set; }

    /// <summary>Reads the CMap <paramref name="stream"/> holds.</summary>
    public static FontCodeMap Read(PdfStream stream)
    {
        var map = new FontCodeMap { IsVertical = stream.Dictionary.GetInteger(WMode) == 1, _isPartial = stream.Dictionary.Get(UseCMap) is PdfName or PdfStream };
        var program = PdfFilterPipeline.Decode(stream, new PdfDiagnostics());
        var guard = stream.Data.LimitGuard;

        if (program.Length > guard.Bound(PdfLimit.FontLength))
        {
            program = program[..guard.Bound(PdfLimit.FontLength)];
            guard.Reach(PdfLimit.FontLength, "A font's CMap is read no further: how far the text its other codes show goes is guessed.", -1);
            map._isPartial = true;
        }

        map.Read(program.Span);
        map.Weight = program.Length + (map._lengths is null ? 0 : (Side * Side * sizeof(int)) + map._lengths.Length);
        return map;
    }

    /// <summary>Reads the code <paramref name="codes"/>, which is not empty, starts with.</summary>
    /// <param name="codes">What is left of a string.</param>
    /// <param name="length">How many bytes the code has.</param>
    /// <param name="character">The character it shows; 0 where it shows none.</param>
    /// <returns>Whether the CMap says it.</returns>
    public bool TryRead(ReadOnlySpan<byte> codes, out int length, out long character)
    {
        int declared = _lengths is null ? _every : _lengths[(codes[0] << 8) | (codes.Length > 1 ? codes[1] : 0)];
        length = Math.Min(codes.Length, declared == 0 ? _shortest : declared);

        if (_characters.TryFind(Key(length, Number(codes[..length])), out var entry))
        {
            character = (long)entry.Value + Number(codes[..length]) - (uint)entry.First;
            return true;
        }

        character = 0;
        return !_isPartial && declared != 0;
    }

    private static long Key(int length, uint code) => ((long)length << 32) | code;

    private static uint Number(ReadOnlySpan<byte> code)
    {
        var number = 0u;

        foreach (var part in code)
        {
            number = (number << 8) | part;
        }

        return number;
    }

    private void Read(ReadOnlySpan<byte> program)
    {
        var lexer = new PdfLexer(program);
        var previous = default(PdfToken);

        while (lexer.Read() is { Kind: not PdfTokenKind.EndOfInput } token)
        {
            if (token.IsKeyword("begincodespacerange"u8))
            {
                while (TryReadCode(ref lexer, out var length, out var first) && TryReadCode(ref lexer, out _, out var last))
                {
                    _spaces[length - 1].Add((first, last));
                }
            }
            else if (token.IsKeyword("begincidrange"u8))
            {
                while (TryReadCode(ref lexer, out var length, out var first) && TryReadCode(ref lexer, out _, out var last) && lexer.Read() is { Kind: PdfTokenKind.Integer } character)
                {
                    _characters.Add(Key(length, first), Key(length, last), character.Integer);
                }
            }
            else if (token.IsKeyword("begincidchar"u8))
            {
                while (TryReadCode(ref lexer, out var length, out var code) && lexer.Read() is { Kind: PdfTokenKind.Integer } character)
                {
                    _characters.Add(Key(length, code), Key(length, code), character.Integer);
                }
            }
            else if (token.IsKeyword("usecmap"u8))
            {
                _isPartial = true;
            }
            else if (token.Kind == PdfTokenKind.Integer && previous.Kind == PdfTokenKind.Name && previous.Text.SequenceEqual("WMode"u8))
            {
                IsVertical = token.Integer == 1;
            }

            previous = token;
        }

        if (_spaces.Sum(static spaces => (long)spaces.Count) <= 1)
        {
            var only = Array.FindIndex(_spaces, static spaces => spaces.Count > 0);

            if (only < 0 || _spaces[only][0] == (0u, uint.MaxValue >> (8 * (3 - only))))
            {
                (_every, _shortest) = ((byte)(only + 1), Math.Max(1, only + 1));
                return;
            }
        }

        _lengths = new byte[1 << 16];

        // The longest first, so that the shortest that has a code says how long it is.
        for (var length = 4; length > 0; length--)
        {
            if (_spaces[length - 1] is { Count: > 0 } spaces)
            {
                Declare(_lengths, length, spaces);
                _shortest = length;
            }
        }
    }

    /// <summary>Declares the code spaces of one length: a range of each of a code's bytes.</summary>
    /// <remarks>Each is told by its corners, and what they cover is summed once: a file may give a space as large as all of them a million times.</remarks>
    private static void Declare(byte[] lengths, int length, List<(uint First, uint Last)> spaces)
    {
        var corners = new int[Side * Side];
        var shift = 8 * (length - 1);

        foreach (var (first, last) in spaces)
        {
            var (low, high) = ((byte)(first >> shift), (byte)(last >> shift));
            var (from, to) = length == 1 ? ((byte)0, byte.MaxValue) : ((byte)(first >> (shift - 8)), (byte)(last >> (shift - 8)));

            if (low <= high && from <= to)
            {
                corners[(low * Side) + from]++;
                corners[(low * Side) + to + 1]--;
                corners[((high + 1) * Side) + from]--;
                corners[((high + 1) * Side) + to + 1]++;
            }
        }

        for (var lead = 0; lead < 256; lead++)
        {
            var covering = 0;

            for (var next = 0; next < 256; next++)
            {
                // What covers a code is what covers the one above it, and what starts and ends along its own row.
                covering += corners[(lead * Side) + next];
                corners[(lead * Side) + next] = covering + (lead > 0 ? corners[((lead - 1) * Side) + next] : 0);

                if (corners[(lead * Side) + next] > 0)
                {
                    lengths[(lead << 8) | next] = (byte)length;
                }
            }
        }
    }

    /// <summary>Reads a code, a hexadecimal string of one to four bytes; false at anything else, which ends the ranges.</summary>
    private static bool TryReadCode(ref PdfLexer lexer, out int length, out uint code)
    {
        var token = lexer.Read();
        var bytes = token.Kind == PdfTokenKind.HexString ? PdfStringDecoder.DecodeHex(token.Text, out _, out _) : [];
        length = bytes.Length;
        code = length <= 4 ? Number(bytes) : 0;
        return length is >= 1 and <= 4;
    }
}
