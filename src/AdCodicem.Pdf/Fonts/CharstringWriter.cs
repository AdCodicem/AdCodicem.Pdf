using System.Buffers;
using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Writes a Type 2 charstring of moves, lines and curves alone, from the points of an outline: no hint, no subroutine.</summary>
/// <param name="output">Where it is written.</param>
/// <param name="most">How many bytes it may take: past them <see cref="IsCut"/> tells to stop.</param>
internal sealed class CharstringWriter(ArrayBufferWriter<byte> output, long most = long.MaxValue)
{
    private const int One = 65_536;
    private const byte LineTo = 5;
    private const byte CurveTo = 8;
    private const byte EndChar = 14;
    private const byte MoveTo = 21;

    /// <summary>The last point written, in the 65,536ths a charstring counts in: what each number rounds off is made up for by the next.</summary>
    private (long X, long Y) _at;

    /// <summary>Gives a charstring that only calls a global subroutine, by its number less what is added to it.</summary>
    public static byte[] CallOf(int subroutine)
    {
        const byte CallGlobal = 29;
        var output = new ArrayBufferWriter<byte>(4);
        new CharstringWriter(output).Number((long)subroutine * One);
        output.Write([CallGlobal]);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Gets whether the glyph takes more than it may.</summary>
    public bool IsCut => output.WrittenCount > most;

    /// <summary>Writes the glyph's width, which comes first: what <paramref name="nominal"/> is added to; nothing where it is <paramref name="usual"/>.</summary>
    public void Width(double width, double usual, double nominal)
    {
        if (width != usual)
        {
            Number(Fixed(width - nominal));
        }
    }

    /// <summary>Starts a contour.</summary>
    public void Move(double x, double y)
    {
        Point((x, y));
        output.Write([MoveTo]);
    }

    /// <summary>Draws a line to a point.</summary>
    public void Line(double x, double y)
    {
        Point((x, y));
        output.Write([LineTo]);
    }

    /// <summary>Draws a curve to <paramref name="end"/>, bent by the two points before it.</summary>
    public void Curve((double X, double Y) first, (double X, double Y) second, (double X, double Y) end)
    {
        Point(first);
        Point(second);
        Point(end);
        output.Write([CurveTo]);
    }

    /// <summary>Ends the glyph.</summary>
    public void End() => output.Write([EndChar]);

    private static long Fixed(double value) => (long)Math.Round(value * One);

    private void Point((double X, double Y) point)
    {
        var (x, y) = (Fixed(point.X), Fixed(point.Y));
        Number(x - _at.X);
        Number(y - _at.Y);
        _at = (x, y);
    }

    /// <summary>Writes a number given in 65,536ths, as an integer where it is one.</summary>
    private void Number(long value)
    {
        value = Math.Clamp(value, int.MinValue, int.MaxValue);
        var span = output.GetSpan(5);

        if ((value & (One - 1)) != 0)
        {
            span[0] = 255;
            BinaryPrimitives.WriteInt32BigEndian(span[1..], (int)value);
            output.Advance(5);
            return;
        }

        var whole = (int)(value / One);

        if (whole is >= -107 and <= 107)
        {
            span[0] = (byte)(whole + 139);
            output.Advance(1);
        }
        else if (Math.Abs(whole) is >= 108 and <= 1131)
        {
            var rest = Math.Abs(whole) - 108;
            span[0] = (byte)((whole > 0 ? 247 : 251) + (rest >> 8));
            span[1] = (byte)rest;
            output.Advance(2);
        }
        else
        {
            span[0] = 28;
            BinaryPrimitives.WriteInt16BigEndian(span[1..], (short)whole);
            output.Advance(3);
        }
    }
}
