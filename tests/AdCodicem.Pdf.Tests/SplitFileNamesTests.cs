using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Documents;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>The names a split gives its parts' files: safe on every file system whatever the document's text, one a part.</summary>
public class SplitFileNamesTests
{
    [Theory]
    [InlineData("Annex A", "Annex A")]
    [InlineData("../../etc/passwd", "....etcpasswd")]
    [InlineData("C:\\Windows\\x<>:\"|?*", "CWindowsx")]
    [InlineData("a\u0000b\u0007c\u007f", "abc")]
    [InlineData("invoice\u202efdp.exe", "invoicefdp.exe")]
    [InlineData("a\u200bb\ufeffc\ue000d", "abcd")]
    [InlineData("  one \t\r\n two\u00a0 ", "one two")]
    [InlineData("e\u0301te\u0301", "été")]
    [InlineData("a\ud800b\udc00c", "abc")]
    [InlineData("Annexe 😀", "Annexe 😀")]
    [InlineData("v1. . .", "v1")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("com1", "_com1")]
    [InlineData("LPT¹ .x", "_LPT¹ .x")]
    [InlineData("conin$", "_conin$")]
    [InlineData("conout$", "_conout$")]
    [InlineData("a\uffffb", "ab")]
    [InlineData("COM", "COM")]
    [InlineData("CONSTAT", "CONSTAT")]
    [InlineData("COMA", "COMA")]
    [InlineData("...", "1")]
    [InlineData("\u202e", "1")]
    [InlineData("", "1")]
    public void A_title_leaves_a_name_every_file_system_takes(string title, string expected)
    {
        var (name, changed) = new SplitFileNames("{title}", 1).Give(0, title, string.Empty);

        name.Should().Be(expected + ".pdf");
        changed.Should().Be(!string.Equals(title, expected, StringComparison.Ordinal));
    }

    [Fact]
    public void A_label_is_made_safe_as_a_title_is() =>
        new SplitFileNames("{label}", 1).Give(0, string.Empty, "../a\u202e:b").Should().Be(("..ab.pdf", true));

    [Fact]
    public void The_pattern_s_placeholders_and_braces_are_replaced()
    {
        var names = new SplitFileNames("{{{index}}} {label} of {title}", 100);

        names.Give(6, "Volume", "iv").Should().Be(("{007} iv of Volume.pdf", false));
        new SplitFileNames("a. ", 1).Give(0, "t", "l").Should().Be(("a.pdf", true));
        new SplitFileNames("e\u0301", 1).Give(0, "t", "l").Should().Be(("é.pdf", true));
    }

    [Fact]
    public void Two_parts_never_have_one_name_whatever_their_case()
    {
        var names = new SplitFileNames("{title}", 6);

        string[] titles = ["Annex", "annex", "ANNEX-2", "Annex", "Annex-2", "Other"];
        string[] given = [.. titles.Select((title, index) => names.Give(index, title, string.Empty).Name)];

        given.Should().Equal("Annex.pdf", "annex-2.pdf", "ANNEX-2-2.pdf", "Annex-3.pdf", "Annex-2-3.pdf", "Other.pdf");
    }

    [Fact]
    public void A_long_title_is_cut_at_a_character_and_what_follows_it_stays()
    {
        var names = new SplitFileNames("{title} {label} {index}", 1);

        var (name, changed) = names.Give(0, new string('é', 300), new string('x', 300));

        name.Should().Be($"{new string('é', 60)} {new string('x', 40)} 1.pdf");
        changed.Should().BeTrue();
        new SplitFileNames("{title}", 1).Give(0, 'a' + string.Concat(Enumerable.Repeat("😀", 40)), string.Empty).Name
            .Should().Be('a' + string.Concat(Enumerable.Repeat("😀", 29)) + ".pdf");
        Encoding.UTF8.GetByteCount(new SplitFileNames(new string('\u0958', 80), 1).Give(0, "t", "l").Name).Should().BeLessThanOrEqualTo(204, "a pattern that composing lengthens is cut after");
        Encoding.UTF8.GetByteCount(new SplitFileNames("{title}{title}", 1).Give(0, new string('a', 300), string.Empty).Name).Should().Be(204);
    }

    [Theory]
    [InlineData("a/b", "*holds a character no file name may*")]
    [InlineData("a\tb", "*holds a character no file name may*")]
    [InlineData("a\u202eb", "*holds a character no file name may*")]
    [InlineData("a\ud800b", "*holds a character no file name may*")]
    [InlineData("{name}", "*at character 1 a brace*")]
    [InlineData("a{index", "*at character 2 a brace*")]
    [InlineData("a}", "*at character 2 a brace*")]
    [InlineData(" ", "*")]
    public void A_pattern_no_name_can_be_made_of_is_refused(string pattern, string message) =>
        FluentActions.Invoking(() => new PdfSplitOptions { FileNames = pattern }).Should().Throw<ArgumentException>().WithParameterName("FileNames").WithMessage(message);

    [Fact]
    public void A_pattern_is_a_hundred_characters_at_most()
    {
        new PdfSplitOptions { FileNames = new string('a', 100) }.FileNames.Should().HaveLength(100);
        FluentActions.Invoking(() => new PdfSplitOptions { FileNames = new string('a', 101) }).Should().Throw<ArgumentException>().WithMessage("*101 characters long*");
        FluentActions.Invoking(() => new PdfSplitOptions { FileNames = null! }).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Whatever_the_titles_the_names_are_distinct_short_and_name_a_file_of_the_folder()
    {
        Prop.ForAll(
            ArbMap.Default.ArbFor<string?[]>(),
            titles =>
            {
                var names = new SplitFileNames("{title}", titles.Length);
                var given = titles.Select((title, index) => names.Give(index, title ?? string.Empty, string.Empty).Name).ToList();

                return given.Distinct(StringComparer.OrdinalIgnoreCase).Count() == given.Count
                    && given.All(name => Encoding.UTF8.GetByteCount(name) < 255 && Path.GetFileName(name) == name && name.EndsWith(".pdf", StringComparison.Ordinal)
                        && !name.StartsWith(' ') && name.IndexOfAny(['/', '\\', ':', '\0']) < 0 && name.IsNormalized(NormalizationForm.FormC));
            }).QuickCheckThrowOnFailure();
    }

    /// <summary>What naming the parts must take little time for, whatever the machine: run apart (<see cref="TimingCollection"/>).</summary>
    [Collection(TimingCollection.Name)]
    [Trait("Category", "timing")]
    public class Time
    {
        [Fact]
        public void Parts_of_one_title_are_named_in_one_try_each()
        {
            // Tried from the first suffix each time, a billion names would be made.
            var names = new SplitFileNames("{title}", 50_000);
            var started = Stopwatch.GetTimestamp();

            for (var part = 0; part < 50_000; part++)
            {
                _ = names.Give(part, "Annex", string.Empty);
            }

            Stopwatch.GetElapsedTime(started).Should().BeLessThan(TimeSpan.FromSeconds(5));
        }
    }
}
