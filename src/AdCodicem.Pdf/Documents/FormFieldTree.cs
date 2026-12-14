using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The field tree of a document's interactive form, as the walk from its <c>/Fields</c> down the <c>/Kids</c> met it: each
/// field and widget once, in the order a walk down meets them, each with its parent, its partial name and what it inherits
/// (M06, *Forms*).
/// </summary>
/// <remarks>
/// <para>
/// <b>How it walks.</b> A stack of its own, never recursion, and a set of the objects entered: an object named again — under a
/// second parent, or by a tree that loops — is entered once, under the first, and the walk ends whatever the file says, after
/// one visit of each object at most. Only indirect objects are entered: a field is one, since its widgets' <c>/Parent</c> and
/// the form's <c>/CO</c> name it; a direct value in <c>/Fields</c> or <c>/Kids</c> is counted (<see cref="DirectEntries"/>) and
/// left alone. A page, a node of the page tree, the catalog or the form itself is no field, whatever a <c>/Kids</c> says.
/// </para>
/// <para>
/// <b>Names.</b> A field's partial name is its <c>/T</c>, kept as the string read; its text is decoded only when asked, so that
/// <c>Prénom</c> in PDFDocEncoding and in UTF-16BE is one name. A fully qualified name joins the partial names from the top
/// down with periods, a field without <c>/T</c> adding none (ISO 32000-1, 12.7.3.2).
/// </para>
/// </remarks>
internal sealed class FormFieldTree
{
    /// <summary>The levels a fully qualified name a message quotes goes up at most; past them, it starts with an ellipsis.</summary>
    internal const int QuotedLevels = 32;

    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName FT = PdfName.Get("FT");
    private static readonly PdfName Ff = PdfName.Get("Ff");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName Q = PdfName.Get("Q");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName Widget = PdfName.Get("Widget");
    private static readonly PdfName AP = PdfName.Get("AP");

    private FormFieldTree(List<FormField> nodes, List<int> tops, int directEntries)
    {
        Nodes = nodes;
        Tops = tops;
        DirectEntries = directEntries;
    }

    /// <summary>Gets the fields and widgets, in the order the walk down met them: a node's kids come after it.</summary>
    public List<FormField> Nodes { get; }

    /// <summary>Gets the nodes <c>/Fields</c> names, in its order.</summary>
    public List<int> Tops { get; }

    /// <summary>Gets how many entries of <c>/Fields</c> and <c>/Kids</c> are direct values, which no field can be.</summary>
    public int DirectEntries { get; }

    /// <summary>
    /// Walks the field tree of <paramref name="document"/>'s interactive form, the pages, the page tree's nodes, the catalog
    /// and the form excluded; null where the catalog names no form.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">Filled with each page of the document, by its object, and its index.</param>
    public static FormFieldTree? Of(PdfDocument document, Dictionary<PdfObjectId, int>? pages = null)
    {
        if (document.Catalog?.GetRaw(AcroForm) is not { } raw || raw.AsDictionary() is not { } form)
        {
            return null;
        }

        var list = document.Pages.Listed();
        var excluded = new HashSet<PdfObjectId>();

        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Id.Number > 0)
            {
                _ = excluded.Add(list[i].Id);
                _ = pages?.TryAdd(list[i].Id, i);
            }
        }

        for (var i = 0; i < list.NodeCount; i++)
        {
            _ = excluded.Add(list.NodeAt(i).Id);
        }

        if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            _ = excluded.Add(root.Id);
        }

        if (raw is PdfReference formReference)
        {
            _ = excluded.Add(formReference.Id);
        }

        return Read(document, form, excluded, document.Reader);
    }

    /// <summary>
    /// Walks the field tree of <paramref name="form"/>, an interactive form of <paramref name="document"/>.
    /// </summary>
    /// <param name="document">The document, a walk begun on its reader.</param>
    /// <param name="form">Its interactive form.</param>
    /// <param name="excluded">The objects that are no field: the pages, the page tree's nodes, the catalog, the form.</param>
    /// <param name="monitor">The reader whose operation the walk is part of: its monitor checks for cancellation.</param>
    public static FormFieldTree Read(PdfDocument document, PdfDictionary form, HashSet<PdfObjectId> excluded, PdfFileReader monitor)
    {
        var nodes = new List<FormField>();
        var tops = new List<int>();
        var direct = 0;

        if (form.GetRaw(Fields).AsArray() is not { } fields)
        {
            return new FormFieldTree(nodes, tops, direct);
        }

        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfObjectId Id, int Parent)>();
        direct += Push(fields, -1, pending);

        while (pending.TryPop(out var item))
        {
            monitor.Monitor.Check();

            if (excluded.Contains(item.Id) || !visited.Add(item.Id) || document.GetObject(item.Id) is not PdfDictionary dictionary)
            {
                continue;
            }

            var parent = item.Parent < 0 ? null : nodes[item.Parent];
            var node = new FormField(item.Id, item.Parent)
            {
                Partial = dictionary.GetRaw(T).AsString(),
                IsWidget = dictionary.GetName(PdfName.Subtype) == Widget,
                IsAnnotation = dictionary.ContainsKey(PdfName.Subtype) || dictionary.ContainsKey(Rect) || dictionary.ContainsKey(AP),
                Type = dictionary.GetName(FT) ?? parent?.Type,
                Flags = dictionary.GetInteger(Ff) ?? parent?.Flags ?? 0,
                Appearance = dictionary.GetRaw(DA).AsString(),
                HasAlignment = dictionary.ContainsKey(Q),
                Page = dictionary.GetRaw(P) is PdfReference page ? page.Id : null,
                HasKids = dictionary.ContainsKey(PdfName.Kids),
            };
            node.Named = node.Partial is not null || parent?.Named == true;
            var index = nodes.Count;
            nodes.Add(node);

            if (parent is null)
            {
                tops.Add(index);
            }
            else
            {
                (parent.Kids ??= []).Add(index);
            }

            if (dictionary.GetRaw(PdfName.Kids).AsArray() is { } kids)
            {
                direct += Push(kids, index, pending);
            }
        }

        return new FormFieldTree(nodes, tops, direct);
    }

    /// <summary>
    /// Gives the fully qualified name of every field that has a widget, once each, in the order the walk met them: the names
    /// a viewer lists, as qpdf does — a widget's field is the widget itself where it has a <c>/T</c> or is named by
    /// <c>/Fields</c>, and its parent otherwise.
    /// </summary>
    public List<string> QualifiedNames()
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var listed = new HashSet<int>();

        for (var i = 0; i < Nodes.Count; i++)
        {
            var node = Nodes[i];

            if (node.Kids is not null || node.HasKids || !node.IsAnnotation)
            {
                continue;
            }

            var field = node.Partial is not null || node.Parent < 0 ? i : node.Parent;

            if (listed.Add(field) && Nodes[field].Named && seen.Add(FullName(field, int.MaxValue)))
            {
                names.Add(FullName(field, int.MaxValue));
            }
        }

        return names;
    }

    /// <summary>
    /// Gives the fully qualified name of node <paramref name="index"/>, going up <paramref name="levels"/> levels at most: past
    /// them, the name starts with an ellipsis. Empty for a node no level of which has a <c>/T</c>.
    /// </summary>
    public string FullName(int index, int levels = QuotedLevels)
    {
        var parts = new List<string>();
        var cut = false;
        var walked = 0;

        for (var at = index; at >= 0; at = Nodes[at].Parent)
        {
            if (walked++ == levels)
            {
                cut = true;
                break;
            }

            if (Nodes[at].Name is { } partial)
            {
                parts.Add(partial);
            }
        }

        parts.Reverse();
        var joined = string.Join('.', parts);
        return cut ? "…." + joined : joined;
    }

    /// <summary>Pushes the indirect entries of <paramref name="array"/>, in reverse, so that they pop in order; counts the others.</summary>
    private static int Push(PdfArray array, int parent, Stack<(PdfObjectId, int)> pending)
    {
        var direct = 0;

        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is PdfReference reference)
            {
                pending.Push((reference.Id, parent));
            }
            else if (array[i] is not PdfNull)
            {
                direct++;
            }
        }

        return direct;
    }
}
