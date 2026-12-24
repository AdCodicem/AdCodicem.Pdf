namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds the bookmarks a selection names, and the pages each opens: from its page to the page before the next page a bookmark
/// of its level leads to, whichever bookmark holds that one — where a split by bookmark cuts (M07).
/// </summary>
/// <remarks>
/// The outline is walked once, whatever the selection names, from a stack of its own: a file makes it as deep as it likes. A
/// long title many bookmarks share, which the reader keeps once, is looked for once under each title named.
/// </remarks>
internal sealed class PageSelectionOutline
{
    /// <summary>What each path named leads to, by its text as the selection writes it.</summary>
    private readonly Dictionary<string, Node> _paths = new(StringComparer.Ordinal);

    /// <summary>The titles the paths start with.</summary>
    private readonly Node _root = new(0);

    /// <summary>The pages the bookmarks of each level a path ends at lead to, in order.</summary>
    private readonly SortedDictionary<int, List<int>> _levels = [];

    private PageSelectionOutline()
    {
    }

    /// <summary>Gives the bookmarks <paramref name="items"/> name in <paramref name="document"/>; null where they name none.</summary>
    public static PageSelectionOutline? Of(PdfPageSelectionItem[] items, IPdfDocument document)
    {
        PageSelectionOutline? found = null;

        foreach (var item in items)
        {
            if (item.Target == PageSelectionTarget.Outline)
            {
                (found ??= new PageSelectionOutline()).Add(item.Name!);
            }
        }

        found?.Walk(document.Outline, document.Pages.Count);
        return found;
    }

    /// <summary>Gives the first and the last page of the bookmark <paramref name="path"/> names, or what is wrong with it.</summary>
    /// <param name="path">The path, its escapes kept.</param>
    /// <param name="count">How many pages the document has.</param>
    /// <param name="fault">What a refusal says of the path; null where it leads to a page.</param>
    public (int First, int Last) Pages(string path, int count, out string? fault)
    {
        var node = _paths[path];
        fault = !node.Met ? "which the document's outline does not hold" : node.Page is null ? "which leads to no page of the document" : null;

        if (node.Page is not { } first)
        {
            return default;
        }

        var marks = _levels[node.Level];
        var next = marks.BinarySearch(first + 1);
        next = next < 0 ? ~next : next;
        return (first, (next < marks.Count ? marks[next] : count) - 1);
    }

    private void Add(string path)
    {
        if (_paths.ContainsKey(path))
        {
            return;
        }

        var node = _root;

        foreach (var title in PageSelectionParser.Titles(path))
        {
            node = node.Below(title);
        }

        _paths.Add(path, node);
        _ = _levels.TryAdd(node.Level, []);
    }

    private void Walk(PdfOutline outline, int count)
    {
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Items, int At, int Level, Node? Above)>();
        pending.Push((outline.Items, 0, 1, _root));

        while (pending.TryPop(out var list))
        {
            if (list.At == list.Items.Count)
            {
                continue;
            }

            var item = list.Items[list.At];
            pending.Push(list with { At = list.At + 1 });
            var node = list.Above?.Find(item.Title);
            int? page = PageOf(item.Target) is { } led && led >= 0 && led < count ? led : null;

            // Two bookmarks of one path: the first in the outline's order is the one named.
            if (node is { Met: false })
            {
                (node.Met, node.Page) = (true, page);
            }

            if (page is { } mark && _levels.TryGetValue(list.Level, out var marks))
            {
                marks.Add(mark);
            }

            if (item.Children.Count > 0)
            {
                pending.Push((item.Children, 0, list.Level + 1, node));
            }
        }

        foreach (var marks in _levels.Values)
        {
            marks.Sort();
        }
    }

    private static int? PageOf(PdfOutlineTarget? target) => target switch
    {
        PdfPageTarget page => (int)page.Destination.Page,
        PdfNamedDestinationTarget { Destination: { } named } => (int)named.Page,
        _ => null,
    };

    /// <summary>A title of the paths named, under those before it.</summary>
    private sealed class Node(int level)
    {
        /// <summary>The length from which a title already looked for is remembered: a few comparisons cost less below it.</summary>
        private const int LongTitle = 256;

        private Dictionary<string, Node>? _below;
        private Dictionary<string, Node?>? _looked;
        private int _longest;

        /// <summary>Gets the level of the bookmarks this title is looked for at, from 1.</summary>
        public int Level => level;

        /// <summary>Gets or sets a value indicating whether the outline holds a bookmark of this path.</summary>
        public bool Met { get; set; }

        /// <summary>Gets or sets the page that bookmark leads to; null for none.</summary>
        public int? Page { get; set; }

        /// <summary>Gives the title under this one, added where no path named it yet.</summary>
        public Node Below(string title)
        {
            _below ??= new(StringComparer.Ordinal);
            _longest = Math.Max(_longest, title.Length);

            if (!_below.TryGetValue(title, out var node))
            {
                _below.Add(title, node = new Node(level + 1));
            }

            return node;
        }

        /// <summary>Gives the title under this one, or null; a title longer than any named is not read.</summary>
        public Node? Find(string title)
        {
            if (_below is null || title.Length > _longest)
            {
                return null;
            }

            if (title.Length < LongTitle)
            {
                return _below.GetValueOrDefault(title);
            }

            _looked ??= new(ReferenceEqualityComparer.Instance);

            if (!_looked.TryGetValue(title, out var node))
            {
                _looked.Add(title, node = _below.GetValueOrDefault(title));
            }

            return node;
        }
    }
}
