using System.Reflection;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.CssProperties;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>The property table, and every value its own grammars say there is.</summary>
public partial class PropertyTableTests
{
    public static TheoryData<string> Names => [.. PropertyTable.All.Select(property => property.Name).Where(name => name != "all").Order(StringComparer.Ordinal)];

    [Fact]
    public void The_committed_table_is_what_the_generator_writes()
    {
        var files = Generator.Generate(Generator.FindRepository(AppContext.BaseDirectory));

        files.Should().HaveCount(6);

        foreach (var (path, text) in files)
        {
            (File.ReadAllText(path).ReplaceLineEndings("\n") == text).Should().BeTrue(
                $"{Path.GetFileName(path)} is what `dotnet run --project tools/AdCodicem.Pdf.CssProperties -- generate` writes");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_property_takes_every_value_of_its_grammar_and_reads_back_what_it_writes(string name)
    {
        var property = PropertyTable.Find(name)!;
        var bench = new StyleBench(isOfPage: property is LonghandProperty { Group: StyleGroupId.Sheet });

        Prop.ForAll(
            Gen.Choose(int.MinValue, int.MaxValue).ToArbitrary(),
            seed =>
            {
                var text = new GrammarSampler(new Random(seed)).Sample(property.GrammarTextOf());

                if (name is "grid" or "grid-template" or "grid-template-areas")
                {
                    // Not every text is a row of areas, nor every two rows a grid.
                    text = Text.Replace(text, "\"a b\"");
                }

                if (name == "flex" && text.StartsWith("0 ", StringComparison.Ordinal))
                {
                    // A zero without a unit is a factor, and no basis (CSS Flexbox 1, section 7.1.1).
                    return;
                }

                var values = Read(property, text);
                values.Should().NotBeNull("{0} takes {1}", name, text);

                foreach (var (id, declared) in values!)
                {
                    if (declared is not StyleValue value)
                    {
                        throw new InvalidOperationException($"{text} is no value of its own.");
                    }

                    var longhand = PropertyTable.GrammarOf(id);
                    var written = value.ToString();
                    var again = Read(longhand, written);
                    again.Should().NotBeNull("{0} writes {1} as {2} for {3}", name, text, written, longhand.Name);
                    (again![0].Value is StyleValue same && same.Equals(value)).Should().BeTrue("{0} writes {1} as {2} for {3}", name, text, written, longhand.Name);
                }

                var style = bench.Resolve($"{name}:{text}");

                foreach (var (id, _) in values)
                {
                    var longhand = PropertyTable.GrammarOf(id);
                    style[longhand.Id].IsComputed.Should().BeTrue("{0} is computed from {1}", name, text);
                    ((Action)(() => ReadTyped(style, longhand))).Should().NotThrow("{0} is read from {1}", name, text);
                }
            }).Check(Campaign.Properties.WithMaxTest(Math.Max(40, Campaign.Properties.MaxTest / 5)));

        bench.Findings.All.Should().BeEmpty();
    }

    [GeneratedRegex("""
        "([^"\\]|\\.)*"|'([^'\\]|\\.)*'
        """)]
    private static partial Regex Text { get; }

    /// <summary>Reads a property as the layout does, in the type the table gives it: a number, a length, a keyword.</summary>
    private static void ReadTyped(ComputedStyle style, LonghandProperty property)
    {
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DoNotWrapExceptions;
        var group = typeof(ComputedStyle).GetProperty(property.Group.ToString(), Internal)!.GetValue(style, Internal, null, null, null)!;
        group.GetType().GetProperty(property.Id.ToString(), Internal)!.GetValue(group, Internal, null, null, null).Should().NotBeNull();
    }

    private static List<(PropertyId Property, DeclaredValue Value)>? Read(PropertyDefinition property, string text)
    {
        using var tokens = CssTokenList.Read(text);
        List<(PropertyId Property, DeclaredValue Value)> values = [];

        return new PropertyReader().TryRead(property, new CssComponentValues(tokens, 0, tokens.Count), "source", values) ? values : null;
    }

    /// <summary>The grammars are the engine's own: one that is written wrong stops the tests, and not a render.</summary>
    [Theory]
    [InlineData("auto ]")]
    [InlineData("[ auto")]
    [InlineData("nosuchkeyword")]
    [InlineData("<length")]
    [InlineData("<nosuchtype>")]
    [InlineData("auto{2")]
    public void A_grammar_written_wrong_is_refused(string grammar) => ((Action)(() => GrammarCompiler.Compile(grammar))).Should().Throw<InvalidOperationException>();

    [Theory]
    [InlineData("<'color'>", "red", "rgb(255, 0, 0)")]
    [InlineData("<'flex-flow'>", "wrap", "wrap")]
    [InlineData("auto?", "red", null)]
    [InlineData("<color>", "", null)]
    public void A_grammar_reads_what_it_takes_and_nothing_else(string grammar, string text, string? expected)
    {
        using var tree = CssParser.ParseDeclarations($"a: {text}", new CssSource("a"), new CssFindings());
        var reader = new ValueReader();
        reader.Start(tree.ValueOf(tree[0]), "a");

        (reader.Read(GrammarCompiler.Compile(grammar))?.ToString()).Should().Be(expected);
    }

    [Fact]
    public void A_grammar_of_a_property_that_is_not_there_reads_nothing()
    {
        using var tree = CssParser.ParseDeclarations("a: b", new CssSource("a"), new CssFindings());
        var reader = new ValueReader();
        reader.Start(tree.ValueOf(tree[0]), "a");

        ((Action)(() => reader.Read(GrammarCompiler.Compile("<'nosuchproperty'>")))).Should().Throw<InvalidOperationException>();
        reader.ReadAnyIdent().Should().BeTrue();
        reader.ReadAnyIdent().Should().BeFalse();
        reader.ReadColor().Should().BeFalse();
    }
}
