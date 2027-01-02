using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What elements look like before any stylesheet says, from the HTML Standard's Rendering section.</summary>
public class UserAgentStylesheetTests
{
    /// <summary>The engine reads all its stylesheets say: what it did not would go untold.</summary>
    [Fact]
    public void The_engine_has_every_declaration_and_selector_of_its_own_stylesheets()
    {
        foreach (var css in new[] { OwnStylesheets.UserAgent, OwnStylesheets.Quirks, OwnStylesheets.Hints })
        {
            new DocumentBench("<!doctype html><p>", css).Findings.All.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("<p id=x>", "margin-top", "16px")]
    [InlineData("<h1 id=x>", "font-size", "32px")]
    [InlineData("<h3 id=x>", "bookmark-level", "3")]
    [InlineData("<b><b id=x>", "font-weight", "900")]
    [InlineData("<a href=x id=x>", "color", "rgb(0, 0, 238)")]
    [InlineData("<a id=x>", "color", "rgb(0, 0, 0)")]
    [InlineData("<p hidden id=x>", "display", "none")]
    [InlineData("<dialog id=x>", "display", "none")]
    [InlineData("<dialog open id=x>", "display", "block")]
    [InlineData("<ul><li><ul id=x>", "list-style-type", "circle")]
    [InlineData("<ul><li><ol><li><ul id=x>", "list-style-type", "square")]
    [InlineData("<ul><li><ul id=x>", "margin-top", "0px")]
    [InlineData("<table><tr><th id=x>", "text-align", "center")]
    [InlineData("<table><tr style='text-align: right'><th id=x>", "text-align", "right")]
    [InlineData("<table><tr align=right><th id=x>", "text-align", "-webkit-right")]
    [InlineData("<table><tr><th id=x style='text-align: start'>", "text-align", "start")]
    [InlineData("<audio id=x>", "display", "none")]
    [InlineData("<audio id=x controls>", "display", "inline")]
    [InlineData("<code id=x>", "font-size", "13px")]
    [InlineData("<code id=x style='font-family: monospace, monospace; font-size: 1em'>", "font-size", "16px")]
    [InlineData("<code id=x style='font-size: 20px'>", "font-size", "20px")]
    [InlineData("<code><span id=x style='font-family: serif'>", "font-size", "16px")]
    [InlineData("<code style='font-size: 2em'><span id=x style='font-family: serif'>", "font-size", "32px")]
    [InlineData("<p style='font-size: 20px'><code id=x>", "font-size", "20px")]
    [InlineData("<p style='font-size: 20px'><code id=x style='font-size: 50%'>", "font-size", "10px")]
    [InlineData("<p style='font-size: large'><code id=x>", "font-size", "16px")]
    [InlineData("<p style='font-size: larger'><code id=x>", "font-size", "15.6px")]
    [InlineData("<p style='font-size: larger'><code><code id=x>", "font-size", "15.6px")]
    public void An_element_looks_as_the_standard_suggests(string html, string property, string expected) =>
        new DocumentBench($"<!doctype html>{html}").ValueOf("x", property).Should().Be(expected);

    [Theory]
    [InlineData("<font size=5><table id=x>", "font-size", "16px")]
    [InlineData("<ul><li id=x>", "list-style-position", "outside")]
    [InlineData("<li id=x>", "list-style-position", "inside")]
    [InlineData("<form id=x>", "margin-bottom", "16px")]
    [InlineData("<img id=x align=left>", "margin-right", "3px")]
    [InlineData("<img id=x align=right>", "margin-left", "3px")]
    [InlineData("<img id=x align=right hspace=2>", "margin-left", "2px")]
    [InlineData("<center><table id=x>", "text-align", "start")]
    [InlineData("<code><font size=1><b id=x>", "font-size", "9px")]
    [InlineData("<code><font size=2><b id=x>", "font-size", "10px")]
    [InlineData("<code><font size=3><b id=x>", "font-size", "13px")]
    [InlineData("<code><font size=7><b id=x>", "font-size", "40px")]
    [InlineData("<font size=1><b id=x>", "font-size", "10px")]
    public void In_quirks_mode_some_look_otherwise(string html, string property, string expected) =>
        new DocumentBench(html).ValueOf("x", property).Should().Be(expected);
}
