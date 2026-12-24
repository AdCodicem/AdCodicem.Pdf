using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The items of a <see cref="PdfOutline"/> laid out for a write — each with those it is linked to and the count it gives, in
/// the outline's order —, and the values of an item that are written the same in a document and in an assembly.
/// </summary>
internal static class OutlineLayout
{
    public static readonly PdfName A = PdfName.Get("A");
    public static readonly PdfName C = PdfName.Get("C");
    public static readonly PdfName Dest = PdfName.Get("Dest");
    public static readonly PdfName F = PdfName.Get("F");
    public static readonly PdfName Last = PdfName.Get("Last");
    public static readonly PdfName Next = PdfName.Get("Next");
    public static readonly PdfName Prev = PdfName.Get("Prev");
    public static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Filespec = PdfName.Get("Filespec");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Uri = PdfName.Get("URI");

    /// <summary>Lays <paramref name="outline"/> out: its root first, then each item before those below it, and these before its next.</summary>
    public static List<Node> Of(PdfOutline outline)
    {
        var nodes = new List<Node>(outline.Count + 1) { new() };
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Items, int At, int Parent)>();
        pending.Push((outline.Items, 0, 0));

        while (pending.TryPop(out var level))
        {
            if (level.At == level.Items.Count)
            {
                continue;
            }

            pending.Push(level with { At = level.At + 1 });
            var index = nodes.Count;
            var node = new Node { Item = level.Items[level.At], Parent = level.Parent };
            var parent = nodes[level.Parent];

            if (parent.Last == 0)
            {
                parent.First = index;
            }
            else
            {
                node.Prev = parent.Last;
                nodes[parent.Last].Next = index;
            }

            parent.Last = index;
            nodes.Add(node);
            pending.Push((node.Item.Children, 0, index));
        }

        // Read backward, every item comes after those below it: its count is whole when its parent adds it.
        for (var at = nodes.Count - 1; at > 0; at--)
        {
            nodes[nodes[at].Parent].Shown += 1 + (nodes[at].Item!.IsOpen ? nodes[at].Shown : 0);
        }

        return nodes;
    }

    /// <summary>Gives the version of PDF <paramref name="outline"/> needs, and for what; 1.0 for none past it.</summary>
    public static (int Version, string Cause) Needs(PdfOutline outline)
    {
        var needs = (Version: 10, Cause: string.Empty);
        var pending = new Stack<IReadOnlyList<PdfOutlineItem>>();
        pending.Push(outline.Items);

        while (pending.TryPop(out var items))
        {
            foreach (var item in items)
            {
                if (item.Target is PdfEmbeddedTarget)
                {
                    return (16, "an outline item that opens an attachment");
                }

                if (item.Color is not null || item.IsBold || item.IsItalic)
                {
                    needs = (14, "an outline item with a color or a style");
                }

                if (item.Children.Count > 0)
                {
                    pending.Push(item.Children);
                }
            }
        }

        return needs;
    }

    /// <summary>
    /// Gives the key and the value an item leads to <paramref name="target"/> with: <c>/Dest</c> within the document, or
    /// <c>/A</c>. An action read from a document is the caller's to place.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="page">Gives the page written at an index.</param>
    /// <param name="name">Gives what names a destination, by the text it reads as.</param>
    public static (PdfName Key, PdfObject Value) Written(PdfOutlineTarget target, Func<PdfPageIndex, PdfObject> page, Func<string, PdfObject> name) => target switch
    {
        PdfPageTarget held => (Dest, OpenActionReader.Written(held.Destination, page(held.Destination.Page))),
        PdfNamedDestinationTarget held => (Dest, name(held.Name)),
        PdfRemoteTarget held => (A, GoToRemote(held.File, Remote(held.Destination))),
        PdfEmbeddedTarget held => (A, Action("GoToE", (T, Child(held.Attachment)), (D, Remote(held.Destination)))),
        PdfUriTarget held => (A, Action("URI", (Uri, new PdfString(System.Text.Encoding.ASCII.GetBytes(held.Uri))))),
        PdfOtherTarget held => (A, held.Reference is { } reference ? reference : held.Action.Clone()),
    };

    /// <summary>
    /// Tells whether <paramref name="name"/>, which names a destination read as <paramref name="text"/>, holds more than any
    /// encoding of the text takes: a key's bytes may say nothing — a text string's language codes —, and thousands of items can
    /// name it. It is written once, as an object of its own.
    /// </summary>
    public static bool IsPadded(PdfObject name, string text) =>
        (name is PdfName named ? named.Value.Length : ((PdfString)name).Length) > (4L * text.Length) + 3;

    public static PdfArray ColorOf(PdfRgbColor color) =>
        new([PdfPageCollection.Number(color.Red), PdfPageCollection.Number(color.Green), PdfPageCollection.Number(color.Blue)]);

    /// <summary>Gives the style of <paramref name="item"/>, over the bits of <paramref name="held"/> an item does not say.</summary>
    public static long StyleOf(PdfOutlineItem item, long held = 0) => (held & ~3L) | (item.IsItalic ? 1L : 0) | (item.IsBold ? 2L : 0);

    /// <summary>Gives the action that opens <paramref name="file"/> at <paramref name="destination"/>.</summary>
    public static PdfDictionary GoToRemote(string file, PdfObject destination) => Action("GoToR", (F, FileOf(file)), (D, destination));

    private static PdfDictionary Action(string type, params ReadOnlySpan<(PdfName Key, PdfObject Value)> entries)
    {
        var action = new PdfDictionary(1 + entries.Length);
        action.Set(S, PdfName.Get(type));

        foreach (var (key, value) in entries)
        {
            action.Set(key, value);
        }

        return action;
    }

    private static PdfDictionary FileOf(string file)
    {
        var name = PdfString.FromText(file);
        var specification = new PdfDictionary(3);
        specification.Set(PdfName.Type, Filespec);
        specification.Set(F, name);
        specification.Set(UF, name);
        return specification;
    }

    private static PdfDictionary Child(string attachment)
    {
        var target = new PdfDictionary(2);
        target.Set(R, PdfName.Get("C"));
        target.Set(N, PdfString.FromText(attachment));
        return target;
    }

    /// <summary>Gives a <c>/D</c> in another file; its first page where the target gives none, since ISO 32000-1 (Tables 200 and 201) requires one.</summary>
    private static PdfObject Remote(PdfRemoteDestination destination) => destination switch
    {
        PdfDestination page => OpenActionReader.Written(page, PdfInteger.Create(page.Page.Value)),
        string name => PdfString.FromText(name),
        null => new PdfArray([PdfInteger.Create(0), PdfName.Get("Fit")]),
    };

    /// <summary>An item laid out, or the outline's root, each link the place of another; 0 for none.</summary>
    internal sealed class Node
    {
        public PdfOutlineItem? Item { get; init; }

        public int Parent { get; init; }

        public int First { get; set; }

        public int Last { get; set; }

        public int Prev { get; set; }

        public int Next { get; set; }

        /// <summary>Gets or sets how many items a viewer shows below this one, once it is open.</summary>
        public int Shown { get; set; }

        /// <summary>Gets the item's <c>/Count</c>: negative where it is closed, null where nothing is below it.</summary>
        public int? Count => Shown == 0 ? null : Item is { IsOpen: false } ? -Shown : Shown;

        /// <summary>Gets or sets the object the item is written as.</summary>
        public PdfObjectId Id { get; set; }

        /// <summary>Gets or sets what the object becomes (<see cref="OutlineEditor"/>).</summary>
        public EditedDictionary? Edited { get; set; }

        /// <summary>Gets or sets a value indicating whether an edit writes the item with the action its own object holds.</summary>
        public bool KeepsAction { get; set; }
    }
}
