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
/// one visit of each object at most. An entry already entered is not pushed again, and a <c>/Kids</c> array that is an object
/// of its own is read once, whatever number of fields name it, directly or through a chain of references: the stack holds no
/// more than the arrays read hold. Only indirect objects are entered: a field is one, since its widgets' <c>/Parent</c> and
/// the form's <c>/CO</c> name it; a direct value in <c>/Fields</c> or <c>/Kids</c> is counted (<see cref="DirectEntries"/>) and
/// left alone. A page, a node of the page tree, the catalog or the form itself is no field, whatever a <c>/Kids</c> says.
/// </para>
/// <para>
/// <b>Repairs.</b> What a tree written to loop or to share takes from the walk is counted (<see cref="Repaired"/>): an entry
/// naming a field or widget entered already — under a second parent, twice by one, or above itself —, a <c>/Kids</c> array
/// that another field names already, and a <c>/Parent</c> that is not the link the walk found — another object, the node
/// itself, as a widget that is its own parent, none under a field, or one on a field <c>/Fields</c> lists. The merge writes
/// each node once, under the field that lists it first, and its <c>/Parent</c> naming that field.
/// </para>
/// <para>
/// <b>Names.</b> A field's partial name is its <c>/T</c>, kept as the string read and decoded once for each string the file
/// writes, so that <c>Prénom</c> in PDFDocEncoding and in UTF-16BE is one name, and fields that share an indirect <c>/T</c> or
/// <c>/DA</c> share what was read of it. A fully qualified name joins the partial names from the top
/// down with periods, a field without <c>/T</c> adding none (ISO 32000-1, 12.7.3.2).
/// </para>
/// </remarks>
internal sealed class FormFieldTree
{
    /// <summary>The levels a fully qualified name a message quotes goes up at most; past them, it starts with an ellipsis.</summary>
    internal const int QuotedLevels = 32;

    /// <summary>The characters a fully qualified name a message quotes holds at most; past them, it starts with an ellipsis.</summary>
    internal const int QuotedCharacters = 256;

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

    private FormFieldTree(List<FormField> nodes, List<int> tops, int directEntries, int repaired)
    {
        Nodes = nodes;
        Tops = tops;
        DirectEntries = directEntries;
        Repaired = repaired;
    }

    /// <summary>Gets the fields and widgets, in the order the walk down met them: a node's kids come after it.</summary>
    public List<FormField> Nodes { get; }

    /// <summary>Gets the place of each node in <see cref="Nodes"/>, by its object.</summary>
    public Dictionary<PdfObjectId, int> Places => field ??= Placed();

    /// <summary>Gets the nodes <c>/Fields</c> names, in its order.</summary>
    public List<int> Tops { get; }

    /// <summary>Gets how many entries of <c>/Fields</c> and <c>/Kids</c> are direct values, which no field can be.</summary>
    public int DirectEntries { get; }

    /// <summary>
    /// Gets how many links of the tree the walk repaired: entries naming a node entered already, <c>/Kids</c> arrays another
    /// field names already, and <c>/Parent</c> entries that are not the link the walk found.
    /// </summary>
    public int Repaired { get; }

    /// <summary>
    /// Walks the field tree of <paramref name="document"/>'s interactive form, the pages, the page tree's nodes, the catalog
    /// and the form excluded; null where the catalog names no form.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">Filled with each page of the document, by its object, and its index.</param>
    public static FormFieldTree? Of(PdfDocument document, Dictionary<PdfObjectId, int>? pages = null) =>
        document.Catalog?.GetRaw(AcroForm) is { } raw && raw.AsDictionary() is { } form
            ? Read(document, form, Excluded(document, raw, pages), document.Reader)
            : null;

    /// <summary>
    /// Gives the objects of <paramref name="document"/> that are no field: its pages, its page tree's nodes, its catalog and
    /// its form, each by the object it is.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="form">The catalog's <c>/AcroForm</c>, as it writes it.</param>
    /// <param name="pages">Filled with each page of the document, by its object, and its index.</param>
    public static HashSet<PdfObjectId> Excluded(PdfDocument document, PdfObject form, Dictionary<PdfObjectId, int>? pages = null)
    {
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

        // By the object each names, as the pages are: a /Fields entry that names it is the catalog or the form.
        if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            _ = excluded.Add(root.Target());
        }

        if (form is PdfReference formReference)
        {
            _ = excluded.Add(formReference.Target());
        }

        return excluded;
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
        var repaired = 0;

        if (form.GetRaw(Fields).AsArray() is not { } fields)
        {
            return new FormFieldTree(nodes, tops, direct, repaired);
        }

        var visited = new HashSet<PdfObjectId>();
        var ends = new ChainEnds();
        var arrays = new Dictionary<PdfObjectId, bool>();
        var strings = new Dictionary<PdfObjectId, (PdfString? Value, string? Text)>();
        var pending = new Stack<(PdfObjectId Id, int Parent)>();
        Push(fields, -1, pending, visited, excluded, ref direct, ref repaired);

        while (pending.TryPop(out var item))
        {
            monitor.Monitor.Check();

            // Listed twice before it was entered: by one array, or by two parents.
            if (!visited.Add(item.Id))
            {
                repaired++;
                continue;
            }

            if (document.GetObject(item.Id) is not PdfDictionary dictionary)
            {
                continue;
            }

            var parent = item.Parent < 0 ? null : nodes[item.Parent];

            if (parent is null ? dictionary.GetRaw(PdfName.Parent) is not (null or PdfNull) : dictionary.GetRaw(PdfName.Parent) is not PdfReference up || up.Id != parent.Id)
            {
                repaired++;
            }

            var (partial, name) = Text(dictionary.GetRaw(T), ends, strings, decode: true, out var nameId);
            var (appearance, _) = Text(dictionary.GetRaw(DA), ends, strings, decode: false, out var appearanceId);
            var kids = Kids(dictionary.GetRaw(PdfName.Kids), ends, arrays, out var hasKids, ref repaired);
            var node = new FormField(item.Id, item.Parent)
            {
                Partial = partial,
                Name = name,
                NameId = nameId,
                IsWidget = dictionary.GetName(PdfName.Subtype) == Widget,
                IsAnnotation = dictionary.ContainsKey(PdfName.Subtype) || dictionary.ContainsKey(Rect) || dictionary.ContainsKey(AP),
                Type = dictionary.GetName(FT) ?? parent?.Type,
                Flags = dictionary.GetInteger(Ff) ?? parent?.Flags ?? 0,
                Appearance = appearance,
                AppearanceId = appearanceId,
                HasAlignment = dictionary.ContainsKey(Q),
                Page = dictionary.GetRaw(P) is PdfReference page ? page.Id : null,
                HasKids = hasKids,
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

            if (kids is not null)
            {
                Push(kids, index, pending, visited, excluded, ref direct, ref repaired);
            }
        }

        return new FormFieldTree(nodes, tops, direct, repaired);
    }

    private Dictionary<PdfObjectId, int> Placed()
    {
        var places = new Dictionary<PdfObjectId, int>(Nodes.Count);

        for (var i = 0; i < Nodes.Count; i++)
        {
            places[Nodes[i].Id] = i;
        }

        return places;
    }

    /// <summary>
    /// Gives the fully qualified name of node <paramref name="index"/>, going up <paramref name="levels"/> levels at most: past
    /// them, the name starts with an ellipsis. Empty for a node no level of which has a <c>/T</c>.
    /// </summary>
    public string FullName(int index, int levels = QuotedLevels, int characters = QuotedCharacters)
    {
        var parts = new List<string>();
        var prefix = string.Empty;
        var length = -1L;
        var walked = 0;

        for (var at = index; at >= 0; at = Nodes[at].Parent)
        {
            if (walked++ == levels)
            {
                prefix = "….";
                break;
            }

            if (Nodes[at].Name is not { } partial)
            {
                continue;
            }

            if (length + 1 + partial.Length > characters)
            {
                // The name's end is what tells two fields apart: the cut keeps the end of the piece it falls in.
                var room = (int)Math.Max(0, characters - length - 1);
                parts.Add(partial[^room..]);
                prefix = "…";
                break;
            }

            parts.Add(partial);
            length += 1 + partial.Length;
        }

        parts.Reverse();
        return prefix + string.Join('.', parts);
    }

    /// <summary>
    /// Gives a field's <c>/Kids</c> where the walk is to read it — a direct array, or an indirect one no field named before,
    /// directly or through a chain of references —, null otherwise; <paramref name="hasKids"/> says whether it names an entry,
    /// which <paramref name="arrays"/> keeps for each indirect array, read once. One named again with entries is counted in
    /// <paramref name="repaired"/>: its kids are the first field's.
    /// </summary>
    private static PdfArray? Kids(PdfObject? raw, ChainEnds ends, Dictionary<PdfObjectId, bool> arrays, out bool hasKids, ref int repaired)
    {
        if (raw is not PdfReference reference)
        {
            var direct = raw.AsArray();
            hasKids = direct is { Count: > 0 };
            return direct;
        }

        var id = ends.Of(reference);

        if (arrays.TryGetValue(id, out hasKids))
        {
            repaired += hasKids ? 1 : 0;
            return null;
        }

        var kids = raw.AsArray();
        hasKids = kids is { Count: > 0 };
        arrays.Add(id, hasKids);
        return kids;
    }

    /// <summary>
    /// Gives a string entry's value and, where <paramref name="decode"/> asks, its text: read and decoded once for each indirect
    /// string, which <paramref name="strings"/> keeps by the object that holds it — the last of a chain of references —, given
    /// in <paramref name="id"/>; default for a direct value.
    /// </summary>
    private static (PdfString? Value, string? Text) Text(
        PdfObject? raw, ChainEnds ends, Dictionary<PdfObjectId, (PdfString? Value, string? Text)> strings, bool decode, out PdfObjectId id)
    {
        if (raw is not PdfReference reference)
        {
            id = default;
            var direct = raw.AsString();
            return (direct, decode ? direct?.ToText() : null);
        }

        id = ends.Of(reference);

        if (!strings.TryGetValue(id, out var known))
        {
            known = (raw.AsString(), null);
        }

        if (decode && known.Text is null && known.Value is { } read)
        {
            known.Text = read.ToText();
        }

        strings[id] = known;
        return known;
    }

    /// <summary>
    /// Pushes the indirect entries of <paramref name="array"/> not yet entered, in reverse, so that they pop in order; counts the
    /// direct ones, and those entered already, under another parent or above.
    /// </summary>
    private static void Push(
        PdfArray array, int parent, Stack<(PdfObjectId, int)> pending, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> excluded, ref int direct, ref int repaired)
    {
        for (var i = array.Count - 1; i >= 0; i--)
        {
            if (array[i] is PdfReference reference)
            {
                if (excluded.Contains(reference.Id))
                {
                    continue;
                }

                if (visited.Contains(reference.Id))
                {
                    repaired++;
                }
                else
                {
                    pending.Push((reference.Id, parent));
                }
            }
            else if (array[i] is not PdfNull)
            {
                direct++;
            }
        }
    }
}
