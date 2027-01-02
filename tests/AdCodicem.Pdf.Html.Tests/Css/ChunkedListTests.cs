using AdCodicem.Pdf.Html.Css;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Css;

public class ChunkedListTests
{
    private const int First = ChunkedList<int>.MostInFirst;
    private const int Chunk = ChunkedList<int>.ChunkLength;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_added_is_at_the_index_it_was_given(bool isPooled)
    {
        const int Many = First + (2 * Chunk) + 3;
        using var list = isPooled ? ChunkedList<int>.Pooled(5) : ChunkedList<int>.Owned();

        for (var item = 0; item < Many; item++)
        {
            list.Add(item).Should().Be(item);
        }

        list.Count.Should().Be(Many);

        for (var item = 0; item < Many; item++)
        {
            list[item].Should().Be(item);
        }
    }

    [Fact]
    public void An_item_may_be_set()
    {
        var list = ChunkedList<int>.Owned();

        foreach (var index in (int[])[list.Add(1), list.Add(new int[First]) + 1])
        {
            list[index] = 7;
            list[index].Should().Be(7);
        }
    }

    [Theory]
    [InlineData(First)]
    [InlineData(First + 1)]
    [InlineData(Chunk, First)]
    [InlineData(Chunk + 1, First)]
    [InlineData(First - 1, 2)]
    [InlineData(First, 1, Chunk - 1, 1)]
    [InlineData(First, 1, Chunk, 1)]
    [InlineData(First, (2 * Chunk) + 1, Chunk - 1, 1, 5)]
    [InlineData(First, (2 * Chunk) + 1, Chunk, 1, 5)]
    [InlineData(3 * First, 3)]
    public void Items_added_together_are_side_by_side(params int[] lengths)
    {
        foreach (var isPooled in (bool[])[false, true])
        {
            Hold(lengths, isPooled);
        }
    }

    [Fact]
    public void Items_added_together_are_side_by_side_whatever_was_added_before()
    {
        var lengths = Gen.Frequency((5, Gen.Choose(0, 200)), (3, Gen.Choose(0, 2 * Chunk)), (1, Gen.Choose(0, 2 * First))).ListOf();

        Check.One(Campaign.Properties, Prop.ForAll(lengths.ToArbitrary(), Gen.Elements(false, true).ToArbitrary(), (items, isPooled) => Hold([.. items], isPooled)));
    }

    [Fact]
    public void No_items_take_no_room()
    {
        var list = ChunkedList<int>.Owned();

        list.Slice(list.Add([]), 0).IsEmpty.Should().BeTrue();
        list.Add(new int[First]);
        list.Slice(list.Add([]), 0).IsEmpty.Should().BeTrue();
        list.Count.Should().Be(First);
    }

    [Fact]
    public void A_list_disposed_of_has_nothing_and_may_be_disposed_of_again()
    {
        var list = ChunkedList<int>.Pooled(1);
        list.Add(new int[First]);
        list.Add(new int[2 * Chunk]);

        list.Dispose();
        list.Dispose();

        list.Count.Should().Be(0);
        list.Invoking(emptied => emptied[0]).Should().Throw<IndexOutOfRangeException>();
    }

    private static void Hold(int[] lengths, bool isPooled)
    {
        using var list = isPooled ? ChunkedList<int>.Pooled(1) : ChunkedList<int>.Owned();
        List<(int Start, int[] Items)> added = [];
        var next = 0;

        foreach (var length in lengths)
        {
            int[] items = [.. Enumerable.Range(next, length)];
            next += length;
            added.Add((list.Add(items), items));
        }

        foreach (var (start, items) in added)
        {
            list.Slice(start, items.Length).SequenceEqual(items).Should().BeTrue();

            if (items.Length > 0)
            {
                (list[start], list[start + items.Length - 1]).Should().Be((items[0], items[^1]));
            }
        }
    }
}
