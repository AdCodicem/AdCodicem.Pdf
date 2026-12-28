using System.Collections;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The subroutines of a CFF font the glyphs run so far call: what a subset keeps.</summary>
/// <remarks>
/// A charstring whose calls cannot be known — one with a fault, or that draws at <c>random</c> — makes every subroutine it might call used.
/// </remarks>
/// <param name="font">The font.</param>
/// <param name="most">
/// How many bytes the glyphs may run in all, each subroutine counted as often as it is called: <c>MaxCharstringOperations</c> bounds a glyph,
/// and a font may have 65,535 that each reach it in a few bytes. A glyph run past it makes every subroutine used, which loses nothing.
/// </param>
internal sealed class CffSubroutineUse(CffFont font, long most = long.MaxValue)
{
    /// <summary>What a glyph may run whatever the others did: enough for one composed of two others to say so.</summary>
    private const int Least = 1024;

    private readonly BitArray _global = new(font.GlobalSubroutines.Count);
    private readonly BitArray[] _local = [.. font.FontDicts.Select(dict => new BitArray(dict.Subroutines.Count))];

    /// <summary>The Font DICTs whose every subroutine is used: marking them all again takes as long as the font has subroutines, for an operator of two bytes.</summary>
    private readonly bool[] _all = new bool[font.FontDicts.Count];

    private long _run;
    private long _runOfGlyph;

    /// <summary>Gets whether a glyph calls a global subroutine.</summary>
    public bool HasGlobal => _global.HasAnySet();

    /// <summary>Gets how many global subroutines the font has.</summary>
    public int GlobalCount => _global.Count;

    /// <summary>Tells whether a glyph calls the global subroutine at <paramref name="index"/>.</summary>
    public bool IsGlobalUsed(int index) => _global[index];

    /// <summary>Tells whether a glyph of the Font DICT at <paramref name="fontDict"/> calls its subroutine at <paramref name="index"/>.</summary>
    public bool IsLocalUsed(int fontDict, int index) => _local[fontDict][index];

    /// <summary>Starts to count what a glyph runs.</summary>
    public void Start() => _runOfGlyph = 0;

    /// <summary>Counts <paramref name="length"/> bytes as run; false where they are more than the glyph may.</summary>
    public bool Run(int length)
    {
        _run += length;
        _runOfGlyph += length;
        return _run <= most || _runOfGlyph <= Least;
    }

    /// <summary>Marks a global subroutine as called.</summary>
    public void UseGlobal(int index) => _global[index] = true;

    /// <summary>Marks a subroutine of a Font DICT as called.</summary>
    public void UseLocal(int fontDict, int index) => _local[fontDict][index] = true;

    /// <summary>Marks every subroutine a glyph of <paramref name="fontDict"/> can call.</summary>
    public void UseAll(int fontDict)
    {
        if (!_all[fontDict])
        {
            _all[fontDict] = true;
            _global.SetAll(true);
            _local[fontDict].SetAll(true);
        }
    }
}
