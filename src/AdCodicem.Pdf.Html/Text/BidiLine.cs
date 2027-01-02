using System.Buffers;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Puts what is on a line in the order it is drawn in, from left to right (UAX #9, L1 and L2): one is used for the lines of a text, one after the other.</summary>
/// <remarks>
/// <para>L3 and L4 are of what draws a run: HarfBuzz, given a run from right to left, keeps the marks of a letter with it and mirrors what the font has the image of.</para>
/// <para>The order is found in one reading, whatever the levels. The arrays are rented, and grow with the line that has the most on it.</para>
/// </remarks>
internal sealed class BidiLine : IDisposable
{
    private const int None = -1;

    /// <summary>A level more than there are, 126 the deepest of all: the stretches waiting are each at a level above that of the one before.</summary>
    private const int MaxStretches = 128;

    private int[] _ordered = ArrayPool<int>.Shared.Rent(16);

    /// <summary>What is drawn after each.</summary>
    private int[] _next = ArrayPool<int>.Shared.Rent(16);

    /// <summary>Gives the order that what is on a line is drawn in.</summary>
    /// <param name="levels">The level of each thing, in the order they are read: a part of the text, all of it at one level, or a box.</param>
    /// <returns>Their places among those, the leftmost first, until the next line is asked.</returns>
    public ReadOnlySpan<int> Order(ReadOnlySpan<byte> levels)
    {
        ObjectDisposedException.ThrowIf(_next.Length == 0, this);

        if (levels.IsEmpty)
        {
            return [];
        }

        // Both are as long: they come from the same pool, asked for the same.
        if (levels.Length > _next.Length)
        {
            Grow(ref _ordered, levels.Length);
            Grow(ref _next, levels.Length);
        }

        var place = 0;

        for (var run = LinkRuns(levels); run != None; run = _next[run])
        {
            _ordered[place++] = run;
        }

        return _ordered.AsSpan(0, place);
    }

    /// <summary>Gives back the arrays.</summary>
    public void Dispose()
    {
        ArrayPool<int>.Shared.Return(_ordered);
        ArrayPool<int>.Shared.Return(_next);
        (_ordered, _next) = ([], []);
    }

    /// <summary>Gives where the white space at the end of a line starts, which is at the level of the paragraph (L1).</summary>
    /// <param name="text">The line.</param>
    /// <returns>The place; the end of the line where it has none.</returns>
    public static int EndOfText(ReadOnlySpan<char> text)
    {
        var end = text.Length;

        while (end > 0)
        {
            var at = end > 1 && char.IsSurrogatePair(text[end - 2], text[end - 1]) ? end - 2 : end - 1;

            // What ends a paragraph, and a tab, are at its level already, and so is the white space before them.
            if (!IsSpace(UnicodeBidi.ClassOf(UnicodeText.CodePointAt(text, at, out _))))
            {
                break;
            }

            end = at;
        }

        return end;
    }

    /// <summary>Gives whether a character is one that the end of a line leaves at the level of the paragraph: a white space, or one that shows nothing (L1, and 5.2).</summary>
    /// <param name="kind">Its class.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsSpace(BidiClass kind) => kind is BidiClass.WS or BidiClass.BN or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI
        or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO or BidiClass.PDF;

    private static void Grow(ref int[] array, int length)
    {
        ArrayPool<int>.Shared.Return(array);
        array = ArrayPool<int>.Shared.Rent(Math.Max(length, 2 * array.Length));
    }

    /// <summary>
    /// L2: links each thing to the one drawn after it, and gives the first. Stretches of runs wait, each at a level above that of the one before it, and each is joined to that one once one comes that
    /// is no deeper than either: so each is joined once, where reversing would read it again at each level.
    /// </summary>
    private int LinkRuns(ReadOnlySpan<byte> levels)
    {
        Span<Stretch> waiting = stackalloc Stretch[MaxStretches];
        var count = 0;

        for (var run = 0; run < levels.Length; run++)
        {
            var level = levels[run];
            _next[run] = None;

            while (count > 1 && waiting[count - 2].Level >= level)
            {
                count--;
                waiting[count - 1] = Join(waiting[count - 1], waiting[count], waiting[count - 1].Level);
            }

            var stretch = new Stretch(run, run, level);

            if (count > 0 && waiting[count - 1].Level >= level)
            {
                waiting[count - 1] = Join(waiting[count - 1], stretch, level);
            }
            else
            {
                waiting[count++] = stretch;
            }
        }

        while (count > 1)
        {
            count--;
            waiting[count - 1] = Join(waiting[count - 1], waiting[count], waiting[count - 1].Level);
        }

        return waiting[0].First;
    }

    /// <summary>Joins two stretches as the level they are at is read: the second is drawn on the right of the first, or on its left where that level is odd.</summary>
    private Stretch Join(Stretch first, Stretch second, byte level)
    {
        var (left, right) = (level & 1) == 0 ? (first, second) : (second, first);
        _next[left.Last] = right.First;

        return new Stretch(left.First, right.Last, level);
    }

    /// <summary>Things drawn one after the other, the leftmost first.</summary>
    private readonly record struct Stretch(int First, int Last, byte Level);
}
