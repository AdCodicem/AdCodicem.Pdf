using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>
/// Reads the characters of a text with the marks on each, their classes resolved as LB1, LB9 and LB10 say and as the style asks (UAX #14; CSS Text 3,
/// section 5), and writes where a cluster ends as it goes. Each UTF-16 unit is read once.
/// </summary>
internal ref struct LineBreakReader
{
    private const int SoftHyphen = 0xAD;

    private readonly ReadOnlySpan<char> _text;
    private readonly ReadOnlySpan<LineBreakRun> _runs;
    private readonly Span<LineBreakKind> _breaks;
    private GraphemeBoundaries _boundaries;
    private int _run;

    /// <summary>Where the code point read ahead is, and how long it is: nothing at the end of the text.</summary>
    private int _at;
    private int _length;
    private int _codePoint;

    /// <summary>Its class as Unicode gives it, then as its style has it.</summary>
    private LineBreakClass _given;
    private LineBreakClass _class;
    private LineBreakTraits _traits;
    private LineBreakStyle _style;

    /// <summary>Starts to read a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="runs">The styles of its parts; the last holds to its end.</param>
    /// <param name="breaks">Where to write what a line may do after each UTF-16 unit, as far as the clusters say.</param>
    public LineBreakReader(ReadOnlySpan<char> text, ReadOnlySpan<LineBreakRun> runs, Span<LineBreakKind> breaks)
    {
        _text = text;
        _runs = runs;
        _breaks = breaks;
        Load();
    }

    /// <summary>Reads the next character, with its marks.</summary>
    /// <returns>It, or the edge of the text.</returns>
    public LineBreakUnit Read()
    {
        if (_length == 0)
        {
            return LineBreakUnit.Edge;
        }

        var (codePoint, last, style, given, kind, traits) = (_codePoint, _codePoint, _style, _given, _class, _traits);

        if (kind is LineBreakClass.CM or LineBreakClass.ZWJ)
        {
            (given, traits) = (LineBreakClass.AL, LineBreakTraits.Letter); // LB10
            kind = Resolve(given, 'A', style);
        }

        Advance();

        // LB9.
        if (kind is not (LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL or LineBreakClass.SP or LineBreakClass.ZW))
        {
            while (_length > 0 && _class is LineBreakClass.CM or LineBreakClass.ZWJ)
            {
                last = _codePoint;
                Advance();
            }
        }

        return new LineBreakUnit(kind, traits, codePoint, _at, last, given, style);
    }

    /// <summary>Gives the class Unicode gives a character, and what else the rules ask of it.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns>Them.</returns>
    internal static (LineBreakClass Class, LineBreakTraits Traits) PropertyOf(int codePoint)
    {
        var property = LineBreakData.Properties[LineBreakData.Values[(LineBreakData.Blocks[codePoint >> 8] << 8) | (codePoint & 0xFF)]];

        return ((LineBreakClass)(property & LineBreakData.ClassMask), (LineBreakTraits)(property & ~LineBreakData.ClassMask));
    }

    /// <summary>Gives the class the rules take a character by, as its style asks.</summary>
    private static LineBreakClass Resolve(LineBreakClass given, int codePoint, LineBreakStyle style)
    {
        var breaksAll = style.Word == WordBreak.BreakAll;
        var isLoose = style.Strictness == LineStrictness.Loose;
        var isLooseEastAsian = isLoose && style.IsChineseOrJapanese;

        return given switch
        {
            LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU or LineBreakClass.SA when breaksAll => LineBreakClass.ID,
            LineBreakClass.SA => LineBreakClass.AL,

            LineBreakClass.BA when codePoint == SoftHyphen && style.IgnoresSoftHyphens => LineBreakClass.CM,

            LineBreakClass.CJ => isLoose ? LineBreakClass.ID : LineBreakClass.NS,
            LineBreakClass.NS when codePoint is 0x3005 or 0x303B or 0x309D or 0x309E or 0x30FD or 0x30FE && isLoose => LineBreakClass.ID,
            LineBreakClass.NS when codePoint is 0x301C or 0x30A0 && style.IsChineseOrJapanese && style.Strictness != LineStrictness.Strict => LineBreakClass.ID,
            LineBreakClass.NS when codePoint is 0x30FB or 0xFF1A or 0xFF1B or 0xFF65 or 0x203C or 0x2047 or 0x2048 or 0x2049 && isLooseEastAsian => LineBreakClass.ID,
            LineBreakClass.EX when codePoint is 0xFF01 or 0xFF1F && isLooseEastAsian => LineBreakClass.ID,
            _ => given,
        };
    }

    private void Advance()
    {
        _at += _length;
        Load();
    }

    /// <summary>Reads the code point at <see cref="_at"/>, and writes whether the cluster before it ends there.</summary>
    private void Load()
    {
        if (_at == _text.Length)
        {
            _length = 0;
            return;
        }

        _codePoint = UnicodeText.CodePointAt(_text, _at, out _length);

        if (_boundaries.StartsWith(_codePoint) && _at > 0)
        {
            _breaks[_at - 1] = LineBreakKind.Emergency;
        }

        while (_run < _runs.Length - 1 && _runs[_run].End <= _at)
        {
            _run++;
        }

        _style = _runs.IsEmpty ? default : _runs[_run].Style;

        (_given, _traits) = PropertyOf(_codePoint);
        _class = Resolve(_given, _codePoint, _style);
    }
}
