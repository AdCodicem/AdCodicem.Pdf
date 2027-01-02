using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>
/// Keeps room in the margins of the pages for how many pages there are in the document, or in the group a page is in: it is known once the last is written, and then
/// laid out (ADR 39).
/// </summary>
/// <remarks>What is kept for a group is let go of as the group ends. A page that is in none is in the document, which is around all groups.</remarks>
/// <param name="digits">How many digits there is room for (<see cref="PdfRenderOptions.ReservedCounterDigits"/>).</param>
/// <param name="blocks">What lays out the number.</param>
/// <param name="styles">Gives the style of what has no element.</param>
/// <param name="root">The root of the document, which the number is said to be of.</param>
/// <param name="findings">Receives a number there is no room for.</param>
/// <param name="locate">Gives where an element is.</param>
internal sealed class PageTotals(int digits, BlockLayout blocks, IBoxStyles styles, BoxSource root, RenderFindings findings, Func<IElement, HtmlLocation> locate)
{
    private readonly Dictionary<Look, PageTotal> _rooms = [];

    /// <summary>The rooms that a number was wider than.</summary>
    private readonly HashSet<BlockBox> _narrow = new(ReferenceEqualityComparer.Instance);

    /// <summary>The document, and then the groups the page is in, one in another.</summary>
    private readonly List<Pages> _around = [new Pages(First: 1)];

    private List<EndedTotal> _ended = [];
    private readonly InlineContentBuilder _lines = new();

    /// <summary>Starts a page: the groups it is not in have ended. Each is started once, in their order.</summary>
    /// <param name="page">What it is.</param>
    internal void Start(PageTraits page)
    {
        var (groups, same) = (page.Groups, 0);

        // The first page of a group, and how many are around it, say which it is. One that starts under another, on its only page, is taken for it.
        while (same < groups.Count && same + 1 < _around.Count && _around[same + 1].First == FirstOf(groups[same]))
        {
            same++;
        }

        End(same + 1, page.Number - 1);

        for (; same < groups.Count; same++)
        {
            _around.Add(new Pages(FirstOf(groups[same])));
        }

        int FirstOf(PageGroupPlace group) => page.Number - group.Place + 1;
    }

    /// <summary>Ends the document: no page is left to start.</summary>
    /// <param name="count">How many there are.</param>
    internal void End(int count) => End(around: 0, count);

    /// <summary>Gives the numbers that are known since this was asked last, in the order room was asked for them.</summary>
    /// <returns>The numbers.</returns>
    internal IReadOnlyList<EndedTotal> TakeEnded()
    {
        if (_ended.Count == 0)
        {
            return [];
        }

        var ended = _ended;
        _ended = [];

        return ended;
    }

    /// <summary>Keeps room for the number, in a line. Those that look the same are one, on however many pages of the document or of a group they are.</summary>
    /// <param name="box">Its place.</param>
    /// <param name="generated">What writes counters, and counts what that takes.</param>
    /// <returns>The box of that room.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal PageTotalBox Reserve(PageCounterBox box, GeneratedContent generated)
    {
        var style = box.Style;
        var counter = generated.StyleOf(box.Counter.Arguments);

        // What is not inherited is the same for all: nothing has asked for it.
        var look = new Look(style[StyleGroupId.Font], style[StyleGroupId.Text], counter, box.Source.Language);

        var pages = GeneratedContent.IsOfGroup(box.Counter) ? _around[^1] : _around[0];

        if (pages.Totals.TryGetValue(look, out var total))
        {
            return new PageTotalBox(style, box.Source, total);
        }

        if (!_rooms.TryGetValue(look, out var room))
        {
            // It is kept to the end, and the element that asks for it is not.
            var source = new BoxSource(root.Element, box.Source.Language);
            _rooms.Add(look, room = new PageTotal(WidestOf(style, counter, source, generated), LetterOf(generated.TextOf(counter, 1, root.Element)), counter, locate(box.Source.Element)));
        }

        // Measured once, whatever there are of groups: what is drawn of it is one for each.
        total = room with { };
        pages.Totals.Add(look, total);
        pages.InOrder.Add(total);

        return new PageTotalBox(style, box.Source, total);
    }

    /// <summary>Lays out the number in the room that was kept for it.</summary>
    /// <param name="ended">That room, and how many pages there are.</param>
    /// <param name="generated">What writes counters, and counts what that takes.</param>
    /// <returns>The number, and how it is put there.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal FilledTotal Fill(EndedTotal ended, GeneratedContent generated)
    {
        var (total, count) = ended;
        var (style, room) = (total.Reserved.Style, WidthOf(total.Reserved));
        var block = BlockOf(generated.TextOf(total.Counter, count, root.Element), style, total.Reserved.Source);
        var width = WidthOf(block);
        var fragment = blocks.LayOutAlone(block, new ContainingBlock(width, Height: null, style.IsRightToLeft));

        if (width > room)
        {
            if (_narrow.Add(total.Reserved))
            {
                findings.Record(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCode.LayoutReservedWidthExceeded,
                    string.Create(CultureInfo.InvariantCulture, $"The number of the pages, {count}, is wider than the {digits} digits it was given room for before it was known: it is narrowed to fit. PdfRenderOptions.ReservedCounterDigits gives more."),
                    total.Location);
            }

            return new FilledTotal(fragment, LayoutUnit.Zero, room.Pixels / width.Pixels);
        }

        var left = room - width;

        return new FilledTotal(fragment, style.Text.TextAlign switch
        {
            Keyword.Center or Keyword.WebkitCenter => new LayoutUnit(left.Count / 2),
            Keyword.Right or Keyword.WebkitRight => left,
            Keyword.Start or Keyword.Justify when style.IsRightToLeft => left,
            Keyword.End when !style.IsRightToLeft => left,
            _ => LayoutUnit.Zero,
        }, Scale: 1);
    }

    /// <summary>Ends the groups from one on, whose last page is known.</summary>
    private void End(int around, int last)
    {
        foreach (var pages in _around[around..])
        {
            _ended.AddRange(pages.InOrder.Select(total => new EndedTotal(total, last - pages.First + 1)));
        }

        _around.RemoveRange(around, _around.Count - around);
    }

    /// <summary>Gives the widest number of so many times one digit, of those of a counter style.</summary>
    private BlockBox WidestOf(ComputedStyle style, CounterStyle counter, BoxSource source, GeneratedContent generated)
    {
        var widest = BlockOf(string.Empty, style, source);

        for (var digit = 0; digit <= 9; digit++)
        {
            var text = generated.TextOf(counter, digit, root.Element);

            // As many times as it is there are as many to measure.
            if (generated.TakeAgain((long)text.Length * digits, root.Element))
            {
                var block = BlockOf(string.Concat(Enumerable.Repeat(text, digits)), style, source);
                widest = WidthOf(block) > WidthOf(widest) ? block : widest;
            }
        }

        return widest;
    }

    /// <summary>Gives the first letter or digit of a number, which there may be none of.</summary>
    private static char LetterOf(string number)
    {
        foreach (var letter in number)
        {
            if (char.IsLetter(letter) || char.IsNumber(letter))
            {
                return letter;
            }
        }

        return '0';
    }

    private LayoutUnit WidthOf(BlockBox block) => blocks.SizesOf(block, height: null).Most;

    private BlockBox BlockOf(string text, ComputedStyle style, BoxSource source)
    {
        _lines.Add(text, style, source);

        return new BlockBox(styles.AnonymousIn(style), source, BlockKind.Root, _lines.Finish(style, DecoratedStyle.In(style, outer: null), style.Box.UnicodeBidi, isFirst: false));
    }

    /// <summary>Pages whose number is asked for: those of the document, or of a group.</summary>
    /// <param name="First">The number of the first.</param>
    private sealed record Pages(int First)
    {
        /// <summary>Gets the room kept for how many there are.</summary>
        internal Dictionary<Look, PageTotal> Totals { get; } = [];

        /// <summary>Gets the same, in the order it was asked for.</summary>
        internal List<PageTotal> InOrder { get; } = [];
    }

    /// <summary>What two numbers that are drawn alike have in common.</summary>
    private readonly record struct Look(StyleGroup Font, StyleGroup Text, CounterStyle Counter, string Language);
}

/// <summary>The room kept for how many pages there are.</summary>
/// <param name="Reserved">The widest number there is room for.</param>
/// <param name="Letter">What stands for the number in the text it is in, before it is known: lines end beside it, and are ordered, as they are beside what it is written with.</param>
/// <param name="Counter">How the number is written.</param>
/// <param name="Location">What asked for it first.</param>
internal sealed record PageTotal(BlockBox Reserved, char Letter, CounterStyle Counter, HtmlLocation Location);

/// <summary>How many pages there are, once it is known.</summary>
/// <param name="Total">The room kept for it.</param>
/// <param name="Count">The number.</param>
internal readonly record struct EndedTotal(PageTotal Total, int Count);

/// <summary>How many pages there are, laid out.</summary>
/// <param name="Fragment">The number.</param>
/// <param name="Left">Where it starts, from the left of the room it has.</param>
/// <param name="Scale">What its widths are multiplied by, for it to fit there.</param>
internal readonly record struct FilledTotal(Fragment Fragment, LayoutUnit Left, double Scale);
