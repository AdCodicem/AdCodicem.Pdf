using AdCodicem.Pdf.Html.Css;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What holds of matching over any document and any selector.</summary>
public class CssSelectorPropertyTests
{
    private static readonly string[] Pieces =
    [
        "a", "b", "*", "|", "a|", ".a", "#a", "#1", ".", "#", " ", ",", ">", "+", "~", "||", "[a]", "[a=b]", "[a=b i]", "[", "]", "=", "^=", "'a'", ":", "::", ":is(", ":not(", ":has(",
        ":where(", ")", ":nth-child(", "2n+1", " of ", ":first-child", ":empty", ":root", ":lang(", "fr", ":dir(", "rtl", ":hover", ":checked", ":disabled", ":x", "::before", ":after", "::marker",
        "::-webkit-a", "::selection", "\\", "\\61 ", "\0", "é", "1", "/**/", "\n", "!", "&", "@", "(", "\"",
    ];

    private static readonly Gen<string> Documents = Nodes(4);

    private static readonly Gen<Selector> Selectors = Gen.Choose(0, 2).SelectMany(depth => SelectorOf(depth, isRelative: false, isInHas: false));

    [Fact]
    public void A_selector_matches_where_elements_are_to_each_other_as_it_says() =>
        Check.One(Campaign.Properties, Prop.ForAll(Documents.Zip(Selectors).ToArbitrary(), pair =>
        {
            var (html, selector) = pair;
            var bed = new SelectorBed("<body>" + html);
            var list = bed.Parse(selector.ToString())!;
            var matcher = bed.Matcher();
            var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
            index.Add(list[0], 7);
            var oracle = new Oracle(bed.Tree);
            var matches = new List<CssMatch>();

            for (var i = 0; i < bed.Tree.Count; i++)
            {
                matches.Clear();
                index.Match(matcher, i, matches);
                var expected = oracle.Matches(selector, i, anchor: -1);

                if (matches.Count != (expected ? 1 : 0) || matcher.Matches(list[0], i) != expected)
                {
                    return false;
                }
            }

            return true;
        }));

    [Fact]
    public void A_nested_selector_matches_and_weighs_as_with_the_list_around_it_written_in_is() =>
        Check.One(Campaign.Properties, Prop.ForAll(Documents.Zip(Selectors.ListOf(3)).Zip(Gen.Elements("&", "& ", "&>", "*:is(&)+", ":not(&) ", "&~")).ToArbitrary(), pair =>
        {
            var ((html, selectors), joint) = pair;
            var bed = new SelectorBed("<body>" + html);
            var around = $"{selectors[0]},{selectors[1]}";
            var inner = joint == "&" ? "&" : joint + selectors[2];
            var nested = bed.Nest(around, inner)!;
            var written = bed.Parse(inner.Replace("&", $":is({around})", StringComparison.Ordinal))!;

            return bed.Match(nested).SequenceEqual(bed.Match(written)) && bed.Selectors[nested[0]].Specificity == bed.Selectors[written[0]].Specificity;
        }));

    [Fact]
    public void Any_text_is_a_list_or_is_said_not_to_be() =>
        Check.One(Campaign.Properties, Prop.ForAll(Gen.Elements(Pieces).ListOf().Select(string.Concat).ToArbitrary(), text =>
        {
            var bed = new SelectorBed("<p class=a id=a lang=fr>a<b a=b></b><b></b>");
            using var tree = CssParser.ParseStylesheet(text + "{}", new CssSource("a.css"), new CssFindings());

            if (tree.Count == 0 || tree[0].Kind != CssNodeKind.QualifiedRule)
            {
                return true;
            }

            var list = new List<int>();

            if (!new CssSelectorParser(bed.Selectors, bed.Namespaces, PdfRenderLimits.Default.MaxSelectorDepth, bed.Findings).TryParse(tree, tree.ValueOf(tree[0]), list))
            {
                return list.Count == 0 && bed.Findings.All.Count > 0;
            }

            var matcher = bed.Matcher();

            foreach (var selector in list)
            {
                for (var i = 0; i < bed.Tree.Count; i++)
                {
                    matcher.Matches(selector, i);
                }
            }

            return list.Count > 0;
        }));

    private static Gen<string> Nodes(int depth) => depth <= 0
        ? Gen.Constant(string.Empty)
        : Gen.Elements("div", "span").Zip(Gen.Elements("", " class=x", " class=y", " class='x y'")).SelectMany(tag => Nodes(depth - 1).Select(nodes => $"<{tag.Item1}{tag.Item2}>{nodes}</{tag.Item1}>"))
            .ListOf(3)
            .Zip(Gen.Choose(0, 3), (nodes, count) => string.Concat(nodes.Take(count)));

    private static Gen<Selector> SelectorOf(int depth, bool isRelative, bool isInHas) =>
        Gen.Choose(1, 5).SelectMany(count => Gen.Elements(" ", ">", "+", "~").Zip(CompoundOf(depth, isInHas)).ArrayOf(count))
            .Select(parts => new Selector([.. parts.Select((part, i) => part.Item2 with { Combinator = i > 0 || isRelative ? part.Item1 : string.Empty })]));

    private static Gen<Compound> CompoundOf(int depth, bool isInHas) =>
        Gen.Elements("*", "div", "span").Zip(Gen.Elements("", "", "x", "y")).Zip(FunctionOf(depth, isInHas), (names, function) => new Compound(string.Empty, names.Item1, names.Item2, function));

    private static Gen<Function> FunctionOf(int depth, bool isInHas)
    {
        var none = Gen.Constant(new Function("", [], 0, 0));

        if (depth <= 0)
        {
            return none;
        }

        var place = Gen.Elements("nth-child", "nth-last-child").Zip(Gen.Choose(-2, 2).Zip(Gen.Choose(-2, 3)));
        var list = SelectorOf(depth - 1, isRelative: false, isInHas).ListOf(2);
        var has = SelectorOf(depth - 1, isRelative: true, isInHas: true).ListOf(2).Select(selectors => new Function("has", [.. selectors], 0, 0));

        return Gen.Frequency(
            (2, none),
            (2, Gen.Elements("is", "not", "where").Zip(list, (name, selectors) => new Function(name, [.. selectors], 0, 0))),
            (2, place.Zip(list, (of, selectors) => new Function(of.Item1, [.. selectors], of.Item2.Item1, of.Item2.Item2))),
            (isInHas ? 0 : 3, has));
    }

    /// <summary>A selector as it was made.</summary>
    private sealed record Selector(IReadOnlyList<Compound> Compounds)
    {
        public override string ToString() => string.Concat(Compounds);
    }

    private sealed record Compound(string Combinator, string Type, string Class, Function Function)
    {
        public override string ToString() => $"{Combinator}{Type}{(Class.Length == 0 ? string.Empty : "." + Class)}{Function}";
    }

    private sealed record Function(string Name, IReadOnlyList<Selector> Selectors, int A, int B)
    {
        public override string ToString() => Name switch
        {
            "" => string.Empty,
            "nth-child" or "nth-last-child" => $":{Name}({A}n{(B < 0 ? "-" : "+")}{Math.Abs(B)} of {string.Join(',', Selectors)})",
            _ => $":{Name}({string.Join(',', Selectors)})",
        };
    }

    /// <summary>Matches as the specification reads, whatever it takes: by trying every element at every place.</summary>
    private sealed class Oracle(ElementTree tree)
    {
        internal bool Matches(Selector selector, int element, int anchor) => Matches(selector.Compounds, selector.Compounds.Count - 1, element, anchor);

        private bool Matches(IReadOnlyList<Compound> compounds, int last, int element, int anchor)
        {
            var compound = compounds[last];

            return Matches(compound, element)
                && compound.Combinator switch
                {
                    "" => true,
                    _ => Seen(compound.Combinator, element).Any(other => last == 0 ? other == anchor : Matches(compounds, last - 1, other, anchor)),
                };
        }

        /// <summary>The elements a combinator leads to from the one on its right.</summary>
        private IEnumerable<int> Seen(string combinator, int element) => combinator switch
        {
            " " => Ancestors(element),
            ">" => Ancestors(element).Take(1),
            "+" => Siblings(element).Where(other => other < element).TakeLast(1),
            _ => Siblings(element).Where(other => other < element),
        };

        private IEnumerable<int> Ancestors(int element)
        {
            for (var parent = tree[element].Parent; parent >= 0; parent = tree[parent].Parent)
            {
                yield return parent;
            }
        }

        private IEnumerable<int> Siblings(int element) => Enumerable.Range(0, tree.Count).Where(other => tree[other].Parent == tree[element].Parent);

        private bool Matches(Compound compound, int element)
        {
            var source = tree[element].Source;

            return (compound.Type == "*" || source.LocalName == compound.Type)
                && (compound.Class.Length == 0 || source.ClassList.Contains(compound.Class))
                && Matches(compound.Function, element);
        }

        private bool Matches(Function function, int element)
        {
            bool IsListed(int other) => function.Selectors.Any(selector => Matches(selector, other, anchor: -1));

            switch (function.Name)
            {
                case "":
                    return true;
                case "is" or "where":
                    return IsListed(element);
                case "not":
                    return !IsListed(element);
                case "has":
                    return function.Selectors.Any(selector => Enumerable.Range(0, tree.Count).Any(other => Matches(selector, other, element)));
                default:
                    var among = Siblings(element).Where(IsListed).ToList();
                    var place = function.Name == "nth-child" ? among.IndexOf(element) + 1 : among.Count - among.IndexOf(element);

                    return among.Contains(element) && Enumerable.Range(0, 100).Any(n => (function.A * n) + function.B == place);
            }
        }
    }
}
