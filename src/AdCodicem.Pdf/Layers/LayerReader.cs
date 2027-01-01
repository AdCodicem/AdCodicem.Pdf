using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Reads the layers of a document (<c>/OCProperties</c>) and the conditions its contents wait on, for one state of the document.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a file cannot make grow.</b> A value many can share as an object of its own — a name, a usage, a list of layers, a part of an expression — is
/// read once, and what it was read as is shared. The lists of a configuration are read when they are asked for, and those of one are kept besides the default's
/// (<see cref="Keep"/>).
/// </para>
/// <para>
/// <b>What a file cannot make endless.</b> Nothing here recurses. An expression is read with a stack of its own, each array once: one that is met
/// while it is read leads to itself, and everything that leads to it is no expression, whichever of them is read first. An order of layers opens each array
/// once, as viewers do.
/// </para>
/// </remarks>
internal sealed class LayerReader
{
    /// <summary>What the memo of the expressions has for an array being read.</summary>
    private const int Open = -2;

    /// <summary>What the memo of the expressions has for an array that is no expression.</summary>
    private const int Malformed = -3;

    /// <summary>What the memo of the expressions has for what is passed over: nothing, or a layer the document does not declare.</summary>
    private const int Absent = -4;

    private readonly PdfDocument _document;
    private readonly ReferenceChain _chain = new();
    private readonly LayerExpressions _expressions = new();
    private readonly List<PdfLayer> _layers = [];

    /// <summary>The layers the document declares, by the reference that names each, and null for a reference that leads to none.</summary>
    private readonly Dictionary<PdfObjectId, PdfLayer?> _byReference = [];
    private readonly Dictionary<PdfLayer, int> _nodes = [];

    // What each object of its own was read as, one memo for each way of reading it.
    private readonly Dictionary<PdfObjectId, string?> _texts = [];
    private readonly Dictionary<PdfObjectId, ReadOnlyCollection<PdfLayerIntent>> _intents = [];
    private readonly Dictionary<PdfObjectId, PdfLayerUsage> _usages = [];
    private readonly Dictionary<PdfObjectId, PdfLanguage?> _languages = [];
    private readonly Dictionary<PdfObjectId, PdfLayerAudience?> _audiences = [];
    private readonly Dictionary<PdfObjectId, ReadOnlyCollection<string>> _names = [];
    private readonly Dictionary<PdfObjectId, PdfLayerCondition?> _conditions = [];
    private readonly Dictionary<PdfObjectId, int> _parts = [];
    private readonly Dictionary<(PdfObjectId List, LayerOperator Operator), int> _lists = [];

    /// <summary>The most entries kept of the lists of all configurations but the default's: a file may have thousands show the same thousands of layers.</summary>
    private const int MaxKeptEntries = 100_000;

    /// <summary>The configurations whose lists are kept, the oldest first, and what they hold.</summary>
    private readonly Queue<LayerConfigurationReader> _kept = [];
    private long _keptEntries;

    private LayerReader(PdfDocument document) => _document = document;

    /// <summary>Gets the layers the document declares, in its order, each once.</summary>
    public IReadOnlyList<PdfLayer> Layers => _layers;

    /// <summary>Gets the configuration viewers open the document with.</summary>
    public PdfLayerConfiguration Default { get; private set; } = null!;

    /// <summary>Gets the other configurations.</summary>
    public IReadOnlyList<PdfLayerConfiguration> Configurations { get; private set; } = [];

    /// <summary>Gets what stands for the document.</summary>
    public object Owner => _document.Identity;

    /// <summary>Reads the layers <paramref name="document"/> declares, and names its configurations.</summary>
    public static LayerReader Read(PdfDocument document)
    {
        var reader = new LayerReader(document);
        var properties = document.Catalog.GetDictionary(LayerKeys.OCProperties);

        foreach (var item in properties.GetArray(LayerKeys.OCGs) ?? [])
        {
            document.Reader.Monitor.Check();
            reader.Declare(item);
        }

        var standard = new LayerConfigurationReader(reader, properties.GetDictionary(LayerKeys.D) ?? [], null);
        reader.Default = reader.Configuration(standard);
        var met = new HashSet<PdfObjectId>();

        reader.Configurations = (properties.GetArray(LayerKeys.Configs) ?? [])
            .Select(item => reader.First(item, met))
            .OfType<PdfDictionary>()
            .Select(configuration => reader.Configuration(new LayerConfigurationReader(reader, configuration, standard)))
            .ToList()
            .AsReadOnly();

        return reader;
    }

    /// <summary>
    /// Gives what a content waits on that names <paramref name="content"/>, the value of an <c>/OC</c> or of a <c>/Properties</c> resource: null where that is
    /// neither a layer nor a membership dictionary, and the content no optional one.
    /// </summary>
    public PdfLayerCondition? ConditionOf(PdfObject content)
    {
        if (content is not PdfReference reference)
        {
            return ConditionOf(content as PdfDictionary);
        }

        if (_chain.TryRecall(reference, _conditions, out var key, out var known))
        {
            return known;
        }

        var condition = LayerNamedBy(reference) is { } layer
            ? new PdfLayerCondition(PdfLayerRule.AnyShown, _expressions, NodeOf(layer))
            : ConditionOf(_chain.Value(reference, key) as PdfDictionary);
        ReferenceChain.Remember(reference, _conditions, key, condition);
        return condition;
    }

    /// <summary>Gives the layer <paramref name="named"/> names; null where the document declares none there.</summary>
    public PdfLayer? LayerNamedBy(PdfObject named)
    {
        if (named is not PdfReference reference)
        {
            return null;
        }

        if (!_byReference.TryGetValue(reference.Id, out var layer))
        {
            layer = _chain.Holder(reference) is { } holder ? _byReference.GetValueOrDefault(holder) : null;
            _byReference.Add(reference.Id, layer);
        }

        return layer;
    }

    /// <summary>Gives the text of <paramref name="value"/>; null where it is none.</summary>
    public string? Text(PdfObject? value) => Shared(value, _texts, static text => (text as PdfString)?.ToText());

    /// <summary>Gives the intents <paramref name="value"/> says: <see cref="PdfLayer.ViewAlone"/> where it says none.</summary>
    public ReadOnlyCollection<PdfLayerIntent> Intents(PdfObject? value) => Shared(value, _intents, IntentsOf);

    /// <summary>Gives the intents <paramref name="value"/>, no reference, says: <see cref="PdfLayer.ViewAlone"/> where it says none.</summary>
    public static ReadOnlyCollection<PdfLayerIntent> IntentsOf(PdfObject? value) => value switch
    {
        PdfName name when PdfLayerIntent.TryCreate(name.Value, out var one) => Array.AsReadOnly([one]),
        PdfArray names => names.Select(static name => name.Resolve()).OfType<PdfName>()
            .Select(static name => PdfLayerIntent.TryCreate(name.Value, out var one) ? one : (PdfLayerIntent?)null).OfType<PdfLayerIntent>()
            .Distinct(EqualityComparer<PdfLayerIntent>.Default).ToList().AsReadOnly(),
        _ => PdfLayer.ViewAlone,
    };

    /// <summary>Gives the object that holds what <paramref name="reference"/> leads to: the one it names, where it leads nowhere.</summary>
    public PdfObjectId HolderOf(PdfReference reference) => _chain.Holder(reference) ?? reference.Id;

    /// <summary>
    /// Gives what <paramref name="item"/> is, or leads to, the first time that is met, which <paramref name="met"/> remembers; null every other time, so that what many
    /// name is gone through once.
    /// </summary>
    public PdfObject? First(PdfObject item, HashSet<PdfObjectId> met) =>
        item is not PdfReference reference ? item
        : met.Add(HolderOf(reference)) ? _chain.Value(reference, _chain.Holder(reference))
        : null;

    /// <summary>
    /// Keeps the <paramref name="added"/> entries <paramref name="configuration"/> just read of its lists, and lets go of what the oldest ones read where all hold too many.
    /// The default's, which the others start from, is always kept.
    /// </summary>
    public void Keep(LayerConfigurationReader configuration, long added)
    {
        if (added == 0 || configuration.IsDefault)
        {
            return;
        }

        if (configuration.Entries == added)
        {
            _kept.Enqueue(configuration);
        }

        _keptEntries += added;

        while (_keptEntries > MaxKeptEntries && _kept.Count > 1)
        {
            var oldest = _kept.Dequeue();

            if (oldest == configuration)
            {
                _kept.Enqueue(oldest);
                continue;
            }

            _keptEntries -= oldest.Entries;
            oldest.Forget();
        }
    }

    /// <summary>Reads in one walk of the document, which bounds what it decodes.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public T Walk<T>(string name, Func<T> read)
    {
        _document.ThrowIfUnreadable();
        _document.Reader.BeginWalk(name);

        try
        {
            return read();
        }
        finally
        {
            _document.Reader.EndWalk();
        }
    }

    /// <summary>Reports a fault of the document's layers.</summary>
    public void Report(PdfDiagnosticCode code, string message) => _document.Diagnostics.RecordWarning(code, message);

    private PdfLayerConfiguration Configuration(LayerConfigurationReader source) => new(source)
    {
        Name = Text(source.Dictionary.GetRaw(LayerKeys.Name)),
        Creator = Text(source.Dictionary.GetRaw(LayerKeys.Creator)),
    };

    private void Declare(PdfObject item)
    {
        if (item is not PdfReference reference || _chain.Holder(reference) is not { } holder || _byReference.ContainsKey(holder)
            || _chain.Value(reference, holder) is not PdfDictionary group)
        {
            return;
        }

        var layer = new PdfLayer(holder, Text(group.GetRaw(LayerKeys.Name)) ?? string.Empty)
        {
            Intents = Intents(group.GetRaw(LayerKeys.Intent)),
            Usage = Shared(group.GetRaw(LayerKeys.Usage), _usages, Usage),
            Owner = Owner,
        };
        _layers.Add(layer);
        _byReference.Add(holder, layer);
    }

    private PdfLayerUsage Usage(PdfObject value)
    {
        if (value is not PdfDictionary usage)
        {
            return PdfLayerUsage.None;
        }

        var print = usage.GetDictionary(LayerKeys.Print);
        return new PdfLayerUsage
        {
            IsViewed = State(usage.GetDictionary(LayerKeys.View), LayerKeys.ViewState),
            IsPrinted = State(print, LayerKeys.PrintState),
            IsExported = State(usage.GetDictionary(LayerKeys.Export), LayerKeys.ExportState),
            PrintKind = print.GetName(LayerKeys.Subtype) is { } printed && PdfLayerPrintKind.TryCreate(printed.Value, out var kind) ? kind : null,
            Zoom = usage.GetDictionary(LayerKeys.Zoom) is { } zoom
                ? new PdfLayerZoomRange(Magnification(zoom, LayerKeys.Min), Magnification(zoom, LayerKeys.Max))
                : null,
            Language = Language(usage.GetDictionary(LayerKeys.Language)),
            Audience = Shared(usage.GetRaw(LayerKeys.User), _audiences, Audience),
            PageElement = PageElement(usage.GetDictionary(LayerKeys.PageElement)),
            Creator = Creator(usage.GetDictionary(LayerKeys.CreatorInfo)),
        };
    }

    /// <summary>Gives a bound of a range; null where the file gives none, or 0.</summary>
    private static PdfMagnification? Magnification(PdfDictionary zoom, PdfName key) =>
        PdfMagnification.TryCreate(zoom.GetNumber(key, 0), out var bound) ? bound : null;

    private static bool? State(PdfDictionary? usage, PdfName key) =>
        usage.GetName(key) is not { } state ? null : state == LayerKeys.On ? true : state == LayerKeys.Off ? false : null;

    private PdfLayerLanguage? Language(PdfDictionary? value) =>
        Shared(value.GetRaw(LayerKeys.Lang), _languages, static text => text is PdfString written && PdfLanguage.TryCreate(written.ToText(), out var tag) ? tag : (PdfLanguage?)null) is { } language
            ? new PdfLayerLanguage(language, State(value, LayerKeys.Preferred) == true)
            : null;

    private PdfLayerAudience? Audience(PdfObject value)
    {
        PdfLayerAudienceKind? kind = (value as PdfDictionary).GetName(PdfName.Type)?.Value switch
        {
            "Ind" => PdfLayerAudienceKind.Individual,
            "Ttl" => PdfLayerAudienceKind.Title,
            "Org" => PdfLayerAudienceKind.Organization,
            _ => null,
        };
        return kind is { } known ? new PdfLayerAudience(known, Shared((value as PdfDictionary).GetRaw(LayerKeys.Name), _names, Names)) : null;
    }

    private ReadOnlyCollection<string> Names(PdfObject value) => value switch
    {
        PdfString name => Array.AsReadOnly([name.ToText()]),
        PdfArray names => names.Select(Text).OfType<string>().ToList().AsReadOnly(),
        _ => ReadOnlyCollection<string>.Empty,
    };

    // PDFMaker 7 for PowerPoint writes the key with another case.
    private static PdfLayerPageElement? PageElement(PdfDictionary? value) => (value.GetName(LayerKeys.Subtype) ?? value.GetName(LayerKeys.SubType))?.Value switch
    {
        "HF" => PdfLayerPageElement.HeaderFooter,
        "FG" => PdfLayerPageElement.Foreground,
        "BG" => PdfLayerPageElement.Background,
        "L" => PdfLayerPageElement.Logo,
        _ => null,
    };

    private PdfLayerCreator? Creator(PdfDictionary? value) => value is null
        ? null
        : new PdfLayerCreator(
            Text(value.GetRaw(LayerKeys.Creator)) ?? string.Empty,
            // LiveCycle writes a string.
            (value.GetName(LayerKeys.Subtype)?.Value ?? Text(value.GetRaw(LayerKeys.Subtype))) is { } subtype && PdfLayerContentKind.TryCreate(subtype, out var kind) ? kind : null);

    private PdfLayerCondition? ConditionOf(PdfDictionary? membership)
    {
        var type = membership.GetName(PdfName.Type);

        if (type == LayerKeys.OCG)
        {
            // A group the document does not declare, as one it deleted.
            return new PdfLayerCondition(PdfLayerRule.AnyShown, _expressions, LayerExpressions.Nothing);
        }

        if (type != LayerKeys.OCMD)
        {
            return null;
        }

        if (membership.GetRaw(LayerKeys.VE) is { } expression && Expression(expression) is not Absent and var root)
        {
            if (root != Malformed)
            {
                return new PdfLayerCondition(PdfLayerRule.Expression, _expressions, root);
            }

            Report(
                PdfDiagnosticCode.LayerExpressionIgnored,
                "A visibility expression is not one, or holds itself: what waits on it follows the layers and the policy beside it.");
        }

        var rule = membership.GetName(LayerKeys.P)?.Value switch
        {
            "AllOn" => PdfLayerRule.AllShown,
            "AnyOff" => PdfLayerRule.AnyHidden,
            "AllOff" => PdfLayerRule.AllHidden,
            _ => PdfLayerRule.AnyShown,
        };
        return new PdfLayerCondition(rule, _expressions, _expressions.Under(rule, List(membership.GetRaw(LayerKeys.OCGs), LayerExpressions.OperatorOf(rule))));
    }

    /// <summary>Gives the node of the layers <paramref name="value"/> names, one or an array of them, under <paramref name="operator"/>.</summary>
    private int List(PdfObject? value, LayerOperator @operator)
    {
        if (value is null)
        {
            return LayerExpressions.Nothing;
        }

        if (LayerNamedBy(value) is { } layer)
        {
            return NodeOf(layer);
        }

        if (value is not PdfReference reference)
        {
            return List(value as PdfArray, @operator);
        }

        if (_chain.Holder(reference) is not { } holder)
        {
            return LayerExpressions.Nothing;
        }

        if (!_lists.TryGetValue((holder, @operator), out var node))
        {
            _lists.Add((holder, @operator), node = List(_chain.Value(reference, holder) as PdfArray, @operator));
        }

        return node;
    }

    private int List(PdfArray? layers, LayerOperator @operator)
    {
        var operands = new List<int>();

        foreach (var item in layers ?? [])
        {
            if (LayerNamedBy(item) is { } layer)
            {
                operands.Add(NodeOf(layer));
            }
        }

        return _expressions.Add(@operator, CollectionsMarshal.AsSpan(operands));
    }

    private int NodeOf(PdfLayer layer)
    {
        if (!_nodes.TryGetValue(layer, out var node))
        {
            _nodes.Add(layer, node = _expressions.Add(layer));
        }

        return node;
    }

    /// <summary>Gives the node of the expression <paramref name="root"/>; <see cref="Malformed"/> or <see cref="Absent"/> where it is none.</summary>
    private int Expression(PdfObject root)
    {
        var open = new Stack<Frame>();
        var operands = new List<int>();

        try
        {
            var result = Begin(root, open, operands);

            while (open.TryPeek(out var frame))
            {
                if (frame.Next < frame.Array.Count)
                {
                    var item = frame.Array[frame.Next++];
                    frame.Take(LayerNamedBy(item) is { } layer ? NodeOf(layer) : Begin(item, open, operands), operands);
                    continue;
                }

                _ = open.Pop();
                result = frame.End(_expressions, operands);

                if (frame.Key is { } key)
                {
                    _parts[key] = result;
                }

                if (open.TryPeek(out var outer))
                {
                    outer.Take(result, operands);
                }
            }

            return result;
        }
        finally
        {
            // A read that threw leaves nothing said of what it was reading.
            foreach (var frame in open)
            {
                if (frame.Key is { } key)
                {
                    _ = _parts.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// Opens the expression <paramref name="value"/> is, and gives <see cref="Open"/>; or gives what is known of it: its node, <see cref="Absent"/> for
    /// what is no operand, and <see cref="Malformed"/> for what is no expression, one being read among them.
    /// </summary>
    private int Begin(PdfObject value, Stack<Frame> open, List<int> operands)
    {
        PdfObjectId? key = null;

        if (value is PdfReference reference)
        {
            if (_chain.TryRecall(reference, _parts, out key, out var known))
            {
                return known == Open ? Malformed : known;
            }

            value = _chain.Value(reference, key);
        }

        // A layer deleted, or not declared, is passed over.
        if (value is PdfNull or PdfDictionary)
        {
            return Known(Absent);
        }

        var array = value as PdfArray;
        LayerOperator? @operator = (array is { Count: > 0 } ? array.Resolved(0) as PdfName : null)?.Value switch
        {
            "And" => LayerOperator.All,
            "Or" => LayerOperator.Any,
            "Not" => LayerOperator.Not,
            _ => null,
        };

        if (array is null || @operator is not { } joined)
        {
            return Known(Malformed);
        }

        _ = Known(Open);

        open.Push(new Frame(array, key, joined, operands.Count));
        return Open;

        int Known(int part)
        {
            if (key is { } id)
            {
                _parts[id] = part;
            }

            return part;
        }
    }

    /// <summary>Gives what <paramref name="value"/> is read as, once however many name the object it is.</summary>
    private T Shared<T>(PdfObject? value, Dictionary<PdfObjectId, T> memo, Func<PdfObject, T> read)
    {
        if (value is not PdfReference reference)
        {
            return read(value ?? PdfNull.Instance);
        }

        if (!_chain.TryRecall(reference, memo, out var key, out var known))
        {
            known = read(_chain.Value(reference, key));
            ReferenceChain.Remember(reference, memo, key, known);
        }

        return known;
    }

    /// <summary>An expression being read.</summary>
    /// <param name="array">The array it is.</param>
    /// <param name="key">The object that holds it; null for one written in another.</param>
    /// <param name="operator">Its operator.</param>
    /// <param name="first">Where its operands start among those of the expressions being read.</param>
    private sealed class Frame(PdfArray array, PdfObjectId? key, LayerOperator @operator, int first)
    {
        private bool _isMalformed = array.Count < 2 || (@operator == LayerOperator.Not && array.Count > 2);

        public PdfArray Array => array;

        public PdfObjectId? Key => key;

        /// <summary>Gets or sets the place of the element read next, after the operator.</summary>
        public int Next { get; set; } = 1;

        public void Take(int node, List<int> operands)
        {
            _isMalformed |= node == Malformed;

            if (node >= 0)
            {
                operands.Add(node);
            }
        }

        public int End(LayerExpressions expressions, List<int> operands)
        {
            var node = _isMalformed
                ? Malformed
                : expressions.Add(@operator, CollectionsMarshal.AsSpan(operands)[first..]);
            operands.RemoveRange(first, operands.Count - first);
            return node;
        }
    }
}
