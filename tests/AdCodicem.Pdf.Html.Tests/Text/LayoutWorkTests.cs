using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>What a table of layout asks for a glyph, counted on tables of a few numbers. The second lookup of each is a plain one, which asks for one.</summary>
public sealed class LayoutWorkTests
{
    /// <summary>The type is that of GSUB; GPOS gives its contexts two more.</summary>
    [Theory]
    [InlineData("one for one", 1, 1, new[] { 1, 6, 1 })]
    [InlineData("several for one", 2, 1, new[] { 1, 8, 1, 14, 1, 1, 5, 2, 5, 5 })]
    [InlineData("a ligature of two and one of three", 4, 6, new[] { 1, 8, 1, 14, 1, 1, 5, 2, 6, 12, 9, 2, 5, 9, 3, 5, 5 })]
    [InlineData("the heavier of two sets, and not both", 4, 3, new[] { 1, 0, 2, 10, 18, 1, 4, 9, 2, 1, 4, 9, 1 })]
    [InlineData("a context that calls nothing", 5, 4, new[] { 1, 8, 1, 14, 1, 1, 5, 1, 4, 2, 0, 5 })]
    [InlineData("a context that calls the plain lookup twice", 5, 6, new[] { 1, 8, 1, 14, 1, 1, 5, 1, 4, 2, 2, 5, 0, 1, 1, 1 })]
    [InlineData("a context that calls a lookup the table lacks", 5, 4, new[] { 1, 8, 1, 14, 1, 1, 5, 1, 4, 2, 1, 5, 0, 9 })]
    [InlineData("a context by classes", 5, 5, new[] { 2, 0, 0, 1, 10, 1, 4, 2, 1, 1, 0, 1 })]
    [InlineData("a context by coverages", 5, 4, new[] { 3, 2, 1, 0, 0, 0, 1 })]
    [InlineData("a chain", 6, 8, new[] { 1, 0, 1, 8, 1, 4, 1, 7, 2, 8, 2, 9, 9, 1, 0, 1 })]
    [InlineData("a chain by classes", 6, 5, new[] { 2, 0, 0, 0, 0, 1, 14, 1, 4, 0, 1, 1, 7, 1, 0, 1 })]
    [InlineData("a chain by coverages", 6, 5, new[] { 3, 1, 0, 2, 0, 0, 1, 0, 0 })]
    public void The_work_of_a_lookup_is_the_glyphs_its_rules_compare(string what, int type, long work, int[] subtable)
    {
        Of(false, [(type, subtable), Plain]).Should().Equal([work, 1], what);

        // The same by the offset of an extension.
        Of(false, [(7, [1, type, 0, 8, .. subtable]), Plain]).Should().Equal([work, 1], what);

        if (type > 4)
        {
            Of(true, [(type + 2, subtable), Plain]).Should().Equal([work, 1], what);
            Of(true, [(9, [1, type + 2, 0, 8, .. subtable]), Plain]).Should().Equal([work, 1], what);
        }
    }

    /// <summary>An offset of zero is no list, and not one at the start, which would be of as many lookups as the version says: fonts of the field have such tables.</summary>
    [Fact]
    public void A_table_without_lookups_asks_for_nothing()
    {
        LayoutWork.Of(LayoutTables.Write(1, 0, 10, 0, 0, 0, 1, 2), isPlacing: false, ShapingLimit.Default, out var works).Should().Be(default(LookupWork));
        works.Should().BeEmpty();
    }

    [Fact]
    public void A_substitution_from_the_end_compares_what_is_around()
        => Of(false, [(8, [1, 0, 2, 0, 0, 3, 0, 0, 0, 1, 5])]).Should().Equal(6);

    /// <summary>A called lookup that ignores some glyphs walks for each it compares; where it is called from, for the whole of the longest substitution too.</summary>
    [Theory]
    [InlineData(5, 0, 0)]
    [InlineData(5, 8, 3)]
    [InlineData(5, 0x100, 3)]
    [InlineData(5, 0x10, 8 * 3)]
    [InlineData(5, 1, 0)]
    public void A_lookup_that_is_called_and_ignores_glyphs_walks(int type, int flag, long walked)
    {
        int[] compares = [3, 2, 0, 0, 0];

        LayoutWork.Of(Table([(5, [3, 1, 1, 0, 0, 1]), (type, compares)], [], flag), isPlacing: false, ShapingLimit.Default, out var works);

        works.Should().Equal(new LookupWork(5, walked, Subtables: 2), new LookupWork(3, Subtables: 1));
    }

    [Fact]
    public void A_walk_is_over_what_was_put_in_the_text_too()
    {
        int[] calling = [3, 1, 2, 0, 0, 1, 0, 2];
        int[] adding = [1, 0, 2, 10, 14, 1, 7, 3, 7, 7, 7];

        var total = LayoutWork.Of(Table([(5, calling), (2, adding), (1, [1, 6, 1])], [], flag: 8), isPlacing: false, ShapingLimit.Default, out var works);

        works[0].Should().Be(new LookupWork(4, 2 * 3, Subtables: 3));
        works[1].Should().Be(new LookupWork(1, Subtables: 1));
        total.Walked.Should().Be(6);
        LayoutWork.Of(Table([(5, calling), (2, adding), (1, [1, 6, 1])], ["liga", "clig"], flag: 8), isPlacing: false, ShapingLimit.Default, out _).Walked.Should().Be(2 * 6);
        works[0].Over(16).Should().Be((16 * (4 + (16 * 3))) + (16 * 16 * 2 * 3 / 8.0));
        works[0].Over(16, ignorable: 5).Should().Be(works[0].Over(16) + (16 * 5 * 4));
    }

    /// <summary>Two rules, each of which calls a lookup that asks for three: one of them holds at most.</summary>
    [Fact]
    public void Of_the_rules_tried_one_alone_calls()
    {
        int[] rules = [1, 8, 1, 14, 1, 1, 5, 2, 6, 14, 1, 1, 0, 1, 1, 1, 0, 1];

        Of(false, [(5, rules), (5, [3, 2, 0, 0, 0])]).Should().Equal(1 + 2 + 2 + 3, 3);
    }

    /// <summary>Version 1.1 gives a feature others lookups where the font varies.</summary>
    [Fact]
    public void The_lookups_a_feature_has_where_the_font_varies_count()
    {
        int[] table =
        [
            1, 1, 0, 14, 32, 0, 52, // The version, then where the scripts, the features, the lookups and the variations are.
            2, 0x6C69, 0x6761, 14, 0x636C, 0x6967, 14, 0, 0, // liga and clig, which have no lookup.
            2, 6, 6, 1, 0, 1, 8, 1, 6, 1,
            1, 0, 0, 1, 0, 0, 0, 16,
            1, 0, 2, 0, 0, 18, 1, 0, 18, 0, 2, 0, 1, // Both have the two.
        ];

        LayoutWork.Of(LayoutTables.Write(table), isPlacing: false, ShapingLimit.Default, out var works).Compared.Should().Be(4);
        works.Should().HaveCount(2);
    }

    [Fact]
    public void A_lookup_counts_once_for_each_feature_that_has_it()
    {
        var table = Table([(1, [1, 6, 1]), Plain], ["liga", "liga", "clig"]);

        LayoutWork.Of(table, isPlacing: false, ShapingLimit.Default, out var works).Compared.Should().Be(3);
        works.Select(static work => work.Compared).Should().Equal(1, 1);
        LayoutWork.Of(table, isPlacing: false, ShapingLimit.Default, out _).Should().Be(new LookupWork(3, Subtables: 3));
    }

    [Fact]
    public void Lookups_that_call_each_other_without_end_ask_for_too_much()
    {
        (int, int[]) calling(int lookup) => (5, [3, 1, 1, 0, 0, lookup]);

        LayoutWork.Of(Table([calling(1), calling(0)], []), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().BeGreaterThan(LayoutWork.Most);
        LayoutWork.Of(Table([calling(1), calling(2), Plain], []), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(9);
    }

    /// <summary>HarfBuzz follows calls no deeper, and each level is a call of the library's own too.</summary>
    [Theory]
    [InlineData(65, false)]
    [InlineData(66, true)]
    public void Lookups_that_call_each_other_too_deep_ask_for_too_much(int lookups, bool isTooMuch)
    {
        (int, int[])[] chain = [.. Enumerable.Range(1, lookups - 1).Select(next => (5, (int[])[3, 1, 1, 0, 0, next])), Plain];

        (LayoutWork.Of(Table(chain, []), isPlacing: false, ShapingLimit.Default, out _).Compared > LayoutWork.Most).Should().Be(isTooMuch);
    }

    /// <summary>Two thousand sets, each two bytes after the last, whose three hundred rules are the same bytes again: none is too much, and all are six hundred thousand rules in 120 KB.</summary>
    [Fact]
    public void A_table_whose_parts_lie_over_each_other_is_not_read_to_the_end()
    {
        var table = Table([(4, [1, 0, 30_000, .. Enumerable.Range(0, 30_000).Select(static set => 6 + 60_000 + (2 * (set % 2000))), .. Enumerable.Repeat(300, 30_000)])], []);

        LayoutWork.Of(table, isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(long.MaxValue);
    }

    [Fact]
    public void A_table_cut_anywhere_is_counted_without_a_fault()
    {
        var table = LayoutTables.Context(5, 2, 3, 0);

        for (var length = 0; length < table.Length; length++)
        {
            LayoutWork.Of(table.AsSpan(0, length), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().BeGreaterThanOrEqualTo(0);
        }
    }

    /// <summary>A mark is placed past all that is between it and what it is on, whatever the flag.</summary>
    [Fact]
    public void A_lookup_that_places_walks_wherever_it_is_called_from()
    {
        LayoutWork.Of(Table([(7, [3, 1, 1, 0, 0, 1]), Plain], []), isPlacing: true, ShapingLimit.Default, out var works);

        works.Should().Equal(new LookupWork(3, 1, Subtables: 2), new LookupWork(1, Subtables: 1));
    }

    /// <summary>HarfBuzz goes through the text for it all the same.</summary>
    [Fact]
    public void A_lookup_of_nothing_counts_for_one()
    {
        LayoutWork.Of(LayoutTables.Write(1, 0, 0, 0, 10, 1, 4, 1, 0, 0), isPlacing: false, ShapingLimit.Default, out var works).Should().Be(new LookupWork(1));
        works.Should().Equal(new LookupWork(1));
    }

    [Theory]
    [InlineData(8192, false)]
    [InlineData(8193, true)]
    public void More_lookups_than_any_font_has_ask_for_too_much(int lookups, bool isTooMuch)
    {
        int[] table = [1, 0, 0, 0, 10, lookups, .. Enumerable.Repeat(2 + (2 * lookups), lookups), 1, 0, 0];

        LayoutWork.Of(LayoutTables.Write(table), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(isTooMuch ? long.MaxValue : lookups);
    }

    /// <summary>The longest counts, and not the last.</summary>
    [Theory]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void A_glyph_more_take_the_place_of_than_in_any_font_asks_for_too_much(int others, bool isTooMuch)
    {
        int[] table = [1, 0, 0, 0, 10, 1, 4, 2, 0, 2, 10, 18, 1, 0, 1, 16, 1, 0, 1, 10, others, 1, 1];

        LayoutWork.Of(LayoutTables.Write(table), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(isTooMuch ? long.MaxValue : 2);
    }

    /// <summary>A number a table says and does not hold is read no further than a table as long could be.</summary>
    [Theory]
    [InlineData("features", new[] { 1, 0, 0, 10, 14, 65535, 0, 0 })]
    [InlineData("the lookups of a feature", new[] { 1, 0, 0, 10, 24, 1, 0, 0, 8, 0, 65535, 0, 0 })]
    [InlineData("variations", new[] { 1, 1, 0, 14, 16, 0, 18, 0, 0, 1, 0, 0, 65535 })]
    [InlineData("the features of a variation", new[] { 1, 1, 0, 14, 16, 0, 18, 0, 0, 1, 0, 0, 1, 0, 0, 0, 16, 1, 0, 65535 })]
    [InlineData("subtables", new[] { 1, 0, 0, 0, 10, 1, 4, 1, 0, 65535 })]
    [InlineData("sequences", new[] { 1, 0, 0, 0, 10, 1, 4, 2, 0, 1, 8, 1, 0, 65535 })]
    [InlineData("sets of rules", new[] { 1, 0, 0, 0, 10, 1, 4, 5, 0, 1, 8, 1, 0, 65535 })]
    [InlineData("rules", new[] { 1, 0, 0, 0, 10, 1, 4, 4, 0, 1, 8, 1, 0, 1, 8, 65535 })]
    [InlineData("calls", new[] { 1, 0, 0, 0, 10, 2, 6, 12, 1, 0, 0, 5, 0, 1, 8, 3, 0, 65535 })]
    public void A_table_that_says_more_than_it_holds_asks_for_too_much(string what, int[] table) =>
        LayoutWork.Of(LayoutTables.Write(table), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(long.MaxValue, what);

    /// <summary>Fifteen lookups, each of which calls the next twice: counted each time, they would be thirty thousand.</summary>
    [Fact]
    public void A_lookup_called_from_many_is_counted_once()
    {
        (int, int[])[] chain = [.. Enumerable.Range(1, 14).Select(static next => (5, (int[])[3, 1, 2, 0, 0, next, 0, next])), Plain];

        LayoutWork.Of(Table(chain, []), isPlacing: false, ShapingLimit.Default, out var works).Compared.Should().Be(works.Sum(static work => work.Compared));

        works[0].Compared.Should().Be((3 << 14) - 2);
    }

    /// <summary>Two hundred calls of a lookup of five hundred subtables.</summary>
    [Fact]
    public void The_subtables_of_a_lookup_called_from_many_are_read_once()
    {
        int[] calling = [5, 0, 1, 8, 3, 1, 200, 0, .. Enumerable.Repeat((int[])[0, 1], 200).SelectMany(static call => call)];
        int[] called = [1, 0, 500, .. Enumerable.Repeat(6 + (2 * 500), 500), 1];

        LayoutWork.Of(LayoutTables.Write([1, 0, 0, 0, 10, 2, 6, 6 + (2 * calling.Length), .. calling, .. called]), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(2 + (200 * 500) + 500);
    }

    /// <summary>Each of seven lookups calls the next 1,024 times, and the first is of two features: 2^63 and some, which is less than nothing once it overflows.</summary>
    [Fact]
    public void Calls_of_calls_do_not_overflow()
    {
        (int, int[])[] chain = [.. Enumerable.Range(1, 6).Select(static next => (5, (int[])[3, 1, 1024, 0, .. Enumerable.Repeat((int[])[0, next], 1024).SelectMany(static call => call)])), (5, [3, 3, 0])];

        LayoutWork.Of(Table(chain, ["liga", "clig"]), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().BeGreaterThan(LayoutWork.Most);
    }

    /// <summary>The fourth of what asks for half of it adds nothing.</summary>
    [Fact]
    public void A_table_that_asks_for_too_much_is_read_no_further()
    {
        int[] half = [3, 65535, 0];

        LayoutWork.Of(Table([(5, half), (5, half), (5, half), Plain], []), isPlacing: false, ShapingLimit.Default, out var works).Compared.Should().Be(3 * 65536);
        works[3].Should().Be(default(LookupWork));
        Compared(5, 4, [14, 14, 14, 14, .. half]).Should().Be(3 * 65536, "of four subtables");
        Compared(4, 1, 8, 1, 0, 1, 8, 4, 10, 10, 10, 10, 9, 65535).Should().Be(1 + (3 * 65535), "of four rules");
        Compared(4, 1, 8, 1, 0, 2, 10, 18, 3, 16, 16, 20, 3, 8, 8, 8, 9, 65535, 9, 2).Should().Be(1 + (2 * 65535) + 2, "of two sets");

        static long Compared(int type, int subtables, params int[] rest) =>
            LayoutWork.Of(LayoutTables.Write([1, 0, 0, 0, 10, 1, 4, type, 0, subtables, .. rest]), isPlacing: false, ShapingLimit.Default, out _).Compared;
    }

    /// <summary>A hundred subtables that are the same, of a hundred sets that are the same, of a hundred rules.</summary>
    [Theory]
    [InlineData(100, 200, 1)]
    [InlineData(1, 100, 1000)]
    public void What_a_table_shares_is_read_once(int subtables, int sets, int rules)
    {
        int[] sequences = [1, 0, sets, .. Enumerable.Repeat(6 + (2 * sets), sets), rules, .. Enumerable.Repeat(2 + (2 * rules), rules), 9, 1];
        int[] table = [1, 0, 0, 0, 10, 1, 4, 4, 0, subtables, .. Enumerable.Repeat(6 + (2 * subtables), subtables), .. sequences];

        LayoutWork.Of(LayoutTables.Write(table), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(subtables * (1 + rules));
    }

    /// <summary>Before version 1.2 a <c>GDEF</c> has no sets of marks, and it may have none since.</summary>
    [Theory]
    [InlineData(2, 14, false)]
    [InlineData(1, 14, true)]
    [InlineData(3, 0, true)]
    [InlineData(4, 0, false)]
    public void Sets_of_marks_count_where_a_table_has_them(int version, int place, bool isSound) =>
        LayoutWork.AreMarkSetsSound(LayoutTables.Write(1, version, 0, 0, 0, 0, place, 1, 1000, 0, 0), ShapingLimit.Default).Should().Be(isSound);

    /// <summary>HarfBuzz reads tables of versions OpenType does not have, whose offsets are elsewhere.</summary>
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(2, 0, false)]
    public void What_a_table_of_another_version_asks_for_cannot_be_told(int major, int minor, bool isKnown) =>
        LayoutWork.Of(LayoutTables.Write(major, minor, 0, 0, 14, 0, 0, 0), isPlacing: false, ShapingLimit.Default, out _).Compared.Should().Be(isKnown ? 0 : long.MaxValue);

    [Theory]
    [InlineData(false, new[] { 2, 1, 1, 1, 3, 3, 1, 1 })]
    [InlineData(true, new[] { 2, 2, 1, 1, 1, 1, 3, 3, 1 })]
    public void What_a_subtable_of_another_format_asks_for_cannot_be_told(bool isPlacing, int[] formats)
    {
        for (var type = 1; type <= formats.Length; type++)
        {
            IsKnown(formats[type - 1]).Should().BeTrue($"the last format of type {type}");
            IsKnown(formats[type - 1] + 1).Should().BeFalse($"no format past it of type {type}");

            bool IsKnown(int format) => LayoutWork.Of(Table([(type, [format, 0, 0, 0, 0])], []), isPlacing, ShapingLimit.Default, out _).Compared != long.MaxValue;
        }
    }

    [Fact]
    public void A_limit_on_tables_grows_with_what_a_character_may_ask_for_and_is_never_less()
    {
        new ShapingLimit(1).Of(64).Should().Be(64);
        new ShapingLimit(4000).Of(64).Should().Be(128);
        new ShapingLimit(int.MaxValue).Of(64).Should().Be(long.MaxValue);
    }

    private static (int Type, int[] Subtable) Plain => (1, [1, 6, 1]);

    private static long[] Of(bool isPlacing, (int Type, int[] Subtable)[] lookups)
    {
        LayoutWork.Of(Table(lookups, []), isPlacing, ShapingLimit.Default, out var works).Compared.Should().Be(works.Sum(static work => work.Compared));

        return [.. works.Select(static work => work.Compared)];
    }

    /// <summary>Writes a table of lookups of one subtable, and features that have the first.</summary>
    private static byte[] Table((int Type, int[] Subtable)[] lookups, string[] features, int flag = 0)
    {
        int[] tags = [.. features.SelectMany((tag, i) => (int[])[(tag[0] << 8) | tag[1], (tag[2] << 8) | tag[3], 2 + (6 * features.Length) + (6 * i)])];
        int[] list = [features.Length, .. tags, .. features.SelectMany(static _ => (int[])[0, 1, 0])];
        List<int> offsets = [];
        List<int> written = [];

        foreach (var (type, subtable) in lookups)
        {
            offsets.Add(2 + (2 * lookups.Length) + (2 * written.Count));
            written.AddRange([type, flag, 1, 8, .. subtable]);
        }

        return LayoutTables.Write([1, 0, 0, 10, 10 + (2 * list.Length), .. list, lookups.Length, .. offsets, .. written]);
    }
}
