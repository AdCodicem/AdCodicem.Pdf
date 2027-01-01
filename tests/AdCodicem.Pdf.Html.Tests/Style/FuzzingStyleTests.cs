using System.Text;
using AdCodicem.Pdf.Html.Css;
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

        for (var seed = 0; seed < Campaign.Mutations; seed++)
        {
            var mutant = Encoding.UTF8.GetString(FuzzingCssTests.Mutate(original, Breaks, new Random(seed)));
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
}
