using System.Buffers.Binary;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// Runs the Type 2 charstrings of a CFF font (Adobe TN 5177) for what is not written anywhere else: a glyph's width, the box its outline
/// fills, the subroutines it calls and the two glyphs an accented one is composed of. Nothing is allocated for a glyph.
/// </summary>
/// <param name="font">The font.</param>
/// <param name="mostOperations">How many operators a glyph may execute, those of its subroutines and its components among them.</param>
internal sealed class CharstringInterpreter(CffFont font, int mostOperations)
{
    /// <summary>The most operands before an operator (TN 5177, appendix B): no valid charstring has more.</summary>
    internal const int MaxOperands = 48;

    /// <summary>The most calls within one another (TN 5177, appendix B): no valid charstring nests more, so that recursion ends here.</summary>
    public const int MaxDepth = 10;

    /// <summary>The places <c>put</c> and <c>get</c> have (TN 5177, appendix B).</summary>
    private const int TransientLength = 32;

    private readonly double[] _operands = new double[MaxOperands];
    private readonly double[] _transient = new double[TransientLength];

    private CffFontDict _dict = font.FontDicts[0];
    private int _dictIndex;
    private CffSubroutineUse? _use;
    private int _count;
    private int _hints;
    private int _operations;
    private double _width;
    private bool _hasWidth;
    private CharstringFault _fault;
    private (int Base, int Accent) _components;

    private CharstringWriter? _path;
    private double _x;
    private double _y;
    private bool _hasMoved;
    private bool _isStarted;
    private int _depth;
    private double _left;
    private double _bottom;
    private double _right;
    private double _top;

    /// <summary>
    /// The most stems a glyph states: past it, it has a fault. The format lets a glyph have 96 (Adobe TN 5177, appendix B): no valid font
    /// comes near, and their count, which a mask is as long as, would otherwise pass what a number holds.
    /// </summary>
    private const int MaxHints = 1 << 20;

    /// <summary>What an operator, or a subroutine, leaves to do.</summary>
    private enum Flow
    {
        /// <summary>What follows it.</summary>
        Continue,

        /// <summary>What follows the call of the subroutine it ends.</summary>
        Return,

        /// <summary>Nothing: the glyph has ended, or has a fault.</summary>
        End,
    }

    /// <summary>Gets how many operators the last charstring run had executed.</summary>
    public int Operations => _operations;

    /// <summary>Runs the charstring of <paramref name="glyph"/>.</summary>
    /// <param name="glyph">One of the font's.</param>
    /// <param name="use">Where the subroutines it calls are marked; null to mark none.</param>
    /// <param name="path">Where what the glyph draws is written again; null to write nothing.</param>
    public CharstringResult Run(int glyph, CffSubroutineUse? use = null, CharstringWriter? path = null)
    {
        _use = use;
        _use?.Start();
        _path = path;
        _operations = 0;
        _depth = 0;
        _fault = CharstringFault.None;
        _components = default;
        (_left, _bottom, _right, _top) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        Start(glyph, 0, 0);
        _width = _dict.DefaultWidth;
        _ = Execute(font.CharStrings[glyph].Span, 0);

        // Sums of numbers that are each a font's own may still leave what a double holds.
        // A point that is no number leaves the box none, which this keeps from passing for a glyph that draws nothing.
        var isDrawn = !(_right < _left);

        if (_fault == CharstringFault.None && !double.IsFinite(_width + (isDrawn ? _left + _bottom + _right + _top : 0)))
        {
            _fault = CharstringFault.Operands;
        }

        if (_fault != CharstringFault.None)
        {
            _use?.UseAll(_dictIndex);
            return new CharstringResult(double.IsFinite(_width) ? _width : 0, null, _fault, _components.Base, _components.Accent, _depth);
        }

        return new CharstringResult(_width, isDrawn ? new PdfRectangle(_left, _bottom, _right, _top) : null, CharstringFault.None, _components.Base, _components.Accent, _depth);
    }

    /// <summary>The number added to the operand of a call, so that small ones reach every subroutine.</summary>
    public static int BiasOf(int count) => count < 1240 ? 107 : count < 33900 ? 1131 : 32768;

    /// <summary>Starts a glyph, or a component of one, at a point.</summary>
    private void Start(int glyph, double x, double y)
    {
        _dictIndex = font.FontDictOf(glyph);
        _dict = font.FontDicts[_dictIndex];
        _count = 0;
        _hints = 0;
        _hasWidth = false;
        _hasMoved = false;
        _isStarted = false;
        (_x, _y) = (x, y);
        _transient.AsSpan().Clear();
    }

    private Flow Fail(CharstringFault fault)
    {
        _fault = fault;
        return Flow.End;
    }

    private Flow Execute(ReadOnlySpan<byte> code, int depth)
    {
        if (_use?.Run(code.Length) == false)
        {
            return Fail(CharstringFault.Unfinished);
        }

        for (var at = 0; at < code.Length;)
        {
            var first = code[at++];

            if (first is >= 32 or 28)
            {
                var length = first switch { 28 => 2, < 247 => 0, 255 => 4, _ => 1 };

                if (at + length > code.Length)
                {
                    return Fail(CharstringFault.Truncated);
                }

                var value = first switch
                {
                    28 => BinaryPrimitives.ReadInt16BigEndian(code[at..]),
                    < 247 => first - 139,
                    < 251 => ((first - 247) * 256) + code[at] + 108,
                    < 255 => (-(first - 251) * 256) - code[at] - 108,
                    _ => BinaryPrimitives.ReadInt32BigEndian(code[at..]) / 65536.0,
                };
                at += length;

                if (!Push(value))
                {
                    return Flow.End;
                }

                continue;
            }

            if (++_operations > mostOperations)
            {
                return Fail(CharstringFault.Limit);
            }

            var flow = Flow.Continue;

            switch (first)
            {
                case 1 or 3 or 18 or 23: // hstem, vstem, hstemhm, vstemhm
                    flow = TakeHints();
                    break;
                case 19 or 20: // hintmask, cntrmask: the stems before them need no operator, and a bit each follows
                    flow = TakeHints();
                    at += (_hints + 7) / 8;
                    flow = flow == Flow.Continue && at > code.Length ? Fail(CharstringFault.Truncated) : flow;
                    break;
                case 10: // callsubr
                    flow = Call(_dict.Subroutines, isGlobal: false, depth);
                    break;
                case 29: // callgsubr
                    flow = Call(font.GlobalSubroutines, isGlobal: true, depth);
                    break;
                case 11: // return
                    return Flow.Return;
                case 12:
                    flow = at < code.Length ? Escaped(code[at++]) : Fail(CharstringFault.Truncated);
                    break;
                case 14: // endchar
                    return End();
                case 4 or 21 or 22: // vmoveto, rmoveto, hmoveto
                    flow = Move(first);
                    break;
                default:
                    Draw(first);
                    _count = 0;
                    break;
            }

            // What has no more room is not drawn further.
            if (flow == Flow.End || _path is { IsCut: true })
            {
                return Flow.End;
            }
        }

        // A subroutine that ends without return, or a glyph without endchar, ends all the same: fonts in use have them.
        return Flow.Return;
    }

    private bool Push(double value)
    {
        if (_count == MaxOperands || !double.IsFinite(value))
        {
            _fault = CharstringFault.Operands;
            return false;
        }

        _operands[_count++] = value;
        return true;
    }

    /// <summary>
    /// Takes the width off the bottom of the operands of the first operator that clears them, where there is one more than it needs: a
    /// glyph that has the default width gives none.
    /// </summary>
    private void TakeWidth(bool isThere)
    {
        if (!_hasWidth && isThere)
        {
            // The width of a composed glyph is its own, not its components'.
            _width = _components == default ? _dict.NominalWidth + _operands[0] : _width;
            _operands.AsSpan(1, --_count).CopyTo(_operands);
        }

        _hasWidth = true;
    }

    private Flow TakeHints()
    {
        TakeWidth((_count & 1) != 0);
        _hints += _count / 2;
        _count = 0;
        return _hints > MaxHints ? Fail(CharstringFault.Operands) : Flow.Continue;
    }

    private Flow Call(CffIndex subroutines, bool isGlobal, int depth)
    {
        if (_count == 0)
        {
            return Fail(CharstringFault.Operands);
        }

        var index = _operands[--_count] + BiasOf(subroutines.Count);

        if (depth == MaxDepth || !(index >= 0 && index < subroutines.Count))
        {
            return Fail(CharstringFault.Subroutine);
        }

        if (isGlobal)
        {
            _use?.UseGlobal((int)index);
        }
        else
        {
            _use?.UseLocal(_dictIndex, (int)index);
        }

        _depth = Math.Max(_depth, depth + 1);
        return Execute(subroutines[(int)index].Span, depth + 1) == Flow.End ? Flow.End : Flow.Continue;
    }

    /// <summary>Ends the glyph; four operands more compose it of two others, an accent and what it stands on, by their codes in the Standard encoding.</summary>
    private Flow End()
    {
        TakeWidth(_count is 1 or 5);

        if (_count < 4)
        {
            return Flow.End;
        }

        var (x, y) = (_operands[0], _operands[1]);
        var (standing, accent) = (GlyphOfStandardCode(_operands[2]), GlyphOfStandardCode(_operands[3]));

        if (_components != default || standing == 0 || accent == 0)
        {
            return Fail(CharstringFault.Component);
        }

        _components = (standing, accent);
        Start(standing, 0, 0);
        _ = Execute(font.CharStrings[standing].Span, 0);

        if (_fault == CharstringFault.None)
        {
            Start(accent, x, y);
            _ = Execute(font.CharStrings[accent].Span, 0);
        }

        return Flow.End;
    }

    private int GlyphOfStandardCode(double code) =>
        !font.IsKeyedByCid && code is >= 0 and <= byte.MaxValue ? font.GlyphOf(CffCharacterSets.IdentifierOf((int)code)) : 0;

    private Flow Move(int code)
    {
        var needed = code == 21 ? 2 : 1;
        TakeWidth(_count > needed);

        if (_count < needed)
        {
            return Fail(CharstringFault.Operands);
        }

        _x += code == 4 ? 0 : _operands[0];
        _y += code == 22 ? 0 : _operands[needed - 1];
        _hasMoved = true;
        _count = 0;
        return Flow.Continue;
    }

    private void Line(double x, double y)
    {
        Step(x, y);
        _path?.Line(_x, _y);
    }

    /// <summary>Adds a point of the outline, that far from the last one.</summary>
    private void Step(double x, double y)
    {
        // A contour starts where a move led, which draws nothing by itself.
        if (_hasMoved)
        {
            _hasMoved = false;
            _path?.Move(_x, _y);
            Reach();
        }
        else if (!_isStarted)
        {
            // One that draws before any move starts where the glyph does, which a charstring written anew has to say.
            _path?.Move(_x, _y);
        }

        _isStarted = true;
        _x += x;
        _y += y;
        Reach();
    }

    private void Reach()
    {
        _left = Math.Min(_left, _x);
        _right = Math.Max(_right, _x);
        _bottom = Math.Min(_bottom, _y);
        _top = Math.Max(_top, _y);
    }

    private void Curve(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        Step(x1, y1);
        var first = (_x, _y);
        Step(x2, y2);
        var second = (_x, _y);
        Step(x3, y3);
        _path?.Curve(first, second, (_x, _y));
    }

    /// <summary>Draws the lines and curves of a path operator; operands that make no whole one are left out.</summary>
    private void Draw(int code)
    {
        // What draws before a move, in a charstring that has none, has no width either.
        TakeWidth(isThere: false);
        ReadOnlySpan<double> v = _operands.AsSpan(0, _count);

        switch (code)
        {
            case 5: // rlineto
                Lines(v);
                break;
            case 6 or 7: // hlineto, vlineto: one after the other
                for (var i = 0; i < v.Length; i++)
                {
                    var isHorizontal = (code == 6) == ((i & 1) == 0);
                    Line(isHorizontal ? v[i] : 0, isHorizontal ? 0 : v[i]);
                }

                break;
            case 8: // rrcurveto
                Curves(v);
                break;
            case 24 when v.Length >= 2: // rcurveline
                Curves(v[..^2]);
                Lines(v[^2..]);
                break;
            case 25 when v.Length >= 6: // rlinecurve
                Lines(v[..^6]);
                Curves(v[^6..]);
                break;
            case 26 or 27: // vvcurveto, hhcurveto: each starts and ends along the same axis
                ParallelCurves(v, isVertical: code == 26);
                break;
            case 30 or 31: // vhcurveto, hvcurveto: each starts along one axis and ends along the other
                AlternateCurves(v, isHorizontal: code == 31);
                break;
        }
    }

    private void Lines(ReadOnlySpan<double> v)
    {
        for (; v.Length >= 2; v = v[2..])
        {
            Line(v[0], v[1]);
        }
    }

    private void Curves(ReadOnlySpan<double> v)
    {
        for (; v.Length >= 6; v = v[6..])
        {
            Curve(v[0], v[1], v[2], v[3], v[4], v[5]);
        }
    }

    private void ParallelCurves(ReadOnlySpan<double> v, bool isVertical)
    {
        var across = 0.0;

        if ((v.Length & 1) != 0)
        {
            across = v[0];
            v = v[1..];
        }

        for (; v.Length >= 4; v = v[4..], across = 0)
        {
            if (isVertical)
            {
                Curve(across, v[0], v[1], v[2], 0, v[3]);
            }
            else
            {
                Curve(v[0], across, v[1], v[2], v[3], 0);
            }
        }
    }

    private void AlternateCurves(ReadOnlySpan<double> v, bool isHorizontal)
    {
        for (; v.Length >= 4; v = v[4..], isHorizontal = !isHorizontal)
        {
            // The last curve may end off its axis.
            var across = v.Length == 5 ? v[4] : 0;

            if (isHorizontal)
            {
                Curve(v[0], 0, v[1], v[2], across, v[3]);
            }
            else
            {
                Curve(0, v[0], v[1], v[2], v[3], across);
            }
        }
    }

    /// <summary>Executes an operator of two bytes: a flex, which draws two curves, or arithmetic on the operands.</summary>
    private Flow Escaped(int code)
    {
        if (code is >= 34 and <= 37)
        {
            return Flex(code);
        }

        // What an operator takes, by its code: an unknown one clears the operands, as dotsection, which fonts of Type 1 left behind.
        var taken = code switch
        {
            3 or 4 or 10 or 11 or 12 or 15 or 20 or 24 or 28 or 30 => 2,
            5 or 9 or 14 or 18 or 21 or 26 or 27 or 29 => 1,
            22 => 4,
            _ => 0,
        };

        if (_count < taken)
        {
            return Fail(CharstringFault.Operands);
        }

        _count -= taken;
        var a = taken > 0 ? _operands[_count] : 0;
        var b = taken > 1 ? _operands[_count + 1] : 0;

        switch (code)
        {
            case 3: // and
                return Give(a != 0 && b != 0 ? 1 : 0);
            case 4: // or
                return Give(a != 0 || b != 0 ? 1 : 0);
            case 5: // not
                return Give(a == 0 ? 1 : 0);
            case 9: // abs
                return Give(Math.Abs(a));
            case 10: // add
                return Give(a + b);
            case 11: // sub
                return Give(a - b);
            case 12: // div
                return Give(a / b);
            case 14: // neg
                return Give(-a);
            case 15: // eq
                return Give(a == b ? 1 : 0);
            case 18: // drop
                return Flow.Continue;
            case 20: // put
                if (!(b >= 0 && b < TransientLength))
                {
                    return Fail(CharstringFault.Operands);
                }

                _transient[(int)b] = a;
                return Flow.Continue;
            case 21: // get
                return a >= 0 && a < TransientLength ? Give(_transient[(int)a]) : Fail(CharstringFault.Operands);
            case 22: // ifelse
                return Give(_operands[_count + 2] <= _operands[_count + 3] ? a : b);
            case 23: // random: any number above 0 and up to 1, always the same; which subroutines it leads to cannot be known
                _use?.UseAll(_dictIndex);
                return Give(0.5);
            case 24: // mul
                return Give(a * b);
            case 26: // sqrt
                return Give(Math.Sqrt(a));
            case 27: // dup
                _ = Give(a);
                return Give(a);
            case 28: // exch
                _ = Give(b);
                return Give(a);
            case 29: // index: the operand that many below, the top one for a negative number
                var below = a < 0 ? 0 : a;
                return below < _count ? Give(_operands[_count - 1 - (int)below]) : Fail(CharstringFault.Operands);
            case 30:
                return Roll(a, b);
            default:
                _count = 0;
                return Flow.Continue;
        }
    }

    private Flow Give(double value) => Push(value) ? Flow.Continue : Flow.End;

    /// <summary>Turns the <paramref name="length"/> operands on top by <paramref name="places"/>, up for a positive number.</summary>
    private Flow Roll(double length, double places)
    {
        if (!(length >= 0 && length <= _count))
        {
            return Fail(CharstringFault.Operands);
        }

        var turned = _operands.AsSpan(_count - (int)length, (int)length);

        if (!turned.IsEmpty)
        {
            var by = (int)(places % turned.Length);
            by = by < 0 ? by + turned.Length : by;
            turned.Reverse();
            turned[..by].Reverse();
            turned[by..].Reverse();
        }

        return Flow.Continue;
    }

    private Flow Flex(int code)
    {
        TakeWidth(isThere: false);
        var needed = code switch { 34 => 7, 35 => 13, 36 => 9, _ => 11 };

        if (_count < needed)
        {
            return Fail(CharstringFault.Operands);
        }

        ReadOnlySpan<double> v = _operands;

        switch (code)
        {
            case 34: // hflex
                Curve(v[0], 0, v[1], v[2], v[3], 0);
                Curve(v[4], 0, v[5], -v[2], v[6], 0);
                break;
            case 35: // flex
                Curves(v[..12]);
                break;
            case 36: // hflex1
                Curve(v[0], v[1], v[2], v[3], v[4], 0);
                Curve(v[5], 0, v[6], v[7], v[8], -(v[1] + v[3] + v[7]));
                break;
            default: // flex1: the last point is level with the first along the axis the curves go the least along
                var (x, y) = (v[0] + v[2] + v[4] + v[6] + v[8], v[1] + v[3] + v[5] + v[7] + v[9]);
                var isHorizontal = Math.Abs(x) > Math.Abs(y);
                Curve(v[0], v[1], v[2], v[3], v[4], v[5]);
                Curve(v[6], v[7], v[8], v[9], isHorizontal ? v[10] : -x, isHorizontal ? -y : v[10]);
                break;
        }

        _count = 0;
        return Flow.Continue;
    }
}
