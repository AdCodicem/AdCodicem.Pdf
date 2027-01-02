using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>Writes boxes as a test reads them: <c>div[p["text"] ()[b("bold")]]</c>, a <c>*</c> before what makes a formatting context of its own, <c>()</c> for a block of no element.</summary>
internal static class BoxTree
{
    internal static string Write(Box box) => box switch
    {
        ReplacedBox => $"<{box.Source.Element.LocalName}>",
        PageCounterBox page => $"<{page.Counter}>",
        PageTotalBox => "N",
        BlockBox { Kind: BlockKind.Anonymous } block => $"(){Write(block.Content)}",
        BlockBox block => $"{(block.Kind == BlockKind.Root ? "*" : "")}{NameOf(block.Source)}{(block.Marker is { } marker ? $"<{Write(marker.Content)[1..^1]}>" : "")}{Write(block.Content)}",
    };

    internal static string Write(BlockContent content) => content switch
    {
        BlockChildren children => $"[{string.Join(' ', children.Select(Write))}]",
        InlineContent lines => $"[{Write(lines)}]",
        TableGrid grid => string.Concat(grid.Groups.Select(group => $"({string.Join(' ', grid.Rows.Skip(group.Start).Take(group.Count).Select(Write))})")),
        TableBand => "",
        null => "?",
    };

    /// <summary>Writes a row as its cells, each after its column and what it takes: <c>{0+2x3 td["text"]}</c>.</summary>
    private static string Write(TableRow row) => $"{{{string.Join(' ', row.Cells.Select(cell => $"{cell.Column}{(cell.Columns * cell.Rows == 1 ? "" : $"+{cell.Columns}x{cell.Rows}")} {Write(cell.Box)[1..]}"))}}}";

    internal static string Write(InlineContent content)
    {
        var open = 0;
        var text = "";

        for (var level = content.Around; level is not null; level = level.Outer)
        {
            text = $"…{NameOf(level.Box.Source)}({text}";
            open++;
        }

        foreach (var item in content.Items)
        {
            switch (item)
            {
                case InlineStart start:
                    text += $"{NameOf(start.Box.Source)}(";
                    open++;
                    break;
                case InlineEnd:
                    text += ")";
                    open--;
                    break;
                case InlineText part:
                    text += $"\"{content.Text.Substring(part.Start, part.Length).Replace("\n", "\\n", StringComparison.Ordinal)}\"";
                    break;
                case InlineAtomic atomic:
                    content.Text[atomic.Start].Should().Be(InlineContent.Object);
                    text += Write(atomic.Box);
                    break;
                case InlineAside aside:
                    text += $"<{Write(aside.Box)}>";
                    break;
                case InlineClear clear:
                    text += $"<clear {clear.Sides}>";
                    break;
            }
        }

        return text + string.Concat(Enumerable.Repeat("…)", open));
    }

    private static string NameOf(BoxSource source) => source.Element.LocalName + source.Part switch
    {
        CssPseudoElement.Before => "::before",
        CssPseudoElement.After => "::after",
        CssPseudoElement.Marker => "::marker",
        CssPseudoElement.BeforeMarker => "::before::marker",
        CssPseudoElement.AfterMarker => "::after::marker",
        _ => "",
    };
}
