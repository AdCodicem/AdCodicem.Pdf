using System.Text;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Unicode;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text;

public sealed class ScriptRunTests
{
    [Theory]
    [InlineData("abc", "Latn:3")]
    [InlineData("12 %", "Zyyy:4")]
    [InlineData("12 abc 34", "Latn:9")]
    [InlineData("abc, \u0416\u0443\u043A.", "Latn:5 Cyrl:4")]
    [InlineData("\u03B1 (abc) \u03B2", "Grek:3 Latn:3 Grek:3")]
    [InlineData("(abc \u03B1) b", "Latn:5 Grek:1 Latn:3")]
    [InlineData("a) b", "Latn:4")]
    [InlineData("e\u0301\u0416\u0301", "Latn:2 Cyrl:2")]
    [InlineData("\u0301a", "Latn:2")]
    [InlineData("0.3\u0305", "Zyyy:4")]
    [InlineData("1\u0301 \u0416", "Cyrl:4")]
    [InlineData("\u30A2\u30FC\u3001a", "Kana:3 Latn:1")]
    [InlineData("a\u30FC", "Latn:1 Hira:1")]
    [InlineData("\u0628\u060C \u0661", "Arab:4")]
    [InlineData("\U0001D54F\U00010400", "Dsrt:4")]
    [InlineData("", "")]
    public void A_character_several_scripts_share_is_of_the_writing_it_is_in(string text, string runs) => RunsOf(text).Should().Be(runs);

    [Fact]
    public void Brackets_opened_without_end_cost_no_more_than_those_that_may_be()
    {
        var text = string.Concat(Enumerable.Repeat("(a", 20_000)) + "\u0416" + new string(')', 20_000);

        RunsOf(text).Should().StartWith("Latn:40000 Cyrl:1");
    }

    /// <summary>A bracket past the sixty-fourth is not kept: what closes it is taken for the other of the one before.</summary>
    [Theory]
    [InlineData(63, "Latn:64 Grek:2 Latn:1 Grek:1")]
    [InlineData(64, "Latn:65 Grek:2 Latn:2")]
    public void Brackets_are_paired_sixty_four_deep(int before, string runs) => RunsOf($"a{new string('(', before)}\u03B1(b)").Should().Be(runs);

    [Fact]
    public void Half_a_pair_is_of_no_script() => RunsOf("\uD800").Should().Be("Zyyy:1");

    [Fact]
    public void Arabic_joins_and_latin_does_not()
    {
        ScriptRuns.Joins((byte)UnicodeScript.NumberOf("Arab")).Should().BeTrue();
        ScriptRuns.Joins((byte)UnicodeScript.NumberOf("Latn")).Should().BeFalse();
        ScriptRuns.Joins(ScriptRuns.Common).Should().BeFalse();
    }

    [Fact]
    public void Every_unit_has_a_script_and_a_pair_has_one() =>
        Prop.ForAll(ArbMap.Default.ArbFor<string>(), text => HasScripts(text ?? "")).Check(Config.QuickThrowOnFailure.WithMaxTest(5000));

    private static bool HasScripts(string text)
    {
        var scripts = new byte[text.Length];
        scripts.AsSpan().Fill(byte.MaxValue);
        ScriptRuns.Find(text, scripts);

        for (var at = 0; at < text.Length; at++)
        {
            if (scripts[at] >= UnicodeScript.Count || (char.IsLowSurrogate(text[at]) && at > 0 && char.IsHighSurrogate(text[at - 1]) && scripts[at] != scripts[at - 1]))
            {
                return false;
            }
        }

        return true;
    }

    private static string RunsOf(string text)
    {
        var scripts = new byte[text.Length];
        ScriptRuns.Find(text, scripts);
        var runs = new StringBuilder();

        for (var (start, at) = (0, 1); at <= text.Length; at++)
        {
            if (at == text.Length || scripts[at] != scripts[start])
            {
                runs.Append(runs.Length == 0 ? "" : " ").Append(UnicodeScript.CodeOf(scripts[start])).Append(':').Append(at - start);
                start = at;
            }
        }

        return runs.ToString();
    }
}
