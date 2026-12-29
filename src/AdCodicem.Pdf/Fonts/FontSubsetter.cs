using System.Buffers.Binary;
using System.Security.Cryptography;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// Numbers the glyphs a document draws of one face as it draws them, and writes at the end the program that holds them alone
/// (<c>docs/milestones/M08.md</c>, subsetting).
/// </summary>
/// <remarks>
/// <para>
/// A glyph's number is the CID content is written with, before the program is. Each pair of a glyph and the text it stands for has its
/// own, given at its first use: a glyph that stands for two texts has two numbers, whose outlines are the same, so that a CID maps back
/// to one text. What a second text takes leaves room for every glyph of the face, so that one subset holds whatever is drawn. Number 0 is
/// <c>.notdef</c> for no text; standing for a text the font has no glyph for, it has numbers as another has.
/// </para>
/// <para>The same pairs in the same order give the same bytes: nothing written depends on the clock, or on the order of a hash table.</para>
/// </remarks>
internal sealed class FontSubsetter
{
    /// <summary>The most glyphs a font holds: <c>maxp</c> counts them on 16 bits.</summary>
    public const int MaxGlyphs = 65_535;

    /// <summary>
    /// The fewest glyphs of a program with instructions. FreeType bounds the loops of a font's instructions by its number of glyphs, 100
    /// for each: with one or two, those of a face hinted by loops, as ttfautohint's are, stop midway, and its glyphs are drawn askew (#1267).
    /// </summary>
    private const int LeastHinted = 10;

    private const string Unsaid = "\uFFFD";

    private readonly PdfFontProgram _program;
    private readonly FontOutlines _outlines;

    /// <summary>What the glyphs are made of; null for those of a CFF font, which are made of nothing.</summary>
    private readonly GlyfComponents? _components;

    /// <summary>The first number of each glyph of the source; 0 for one that has none, <c>.notdef</c> among them.</summary>
    private readonly int[] _numbers;

    private readonly List<int> _sources = [0];

    /// <summary>What a number stands for that stands for no text yet.</summary>
    private const string? Nothing = null;

    /// <summary>What each number stands for; <see cref="Nothing"/> for one that stands for no text yet.</summary>
    private readonly List<string?> _texts = [string.Empty];

    /// <summary>The texts of the pairs whose glyph had a number already, for another text, each once.</summary>
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _otherTexts =
        new Dictionary<string, int>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The numbers of these pairs, by glyph and by text.</summary>
    private readonly Dictionary<(long Glyph, int Text), int> _others = new(SeededComparer.Instance);

    /// <summary>The numbers shown before they stood for a text: the page says what they are.</summary>
    private readonly HashSet<int> _unsaid = new(SeededComparer.Instance);

    /// <summary>Starts a subset of <paramref name="program"/>, which stays open until it is written.</summary>
    /// <param name="program">The font.</param>
    /// <param name="isWhole">Whether it holds every glyph of the font, by its own number, used or not: a license may ask for no less.</param>
    /// <exception cref="PdfFontFormatException">The font has no outline the library reads: there is nothing to embed.</exception>
    public FontSubsetter(PdfFontProgram program, bool isWhole = false)
    {
        if (program.GlyphCount == 0 || program.Outlines is not { } outlines)
        {
            throw new PdfFontFormatException("The font has no glyph whose outline the library reads, and cannot be embedded.");
        }

        _program = program;
        _outlines = outlines;
        _numbers = new int[program.GlyphCount];

        if (outlines is GlyfTable glyphs)
        {
            _components = new GlyfComponents(glyphs);
            _components.Add(0);
        }

        for (var glyph = 1; isWhole && glyph < program.GlyphCount; glyph++)
        {
            _numbers[glyph] = glyph;
            _sources.Add(glyph);
            _texts.Add(Nothing);
            _components?.Add(glyph);
        }
    }

    /// <summary>Gets how many numbers were given, <c>.notdef</c>'s among them.</summary>
    public int Count => _sources.Count;

    /// <summary>Gives the glyph of the source <paramref name="number"/> draws.</summary>
    public int GlyphOf(int number) => _sources[number];

    /// <summary>Gives the text <paramref name="number"/> stands for; empty for number 0, and for one that is not used, U+FFFD for one the page alone says.</summary>
    public string TextOf(int number) => _texts[number] ?? (_unsaid.Contains(number) ? Unsaid : string.Empty);

    /// <summary>Gives the number of <paramref name="glyph"/> where the page says what it stands for: any it has will do, and it stays free for a text.</summary>
    public int Add(int glyph)
    {
        if (_numbers[glyph] == 0)
        {
            _ = TryAdd(glyph, Unsaid, out var number);

            if (glyph == 0)
            {
                return number;
            }

            _texts[number] = Nothing;
        }

        if (_texts[_numbers[glyph]] is null)
        {
            _unsaid.Add(_numbers[glyph]);
        }

        return _numbers[glyph];
    }

    /// <summary>Gives the number of <paramref name="glyph"/> standing for <paramref name="text"/>, a new one at its first use.</summary>
    /// <param name="glyph">A glyph of the source.</param>
    /// <param name="text">What it stands for.</param>
    /// <param name="number">Its number, or, where it returns false, the glyph's for another text.</param>
    /// <returns>False where the glyph stands for another text already, and what is left is for the glyphs that have no number yet.</returns>
    public bool TryAdd(int glyph, ReadOnlySpan<char> text, out int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyph);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyph, _numbers.Length);
        number = _numbers[glyph];

        if ((number > 0 || glyph == 0) && _texts[number] is { } first && text.SequenceEqual(first))
        {
            return true;
        }

        if (number > 0 && _texts[number] is null)
        {
            _texts[number] = text.ToString();
            return true;
        }

        var isKnown = number > 0 || glyph == 0;

        if (isKnown && _otherTexts.TryGetValue(text, out var known) && _others.TryGetValue((glyph, known), out number))
        {
            return true;
        }

        if (isKnown && _others.Count == MaxGlyphs - _numbers.Length)
        {
            number = _numbers[glyph];
            return false;
        }

        number = _sources.Count;
        _sources.Add(glyph);
        _texts.Add(text.ToString());

        if (isKnown)
        {
            if (!_otherTexts.TryGetValue(text, out var other))
            {
                other = _otherTexts.Dictionary.Count;
                _otherTexts[text] = other;
            }

            _others.Add((glyph, other), number);
        }
        else
        {
            _numbers[glyph] = number;
            _components?.Add(glyph);
        }

        return true;
    }

    /// <summary>Writes the program that holds the glyphs numbered so far, and those they are made of.</summary>
    public FontSubset Finish()
    {
        var sources = new List<int>(_sources);
        var numbers = (int[])_numbers.Clone();

        foreach (var glyph in _components?.Found ?? [])
        {
            if (numbers[glyph] == 0 && glyph != 0)
            {
                numbers[glyph] = sources.Count;
                sources.Add(glyph);
            }
        }

        if (_outlines is CffFont cff)
        {
            var font = CffSubsetWriter.Write(_program, cff, sources);
            return new FontSubset(font, true, TagOf(font), sources, 0);
        }

        var isHinted = _program.HasTable(FontTag.Fpgm) || _program.HasTable(FontTag.Prep);
        var blanks = isHinted ? Math.Max(0, LeastHinted - sources.Count) : 0;
        var program = TrueTypeSubsetWriter.Write(_program, sources, numbers, _components!, blanks);
        return new FontSubset(program, false, TagOf(program), sources, blanks);
    }

    private static string TagOf(ReadOnlyMemory<byte> program)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(program.Span, hash);
        var value = BinaryPrimitives.ReadUInt64BigEndian(hash);

        return string.Create(6, value, static (tag, value) =>
        {
            foreach (ref var letter in tag)
            {
                (value, var rest) = Math.DivRem(value, 26);
                letter = (char)('A' + rest);
            }
        });
    }
}
