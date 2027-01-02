using System.Globalization;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Html.Text.Lines;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>What fills a line that is justified. Where Chromium has each letter is in <see cref="BidiPlaceTests"/>; what it does otherwise, or cannot be asked, is here.</summary>
public sealed class JustifiedLineTests
{
    private const string Justified = "font-family: 'Liberation Mono'; font-size: 13.33px; text-align: justify; text-align-last: justify; width: 200px";

    /// <summary>Letters are 8 pixels wide.</summary>
    [Theory]
    [InlineData("white-space: pre-wrap; width: 160px", "a\tb c d", "a 0, b 64, c 108, d 152")]
    [InlineData("white-space: pre-wrap; width: 160px", "a b\tc d", "a 0, b 16, c 64, d 152")]
    [InlineData("white-space: pre-wrap; width: 160px", "a b\tc", "a 44, b 60, c 108")]
    [InlineData("width: 80px", "a b <span style='text-justify: none'>c d</span>", "a 0, b 28, c 56, d 72")]
    [InlineData("width: 80px; text-justify: none", "a b <span style='text-justify: inter-word'>c d</span>", "a 0, b 16, c 32, d 72")]
    [InlineData("width: 80px; text-justify: none", "ab<span style='text-justify: inter-character'>cde</span>f", "a 0, b 8, c 16, d 40, e 64, f 72")]
    [InlineData("width: 80px; text-justify: inter-character", "ab<span style='text-justify: none'>cde</span>f", "a 0, b 18.7, c 37.3, d 45.3, e 53.3, f 72")]
    [InlineData("width: 80px; text-justify: inter-character", "ae\u0301b", "a 0, e 36, b 72")]
    [InlineData("width: 80px; text-justify: inter-character", "a\u00ADb\u200Dc", "a 0, b 36, c 72")]
    [InlineData("width: 80px; text-justify: inter-character", "a<span style='font-size: 0'>xyz</span>bc", "a 0, b 36, c 72")]
    [InlineData("width: 80px", "ab", "a 32, b 40")]
    [InlineData("width: 80px; text-align-last: auto", "ab", "a 0, b 8")]
    [InlineData("width: 80px; text-align-last: auto", "ab abcdefghij", "a 0, b 8, a 0, b 8, c 16, d 24, e 32, f 40, g 48, h 56, i 64, j 72")]
    [InlineData("width: 80px; text-align-last: right", "ab abcdefghij", "a 64, b 72, a 0, b 8, c 16, d 24, e 32, f 40, g 48, h 56, i 64, j 72")]
    [InlineData("width: 40px; white-space: nowrap", "a b cdefg", "a 0, b 16, c 32, d 40, e 48, f 56, g 64")]
    [InlineData("width: 20px", "a b c", "a 6, b 6, c 6")]
    [InlineData("width: 8px; overflow: hidden; white-space: nowrap; text-overflow: ellipsis", "a b c", "a 0, … 8")]
    [InlineData("white-space: pre-wrap; width: 200px; text-justify: inter-character", "<img style='width: 8px'><img style='width: 8px'>\tb c", "b 64, c 192")]
    [InlineData("text-align-last: auto; width: 63px; overflow: hidden; white-space: nowrap; text-overflow: ellipsis", "a b cdefghij", "a 0, b 16, c 32, d 40, … 48")]
    [InlineData("width: 100px; overflow: hidden; white-space: nowrap; text-overflow: ellipsis", "a b <img style='width: 90px'>", "a 0, b 16, … 24")]
    [InlineData("width: 100px; overflow: hidden; white-space: nowrap; text-overflow: ellipsis", "\u05D0 b <img style='width: 90px'>", "\u05D0 0, b 16, … 32")]
    [InlineData("width: 100px; overflow: hidden; line-clamp: 1", "<span style='white-space: nowrap'>a b <img style='width: 90px'></span> c", "a 0, b 16, … 24")]
    [InlineData("width: 100px; overflow: hidden; line-clamp: 1", "a b cdefghijkl", "a 0, b 84, … 92")]
    public void The_line_is_filled_where_its_style_lets_it_be(string style, string text, string places) =>
        Places($"<div style=\"{Justified}; {style}\">{text}</div>").Should().Be(places);

    /// <summary>No font here has these letters: each is drawn as the box of one that has none.</summary>
    [Theory]
    [InlineData("auto", "日本語", "日 0, 本 33.3, 語 66.7")]
    [InlineData("inter-word", "日本 語", "日 0, 本 13.3, 語 66.7")]
    [InlineData("auto", "a日b c", "a 0, 日 19.5, b 44.4, c 72")]
    [InlineData("auto", "ab 한국", "a 0, b 8, 한 64, 국 72")]
    [InlineData("auto", "日<img style='width: 8px'>本", "日 0, 本 66.7")]
    [InlineData("auto", "ab<img style='width: 8px'>本", "a 0, b 8, 本 66.7")]
    public void Letters_that_no_space_parts_are_spread(string justify, string text, string places) =>
        Places($"<div style=\"{Justified}; width: 80px; text-justify: {justify}\">{text}</div>").Should().Be(places);

    [Theory]
    [InlineData(0x65E5, true)]
    [InlineData(0x3042, true)]
    [InlineData(0x30A2, true)]
    [InlineData(0x3001, true)]
    [InlineData(0xFF01, true)]
    [InlineData(0x20000, true)]
    [InlineData(0xAC00, false)]
    [InlineData(0xAC01, false)]
    [InlineData(0x1100, false)]
    [InlineData(0x1F600, false)]
    [InlineData(0x3131, false)]
    [InlineData(0xFFA1, false)]
    [InlineData(0x2B50, false)]
    [InlineData(0x2705, false)]
    [InlineData(0x3000, true)]
    [InlineData(0x2E80, true)]
    [InlineData(0xFF71, true)]
    [InlineData(0xFFE5, true)]
    [InlineData('a', false)]
    [InlineData(0x5D0, false)]
    public void What_is_spread_with_no_space_is_of_chinese_and_japanese(int codePoint, bool isSpread) => LineJustifier.IsIdeographic(codePoint).Should().Be(isSpread);

    /// <summary>A line that can be filled is, to what a length of the layout counts, and has what it had in the same order; its boxes are around what is in them.</summary>
    [Fact]
    public void Any_line_is_filled_and_says_what_it_did()
    {
        string[] pieces = ["a", "bc ", "ffi", " ", "\u05D0\u05D1 ", "\u05D2", "1", "<b style='padding: 0 3px'>", "</b>", "<i style='box-decoration-break: clone; border-left: 2px solid'>", "</i>", "<bdo dir=rtl>", "</bdo>", "<img style='width: 9px'>", "<span style='font-size: 9px; letter-spacing: 1px'>x y</span>", "&shy;", "<br>"];
        var bodies = Gen.Elements(pieces).NonEmptyListOf().Select(static all => string.Concat(all));
        var styles = Gen.Elements("auto", "inter-word", "inter-character");

        Prop.ForAll(Arb.From(from body in bodies from justify in styles from isTurned in Gen.Elements("ltr", "rtl") select (body, justify, isTurned)), static one =>
        {
            using var bench = new LineBench();
            string BodyWith(string align) => $"<div dir={one.isTurned} style=\"width: 60px; overflow-wrap: anywhere; text-justify: {one.justify}; text-align: {align}\">{one.body}</div>";
            var (plain, filled) = (bench.LinesIn(BodyWith("start")), bench.LinesIn(BodyWith("justify; text-align-last: justify")));
            filled.Select(static line => LineBench.TextOf(line.Fragment)).Should().Equal(plain.Select(static line => LineBench.TextOf(line.Fragment)));

            foreach (var (before, after) in plain.Zip(filled))
            {
                if (after.Fragment.Width != before.Fragment.Width)
                {
                    after.Fragment.Width.Pixels.Should().BeApproximately(60, 1d / 64);
                    after.Left.Pixels.Should().BeApproximately(0, 1d / 64);
                }

                Check(after.Fragment, 1d / 16);
            }
        }).Check(Config.QuickThrowOnFailure.WithMaxTest(300));

        static void Check(Fragment fragment, double slack)
        {
            var end = double.NegativeInfinity;

            foreach (var child in fragment.Children)
            {
                child.Left.Pixels.Should().BeGreaterThanOrEqualTo(end - slack);
                end = child.Left.Pixels + child.Fragment.Width.Pixels;

                if (child.Fragment is TextFragment { Run: var run, Width: var width })
                {
                    run.Width.Should().BeApproximately(width.Pixels, 1d / 32);
                }

                Check(child.Fragment, slack);
            }

            end.Should().BeLessThanOrEqualTo(fragment.Width.Pixels + slack);
        }
    }

    /// <summary>A line as wide as there can be is filled by what a glyph may be moved by at most.</summary>
    [Fact]
    public void What_is_added_is_bounded()
    {
        using var bench = new LineBench();

        foreach (var child in bench.LinesIn("<div style=\"width: 30000000px; font-size: 0.01px; text-align-last: justify\">a b</div>").Single().Fragment.Children)
        {
            foreach (var glyph in ((TextFragment)child.Fragment).Run.Shaped.Run.Glyphs)
            {
                glyph.Advance.Should().BeInRange(0, ShapedFace.Bounded(double.MaxValue));
            }
        }
    }

    private static string Places(string body)
    {
        using var bench = new LineBench();
        var said = new List<string>();

        foreach (var line in bench.LinesIn(body))
        {
            Say(line, 0);
        }

        return string.Join(", ", said);

        void Say(PlacedFragment placed, double left)
        {
            left += placed.Left.Pixels;

            if (placed.Fragment is TextFragment { Run: var run })
            {
                foreach (var (letter, at) in BidiPages.LettersOf(run))
                {
                    said.Add(string.Create(CultureInfo.InvariantCulture, $"{letter} {Math.Round(left + at, 1):0.#}"));
                }
            }

            foreach (var child in placed.Fragment.Children)
            {
                Say(child, left);
            }
        }
    }
}
