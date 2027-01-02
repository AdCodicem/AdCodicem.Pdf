using System.Text.Json;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Text.Lines;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>
/// The columns and the rows of tables, held to what Chromium 159 makes of them. Each line of the files has a table, drawn at random, and where Chromium has its
/// cells or how high its rows are. <c>b</c> is what a cell holds: inline blocks by their width, or a block by its height.
/// </summary>
/// <remarks>
/// They are some of the thousands that were compared. Left out are those that differ: mostly where <c>table-layout</c> is <c>fixed</c> and a column and a cell ask for shares, since
/// the column has its own here, as CSS 2.2 says (section 17.5.2.1), and the larger there; and where a cell is narrower than its padding, which it never is here.
/// </remarks>
public sealed class MeasuredTablesTests
{
    [Fact]
    public void Columns_are_as_wide_as_chromium_has_them() => Compare("chromium-table-columns.jsonl", CellsOf);

    [Fact]
    public void Rows_are_as_high_as_chromium_has_them() => Compare("chromium-table-rows.jsonl", RowsOf);

    /// <summary>Whole documents, each element of which is where Chromium has it. The rows and their groups are left out: a border that is shared is a part of them in Chromium.</summary>
    [Fact]
    public void Tables_are_where_chromium_has_them()
    {
        using var lines = new LineBench();
        var wrong = new List<string>();
        var count = 0;

        foreach (var (body, expected) in MeasuredTables.Read())
        {
            var found = MeasuredTables.PlacesIn(LayoutBench.Start + body, lines.Lines);
            count++;

            if (!MeasuredTables.AreSame(found, expected))
            {
                wrong.Add($"{body}\n  {string.Join(", ", found)} here\n  {string.Join(", ", expected)} in Chromium");
            }
        }

        count.Should().BeGreaterThan(200);
        wrong.Should().BeEmpty();
    }

    private static void Compare(string name, Func<JsonElement, IEnumerable<double>> lay)
    {
        using var stream = typeof(MeasuredTablesTests).Assembly.GetManifestResourceStream("AdCodicem.Pdf.Html.Tests.Fixtures." + name)!;
        using var lines = new StreamReader(stream);
        var wrong = new List<string>();
        var count = 0;

        while (lines.ReadLine() is { } line)
        {
            using var read = JsonDocument.Parse(line);
            var expected = read.RootElement.GetProperty("is").EnumerateArray().SelectMany(static one => one.ValueKind == JsonValueKind.Array ? one.EnumerateArray() : Enumerable.Repeat(one, 1))
                .Select(static one => one.GetDouble()).ToList();
            var found = lay(read.RootElement.GetProperty("case")).ToList();
            count++;

            if (found.Count != expected.Count || found.Zip(expected).Any(static pair => Math.Abs(pair.First - pair.Second) > 0.5))
            {
                wrong.Add($"{line} and not {string.Join(' ', found.Select(static one => Math.Round(one, 1)))}");
            }
        }

        count.Should().BePositive();
        wrong.Should().BeEmpty();
    }

    private static IEnumerable<double> CellsOf(JsonElement table)
    {
        var rows = table.GetProperty("rows").EnumerateArray().Select(static row => row.EnumerateArray().ToList()).ToList();
        var count = Math.Max(table.GetProperty("cols").GetArrayLength(), rows.Max(static row => row.Sum(SpanOf)));
        var spacing = LayoutUnit.Of(table.GetProperty("sp").GetInt32());
        var isFixed = table.TryGetProperty("fixed", out _);
        ColumnWidths columns = isFixed ? new FixedColumns(count, spacing, isShare: false) : new AutomaticColumns(count, spacing);
        var at = 0;

        foreach (var column in table.GetProperty("cols").EnumerateArray())
        {
            columns.AddColumns(at++, 1, DemandOf(column, []));
        }

        foreach (var row in isFixed ? rows.Take(1) : rows)
        {
            at = 0;

            foreach (var cell in row)
            {
                columns.AddCell(at, SpanOf(cell), DemandOf(cell.GetProperty("w"), isFixed ? [] : [.. cell.GetProperty("b").EnumerateArray().Select(static one => one.GetInt32())]));
                at += SpanOf(cell);
            }
        }

        var around = LayoutUnit.Of(table.GetProperty("cw").GetInt32());
        var (least, most) = columns.Measure();
        var width = LengthOf(table.GetProperty("tw"), around) ?? LayoutUnit.Shorter(most, around);
        var places = columns.PlacesFor(LayoutUnit.Longer(width, least));

        foreach (var row in rows)
        {
            at = 0;

            foreach (var cell in row)
            {
                yield return places.StartOf(at).Pixels;
                yield return places.WidthOf(at, SpanOf(cell)).Pixels;
                at += SpanOf(cell);
            }
        }
    }

    private static IEnumerable<double> RowsOf(JsonElement table)
    {
        var rows = table.GetProperty("rows").EnumerateArray().ToList();
        var spacing = LayoutUnit.Of(table.GetProperty("sp").GetInt32());
        var sizes = new RowSize[rows.Count];
        var spans = new List<(int Start, int Span, LayoutUnit Height)>();

        for (var index = 0; index < rows.Count; index++)
        {
            var size = Given(default, rows[index].GetProperty("h"));

            foreach (var cell in rows[index].GetProperty("c").EnumerateArray())
            {
                var height = LayoutUnit.Of(cell.GetProperty("b").GetInt32());

                if (SpanOf(cell) == 1)
                {
                    size = Given(size with { Height = LayoutUnit.Longer(size.Height, height) }, cell.GetProperty("h"));
                }
                else
                {
                    size = size with { StartsCells = true };
                    spans.Add((index, Math.Min(SpanOf(cell), rows.Count - index), LayoutUnit.Longer(height, Given(default, cell.GetProperty("h")).Height)));
                }
            }

            sizes[index] = size;
        }

        foreach (var (start, span, height) in spans.OrderBy(static cell => cell.Start + cell.Span).ThenByDescending(static cell => cell.Start))
        {
            RowHeights.Suit(sizes.AsSpan(start, span), LayoutUnit.Of(height.Pixels - (spacing.Pixels * (span - 1))));
        }

        if (LengthOf(table.GetProperty("th"), default) is { } whole)
        {
            RowHeights.Fill(sizes, LayoutUnit.Of(whole.Pixels - (spacing.Pixels * (rows.Count + 1))), LayoutUnit.Of(whole.Pixels - (spacing.Pixels * 2)));
        }

        return sizes.Select(static size => size.Height.Pixels);
    }

    private static RowSize Given(RowSize size, JsonElement length) => length.ValueKind == JsonValueKind.Null
        ? size
        : length[0].GetString() == "%"
            ? size with { Share = Math.Max(size.Share ?? 0, length[1].GetInt32()) }
            : size with { Height = LayoutUnit.Longer(size.Height, LayoutUnit.Of(length[1].GetInt32())), IsGiven = true };

    private static int SpanOf(JsonElement cell) => cell.GetProperty("s").GetInt32();

    private static LayoutUnit? LengthOf(JsonElement length, LayoutUnit whole) => length.ValueKind == JsonValueKind.Null
        ? null
        : LayoutUnit.Of(length[0].GetString() == "%" ? whole.Pixels * length[1].GetInt32() / 100 : length[1].GetInt32());

    private static ColumnDemand DemandOf(JsonElement width, int[] held)
    {
        var least = LayoutUnit.Of(held.DefaultIfEmpty().Max());
        var isGiven = width.ValueKind != JsonValueKind.Null && width[0].GetString() == "px";

        return new ColumnDemand(
            least,
            isGiven ? LayoutUnit.Longer(least, LayoutUnit.Of(width[1].GetInt32())) : LayoutUnit.Of(held.Sum()),
            width.ValueKind != JsonValueKind.Null && !isGiven ? width[1].GetInt32() : null,
            isGiven);
    }
}
