using System.Text;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Mutates the declarations of the corpus's sources and of a framework: whatever becomes of them, styles are computed from them, without an exception.</summary>
public class FuzzingStyleTests
{
    private static readonly byte[][] Breaks =
    [
        .. new[]
        {
            "(", ")", ";", ",", "/", "!important", "var(", "var(--a,", "var(--b) ", "--a:var(--b) var(--b);", "--b:var(--a);", "--c:1em;", "font-size:var(--c);", "calc(", "calc(1em*", "min(", "round(",
            "sin(", "pow(10,", "1e999", "1e-999", "-1px", "0", "%", "1fr", "1ex", "NaN", "infinity*1px", " + ", " - ", "*", "rgb(", "hsl(", "#12", "inherit", "initial", "unset",
            "revert", "revert-layer", "all:", "font:", "grid:", "background:", "border:", "url(", "linear-gradient(", "repeat(", "[", "]", "\"", "\\", "é",
        }.Select(Encoding.UTF8.GetBytes),
    ];

    /// <summary>Gets a stylesheet a line, by its path in the corpus.</summary>
    public static TheoryData<string> Sources =>
    [
        .. FuzzingCssTests.Sources.Select(source => source.Data),
        Path.Combine("third-party", "tailwindcss", "invoice.css"),
        Path.Combine("third-party", "normalize.css", "normalize.css"),
    ];

    [Theory]
    [MemberData(nameof(Sources))]
    public void Styles_are_computed_from_fuzzed_declarations(string source)
    {
        var text = File.ReadAllText(Path.Combine(Corpus.Root, "sources", source));
        var original = Encoding.UTF8.GetBytes(source.EndsWith(".css", StringComparison.Ordinal) ? text : FuzzingCssTests.StyleOf(text));

        foreach (var seed in Campaign.Seeds)
        {
            var mutant = Encoding.UTF8.GetString(Mutation.Of(original, Breaks, new Random(seed)));
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var used = ThreadCpuTime.Used;
            var bench = new StyleBench(mutant);
            using var tree = CssParser.ParseStylesheet(mutant, new CssSource(source), bench.Findings);
            var reader = new DeclarationReader(bench.Findings);
            var level = new CascadeLevel(CascadeOrigin.Author, 1);
            List<StyleDeclaration> read = [];
            ComputedStyle? style = null;

            // Each rule gives the style of an element in the one before, and all of them that of a last one.
            for (var index = 0; index < tree.Count; index++)
            {
                if (tree[index].Kind == CssNodeKind.QualifiedRule)
                {
                    var start = read.Count;
                    reader.Read(tree, tree.ItemsOf(index), read);
                    style = bench.Resolver.Resolve([.. read.Skip(start).Select(declaration => new CascadedDeclaration(declaration, level))], style);
                }
            }

            style = bench.Resolver.Resolve([.. read.Select(declaration => new CascadedDeclaration(declaration, level))], style);

            for (var property = 0; property < PropertyTable.LonghandCount; property++)
            {
                style[(PropertyId)property].ToString().Should().NotBeEmpty("{0} of {1} with seed {2}", PropertyTable.GetLonghand((PropertyId)property).Name, source, seed);
            }

            (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(64L << 20, "{0} with seed {1}", source, seed);
            (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5), "{0} with seed {1}", source, seed);
        }
    }

    /// <summary>Whatever a stylesheet says of pages, they have a sheet a PDF may have, room for a content, and boxes of sizes that are numbers.</summary>
    [Fact]
    public void Pages_are_laid_out_from_fuzzed_rules()
    {
        var original = Encoding.UTF8.GetBytes(
            """
            @page { size: A4 landscape; margin: 2cm 10% auto 1em; padding: 5px; border: 1px solid; width: 50%; max-height: 900px;
                @top-left { content: "a b" counter(page); width: 30%; margin: auto } @top-center { content: "c"; min-width: 20px; max-width: 10em }
                @top-right { content: "d"; padding: 1em } @left-top { content: "e"; height: max-content } @left-bottom { content: "f"; margin: 10% }
                @bottom-right-corner { content: "g"; width: fit-content; height: calc(100% - 1em) } }
            @page a:first, :left:nth(2n + 1 of a) { size: 10cm 200mm !important; page-orientation: rotate-left; @top-left { content: none; color: red !important } }
            @layer b { @page :blank { margin: revert-layer; @right-middle { content: "h"; height: 10vh; box-sizing: border-box } } }
            """);
        PageTraits[] pages = [PageStyleBench.First, new("a", 1, PageSide.Left, IsBlank: false, [new("a", 1)]), new("a", 2, PageSide.Left, IsBlank: true, [new("a", 2), new("b", 1)])];

        foreach (var seed in Campaign.Seeds)
        {
            var used = ThreadCpuTime.Used;
            var bench = new PageStyleBench(Encoding.UTF8.GetString(Mutation.Of(original, Breaks, new Random(seed))));

            foreach (var page in pages)
            {
                var sheet = bench.SheetOf(page);
                sheet.Width.Should().BeInRange(4, 19_200, "with seed {0}", seed);
                sheet.Height.Should().BeInRange(4, 19_200, "with seed {0}", seed);
                sheet.Content.Width.Should().BeGreaterThan(0, "with seed {0}", seed);
                sheet.Content.Height.Should().BeGreaterThan(0, "with seed {0}", seed);

                foreach (var box in PageMarginLayout.Place(sheet, bench.MarginsOf(page), new AnyText()))
                {
                    var (left, top, width, height) = box.BorderBox;
                    (double.IsFinite(left) && double.IsFinite(top) && width >= 0 && height >= 0 && double.IsFinite(width) && double.IsFinite(height)).Should().BeTrue("{0} with seed {1}", box, seed);
                }
            }

            (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5), "with seed {0}", seed);
        }
    }

    private sealed class AnyText : IPageMarginContents
    {
        public (double Least, double Most) WidthsOf(in PageMarginStyle box) => (20, 100);

        public double HeightOf(in PageMarginStyle box, double width) => 10;
    }
}
