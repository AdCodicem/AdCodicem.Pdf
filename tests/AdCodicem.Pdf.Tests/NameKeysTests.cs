using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06: the keys of a merged name tree — the base keeps its own, a later colliding key takes the smallest suffix that collides
/// with nothing, the same every run.
/// </summary>
public class NameKeysTests
{
    private static readonly Config Settings =
        Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_0883UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Fact]
    public void A_key_given_first_keeps_itself_and_a_later_one_like_it_takes_the_smallest_free_suffix()
    {
        var keys = new NameKeys(["chap1", "chap2"]);

        keys.Give("chap1").Should().Be("chap1");
        keys.Give("chap2").Should().Be("chap2");
        keys.Give("chap1").Should().Be("chap1~2");
        keys.Give("chap1").Should().Be("chap1~3");
        keys.Give("chap2").Should().Be("chap2~2");
    }

    [Fact]
    public void A_suffix_another_part_holds_as_its_own_key_is_passed_over()
    {
        // The second part holds "a" and "a~2": its "a" must not land on the key it also keeps.
        var keys = new NameKeys(["a", "a~2"]);

        keys.Give("a").Should().Be("a");
        keys.Give("a").Should().Be("a~3");
        keys.Give("a~2").Should().Be("a~2");
    }

    [Fact]
    public void A_suffix_given_already_to_another_key_is_passed_over()
    {
        var keys = new NameKeys(["a"]);

        keys.Give("a").Should().Be("a");
        keys.Give("a").Should().Be("a~2");

        // "a~2" was given as a suffix; a key written so later is renamed in its turn.
        keys.Give("a~2").Should().Be("a~2~2");
    }

    [Fact]
    public void A_key_in_utf16_takes_its_suffix_in_utf16()
    {
        const string Key = "þÿ\0A";
        var keys = new NameKeys([Key]);

        _ = keys.Give(Key);

        keys.Give(Key).Should().Be("þÿ\0A\0~\02");
        NameKeys.Suffixed(Key, 12).Should().Be("þÿ\0A\0~\01\02");
    }

    [Theory]
    [InlineData("þÿ\0", "þÿ\0~3")]
    [InlineData("þ", "þ~3")]
    [InlineData("", "~3")]
    public void A_key_that_is_not_utf16_takes_its_suffix_in_ascii(string key, string expected) =>
        NameKeys.Suffixed(key, 3).Should().Be(expected);

    [Fact]
    public void Many_parts_holding_one_key_cost_one_step_a_key()
    {
        var keys = new NameKeys(["k"]);
        var given = new List<string>();

        for (var i = 0; i < 100_000; i++)
        {
            given.Add(keys.Give("k"));
        }

        given[^1].Should().Be("k~100000");
        given.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_key_given_is_distinct_and_lands_on_no_key_held_but_its_own()
    {
        var alphabet = Gen.Elements("a", "b", "a~2", "b~2", "a~3", "c");

        Check.One(Settings, Prop.ForAll(Gen.ListOf(alphabet).ToArbitrary(), sequence =>
        {
            var held = new HashSet<string>(sequence, StringComparer.Ordinal);
            var keys = new NameKeys(held);
            var given = new HashSet<string>(StringComparer.Ordinal);
            var order = new List<string>();

            foreach (var key in sequence)
            {
                var free = !given.Contains(key);
                var written = keys.Give(key);
                given.Add(written).Should().BeTrue("a key is given once");
                order.Add(written);

                if (free)
                {
                    written.Should().Be(key, "a key not given yet keeps itself");
                }
                else
                {
                    held.Should().NotContain(written, "a suffix never lands on a key a part holds");
                }
            }

            // The same keys in the same order give the same keys.
            var again = new NameKeys(held);
            var replay = new List<string>();

            foreach (var key in sequence)
            {
                replay.Add(again.Give(key));
            }

            replay.Should().Equal(order);
        }));
    }
}
