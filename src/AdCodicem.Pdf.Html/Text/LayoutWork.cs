using System.Runtime.InteropServices;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Counts what a font's table of layout has HarfBuzz do for one glyph at most, before it is given it.</summary>
/// <remarks>
/// HarfBuzz checks where a table leads, and not how long it takes: rules that share their bytes make hours of work of a few kilobytes, in a call nothing stops. What is counted is the
/// glyphs its rules compare: for each way to use a lookup, the rules tried for the glyph that has the most, and the lookups called by one of them: the first that holds is the last tried. A lookup that is called starts from any glyph,
/// even from one it ignores, and walks over those to the next it does not: that is as long as the text, and counted apart. Called from none, its walks add up to the text about once,
/// but for those over characters that show nothing, which depend on how many the text has (<see cref="LookupWork.Across"/>).
/// </remarks>
internal ref struct LayoutWork
{
    /// <summary>
    /// The most glyphs a table may have compared for one. The heaviest font found, Noto Nastaliq Urdu in bold, whose every letter has its form by what is around it, asks for some 23,000, and most for less than 1,000.
    /// </summary>
    internal const int Most = 1 << 17;

    /// <summary>How many lookups a table may have, and how many times its features may use one: HarfBuzz goes through the text for each. The most found is 1,164.</summary>
    internal const int MostLookups = 1 << 13;

    /// <summary>How many glyphs a table may put in the place of one: the longest decomposition of Unicode is of eighteen, and the most found in a font is five.</summary>
    internal const int MostForOne = 64;

    /// <summary>How many times as long a walk is where each glyph of it is looked for in a set of marks: three for a small set, and some twenty for one of hundreds of ranges.</summary>
    private const int WalkedOverSet = 8;

    private readonly ReadOnlySpan<byte> _table;
    private readonly bool _isPlacing;
    private readonly int _lookups;
    private readonly Dictionary<int, Part> _lookupWork = new(SeededComparer.Instance);
    private readonly Dictionary<(long At, int Type), Part> _sharedWork = new(SeededComparer.Instance);

    /// <summary>How much may still be read: a table whose parts are shared, or laid over each other, more than any font's is refused.</summary>
    private long _left;

    /// <summary>The most glyphs put in the place of one.</summary>
    private int _longest;

    /// <summary>The most this table may have compared for a glyph.</summary>
    private readonly long _most;

    private LayoutWork(ReadOnlySpan<byte> table, bool isPlacing, ShapingLimit limit)
    {
        _most = limit.Of(Most);
        _table = table;
        _isPlacing = isPlacing;
        _lookups = table.UInt16At(8);

        // HarfBuzz reads tables later than OpenType's last, 1.1, whose offsets are longer and elsewhere: what they ask for cannot be told.
        _left = table.UInt32At(0) > 0x0001_0001 ? -1 : limit.Of(4096 + (4L * table.Length));
    }

    /// <summary>Counts it for a <c>GSUB</c> or a <c>GPOS</c>.</summary>
    /// <param name="table">The table.</param>
    /// <param name="isPlacing">Whether it is a <c>GPOS</c>.</param>
    /// <param name="limit">What a document may ask for; not none.</param>
    /// <param name="works">What each lookup asks for.</param>
    /// <returns>What they all do; <see cref="long.MaxValue"/> glyphs compared, or more than the limit, where it cannot be told, for lookups that call each other without end, a table that takes too long to read or one of a version or a format OpenType does not have, and past the other limits.</returns>
    public static LookupWork Of(ReadOnlySpan<byte> table, bool isPlacing, ShapingLimit limit, out LookupWork[] works)
    {
        var work = new LayoutWork(table, isPlacing, limit);
        var uses = work.CountUses();
        var total = default(LookupWork);
        works = new LookupWork[uses.Length];
        var isRefused = uses.Length > limit.Of(MostLookups) || uses.Sum(static use => (long)use) > limit.Of(MostLookups);

        for (var lookup = 0; lookup < uses.Length && !isRefused && total.Compared <= work._most; lookup++)
        {
            // What is added is among what this lookup walks over, and no other table's.
            var (compared, walked, added, subtables) = work.OfLookup(lookup, depth: 0).Whole;
            var times = Math.Max(uses[lookup], 1);
            works[lookup] = new LookupWork(Math.Max(compared, 1), walked * (1 + added), Subtables: subtables);
            isRefused = work._longest > limit.Of(MostForOne);
            total += new LookupWork(Math.Max(compared, 1) * times, walked * (1 + added) * times, Subtables: subtables * times);
        }

        return isRefused || work._left < 0 ? new LookupWork(long.MaxValue) : total;
    }

    /// <summary>Gives whether the sets of marks of a <c>GDEF</c>, each of which HarfBuzz goes through when it is given the face, take no longer to read than the table is long: they may all be the same.</summary>
    /// <param name="table">The table.</param>
    /// <param name="limit">What a font may ask for; not none.</param>
    /// <returns>Whether they do.</returns>
    public static bool AreMarkSetsSound(ReadOnlySpan<byte> table, ShapingLimit limit)
    {
        // The last version of OpenType is 1.3.
        if (table.UInt32At(0) > 0x0001_0003)
        {
            return false;
        }

        // From version 1.2 on.
        var sets = table.UInt16At(2) < 2 ? 0 : table.UInt16At(12);
        var left = limit.Of(4096 + table.Length);

        for (var i = 0; sets != 0 && i < table.UInt16At(sets + 2); i++)
        {
            left -= table.UInt16At(sets + table.UInt32At(sets + 4 + (4 * i)) + 2);
        }

        return left >= 0;
    }

    /// <summary>Counts how many features have each lookup: HarfBuzz takes those of a script a few at a time, and may use it again for each.</summary>
    private int[] CountUses()
    {
        // Where it has no list of lookups, its offset is zero.
        var uses = new int[_lookups == 0 ? 0 : _table.UInt16At(_lookups)];
        var last = new uint[uses.Length];
        var features = _table.UInt16At(6);

        for (var i = 0; i < _table.UInt16At(features) && Take(1); i++)
        {
            var record = features + 2 + (6 * i);
            CountUses(features + _table.UInt16At(record + 4), _table.UInt32At(record), uses, last);
        }

        // A font that varies may give its features other lookups, from version 1.1 on.
        var variations = _table.UInt16At(2) == 0 ? 0 : _table.UInt32At(10);

        for (var i = 0L; variations != 0 && i < _table.UInt32At(variations + 4) && Take(1); i++)
        {
            var others = variations + _table.UInt32At(variations + 12 + (8 * i));

            for (var j = 0; j < _table.UInt16At(others + 4) && Take(1); j++)
            {
                var other = others + 6 + (6 * j);
                CountUses(others + _table.UInt32At(other + 2), _table.UInt32At(features + 2 + (6L * _table.UInt16At(other))), uses, last);
            }
        }

        return uses;
    }

    private void CountUses(long feature, uint tag, int[] uses, uint[] last)
    {
        var count = _table.UInt16At(feature + 2);

        for (var i = 0; i < count && Take(1); i++)
        {
            var lookup = _table.UInt16At(feature + 4 + (2 * i));

            if (lookup < uses.Length && last[lookup] != tag)
            {
                last[lookup] = tag;
                uses[lookup]++;
            }
        }
    }

    private bool Take(long count) => (_left -= count) >= 0;

    private Part OfLookup(int index, int depth)
    {
        // HarfBuzz follows calls 64 deep; no font goes near.
        if (depth > 64)
        {
            return new Part(_most + 1);
        }

        if (index >= _table.UInt16At(_lookups))
        {
            return default;
        }

        ref var known = ref CollectionsMarshal.GetValueRefOrAddDefault(_lookupWork, index, out var exists);

        if (exists)
        {
            return known;
        }

        // Found again while it is counted, it calls itself.
        known = new Part(_most + 1);
        var lookup = _lookups + _table.UInt16At(_lookups + 2 + (2 * index));
        var (type, count, work) = (_table.UInt16At(lookup), _table.UInt16At(lookup + 4), default(Part));

        for (var i = 0; i < count && work.Whole.Compared <= _most && Take(1); i++)
        {
            work += OfSubtable(type, lookup + _table.UInt16At(lookup + 6 + (2 * i)), depth) with { Subtables = 1 };
        }

        return _lookupWork[index] = work;
    }

    private Part OfSubtable(int type, long at, int depth)
    {
        if (type == (_isPlacing ? 9 : 7))
        {
            (type, at) = (_table.UInt16At(at + 2), at + _table.UInt32At(at + 4));
        }

        if (_sharedWork.TryGetValue((at, type), out var known))
        {
            return known;
        }

        var format = _table.UInt16At(at);

        // So does a subtable whose format OpenType does not have.
        if (format > FormatsOf(type))
        {
            _left = -1;
        }

        var work = (_isPlacing ? type - 2 : type) switch
        {
            4 when !_isPlacing => OfSets(type, at, 4, depth),
            5 when format != 3 => OfSets(type, at, format == 2 ? 6 : 4, depth),
            5 => OfRule(type, at, isOfCoverages: true, depth),
            6 when format != 3 => OfSets(type, at, format == 2 ? 10 : 4, depth),
            6 => OfRule(type, at, isOfCoverages: true, depth),
            8 when !_isPlacing => new Part(1L + _table.UInt16At(at + 4) + _table.UInt16At(at + 6 + (2L * _table.UInt16At(at + 4)))),
            2 when !_isPlacing => new Part(1, new LookupWork(0, Added: AddedBy(at))),
            _ => new Part(1),
        };
        _sharedWork[(at, type)] = work;

        return work;
    }

    /// <summary>Gives how many formats the subtables of a type of lookup have.</summary>
    private int FormatsOf(int type) => (_isPlacing, type) switch
    {
        (false, 5 or 6) or (true, 7 or 8) => 3,
        (false, 1) or (true, 1 or 2) => 2,
        _ => 1,
    };

    /// <summary>Gives how many glyphs the longest of the sequences of a substitution adds to the one it takes the place of.</summary>
    private long AddedBy(long at)
    {
        var most = 1;

        for (var i = 0; i < _table.UInt16At(at + 4) && Take(1); i++)
        {
            most = Math.Max(most, _table.UInt16At(at + _table.UInt16At(at + 6 + (2 * i))));
        }

        _longest = Math.Max(_longest, most);

        return most - 1;
    }

    /// <summary>Gives the work of the heaviest of some sets of rules: a glyph has one.</summary>
    private Part OfSets(int type, long at, int counted, int depth)
    {
        var most = new Part(1);

        for (var i = 0; i < _table.UInt16At(at + counted) && most.Whole.Compared <= _most && Take(1); i++)
        {
            if (_table.UInt16At(at + counted + 2 + (2 * i)) is > 0 and var offset)
            {
                var (tried, called, _) = OfSet(type, at + offset, depth);
                most = new Part(Math.Max(most.Tried, tried), LookupWork.Max(most.Called, called));
            }
        }

        return most;
    }

    private Part OfSet(int type, long set, int depth)
    {
        if (_sharedWork.TryGetValue((set, -type), out var known))
        {
            return known;
        }

        var work = new Part(1);

        for (var i = 0; i < _table.UInt16At(set) && work.Whole.Compared <= _most && Take(1); i++)
        {
            var rule = set + _table.UInt16At(set + 2 + (2 * i));
            work += type == 4 && !_isPlacing ? new Part(Math.Max(_table.UInt16At(rule + 2), 1)) : OfRule(type, rule, isOfCoverages: false, depth);
        }

        return _sharedWork[(set, -type)] = work;
    }

    /// <summary>Gives how long a lookup walks for each glyph it compares: not at all where it ignores none, by its flag, or by placing a mark, between which and what it is on all are ignored.</summary>
    private int WalksOf(int index)
    {
        var flag = _table.UInt16At(_lookups + _table.UInt16At(_lookups + 2 + (2 * index)) + 2);

        return (flag & 0x10) != 0 ? WalkedOverSet : (flag & 0xFF0E) != 0 || _isPlacing ? 1 : 0;
    }

    /// <summary>Gives the work of a rule: the glyphs it compares, and the lookups it calls.</summary>
    private Part OfRule(int type, long at, bool isOfCoverages, int depth)
    {
        var isChained = type == (_isPlacing ? 8 : 6);
        var (compared, calls) = (1L, 0);

        if (isOfCoverages)
        {
            at += 2;
        }

        if (isChained)
        {
            // What is before, the glyphs themselves, and what is after; the first of a rule's own is its set's.
            for (var part = 0; part < 3; part++)
            {
                var count = _table.UInt16At(at);
                compared += count;
                at += 2 + (2L * (part == 1 && !isOfCoverages ? Math.Max(count - 1, 0) : count));
            }

            calls = _table.UInt16At(at);
            at += 2;
        }
        else
        {
            var count = _table.UInt16At(at);
            calls = _table.UInt16At(at + 2);
            compared += count;
            at += 4 + (2L * (isOfCoverages ? count : Math.Max(count - 1, 0)));
        }

        var work = new Part(compared);

        for (var i = 0; i < calls && work.Whole.Compared <= _most && Take(1); i++)
        {
            var lookup = _table.UInt16At(at + 2 + (4L * i));
            var called = OfLookup(lookup, depth + 1);
            work = work with { Called = work.Called + called.Whole + new LookupWork(0, WalksOf(lookup) * called.Tried) };
        }

        return work;
    }

    /// <summary>What is done for a part of a lookup.</summary>
    /// <param name="Tried">How many glyphs are compared to find the rule that holds.</param>
    /// <param name="Called">What that rule then does.</param>
    /// <param name="Subtables">In how many subtables it is looked for.</param>
    private readonly record struct Part(long Tried, LookupWork Called = default, long Subtables = 0)
    {
        public LookupWork Whole => Called + new LookupWork(Tried, Subtables: Subtables);

        /// <summary>Adds what is tried where nothing before holds.</summary>
        public static Part operator +(Part left, Part right) => new(left.Tried + right.Tried, LookupWork.Max(left.Called, right.Called), left.Subtables + right.Subtables);
    }
}
