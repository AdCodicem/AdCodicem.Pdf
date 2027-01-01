using System.Text;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Tests;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Mutates the stylesheets of the corpus's own sources: whatever becomes of them, they are read to their end, without an exception.</summary>
public class FuzzingCssTests
{
    private static readonly byte[][] Breaks = [.. new[] { "{", "}", "(", ")", "[", "]", "\"", "'", "\\", "/*", "*/", ";", ":", "@", "!", "url(", "--", "-->", "<!--", "\0", "\n", "1e999", "U+", "unicode-range:U+1-2,", "-n+3 ", "2n- 1 ", ":has(", ":not(", ":is(", ":nth-child(2n of ", "::before", "*", "~", "+", ">", "|", "[a*=", ":lang(" }.Select(Encoding.UTF8.GetBytes)];

    public static TheoryData<string> Sources =>
        [.. Directory.EnumerateFiles(Root, "*.html").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <summary>Gets those and the frameworks: the document each is matched with, beside it.</summary>
    public static TheoryData<string, string> Stylesheets
    {
        get
        {
            var all = new TheoryData<string, string>
            {
                { Path.Combine("third-party", "tailwindcss", "invoice.css"), Path.Combine("third-party", "tailwindcss", "invoice.html") },
                { Path.Combine("third-party", "bootstrap", "bootstrap.css"), "report-fr.html" },
                { Path.Combine("third-party", "normalize.css", "normalize.css"), Path.Combine("third-party", "tailwindcss", "invoice.html") },
            };

            foreach (var source in Sources)
            {
                all.Add(source, source);
            }

            return all;
        }
    }

    private static string Root => Path.Combine(Corpus.Root, "sources");

    [Theory]
    [MemberData(nameof(Stylesheets))]
    public void Fuzzed_stylesheets_are_read_to_their_end(string source, string html)
    {
        var text = File.ReadAllText(Path.Combine(Root, source));
        var original = Encoding.UTF8.GetBytes(source == html ? StyleOf(text) : text);
        original.Should().NotBeEmpty();

        var document = new HtmlParser().ParseDocument(File.ReadAllText(Path.Combine(Root, html)));

        foreach (var seed in Campaign.Seeds)
        {
            var mutant = Mutation.Of(original, Breaks, new Random(seed));
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var used = ThreadCpuTime.Used;
            var decoded = CssEncoding.Decode(mutant);

            foreach (var parse in new[] { CssParser.ParseStylesheet, CssParser.ParseDeclarations })
            {
                var report = new CssFindings();
                using var tree = parse(decoded, new CssSource(source), report);

                for (var index = 0; index < tree.Count; index++)
                {
                    tree[index].End.Should().BeInRange(index + 1, tree.Count, "{0} with seed {1}", source, seed);
                    ReadValue(tree.ValueOf(tree[index]));
                }

                Match(document, tree, report);
                report.All.Should().OnlyContain(finding => finding.Line >= 1 && finding.Column >= 1, "{0} with seed {1}", source, seed);
            }

            (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(64L << 20, "{0} with seed {1}", source, seed);
            (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5), "{0} with seed {1}", source, seed);
        }
    }

    /// <summary>Asks each rule's selectors of each element of the document the stylesheet is from.</summary>
    private static void Match(IDocument document, CssSyntaxTree tree, CssFindings report)
    {
        var names = new CssNames();
        var elements = ElementTree.Read(document, names);
        var selectors = new CssSelectors(names);
        var parser = new CssSelectorParser(selectors, new CssNamespaces(), PdfRenderLimits.Default.MaxSelectorDepth, report);
        var index = new CssRuleIndex(selectors, elements.IsQuirky);
        var nested = new CssNestedSelectors(parser);
        var around = new Stack<(CssRuleSelectors Rule, int End)>();
        var pages = new List<CssPageSelector>();

        for (var rule = 0; rule < tree.Count; rule++)
        {
            var values = tree[rule].Kind is CssNodeKind.QualifiedRule or CssNodeKind.AtRule ? tree.ValueOf(tree[rule]) : default;

            if (values.IsEmpty)
            {
                continue;
            }

            CssPageSelectorParser.TryParse(tree, values, report, pages);

            while (around.TryPeek(out var last) && last.End <= rule)
            {
                around.Pop();
            }

            var asked = new CssRuleSelectors(tree, rule, around.TryPeek(out var parent) ? parent.Rule : null);
            around.Push((asked, tree[rule].End));

            if (nested.TryRead(asked, out var list))
            {
                foreach (var selector in selectors.ListAt(list.Selectors))
                {
                    index.Add(selector, rule);
                }
            }
        }

        var matcher = new CssSelectorMatcher(elements, selectors, maxSteps: 1_000_000, report);
        var matches = new List<CssMatch>();

        for (var element = 0; element < elements.Count; element++)
        {
            index.Match(matcher, element, matches);
        }
    }

    /// <summary>Reads a value as an An+B from each of its places, and as groups.</summary>
    private static void ReadValue(CssComponentValues values)
    {
        for (var places = values; !places.IsEmpty; places.Pass())
        {
            var place = places;
            CssNth.TryRead(ref place, out _);
            places.Tokens.ValueOf(places.Current).Length.Should().BeLessThanOrEqualTo(places.Current.Length);
        }

        while (!values.IsEmpty)
        {
            values.ReadToComma();
        }
    }

    /// <summary>Gives the stylesheet a document starts with.</summary>
    internal static string StyleOf(string html)
    {
        var start = html.IndexOf("<style", StringComparison.Ordinal);
        start = html.IndexOf('>', start) + 1;

        return html[start..html.IndexOf("</style>", start, StringComparison.Ordinal)];
    }
}
