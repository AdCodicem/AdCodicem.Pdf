using System.Collections;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The subroutines of a CFF font the glyphs run so far call: what a subset keeps.</summary>
/// <remarks>
/// A charstring whose calls cannot be known — one with a fault, or that draws at <c>random</c> — makes every subroutine it might call used.
/// </remarks>
/// <param name="font">The font.</param>
internal sealed class CffSubroutineUse(CffFont font)
{
    private readonly BitArray _global = new(font.GlobalSubroutines.Count);
    private readonly BitArray[] _local = [.. font.FontDicts.Select(dict => new BitArray(dict.Subroutines.Count))];

    /// <summary>Tells whether a glyph calls the global subroutine at <paramref name="index"/>.</summary>
    public bool IsGlobalUsed(int index) => _global[index];

    /// <summary>Tells whether a glyph of the Font DICT at <paramref name="fontDict"/> calls its subroutine at <paramref name="index"/>.</summary>
    public bool IsLocalUsed(int fontDict, int index) => _local[fontDict][index];

    /// <summary>Marks a global subroutine as called.</summary>
    public void UseGlobal(int index) => _global[index] = true;

    /// <summary>Marks a subroutine of a Font DICT as called.</summary>
    public void UseLocal(int fontDict, int index) => _local[fontDict][index] = true;

    /// <summary>Marks every subroutine a glyph of <paramref name="fontDict"/> can call.</summary>
    public void UseAll(int fontDict)
    {
        _global.SetAll(true);
        _local[fontDict].SetAll(true);
    }
}
