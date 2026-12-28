namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>The time a text takes in a font whose glyphs are long to run, which a file chooses.</summary>
[Collection(TimingCollection.Name)]
public sealed class FontTimingTests
{
    [Fact]
    public void A_glyph_shown_again_does_not_run_its_charstring_again()
    {
        // Some 60,000 operators, some 15 ms: a page of them, were each run, takes a minute.
        var line = CffFile.Code(string.Concat(Enumerable.Repeat("1 1 rlineto ", 100)) + "return");
        var glyph = CffFile.Code("0 0 rmoveto " + string.Concat(Enumerable.Repeat("-107 callsubr ", 590)) + "endchar");
        var program = FontPrograms.Open(new CffFile { Glyphs = [CffFile.Code("endchar"), glyph], Local = [[line]] }.ToArray()).Program;
        var width = program.AdvanceOf(1);

        var started = ThreadCpuTime.Used;

        for (var i = 0; i < 4_000; i++)
        {
            program.AdvanceOf(1).Should().Be(width);
        }

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(2));
    }
}
