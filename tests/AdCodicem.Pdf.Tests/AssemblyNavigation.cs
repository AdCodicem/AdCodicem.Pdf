using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Where a document's bookmarks and links lead, read with the library (<see cref="NavigationView"/>): what M06's fourth slice
/// compares between the parts of a merge and the volume written.
/// </summary>
internal sealed class AssemblyNavigation
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName First = PdfName.Get("First");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName Outlines = PdfName.Get("Outlines");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Uri = PdfName.Get("URI");

    private readonly PdfDocument _document;
    private readonly Dictionary<PdfObjectId, int> _pages = [];
    private readonly Dictionary<string, PdfObject> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PdfObject> _strings = new(StringComparer.Ordinal);

    public AssemblyNavigation(PdfDocument document)
    {
        _document = document;

        for (var i = 0; i < document.Pages.Count; i++)
        {
            if (document.Pages[(PdfPageIndex)i].Id is { } id)
            {
                _pages.TryAdd(id, i);
            }
        }

        if (document.Catalog?.GetDictionary(PdfName.Dests) is { } dests)
        {
            foreach (var (key, value) in dests)
            {
                _names.TryAdd(key.Value, value);
            }
        }

        foreach (var (key, value) in NameTreeReader.Read(document, document.Catalog.GetDictionary(PdfName.Names)?.GetRaw(PdfName.Dests), out _))
        {
            _strings.TryAdd(Latin1(key), value);
        }
    }

    /// <summary>The number of pages of the document.</summary>
    public int PageCount => _document.Pages.Count;

    /// <summary>The number of named destinations the document holds, in its /Dests dictionary and its name tree.</summary>
    public int NamedDestinations => _names.Count + _strings.Count;

    /// <summary>The document's bookmarks, links and rotations.</summary>
    public NavigationView View()
    {
        var links = new List<IReadOnlyList<NavigationLink>>();
        var rotations = new List<int>();

        for (var page = 0; page < PageCount; page++)
        {
            links.Add(Links(page));
            rotations.Add(_document.Pages[(PdfPageIndex)page].Rotate.Value);
        }

        return new(Bookmarks(), links, rotations);
    }

    /// <summary>The outline items in the order a reader lists them, depth first, each with the page it opens.</summary>
    public List<NavigationBookmark> Bookmarks()
    {
        var items = new List<NavigationBookmark>();
        var visited = new HashSet<PdfObjectId>();
        var stack = new Stack<(PdfObject Item, int Depth)>();

        if (_document.Catalog.GetDictionary(Outlines)?.GetRaw(First) is { } first)
        {
            stack.Push((first, 0));
        }

        while (stack.TryPop(out var top))
        {
            if (top.Item is PdfReference reference && !visited.Add(reference.Id))
            {
                continue;
            }

            if (top.Item.Resolve() is not PdfDictionary item)
            {
                continue;
            }

            items.Add(new(item.GetText(Title) ?? string.Empty, top.Depth, PageOf(item.GetRaw(Dest) ?? GoToOf(item.GetRaw(A)))));

            if (item.GetRaw(Next) is { } next)
            {
                stack.Push((next, top.Depth));
            }

            if (item.GetRaw(First) is { } child)
            {
                stack.Push((child, top.Depth + 1));
            }
        }

        return items;
    }

    /// <summary>The link annotations of a page, each with the page it opens or the URI it follows.</summary>
    public List<NavigationLink> Links(int page)
    {
        var links = new List<NavigationLink>();

        foreach (var value in _document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots) ?? [])
        {
            if (value.Resolve() is not PdfDictionary annotation || annotation.GetName(PdfName.Subtype) != Link)
            {
                continue;
            }

            var action = annotation.GetDictionary(A);
            var uri = action.GetName(S) == Uri ? action.GetRaw(Uri).AsString() : null;
            links.Add(new(uri is null ? PageOf(annotation.GetRaw(Dest) ?? GoToOf(action)) : null, uri is null ? null : Latin1(uri)));
        }

        return links;
    }

    /// <summary>The page a destination opens, through the document's named destinations; <see langword="null"/> for none.</summary>
    public int? PageOf(PdfObject? destination)
    {
        var resolved = destination.Resolved();

        resolved = resolved switch
        {
            PdfName name => _names.GetValueOrDefault(name.Value).Resolved(),
            PdfString key => _strings.GetValueOrDefault(Latin1(key)).Resolved(),
            _ => resolved,
        };

        if (resolved is PdfDictionary dictionary)
        {
            resolved = dictionary.GetRaw(D).Resolved();
        }

        return resolved is PdfArray { Count: > 0 } explicitDestination
            ? explicitDestination[0] switch
            {
                PdfReference page => _pages.TryGetValue(page.Id, out var index) ? index : null,
                PdfInteger index => (int)index.Value,
                _ => null,
            }
            : null;
    }

    private static PdfObject? GoToOf(PdfObject? action) =>
        action.AsDictionary() is { } dictionary && dictionary.GetName(S) == GoTo ? dictionary.GetRaw(D) : null;

    private static string Latin1(PdfString text) => System.Text.Encoding.Latin1.GetString(text.Bytes.Span);
}
