using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What stylesheets were read into is given back: a service that renders all day would otherwise rent its arrays anew each time.</summary>
public class StylesheetReleaseTests
{
    private const string Data = "data:text/css,a{top:0}";

    [Fact]
    public async Task What_a_set_of_rules_keeps_is_given_back_with_it_and_what_is_loaded_with_the_reader()
    {
        var options = PdfRenderOptions.CreateBuilder().LoadResources(resources => resources.AskResolver(new OneSheet("b { top: 0 }"))).Build();
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        var rules = new CssRuleSet(new CssLayers());
        var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);

        await reader.ReadAsync(
            $"@import '{Data}'; @import 'b.css'; @page {{ margin: 0 }} c {{ top: 0 }}", new CssSource("a.css"), ResourceAddress.Root, string.Empty, rules, TestContext.Current.CancellationToken);
        var trees = rules.Styles.Select(rule => rule.Selectors.Tree).ToArray();
        rules.Descriptors.Should().ContainSingle();
        trees.Select(tree => tree.Source.Name).Should().Equal(Data, "b.css", "a.css");

        rules.Dispose();

        // The one that has an address may be named again.
        trees.Select(tree => tree.Count > 0).Should().Equal(false, true, false);
        rules.Styles.Should().BeEmpty();
        rules.Descriptors.Should().BeEmpty();

        reader.Dispose();

        trees[1].Count.Should().Be(0);
    }

    /// <summary>The task that loaded it holds it for as long as what comes after the task runs, which is to the end of the render.</summary>
    [Fact]
    public void A_stylesheet_given_back_lets_go_of_its_text_though_it_is_held()
    {
        var (tree, text) = ReadAndGiveBack();

        GC.Collect();

        text.IsAlive.Should().BeFalse();
        GC.KeepAlive(tree);

        // On its own, for no variable of the test to hold the text.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static (CssSyntaxTree Tree, WeakReference Text) ReadAndGiveBack()
        {
            var css = string.Concat(Enumerable.Repeat("a{}", 10));
            var tree = CssParser.ParseStylesheet(css, new CssSource("a.css"), SilentCssReport.Instance);
            tree.Dispose();
            return (tree, new WeakReference(css));
        }
    }

    /// <summary>It counts for nothing in the guard on the length of stylesheets, and a document may have a million.</summary>
    [Fact]
    public async Task An_empty_stylesheet_is_not_held()
    {
        const int Count = 2_000;
        var options = PdfRenderOptions.Default;
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        using var rules = new CssRuleSet(new CssLayers());
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);
        var source = new CssSource("document");
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var index = 0; index < Count; index++)
        {
            await reader.ReadAsync(string.Empty, source, ResourceAddress.Root, string.Empty, rules, TestContext.Current.CancellationToken);
        }

        ((GC.GetAllocatedBytesForCurrentThread() - before) / Count).Should().BeLessThan(256);
    }

    [Fact]
    public async Task What_is_held_is_kept_after_a_part_where_it_is_as_long_as_allowed()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapTotalStylesheetLength(7)).Build();
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        using var rules = new CssRuleSet(new CssLayers());
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);

        await reader.ReadFileAsync("a { }  "u8.ToArray(), "a.css", AddressResolver.Resolve("a.css", ResourceAddress.Root), rules, TestContext.Current.CancellationToken);
        reader.EndPart();

        reader.Held.Should().Be(1);
    }

    /// <summary>Its tokens alone are an array of 25 megabytes, which a render has from the one before it.</summary>
    [Theory]
    [InlineData("options")]
    [InlineData("element")]
    [InlineData("link")]
    public void A_render_gives_back_what_its_stylesheets_were_read_into(string place)
    {
        var css = string.Concat(Enumerable.Repeat("a{}", 200_000));
        var html = place switch
        {
            "element" => $"<style>{css}</style>",
            "link" => "<link rel=stylesheet href=b.css>",
            _ => "<p>a",
        };
        var renderer = new PdfRenderer(options =>
        {
            options.LoadResources(resources => resources.AskResolver(new OneSheet(css)));

            if (place == "options")
            {
                options.AddStylesheet(css);
            }
        });

        AllocatedBy(() =>
        {
            using var output = new AsyncOnlyWriteStream();
            var rendering = renderer.RenderAsync(HtmlSource.FromText(html), output, cancellationToken: TestContext.Current.CancellationToken);

            // On this thread to its end, whose allocations are counted.
            rendering.IsCompletedSuccessfully.Should().BeTrue();
        }).Should().BeLessThan(24_000_000);
    }

    [Fact]
    public void A_condition_gives_back_what_it_was_read_into()
    {
        const int Count = 600_000;
        var media = "(" + new string(':', Count) + ")";
        using var tokens = CssTokenList.Read("color:" + new string(':', Count));

        AllocatedBy(() => CssRules.Conditions.Media.Match(media).Should().BeFalse()).Should().BeLessThan(10 * Count);
        AllocatedBy(() => new CssSupports(CssRules.Conditions.Support, new CssNamespaces()).MatchImport(new CssComponentValues(tokens, 0, tokens.Count)).Should().BeTrue()).Should().BeLessThan(10 * Count);
    }

    /// <summary>What the median of a few runs allocates: tests beside this one rent from the same pool and give back to it.</summary>
    private static long AllocatedBy(Action act)
    {
        var allocated = new long[7];

        for (var time = 0; time < allocated.Length; time++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            act();
            allocated[time] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(allocated);
        return allocated[allocated.Length / 2];
    }

    private sealed class OneSheet(string css) : IHtmlResourceResolver
    {
        private readonly byte[] _css = Encoding.UTF8.GetBytes(css);

        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken) => new(HtmlResourceContent.FromBytes(_css));
    }
}
