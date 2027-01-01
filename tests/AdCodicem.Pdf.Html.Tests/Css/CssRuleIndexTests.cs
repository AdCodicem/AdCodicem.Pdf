using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Which rules the index gives an element.</summary>
public class CssRuleIndexTests
{
    [Theory]
    [InlineData("<!DOCTYPE html>", "1 2 3 4 5 6 7 9 11 14")]
    [InlineData("", "1 2 3 4 5 6 7 9 10 11 12 14")]
    public void An_element_has_the_rules_of_its_id_its_classes_its_type_its_attributes_and_the_others(string doctype, string rules)
    {
        var bed = new SelectorBed(doctype + "<p id=Id class='One two Two two' title=t lang=fr>");
        string[] selectors =
        [
            "b", "p", "#Id", ".One", ".two", ".Two", "[title]", "*", "#other, .other, i, [other], div *", ":lang(fr)", ".ONE", "P.two[title]:not(b)", "#ID", "[Title=x]", "[TITLE]",
        ];
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);

        for (var rule = 0; rule < selectors.Length; rule++)
        {
            bed.Parse(selectors[rule])!.ForEach(selector => index.Add(selector, rule));
        }

        var matches = new List<CssMatch>();
        index.Match(bed.Matcher(), bed.Tree.Count - 1, matches);

        matches.Select(match => match.Rule).Order().Should().OnlyHaveUniqueItems().And.Equal(rules.Split(' ').Select(int.Parse));
    }

    [Theory]
    [InlineData("<!DOCTYPE html>")]
    [InlineData("")]
    public void An_element_of_svg_has_the_rules_of_its_name_as_it_is_written_and_of_its_attributes(string doctype)
    {
        var bed = new SelectorBed(doctype + "<svg><linearGradient xlink:href=x viewBox=y>");
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        string[] selectors = ["linearGradient", "lineargradient", "[viewBox]", "[viewbox]", "[href]", "[*|href]"];

        for (var rule = 0; rule < selectors.Length; rule++)
        {
            bed.Parse(selectors[rule])!.ForEach(selector => index.Add(selector, rule));
        }

        var matches = new List<CssMatch>();
        index.Match(bed.Matcher(), bed.Tree.Count - 1, matches);

        matches.Select(match => match.Rule).Order().Should().Equal(0, 2, 5);
    }

    [Fact]
    public void Rules_read_one_after_the_other_take_memory_in_proportion()
    {
        var bed = new SelectorBed("<p>");
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        var allocated = 0L;

        for (var rule = 0; rule < 5_000; rule++)
        {
            var selector = bed.Parse($".c{rule}")![0];
            var before = GC.GetAllocatedBytesForCurrentThread();
            index.Add(selector, rule);
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        allocated.Should().BeLessThan(2_000_000, "the names known grow with each");
    }

    [Fact]
    public void A_match_says_how_specific_it_is_and_the_part_it_is_of()
    {
        var bed = new SelectorBed("<p class=a>");
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Parse("p.a::before, body p")!.ForEach(selector => index.Add(selector, 4));
        var matches = new List<CssMatch>();

        index.Match(bed.Matcher(), bed.Tree.Count - 1, matches);

        matches.Should().BeEquivalentTo([
            new CssMatch(4, bed.Selectors[0].Specificity, CssPseudoElement.Before),
            new CssMatch(4, CssSpecificity.Type + CssSpecificity.Type, CssPseudoElement.None),
        ]);
    }
}
