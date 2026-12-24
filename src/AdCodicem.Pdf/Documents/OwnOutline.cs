using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The outline a caller gives a document made of parts (<see cref="PdfAssemblyOptions.Outline"/>), written in it.</summary>
internal sealed class OwnOutline
{
    private readonly List<OutlineLayout.Node> _nodes;
    private readonly bool _cut;
    private int _structured;

    /// <summary>The names written as objects of their own (<see cref="OutlineLayout.IsPadded"/>), by the text an item gives.</summary>
    private readonly Dictionary<string, PdfObjectId> _padded = new(StringComparer.Ordinal);

    /// <summary>The texts of the destinations its items name.</summary>
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);

    /// <summary>Lays <paramref name="outline"/> out and reserves its objects' numbers in <paramref name="output"/>.</summary>
    public OwnOutline(PdfOutline outline, CatalogOutput output)
    {
        _nodes = OutlineLayout.Of(outline);
        _cut = outline.IsCut;

        if (_nodes.Count > 1)
        {
            foreach (var node in _nodes)
            {
                node.Id = output.Writer.Reserve();

                switch (node.Item?.Target)
                {
                    case PdfPageTarget page:
                        Page ??= page.Destination.Page;
                        break;
                    case PdfNamedDestinationTarget named:
                        _ = _names.Add(named.Name);
                        break;
                }
            }
        }
    }

    /// <summary>Gets the page the first item that leads to one by its place leads to; null where none does.</summary>
    public PdfPageIndex? Page { get; }

    /// <summary>Tells whether an item leads to the destination of the output whose key is <paramref name="key"/>.</summary>
    public bool Names(PdfString key) => _names.Count > 0 && _names.Contains(NameKeys.TextOf(DestinationMap.Key(key)));

    /// <summary>Gets the outline's root; null for an empty one, which the document is written without.</summary>
    public PdfObjectId? Root => _nodes.Count > 1 ? _nodes[0].Id : null;

    /// <summary>Writes the outline, <paramref name="name"/> giving what names a destination of the output.</summary>
    /// <returns>A step after every <see cref="OutlineAssembly.ItemsAStep"/> items, where the caller settles and flushes.</returns>
    public IEnumerable<bool> Write(CatalogOutput output, Func<string, PdfObject> name)
    {
        if (_cut)
        {
            output.ReportWhole(PdfOperationCode.OutlineCut, OutlineEditor.Cut);
        }

        for (var at = 0; at < _nodes.Count && _nodes.Count > 1; at++)
        {
            var node = _nodes[at];
            output.Writer.WriteObject(node.Id, node.Item is { } item ? Item(node, item, output, name) : RootOf(node), BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);

            if ((at + 1) % OutlineAssembly.ItemsAStep == 0)
            {
                yield return true;
            }
        }

        if (_structured > 0)
        {
            output.ReportWhole(PdfOperationCode.OutlineStructureDropped, OutlineEditor.Unstructured(_structured));
        }
    }

    private PdfDictionary RootOf(OutlineLayout.Node node)
    {
        var written = new PdfDictionary(4);
        written.Set(PdfName.Type, PdfName.Outlines);
        Link(written, node);
        return written;
    }

    private PdfDictionary Item(OutlineLayout.Node node, PdfOutlineItem item, CatalogOutput output, Func<string, PdfObject> name)
    {
        _structured += item.Origin is { HasStructure: true } ? 1 : 0;
        var written = new PdfDictionary(10);
        written.Set(OutlineLayout.Title, PdfString.FromText(item.Title));
        written.Set(PdfName.Parent, PdfObjectCopier.Own(_nodes[node.Parent].Id));
        Link(written, OutlineLayout.Prev, node.Prev);
        Link(written, OutlineLayout.Next, node.Next);
        Link(written, node);

        if (item.Target is PdfOtherTarget)
        {
            output.ReportWhole(PdfOperationCode.OutlineActionDropped, OutlineEditor.Dropped);
        }
        else if (item.Target is { } target)
        {
            var (key, value) = OutlineLayout.Written(target, page => PdfObjectCopier.Own(output.Tree.PageAt(page.Value)), text => NameOf(text, output, name));
            written.Set(key, value);
        }

        if (item is { Target: null, Origin.IsUnread: true })
        {
            output.ReportWhole(PdfOperationCode.OutlineActionDropped, OutlineEditor.Unread);
        }

        if (item.Origin is { HoldsMore: true } && item.Target is not PdfOtherTarget)
        {
            output.ReportWhole(PdfOperationCode.OutlineActionShortened, OutlineEditor.Shortened);
        }

        if (item.Color is { } color)
        {
            written.Set(OutlineLayout.C, OutlineLayout.ColorOf(color));
        }

        if (item.IsBold || item.IsItalic)
        {
            written.Set(OutlineLayout.F, PdfInteger.Create(OutlineLayout.StyleOf(item)));
        }

        return written;
    }

    private PdfObject NameOf(string text, CatalogOutput output, Func<string, PdfObject> name)
    {
        if (!_padded.TryGetValue(text, out var id))
        {
            var given = name(text);

            if (!OutlineLayout.IsPadded(given, text))
            {
                return given;
            }

            id = output.Writer.Reserve();
            output.Writer.WriteObject(id, given, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
            _padded.Add(text, id);
        }

        return PdfObjectCopier.Own(id);
    }

    private void Link(PdfDictionary written, OutlineLayout.Node node)
    {
        Link(written, PdfName.First, node.First);
        Link(written, OutlineLayout.Last, node.Last);

        if (node.Count is { } count)
        {
            written.Set(PdfName.Count, PdfInteger.Create(count));
        }
    }

    private void Link(PdfDictionary written, PdfName key, int node)
    {
        if (node != 0)
        {
            written.Set(key, PdfObjectCopier.Own(_nodes[node].Id));
        }
    }
}
