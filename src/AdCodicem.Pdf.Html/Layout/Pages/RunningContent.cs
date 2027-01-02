using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Follows the named strings and the running elements of a document from page to page (CSS GCPM 3, section 1).</summary>
/// <remarks>
/// It reads pages that are laid out, each once and in their order, so that no break taken back has to be undone here. It keeps the values there are, and no more
/// for a document of more pages.
/// </remarks>
internal sealed class RunningContent
{
    private readonly Dictionary<string, PageValues<NamedString>> _strings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PageValues<RunningElement>> _elements = new(StringComparer.Ordinal);

    /// <summary>The values the last page read gives.</summary>
    private readonly Queue<PageValues> _ofPage = [];

    private int _page;

    /// <summary>Whether all that is read of the page so far only holds what comes next.</summary>
    private bool _isFirst;

    /// <summary>Where the lines that go on on the next page stopped: the next of their assignments, and the place in their text. One block at most has such lines.</summary>
    private (int Mark, int Start) _lines;

    /// <summary>What is left to come to of the one thing that is cut across pages, each with its place in the document: from the top down, for cells are side by side.</summary>
    private Queue<(Met Met, int Place)> _cut = [];

    /// <summary>Reads a page.</summary>
    /// <param name="root">What of the document is on it; null where nothing is.</param>
    /// <param name="counters">Gives the text of a counter of that page.</param>
    internal void Read(PlacedFragment? root, Func<FunctionValue, string> counters)
    {
        _page++;
        _isFirst = true;

        while (_ofPage.TryDequeue(out var values))
        {
            values.EndPage();
        }

        if (root is not { } placed)
        {
            return;
        }

        foreach (var (assignment, isFirst, _) in MetIn(placed))
        {
            switch (assignment)
            {
                case NamedString named:
                    named.Parts = [.. named.Parts.Select(part => part is FunctionValue counter && !GeneratedContent.IsOfAllPages(counter) ? counters(counter) : part)];
                    Assign(_strings, named, isFirst);
                    break;
                case RunningElement element:
                    Assign(_elements, element, isFirst);
                    break;
            }
        }
    }

    /// <summary>Gives a named string as the page has it.</summary>
    /// <param name="asked">What <c>string()</c> is given: a name, and which of its values.</param>
    /// <returns>The text; empty where there is none.</returns>
    internal IReadOnlyList<StringPart> StringOf(StyleValue asked) => ValueOf(_strings, asked)?.Parts ?? [];

    /// <summary>Gives a running element as the page has it.</summary>
    /// <param name="asked">What <c>element()</c> is given: a name, and which of its values.</param>
    /// <returns>The element; null where there is none.</returns>
    internal RunningElement? ElementOf(StyleValue asked) => ValueOf(_elements, asked);

    private void Assign<T>(Dictionary<string, PageValues<T>> values, T value, bool isFirst)
        where T : PageAssignment
    {
        if (!values.TryGetValue(value.Name, out var state))
        {
            values.Add(value.Name, state = new PageValues<T>());
        }

        if (state.Page != _page)
        {
            (state.Page, state.Entry, state.First, state.IsAtStart) = (_page, state.Last, value, isFirst);
            _ofPage.Enqueue(state);
        }

        state.Last = value;
    }

    private T? ValueOf<T>(Dictionary<string, PageValues<T>> values, StyleValue asked)
        where T : PageAssignment
    {
        var (name, which) = asked is ListValue { Items: [IdentValue one, KeywordValue { Keyword: var keyword }] } ? (one, keyword) : ((IdentValue)asked, Keyword.First);

        if (!values.TryGetValue(name.Name, out var state))
        {
            return null;
        }

        if (state.Page != _page)
        {
            return state.Last;
        }

        return which switch
        {
            Keyword.Last => state.Last,
            Keyword.Start => state.IsAtStart ? state.First : state.Entry,
            Keyword.FirstExcept => null,
            _ => state.First,
        };
    }

    /// <summary>Gives what is assigned in a fragment, in the order of the document. It keeps its own stack: boxes are as deep as the limit has them.</summary>
    private IEnumerable<Met> MetIn(PlacedFragment root)
    {
        var open = new Stack<(Fragment Of, LayoutUnit Top, int Next, bool WasFirst)>();
        var (placed, top) = (root, root.Top);

        while (true)
        {
            switch (placed.Fragment)
            {
                case BoxFragment box:
                    if (box.HasStart)
                    {
                        foreach (var assignment in box.Box.Starts)
                        {
                            yield return new Met(assignment, _isFirst, top);
                        }
                    }

                    open.Push((box, top, 0, _isFirst));

                    if (box.Box is BlockBox { Content: InlineContent { Marks.Count: > 0 } content })
                    {
                        foreach (var met in MetInLines(box, content, top))
                        {
                            yield return met;
                        }
                    }

                    break;

                // The rows of a table, one cell after the other.
                case BandFragment band:
                    open.Push((band, top, 0, _isFirst));
                    break;

                case CutFragment cut:
                    if (cut.HasStart)
                    {
                        _cut = new Queue<(Met Met, int Place)>(MetIn(new PlacedFragment(default, default, cut.Whole)).Select(static (met, place) => (met, place)).OrderBy(static one => one.met.Top.Count));
                    }

                    var shown = new List<(Met Met, int Place)>();

                    while (_cut.TryPeek(out var next) && (cut.HasEnd || next.Met.Top < cut.From + cut.Height))
                    {
                        shown.Add(_cut.Dequeue());
                    }

                    foreach (var (met, _) in shown.OrderBy(static one => one.Place))
                    {
                        yield return met with { Top = top + met.Top - cut.From };
                    }

                    _isFirst = false;
                    break;

                case LineFragment:
                    _isFirst = false;
                    break;
            }

            // To the next that is in a box still open.
            while (true)
            {
                if (!open.TryPop(out var around))
                {
                    yield break;
                }

                if (around.Next < around.Of.Children.Count)
                {
                    placed = around.Of.Children[around.Next];
                    open.Push(around with { Next = around.Next + 1 });

                    // The marker beside a list item comes before nothing that is in it.
                    if (placed.Fragment is BoxFragment { Box: BlockBox marker } && around.Of is BoxFragment { Box: BlockBox item } && marker == item.Marker)
                    {
                        continue;
                    }

                    top = around.Top + placed.Top;
                    break;
                }

                if (around.Of is not BoxFragment ended)
                {
                    continue;
                }

                _isFirst = !BoxOpening.Applies(ended.Box) && around.WasFirst;

                if (ended.HasEnd)
                {
                    foreach (var assignment in ended.Box.Ends)
                    {
                        yield return new Met(assignment, _isFirst, around.Top + ended.Height);
                    }
                }
            }
        }
    }

    private IEnumerable<Met> MetInLines(BoxFragment box, InlineContent content, LayoutUnit top)
    {
        var (mark, start) = box.HasStart ? default : _lines;
        var end = top;

        foreach (var placed in box.Children)
        {
            var line = placed.Fragment switch
            {
                LineFragment whole => whole,
                CutFragment { HasStart: true, Whole: LineFragment whole } => whole,
                _ => null,
            };

            if (line is null)
            {
                // What is left of a line that the page before cut comes first; the marker beside a list item does not.
                _isFirst &= placed.Fragment is not CutFragment;
                continue;
            }

            for (; mark < content.Marks.Count && content.Marks[mark].Start < line.Next.Text; mark++)
            {
                yield return new Met(content.Marks[mark].Assignment, _isFirst && content.Marks[mark].Start == start, top + placed.Top);
            }

            (start, end, _isFirst) = (line.Next.Text, top + placed.Top, false);
        }

        if (!box.HasEnd)
        {
            _lines = (mark, start);

            yield break;
        }

        // What comes after the last letter is on the line that has it.
        for (; mark < content.Marks.Count; mark++)
        {
            yield return new Met(content.Marks[mark].Assignment, _isFirst, end);
        }
    }

    /// <summary>An assignment that is come to.</summary>
    /// <param name="Assignment">The assignment.</param>
    /// <param name="IsFirst">Whether nothing but what it is in comes before it on the page.</param>
    /// <param name="Top">Where it is, from the top of what is read.</param>
    private readonly record struct Met(PageAssignment Assignment, bool IsFirst, LayoutUnit Top);

    /// <summary>The values of a name on the last page that gives it one.</summary>
    private abstract class PageValues
    {
        /// <summary>Lets go of what that page alone asks for.</summary>
        public abstract void EndPage();
    }

    /// <inheritdoc/>
    private sealed class PageValues<T> : PageValues
        where T : PageAssignment
    {
        public int Page { get; set; }

        /// <summary>Gets or sets the value the page starts with.</summary>
        public T? Entry { get; set; }

        public T? First { get; set; }

        public T? Last { get; set; }

        /// <summary>Gets or sets whether the element that gives the first is the first of the page.</summary>
        public bool IsAtStart { get; set; }

        /// <inheritdoc/>
        public override void EndPage() => (Entry, First) = (null, null);
    }
}
