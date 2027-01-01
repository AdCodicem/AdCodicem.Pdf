using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

public sealed class ShapeCacheTests
{
    private static readonly ShapedText Shaped = ShapingBench.Shape("abcd", "font-family: 'Noto Sans'")[0].Shaped;

    /// <summary>What an entry of four characters and four glyphs takes.</summary>
    private const int Entry = 256 + 8 + (4 * 24);

    private static readonly ShapeSettings Plain = new(Shaped.Run.Face, FontFeatures.None, 1, "fr", false);

    [Fact]
    public void A_text_is_found_with_no_allocation()
    {
        var cache = new ShapeCache();
        cache.Add(Query("abcd"), Shaped);
        cache.Find(Query("abcd")).Should().BeSameAs(Shaped);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var found = 0;

        for (var i = 0; i < 1000; i++)
        {
            found += cache.Find(Query("abcd")) is null ? 0 : 1;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        (found, allocated).Should().Be((1000, 0));
    }

    [Fact]
    public void A_text_is_found_only_as_it_was_shaped()
    {
        var cache = new ShapeCache();
        cache.Add(Query("abcd"), Shaped);
        var kerned = FontFeatures.Of([new FontFeature(FontFeature.TagOf("kern"), 0)]);
        var twin = ShapingBench.Shape("a", "font-family: serif")[0].Shaped.Run.Face;

        Find(Query("abce")).Should().BeNull();
        Find(new ShapeQuery("abcd", 1, 3) { Settings = Plain }).Should().BeNull();
        Find(new ShapeQuery("abcd", 0, 3) { Settings = Plain }).Should().BeNull();
        Find(Query("abcd", Plain with { Face = twin })).Should().BeNull();
        Find(Query("abcd", Plain with { Features = kerned })).Should().BeNull();
        Find(Query("abcd", Plain with { Script = 2 })).Should().BeNull();
        Find(Query("abcd", Plain with { Language = "de" })).Should().BeNull();
        Find(Query("abcd", Plain with { IsRightToLeft = true })).Should().BeNull();
        Find(Query("abcd", Plain with { IsCapitalized = true })).Should().BeNull();
        Find(Query("abcd")).Should().BeSameAs(Shaped);

        ShapedText? Find(ShapeQuery query) => cache.Find(query);
    }

    [Fact]
    public void What_is_not_asked_for_goes_first_and_the_whole_stays_within_its_capacity()
    {
        var cache = new ShapeCache(3 * Entry);

        foreach (var text in new[] { "aaaa", "bbbb", "cccc" })
        {
            cache.Add(Query(text), Of(text));
        }

        cache.Find(Query("aaaa"));
        cache.Find(Query("cccc"));
        cache.Add(Query("dddd"), Of("dddd"));

        (cache.Count, cache.Size).Should().Be((3, 3 * Entry));
        IsKept("bbbb").Should().BeFalse();
        (IsKept("aaaa"), IsKept("cccc"), IsKept("dddd")).Should().Be((true, true, true));

        for (var i = 0; i < 1000; i++)
        {
            cache.Add(Query($"{i:0000}"), Of($"{i:0000}"));
            cache.Size.Should().BeLessThanOrEqualTo(3 * Entry);
        }

        (cache.Count, IsKept("0999"), IsKept("0000")).Should().Be((3, true, false));

        bool IsKept(string text) => cache.Find(Query(text)) is not null;
    }

    [Fact]
    public void The_features_of_a_text_take_room_too()
    {
        var cache = new ShapeCache();

        cache.Add(Query("abcd", Plain with { Features = FontFeatures.Of([new(1, 1), new(2, 1), new(3, 1)]) }), Shaped);

        cache.Size.Should().Be(Entry + (3 * 16));
    }

    [Fact]
    public void A_text_too_long_or_larger_than_the_whole_is_not_kept()
    {
        var cache = new ShapeCache();
        cache.Add(Query(new string('a', ShapeCache.LongestKept)), Shaped);
        cache.Add(Query(new string('a', ShapeCache.LongestKept + 1)), Shaped);
        var small = new ShapeCache(Entry - 1);
        small.Add(Query("aaaa"), Shaped);

        (cache.Count, small.Count).Should().Be((1, 0));
    }

    /// <summary>The same glyphs, for another text as long.</summary>
    private static ShapedText Of(string text) => new(new PdfGlyphRun(Shaped.Run.Face, text, Shaped.Run.Glyphs), new bool[Shaped.Run.Glyphs.Length], LayoutUse.Whole);

    private static ShapeQuery Query(string text, ShapeSettings? settings = null) => new(text, 0, text.Length) { Settings = settings ?? Plain };
}
