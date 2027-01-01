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
        StyleValue.AreEqual(value, new NumberValue(1)).Should().BeFalse();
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
        ];
    }
}
