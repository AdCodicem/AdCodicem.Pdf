using AdCodicem.Pdf.Html.Style;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Things found equal once are known to be from then on, whatever the order they were compared in.</summary>
public class EqualityMarkTests
{
    private const int Count = 12;

    /// <summary>As many pairs as there are numbers, united one after the other, beside the sets they make.</summary>
    [Fact]
    public void Marks_are_united_as_sets_are() => Prop.ForAll<int[]>(Unite).Check(Campaign.Properties);

    private static void Unite(int[] pairs)
    {
        var marks = Enumerable.Range(0, Count).Select(_ => new EqualityMark()).ToArray();
        var sets = Enumerable.Range(0, Count).ToArray();

        foreach (var pair in pairs)
        {
            var (left, right) = (Math.Abs(pair % Count), Math.Abs(pair / Count % Count));
            marks[left].Unite(marks[right]);
            var (from, to) = (sets[left], sets[right]);
            sets = Array.ConvertAll(sets, set => set == from ? to : set);

            for (var index = 0; index < Count * Count; index++)
            {
                EqualityMark.AreUnited(marks[index / Count], marks[index % Count]).Should().Be(sets[index / Count] == sets[index % Count]);
            }
        }
    }

    /// <summary>Renders that run at once may have the same values: none makes a circle of them, which would have no end.</summary>
    [Fact]
    public async Task Marks_united_from_several_threads_each_its_own_way_round_make_no_circle()
    {
        for (var round = 0; round < 200; round++)
        {
            var marks = Enumerable.Range(0, 50).Select(_ => new EqualityMark()).ToArray();
            using var start = new Barrier(4);

            var threads = Enumerable.Range(0, 4).Select(thread => Task.Factory.StartNew(
                () =>
                {
                    start.SignalAndWait();

                    for (var index = 0; index < marks.Length; index++)
                    {
                        var (left, right) = (marks[index], marks[(index + 1) % marks.Length]);
                        (thread % 2 == 0 ? left : right).Unite(thread % 2 == 0 ? right : left);
                    }
                },
                TestContext.Current.CancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default));

            await Task.WhenAll(threads).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            marks.Should().OnlyContain(mark => EqualityMark.AreUnited(mark, marks[0]));
        }
    }

    public static TheoryData<int, int> Kinds => [.. Enumerable.Range(0, Values(0, 0).Length).SelectMany(kind => new (int, int)[] { (kind, 1), (kind, 300) })];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Values_are_equal_by_what_they_say_however_long_and_often_asked(int kind, int length)
    {
        var (value, equal, other) = (Values(length, 0)[kind], Values(length, 0)[kind], Values(length, 1)[kind]);

        for (var asked = 0; asked < 3; asked++)
        {
            StyleValue.AreEqual(value, value).Should().BeTrue();
            StyleValue.AreEqual(value, equal).Should().BeTrue();
            StyleValue.AreEqual(equal, value).Should().BeTrue();
            StyleValue.AreEqual(value, other).Should().BeFalse();
            StyleValue.AreEqual(other, equal).Should().BeFalse();
            value.Equals(equal).Should().BeTrue();
            value.Equals(other).Should().BeFalse();
        }

        value.IsLong.Should().Be(length == 300);
        value.GetHashCode().Should().Be(equal.GetHashCode());
        value.GetHashCode().Should().NotBe(other.GetHashCode());
        StyleValue.AreEqual(value, new NumberValue(1)).Should().BeFalse();
    }

    [Fact]
    public void Lists_of_values_are_equal_by_each_of_them()
    {
        StyleValue[] values = Values(1, 0);

        StyleValue.AreEqual(values, Values(1, 0)).Should().BeTrue();
        StyleValue.AreEqual(values, values.AsSpan(1)).Should().BeFalse();
        StyleValue.AreEqual(values.AsSpan(1), values).Should().BeFalse();
        StyleValue.AreEqual(values, [.. values[..^1], values[0]]).Should().BeFalse();
    }

    /// <summary>Equal hashes do not make equal values: of enough lists, two have the same one, whatever the process adds to it.</summary>
    [Fact]
    public void Long_values_whose_hashes_are_equal_are_still_compared()
    {
        Dictionary<int, StyleValue> lists = [];

        for (var index = 1; index < 1_000_000; index++)
        {
            ListValue list = new(ListSeparator.Space, [.. Enumerable.Repeat(LengthValue.Zero, 40), new NumberValue(Math.Sqrt(index)), new NumberValue(index)]);

            if (!lists.TryAdd(list.GetHashCode(), list))
            {
                StyleValue.AreEqual(list, lists[list.GetHashCode()]).Should().BeFalse();
                return;
            }
        }

        Assert.Fail("No two lists have the same hash.");
    }

    /// <summary>A name or a text has a mark whatever its length.</summary>
    [Fact]
    public void Names_and_texts_are_equal_by_their_characters()
    {
        KeptText text = new("--a");
        CustomPropertyName name = "--a";

        text.Equals(text).Should().BeTrue();
        text.Equals((object)new KeptText("--a")).Should().BeTrue();
        text.Equals((object)"--a").Should().BeFalse();
        text.Equals(new KeptText("--A")).Should().BeFalse();
        name.Equals((object)new CustomPropertyName("--a")).Should().BeTrue();
        name.Equals((object)"--a").Should().BeFalse();
        name.Equals(new CustomPropertyName("--A")).Should().BeFalse();
    }

    /// <summary>What the address in a value is relative to, and what it weighs, are parts of it.</summary>
    [Fact]
    public void Custom_properties_are_equal_by_their_text_their_weight_and_their_base()
    {
        CustomPropertyValue value = new("text", 2, "base");

        value.Equals(value).Should().BeTrue();
        value.Equals(new CustomPropertyValue("text", 2, "base")).Should().BeTrue();
        value.GetHashCode().Should().Be(new CustomPropertyValue("text", 2, "base").GetHashCode());

        foreach (var other in (CustomPropertyValue?[])[null, new("text", 3, "base"), new("text", 2), new("texts", 2, "base"), new("tent", 2, "base")])
        {
            value.Equals(other).Should().BeFalse();
        }
    }

    /// <summary>A copy says something else than what it is made from, which may be known to equal another.</summary>
    [Fact]
    public void A_copy_is_not_taken_for_what_it_is_made_from()
    {
        var (value, equal) = (new FunctionValue(Keyword.Minmax, Values(300, 0)[1]), new FunctionValue(Keyword.Minmax, Values(300, 0)[1]));
        StyleValue.AreEqual(value, equal).Should().BeTrue();

        var copy = value with { Arguments = Values(300, 1)[1] };

        StyleValue.AreEqual(copy, value).Should().BeFalse();
        StyleValue.AreEqual(copy, copy with { }).Should().BeTrue();
    }

    /// <summary>Values of several kinds hold the same number, which a document could fill a table with.</summary>
    [Fact]
    public void Values_of_each_kind_have_a_hash_of_their_own()
    {
        StyleValue[] ones =
        [
            new NumberValue(1), new PercentageValue(1), LengthValue.Of(1), new AngleValue(1), new TimeValue(1), new ResolutionValue(1), new FlexibleValue(1),
            new RelativeLengthValue(1, default), new IdentValue("a"), new StringValue("a"), new UrlValue("a", string.Empty), new LineNamesValue(["a"]),
        ];

        ones.Select(one => new StyleGroup([one]).GetHashCode()).Should().OnlyHaveUniqueItems();
    }

    private static StyleValue[] Values(int length, int last)
    {
        var text = $"{new string('a', length)}{last}";

        return
        [
            new IdentValue(text),
            new StringValue(text),
            new UrlValue(text, "b"),
            new LineNamesValue([text]),
            new LineNamesValue([.. Enumerable.Repeat("a", length), $"{last}"]),
            new ListValue(ListSeparator.Comma, [new StringValue(text)]),
            new ListValue(ListSeparator.Comma, [.. Enumerable.Repeat(new NumberValue(1), length), new NumberValue(last + 2)]),
            new FunctionValue(Keyword.Minmax, new StringValue(text)),
            new StyleBench().Resolve($"width: max({last + 1}px{string.Concat(Enumerable.Range(1, length).Select(share => $", {share}%"))})")[PropertyId.Width],
        ];
    }
}
