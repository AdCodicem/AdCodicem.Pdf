using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Tables made to take the time or the memory of a render, with the limits as they are by default. They are measured alone, as the stylesheets of <see cref="HostileCssTests"/> are.</summary>
[Collection(nameof(HostileCssTests))]
public class HostileTableTests
{
    private const int Length = 150_000;
    private const string Collapsed = "<table border style=border-collapse:collapse>";

    /// <summary>A name, the document, and the code of the guard that is reached, where there is one.</summary>
    public static TheoryData<string, string, string?> Tables => new()
    {
        { "cells that go through every row", $"<table><tr>{Repeat("<td rowspan=65534>", Length / 2)}{Repeat("<tr>", Length / 2)}", "limit.nodes" },
        { "many tables of columns with nothing in them, whose borders are shared", Repeat($"{Collapsed}<col span=1000><td></table>", Length), "limit.nodes" },
        { "the same, with borders they share", $"{Collapsed}<tr>{Repeat("<td rowspan=65534>", Length / 2)}{Repeat("<tr>", Length / 2)}", "limit.nodes" },
        { "the same, one column in two", $"<style>tr{{border:1px solid}}</style>{Collapsed}<tr>{Repeat("<td rowspan=65534><td>", Length / 2)}{Repeat("<tr>", Length / 2)}", "limit.nodes" },
        { "a cell from each row to the last", $"{Collapsed}{Repeat("<tr><td rowspan=65534>", Length)}", "limit.nodes" },
        { "columns with a border and nothing in them", $"{Collapsed}{Repeat("<col span=1000 style='border:1px solid'>", 400)}{Repeat("<tr>", Length)}", "limit.nodes" },
        { "wide cells over those of the rows above, and columns with a border", $"{Collapsed}{Repeat("<col span=1000 style='border:1px solid'>", 400)}{string.Concat(Enumerable.Range(0, 11).Select(static index => $"<tr><td colspan={12 - index}><td colspan=1000 rowspan=65534>"))}{Repeat("<tr>", Length)}", "limit.nodes" },
        { "a wide row over narrow ones", $"{Collapsed}<tr>{Repeat("<td>", 40_000)}{Repeat("<tr><td>", Length)}", null },
        { "a row with a cell in each of many columns", $"<table><tr>{Repeat("<td>", Length)}", "limit.table-columns" },
        { "many tables of a wide cell each", Repeat("<table><td colspan=1000></table>", Length), null },
        { "many tables of wide columns", Repeat("<table><col span=1000 width=1><td></table>", Length), null },
        { "cells over columns in every way", $"<table>{string.Concat(Enumerable.Range(0, Length / 40).Select(static index => $"<tr><td colspan={1 + (index % 997)}><td colspan={1000 - (index % 991)}>"))}", null },
        { "rows that one cell holds together over many pages", $"{Collapsed}<tr><td rowspan=65534>a<td>b{Repeat("<tr><td>a", Length)}", null },
        { "captions", $"<table>{Repeat("<caption>a", 2 * Length)}<tr><td>x</table>", null },
        { "a table with a height on pages of two widths", $"<style>@page:left{{margin-left:100px}}</style><table style=height:10px;width:100%>{Repeat("<tr><td>a<td>b", Length)}", null },
        { "tables in tables, each as high as it is asked to be", $"{Repeat("<table style=height:9999px><tr><td>", 35 * 160)}a", "limit.box-depth" },
        { "tables in tables, each with a height, and much in the last", $"{Repeat("<table style=height:999px><tr><td>", 34 * 100)}{Repeat("<p>a</p>", Length)}", null },
        { "tables in tables, each in a line", $"{Repeat("<table style=display:inline-table><tr><td>", 42 * 160)}a", "limit.box-depth" },
        { "tables in tables, each beside a float", $"{Repeat("<div style=float:left;width:1px;height:9px></div><table><tr><td>", 64 * 160)}a", "limit.box-depth" },
        { "tables in tables, each with a height and a box that its cell contains", $"{Repeat("<table style=height:9999px><tr><td style=position:relative><i style=position:absolute;bottom:0>a</i>", 97 * 160)}a", "limit.box-depth" },
        { "tables in tables, each out of the flow", $"{Repeat("<table style=position:absolute><tr><td style=position:relative>", 62 * 160)}a", "limit.box-depth" },
        { "boxes that no cell contains, tables in tables", $"{Repeat("<table><tr><td>", 15 * 100)}{Repeat("<b style=position:absolute></b>", 10 * Length)}", null },
        { "boxes out of the flow among the cells", $"<div style=display:table>{Repeat("<b style=position:absolute></b><u style=display:table-row></u>", 10 * Length)}</div>", null },
        { "cells that float", $"<table>{Repeat("<tr><td style=float:left>a<td style=position:relative>b", 5 * Length)}", null },
    };

    [Theory]
    [MemberData(nameof(Tables))]
    public async Task Hostile_tables_end_in_a_render_or_a_guard(string name, string html, string? code)
    {
        using var cost = RenderCost.Start();

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"<!DOCTYPE html>{html}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.PageCount.Should().BePositive();
        result.Report.Findings.Select(static finding => finding.Code.Value).Distinct().Where(static one => one.StartsWith("limit.", StringComparison.Ordinal)).Should().Equal(code is null ? [] : [code], "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {cost.Time.TotalMilliseconds:F0} ms, {cost.Allocated >> 20} MB");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(15), "of {0}", name);
        cost.Allocated.Should().BeLessThan(2L << 30, "of {0}", name);
    }

    /// <summary>A document may have as many tables as it likes: each limit is reported at the first that reaches it.</summary>
    [Theory]
    [InlineData("<table><tr><td><td><td></table><table><tr><td><td><td></table>", 2, "limit.table-columns")]
    [InlineData("<table><tr><td rowspan=9><td rowspan=9><td rowspan=9><td rowspan=9><td rowspan=9><td rowspan=9><td rowspan=9><td rowspan=9><tr><tr><tr><tr><tr></table><table><tr><td rowspan=9><tr></table>", 9, "limit.nodes")]
    public async Task What_a_table_has_too_much_of_is_reported_once_for_a_document(string tables, int columns, string code)
    {
        var options = PdfRenderOptions.Default with { Limits = PdfRenderLimits.Default with { MaxTableColumns = columns, MaxNodes = 36 } };

        var result = await new PdfRenderer(options: options).RenderAsync(HtmlSource.FromText($"<!DOCTYPE html>{tables}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.Report.Findings.Where(finding => finding.Code.Value.StartsWith("limit.", StringComparison.Ordinal)).Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(finding => finding.Code.Value == code && finding.Count == 1);
    }

    private static string Repeat(string text, int length) => string.Concat(Enumerable.Repeat(text, length / text.Length));
}
