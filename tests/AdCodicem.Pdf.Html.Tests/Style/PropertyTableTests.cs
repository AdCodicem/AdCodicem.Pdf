using System.Text.RegularExpressions;
using AdCodicem.Pdf.CssProperties;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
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

        files.Should().HaveCount(4);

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
        var bench = new StyleBench();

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
                    style[PropertyTable.GrammarOf(id).Id].IsComputed.Should().BeTrue("{0} is computed from {1}", name, text);
                }
            }).Check(Campaign.Properties.WithMaxTest(Math.Max(40, Campaign.Properties.MaxTest / 5)));

        bench.Findings.All.Should().BeEmpty();
    }

    [GeneratedRegex("""
        "([^"\\]|\\.)*"|'([^'\\]|\\.)*'
        """)]
    private static partial Regex Text { get; }

    private static List<(PropertyId Property, DeclaredValue Value)>? Read(PropertyDefinition property, string text)
    {
        using var tokens = CssTokenList.Read(text);
        List<(PropertyId Property, DeclaredValue Value)> values = [];

        return new PropertyReader().TryRead(property, new CssComponentValues(tokens, 0, tokens.Count), "source", values) ? values : null;
    }
}
