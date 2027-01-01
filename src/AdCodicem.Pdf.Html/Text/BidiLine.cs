using System.Buffers;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Puts the parts of a line in the order they are drawn in, from left to right (UAX #9, L1 and L2): one is used for the lines of a text, one after the other.</summary>
/// <remarks>
/// <para>
/// L3 and L4 are of what draws a run: HarfBuzz, given a run from right to left, keeps the marks of a letter with it and mirrors what it can; <see cref="BidiPairs.MirrorOf"/> is for what is drawn without it.
/// </para>
/// <para>The order is found in one reading of the runs, whatever their levels. The arrays are rented, and grow with the line that has the most runs.</para>
/// </remarks>
internal sealed class BidiLine : IDisposable
{
    private const int None = -1;

    /// <summary>A level more than there are, 126 the deepest of all: the stretches waiting are each at a level above that of the one before.</summary>
    private const int MaxStretches = 128;

    private BidiRun[] _runs = ArrayPool<BidiRun>.Shared.Rent(16);
    private BidiRun[] _ordered = ArrayPool<BidiRun>.Shared.Rent(16);

    /// <summary>The run drawn after each.</summary>
    private int[] _next = ArrayPool<int>.Shared.Rent(16);
    private int _count;

    /// <summary>Gives the runs of a line, in the order they are drawn in.</summary>
    /// <param name="text">The line.</param>
    /// <param name="levels">The levels of its characters, as <see cref="BidiLevels.Resolve"/> gives them; they are left as they are, for another line to be tried.</param>
    /// <param name="paragraphLevel">The level of its paragraph.</param>
    /// <returns>The runs, until the next line is asked.</returns>
    public ReadOnlySpan<BidiRun> Order(ReadOnlySpan<char> text, ReadOnlySpan<byte> levels, byte paragraphLevel)
    {
        ObjectDisposedException.ThrowIf(_next.Length == 0, this);
        ReadRuns(text, levels, paragraphLevel);

        if (_count < 2)
        {
            return _runs.AsSpan(0, _count);
        }

        var place = 0;

        for (var run = LinkRuns(); run != None; run = _next[run])
        {
            _ordered[place++] = _runs[run];
        }

        return _ordered.AsSpan(0, _count);
    }

    /// <summary>Gives back the arrays.</summary>
    public void Dispose()
    {
        ArrayPool<BidiRun>.Shared.Return(_runs);
        ArrayPool<BidiRun>.Shared.Return(_ordered);
        ArrayPool<int>.Shared.Return(_next);
        (_runs, _ordered, _next, _count) = ([], [], [], 0);
    }

    /// <summary>Gives whether a character is one that the end of a line leaves at the level of the paragraph: a white space, or one that shows nothing (L1, and 5.2).</summary>
    /// <param name="kind">Its class.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsSpace(BidiClass kind) => kind is BidiClass.WS or BidiClass.BN or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI
        or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO or BidiClass.PDF;

    /// <summary>Reads the runs of the line in the order of its text, its trailing white space at the level of the paragraph (L1).</summary>
    private void ReadRuns(ReadOnlySpan<char> text, ReadOnlySpan<byte> levels, byte paragraphLevel)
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

        _count = 0;

        for (var start = 0; start < end;)
        {
            var length = levels[start..end].IndexOfAnyExcept(levels[start]);
            length = length < 0 ? end - start : length;
            Add(new BidiRun(start, length, levels[start]));
            start += length;
        }

        if (end == text.Length)
        {
            return;
        }

        if (_count > 0 && _runs[_count - 1] is var last && last.Level == paragraphLevel)
        {
            _runs[_count - 1] = last with { Length = text.Length - last.Start };
        }
        else
        {
            Add(new BidiRun(end, text.Length - end, paragraphLevel));
        }
    }

    private void Add(BidiRun run)
    {
        if (_count == Math.Min(_runs.Length, Math.Min(_ordered.Length, _next.Length)))
        {
            Grow(ref _runs);
            Grow(ref _ordered);
            Grow(ref _next);
        }

        _runs[_count++] = run;
    }

    private void Grow<T>(ref T[] array)
    {
        var larger = ArrayPool<T>.Shared.Rent(2 * _count);
        array.AsSpan(0, _count).CopyTo(larger);
        ArrayPool<T>.Shared.Return(array);
        array = larger;
    }

    /// <summary>
    /// L2: links each run to the one drawn after it, and gives the first. Stretches of runs wait, each at a level above that of the one before it, and each is joined to that one once a run comes that
    /// is no deeper than either: so a run is joined once, where reversing would read it again at each level.
    /// </summary>
    private int LinkRuns()
    {
        Span<Stretch> waiting = stackalloc Stretch[MaxStretches];
        var count = 0;

        for (var run = 0; run < _count; run++)
        {
            var level = _runs[run].Level;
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

    /// <summary>Runs drawn one after the other, the leftmost first.</summary>
    private readonly record struct Stretch(int First, int Last, byte Level);
}
