using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The document's layers, against what names them: the resources and the <c>/OC</c> entries the walk of the objects met (<see cref="ObjectGraph.ContentNames"/>),
/// and the lists of the configurations.
/// </summary>
/// <remarks>
/// It goes through what is named without recursion, each object once: a membership dictionary or a list many share is judged once, at the first that names it. Where
/// one of the reader's limits cut an object, or left one out of the index, nothing is judged: what declares a layer, or what uses it, may be in it (ADR 34).
/// </remarks>
internal sealed class LayerWalk
{
    private readonly PdfDocument _document;
    private readonly PageTreeWalk _pages;
    private readonly LayerReader _layers;
    private readonly HashSet<int> _met = new(SeededComparer.Instance);
    private readonly HashSet<PdfObjectId> _used = [];

    /// <summary>What each reference met leads to: it is asked again only of here, however many times a list writes it, for the reader may not have kept the object.</summary>
    private readonly Dictionary<PdfObjectId, (int Number, Kind Kind)> _targets = [];

    private LayerWalk(PdfDocument document, PageTreeWalk pages, int room)
    {
        (_document, _pages, _layers) = (document, pages, document.Layers.Reader);
        (Undeclared, Unknown, Unused) = (new(room), new(room), new(room));
    }

    /// <summary>What a list of a configuration names that is no layer.</summary>
    private enum Kind
    {
        Other,
        Null,
        Text,
        List,
    }

    /// <summary>Gets the layers, one finding each, that a content names and the document does not declare.</summary>
    public ProbeFindings Undeclared { get; }

    /// <summary>Gets what the configurations list, one finding each for a configuration, that is no layer the document declares.</summary>
    public ProbeFindings Unknown { get; }

    /// <summary>Gets the layers, one finding each, that the document declares and nothing names.</summary>
    public ProbeFindings Unused { get; }

    /// <summary>Judges the layers of <paramref name="document"/>, writing of each kind of fault the first <paramref name="room"/>.</summary>
    public static LayerWalk Run(PdfDocument document, ObjectGraph graph, PageTreeWalk pages, int room = int.MaxValue)
    {
        var walk = new LayerWalk(document, pages, room);

        if (!graph.CutByGuard)
        {
            walk.JudgeContents(graph);
            walk.JudgeConfigurations();
            walk.JudgeUse();
        }

        return walk;
    }

    private void JudgeContents(ObjectGraph graph)
    {
        foreach (var (number, _) in graph.PropertyLists)
        {
            if (_document.GetObject(number) is PdfDictionary lists)
            {
                foreach (var (_, named) in lists)
                {
                    JudgeContent(named, number.Number);
                }
            }
        }

        foreach (var (named, owner) in graph.ContentNames)
        {
            JudgeContent(new PdfReference(named, _document.Reader), owner);
        }
    }

    /// <summary>Judges what the content or the object <paramref name="owner"/> holds is in, through the membership dictionaries.</summary>
    private void JudgeContent(PdfObject content, int owner)
    {
        // A unit of the validation's work: the operation's token is checked before it (ADR 61).
        _document.Reader.Monitor.Check();
        var pending = new Stack<(PdfObject Value, int Owner)>();
        pending.Push((content, owner));

        while (pending.TryPop(out var next))
        {
            var (value, holder) = next;

            if (_layers.LayerNamedBy(value) is { } layer)
            {
                _ = _used.Add(layer.Id);
                continue;
            }

            if (value is PdfReference reference)
            {
                var target = TargetOf(reference).Number;

                if (!_met.Add(target))
                {
                    continue;
                }

                value = reference.Resolve();

                if (value is PdfDictionary group && group.GetName(PdfName.Type) == LayerKeys.OCG)
                {
                    Report(Undeclared, holder, $"Object {holder} names layer {target}, which the document's /OCProperties does not declare in its /OCGs: a viewer shows what is in it.");
                    continue;
                }

                holder = target;
            }

            if (value is PdfArray list)
            {
                // Last first, so that they are judged in the order they are written.
                for (var at = list.Count - 1; at >= 0; at--)
                {
                    pending.Push((list[at], holder));
                }
            }
            else if (value is PdfDictionary membership && membership.GetName(PdfName.Type) == LayerKeys.OCMD)
            {
                pending.Push((membership.GetRaw(LayerKeys.VE) ?? PdfNull.Instance, holder));
                pending.Push((membership.GetRaw(LayerKeys.OCGs) ?? PdfNull.Instance, holder));
            }
        }
    }

    private void JudgeConfigurations()
    {
        var root = _document.Trailer.GetRaw(PdfName.Root);
        var catalog = Holder(root, 0);
        var properties = _document.Catalog.GetRaw(LayerKeys.OCProperties);
        var holder = Holder(properties, catalog);

        if (properties?.Resolve() is not PdfDictionary layers)
        {
            return;
        }

        _met.Clear();
        JudgeConfiguration(layers.GetRaw(LayerKeys.D), holder);

        foreach (var configuration in layers.GetArray(LayerKeys.Configs) ?? [])
        {
            _document.Reader.Monitor.Check();
            JudgeConfiguration(configuration, Holder(layers.GetRaw(LayerKeys.Configs), holder));
        }
    }

    private void JudgeConfiguration(PdfObject? value, int holder)
    {
        if (!Open(ref value, ref holder) || value is not PdfDictionary configuration)
        {
            return;
        }

        var named = new HashSet<int>(SeededComparer.Instance);

        foreach (var key in (ReadOnlySpan<PdfName>)[LayerKeys.On, LayerKeys.Off, LayerKeys.Order, LayerKeys.RBGroups, LayerKeys.Locked])
        {
            JudgeList(configuration.GetRaw(key), holder, key, named);
        }

        var usage = configuration.GetRaw(LayerKeys.AS);
        var within = holder;

        if (!Open(ref usage, ref within) || usage is not PdfArray applications)
        {
            return;
        }

        foreach (var item in applications)
        {
            PdfObject? application = item;
            var place = within;

            if (Open(ref application, ref place) && application is PdfDictionary applied)
            {
                JudgeList(applied.GetRaw(LayerKeys.OCGs), place, LayerKeys.AS, named);
            }
        }
    }

    /// <summary>Judges a list of a configuration, and those in it; <paramref name="named"/> holds what the configuration was found to name already.</summary>
    private void JudgeList(PdfObject? list, int holder, PdfName key, HashSet<int> named)
    {
        if (!Open(ref list, ref holder) || list is not PdfArray first)
        {
            return;
        }

        var pending = new Stack<(PdfArray List, int Next, int Holder)>();
        pending.Push((first, 0, holder));

        while (pending.TryPop(out var open))
        {
            if (open.Next == open.List.Count)
            {
                continue;
            }

            var item = open.List[open.Next];
            pending.Push(open with { Next = open.Next + 1 });
            _document.Reader.Monitor.Check();

            if (_layers.LayerNamedBy(item) is not null)
            {
                continue;
            }

            PdfObject? value = item;
            var within = open.Holder;
            var (number, kind) = item is PdfReference reference ? TargetOf(reference) : (0, KindOf(item));

            switch (kind)
            {
                // A null is a layer deleted, and a text is a title of the order.
                case Kind.Null:
                case Kind.Text when key == LayerKeys.Order:
                    break;
                case Kind.List:
                    if (Open(ref value, ref within) && value is PdfArray nested)
                    {
                        pending.Push((nested, 0, within));
                    }

                    break;
                default:
                    if (number == 0 || named.Add(number))
                    {
                        var what = number == 0 ? "a value that is no reference" : string.Create(CultureInfo.InvariantCulture, $"object {number}");
                        Report(Unknown, open.Holder, $"A configuration of the layers lists {what} in its /{key.Value}, where the document's /OCGs declares no such layer: it is passed over.");
                    }

                    break;
            }
        }
    }

    private void JudgeUse()
    {
        foreach (var layer in _layers.Layers)
        {
            if (!_used.Contains(layer.Id))
            {
                Report(Unused, layer.Id.Number, $"Layer {layer.Id.Number} is declared, and no content, image, form or annotation names it: showing or hiding it changes nothing.");
            }
        }
    }

    /// <summary>
    /// Replaces a reference with what it leads to and the object it is written in with the one it leads to, and says whether that is met for the first time; a
    /// value written in place always is.
    /// </summary>
    private bool Open(ref PdfObject? value, ref int holder)
    {
        if (value is not PdfReference reference)
        {
            return true;
        }

        holder = TargetOf(reference).Number;

        if (!_met.Add(holder))
        {
            return false;
        }

        value = reference.Resolve();
        return true;
    }

    private int Holder(PdfObject? value, int within) => value is PdfReference reference ? TargetOf(reference).Number : within;

    private (int Number, Kind Kind) TargetOf(PdfReference reference)
    {
        if (!_targets.TryGetValue(reference.Id, out var target))
        {
            _targets.Add(reference.Id, target = (reference.Target().Number, KindOf(reference.Resolve())));
        }

        return target;
    }

    private static Kind KindOf(PdfObject value) => value switch
    {
        PdfNull => Kind.Null,
        PdfString => Kind.Text,
        PdfArray => Kind.List,
        _ => Kind.Other,
    };

    private void Report(ProbeFindings findings, int holder, FormattableString message)
    {
        if (findings.Take())
        {
            var location = holder > 0 ? _pages.Locate(new PdfObjectId(holder))
                : _document.Reader.TrailerLocation is >= 0 and var trailer ? PdfValidationLocation.AtPosition(trailer)
                : default;
            findings.Keep(new ProbeFinding(location, message.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
