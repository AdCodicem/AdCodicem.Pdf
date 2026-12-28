using System.Buffers.Binary;
using System.Globalization;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Reads a DICT of a CFF font operator by operator, each after its operands (Adobe TN 5176, 4).</summary>
/// <param name="dict">The DICT's bytes.</param>
/// <param name="operands">Where the operands are put: 48 of them, the most the format lets an operator have; those past them are dropped.</param>
internal ref struct CffDictReader(ReadOnlySpan<byte> dict, Span<double> operands)
{
    /// <summary>The most operands an operator has.</summary>
    public const int MaxOperands = 48;

    /// <summary>What an operator of two bytes, whose first is 12, adds to its second.</summary>
    public const int Escape = 0x0C00;

    /// <summary>More digits than a real number needs, whose first 17 say all a <see cref="double"/> holds: those past them are dropped.</summary>
    private const int MaxDigits = 64;

    /// <summary>The most of a real number that is kept: its digits, and a sign, a point and an exponent.</summary>
    private const int MaxRealLength = MaxDigits + 16;

    /// <summary>
    /// The lowest exponent a real number is read with. Below it, whatever its digits, the number is less than any a font can
    /// mean, and is 0: one near the smallest a <see cref="double"/> holds takes ten times as long to convert as another.
    /// </summary>
    private const int MinExponent = -99;

    private readonly ReadOnlySpan<byte> _dict = dict;
    private readonly Span<double> _operands = operands;
    private int _start;
    private int _at;
    private int _count;

    /// <summary>Gets the bytes of the operator last read, its operands before it.</summary>
    public readonly ReadOnlySpan<byte> Entry => _dict[_start.._at];

    /// <summary>Gets the operands of the operator last read.</summary>
    public readonly ReadOnlySpan<double> Operands => _operands[.._count];

    /// <summary>Gets the operand at <paramref name="index"/> as an integer, or <paramref name="missing"/> where there is none or it is none a font's offset can be.</summary>
    public readonly int IntegerAt(int index, int missing = 0) =>
        index < _count && _operands[index] is >= int.MinValue and <= int.MaxValue ? (int)_operands[index] : missing;

    /// <summary>Reads up to the next operator; false at the end of the DICT, operands without an operator left out.</summary>
    public bool Next(out int code)
    {
        _count = 0;
        _start = _at;

        while (_at < _dict.Length)
        {
            var first = _dict[_at++];

            if (first <= 21)
            {
                code = first != 12 ? first : _at < _dict.Length ? Escape + _dict[_at++] : -1;
                return true;
            }

            var value = first switch
            {
                28 => Take(2) is { Length: 2 } two ? BinaryPrimitives.ReadInt16BigEndian(two) : 0,
                29 => Take(4) is { Length: 4 } four ? BinaryPrimitives.ReadInt32BigEndian(four) : 0,
                30 => ReadReal(_count < _operands.Length),
                >= 32 and <= 246 => first - 139,
                >= 247 and <= 250 => ((first - 247) * 256) + Byte() + 108,
                >= 251 and <= 254 => (-(first - 251) * 256) - Byte() - 108,
                _ => 0.0, // 22 to 27, 31 and 255 are reserved.
            };

            if (_count < _operands.Length)
            {
                _operands[_count++] = value;
            }
        }

        code = -1;
        return false;
    }

    private int Byte() => _at < _dict.Length ? _dict[_at++] : 0;

    private ReadOnlySpan<byte> Take(int length)
    {
        var start = _at;
        _at = Math.Min(_at + length, _dict.Length);
        return _dict[start.._at];
    }

    /// <summary>Reads a real number: a digit, a sign, a point or an exponent on each four bits, up to 15; 0 where it is not <paramref name="kept"/>.</summary>
    private double ReadReal(bool kept)
    {
        Span<byte> text = stackalloc byte[MaxRealLength + 2];
        var (length, hasExponent) = (0, false);

        while (_at < _dict.Length)
        {
            var pair = _dict[_at++];

            if (!Append(pair >> 4, text, ref length, ref hasExponent) || !Append(pair & 15, text, ref length, ref hasExponent))
            {
                break;
            }
        }

        if (!kept || IsTiny(text[..length]))
        {
            return 0;
        }

        return double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : 0;

        static bool IsTiny(ReadOnlySpan<byte> text) =>
            text.IndexOf((byte)'E') is >= 0 and var at && int.TryParse(text[(at + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent) && exponent < MinExponent;

        static bool Append(int digit, Span<byte> text, ref int length, ref bool hasExponent)
        {
            hasExponent |= digit is 11 or 12;

            if (digit < 15 && length < (digit < 10 && !hasExponent ? MaxDigits : MaxRealLength))
            {
                text[length++] = digit switch { < 10 => (byte)('0' + digit), 10 => (byte)'.', 11 or 12 => (byte)'E', 14 => (byte)'-', _ => (byte)'?' };

                if (digit == 12)
                {
                    text[length++] = (byte)'-';
                }
            }

            return digit < 15;
        }
    }
}
