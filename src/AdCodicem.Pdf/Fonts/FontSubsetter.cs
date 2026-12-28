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
/// to one text. Number 0 is <c>.notdef</c> for no text; standing for a text the font has no glyph for, it has numbers as another has.
/// </para>
/// <para>The same pairs in the same order give the same bytes: nothing written depends on the clock, or on the order of a hash table.</para>
/// </remarks>
internal sealed class FontSubsetter
{
    /// <summary>The most glyphs a font holds: <c>maxp</c> counts them on 16 bits.</summary>
    public const int MaxGlyphs = 65_535;

    private readonly PdfFontProgram _program;
    private readonly GlyfComponents? _components;

    /// <summary>The first number of each glyph of the source; 0 for one that has none, <c>.notdef</c> among them.</summary>
    private readonly int[] _numbers;

    private readonly List<int> _sources = [0];
    private readonly List<string> _texts = [string.Empty];

    /// <summary>The texts of the pairs whose glyph had a number already, for another text, each once.</summary>
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _otherTexts =
        new Dictionary<string, int>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The numbers of these pairs, by glyph and by text.</summary>
    private readonly Dictionary<(long Glyph, int Text), int> _others = new(SeededComparer.Instance);

    private int _componentCount;
    private int _unusedComponents;
    private bool _isFull;

    /// <summary>Starts a subset of <paramref name="program"/>, which stays open until it is written.</summary>
    /// <exception cref="PdfFontFormatException">The font has no outline the library reads: there is nothing to embed.</exception>
    public FontSubsetter(PdfFontProgram program)
    {
        if (program.GlyphCount == 0 || (program.Glyphs is null && program.Cff is null))
        {
            throw new PdfFontFormatException("The font has no glyph whose outline the library reads, and cannot be embedded.");
        }

        _program = program;
        _numbers = new int[program.GlyphCount];

        if (program.Glyphs is { } glyphs)
        {
            _components = new GlyfComponents(glyphs);
            Meet(0);
            _componentCount = _components.Found.Count;
        }
    }

    /// <summary>Gets how many numbers were given, <c>.notdef</c>'s among them.</summary>
    public int Count => _sources.Count;

    /// <summary>Gives the glyph of the source <paramref name="number"/> draws.</summary>
    public int GlyphOf(int number) => _sources[number];

    /// <summary>Gives the text <paramref name="number"/> stands for; empty for number 0.</summary>
    public string TextOf(int number) => _texts[number];

    /// <summary>Gives the number of <paramref name="glyph"/> standing for <paramref name="text"/>, a new one at its first use.</summary>
    /// <param name="glyph">A glyph of the source.</param>
    /// <param name="text">What it stands for.</param>
    /// <param name="number">Its number.</param>
    /// <returns>
    /// False where the pair is new and the subset has no room for it, nor for what its glyph is made of: it takes no new pair from then on,
    /// and the caller opens another subset of the face.
    /// </returns>
    public bool TryAdd(int glyph, ReadOnlySpan<char> text, out int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyph);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyph, _numbers.Length);
        number = _numbers[glyph];

        if ((number > 0 || glyph == 0) && text.SequenceEqual(_texts[number]))
        {
            return true;
        }

        var isKnown = number > 0 || glyph == 0;

        if (isKnown && _otherTexts.TryGetValue(text, out var known) && _others.TryGetValue((glyph, known), out number))
        {
            return true;
        }

        if (_isFull || !HasRoom(glyph, isKnown))
        {
            (_isFull, number) = (true, 0);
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
        }

        return true;
    }

    /// <summary>Writes the program that holds the glyphs numbered so far, and those they are made of.</summary>
    public FontSubset Finish()
    {
        var sources = new List<int>(_sources);
        var numbers = (int[])_numbers.Clone();

        for (var i = 0; i < _componentCount; i++)
        {
            var glyph = _components!.Found[i];

            if (numbers[glyph] == 0 && glyph != 0)
            {
                numbers[glyph] = sources.Count;
                sources.Add(glyph);
            }
        }

        var program = _components is null ? CffSubsetWriter.Write(_program, sources) : TrueTypeSubsetWriter.Write(_program, sources, numbers, _components);
        return new FontSubset(program, _components is null, TagOf(program), sources);
    }

    /// <summary>Tells whether the subset can take one more glyph and what it is made of, which it then counts.</summary>
    private bool HasRoom(int glyph, bool isKnown)
    {
        if (!isKnown && _components is not null)
        {
            // Taken as a component before it is as a glyph of its own, it has its room already.
            _unusedComponents -= _components.IsFound(glyph) ? 1 : 0;
            _numbers[glyph] = -1;
            Meet(glyph);
            _numbers[glyph] = 0;
        }

        if (_sources.Count + 1 + _unusedComponents > MaxGlyphs)
        {
            return false;
        }

        _componentCount = _components?.Found.Count ?? 0;
        return true;
    }

    /// <summary>Counts the glyphs <paramref name="glyph"/> is made of that have no number: they get theirs when the program is written.</summary>
    private void Meet(int glyph)
    {
        var found = _components!.Found.Count;
        _components.Add(glyph);

        for (var i = found; i < _components.Found.Count; i++)
        {
            var part = _components.Found[i];
            _unusedComponents += part != 0 && _numbers[part] == 0 ? 1 : 0;
        }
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
