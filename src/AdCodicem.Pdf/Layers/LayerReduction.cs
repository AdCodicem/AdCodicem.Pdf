using System.Runtime.InteropServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// What each condition of a document says once some of its layers are shown or hidden for good: that its content is shown, that it is hidden, or a simpler condition on the
/// layers that are left.
/// </summary>
/// <remarks>
/// The table of conditions is gone through once, a node after its operands, as <see cref="PdfLayerVisibility"/> does: what conditions share is said once, and written once.
/// </remarks>
/// <param name="document">The document, which the conditions left are added to.</param>
/// <param name="reader">What reads its layers.</param>
/// <param name="decided">Whether each layer decided is shown.</param>
/// <param name="ignored">The layers that say nothing in a condition once they are decided, as the configuration does not consider them.</param>
internal sealed class LayerReduction(PdfDocument document, LayerReader reader, IReadOnlyDictionary<PdfObjectId, bool> decided, IReadOnlySet<PdfObjectId> ignored)
{
    /// <summary>How deep an expression is written in one object: a part of one deeper is an object of its own, as readers do not follow arrays nested without end.</summary>
    private const int MostNested = 16;

    /// <summary>How many values an expression has at most in one object: what several conditions share is then written again for each at no more than that.</summary>
    private const int MostWritten = 64;

    /// <summary>What going through an operand weighs.</summary>
    private const int OperandCost = 16;

    private readonly bool _areAllDecided = reader.Layers.All(layer => decided.ContainsKey(layer.Id));
    private readonly List<Said> _said = [];
    private readonly LayerExpressions _left = new();

    private readonly Dictionary<int, PdfReference> _conditions = new(SeededComparer.Instance);
    private readonly Dictionary<int, Part> _parts = new(SeededComparer.Instance);

    /// <summary>The lists of layers written, by their node: null for what joins something else.</summary>
    private readonly Dictionary<int, PdfObject?> _lists = new(SeededComparer.Instance);

    /// <summary>The nodes gone through for the layers that stay, and those to go through.</summary>
    private readonly HashSet<int> _kept = new(SeededComparer.Instance);
    private readonly Stack<int> _toKeep = new();

    private readonly HashSet<int> _reduced = new(SeededComparer.Instance);

    /// <summary>Gets the layers decided that stay all the same, for what still waits on them.</summary>
    public HashSet<PdfObjectId> Kept { get; } = [];

    /// <summary>Gets how many conditions wait on fewer layers than they did.</summary>
    public int Reduced => _reduced.Count;

    /// <summary>What a node says.</summary>
    /// <param name="Value">Whether it is true; null where that waits on the layers left.</param>
    /// <param name="Node">Its node among those left, where it waits.</param>
    /// <param name="IsKept">Whether it names no layer decided.</param>
    /// <param name="IsIgnored">Whether it names only layers that are ignored, and so says nothing where the document is opened.</param>
    private readonly record struct Said(bool? Value, int Node, bool IsKept, bool IsIgnored)
    {
        /// <summary>Gets whether it says nothing, naming only layers that are decided and ignored.</summary>
        public bool IsUnsaid => Value is true && IsIgnored;
    }

    /// <summary>A part of an expression, as it is written.</summary>
    /// <param name="Value">What names it: itself, a layer, or a reference to it.</param>
    /// <param name="Depth">How deep it is nested in the object that names it.</param>
    /// <param name="Size">How many values it writes there.</param>
    private readonly record struct Part(PdfObject Value, int Depth, int Size);

    /// <summary>Says what becomes of a content whose <c>/OC</c>, or whose property list, is <paramref name="content"/>.</summary>
    public LayerVerdict Of(PdfObject? content)
    {
        if (content is null || reader.ConditionOf(content) is not { } condition)
        {
            return LayerVerdict.Kept.Instance;
        }

        if (condition.Root == LayerExpressions.Nothing)
        {
            // It waits on a layer the document does not declare, and is shown: once no layer is left, nothing says so any more.
            return _areAllDecided ? LayerVerdict.Shown.Instance : LayerVerdict.Kept.Instance;
        }

        for (var node = _said.Count; node <= condition.Root; node++)
        {
            _said.Add(Say(condition.Expressions, node));
        }

        var said = _said[condition.Root];

        if (said is { IsKept: false, Value: null })
        {
            _ = _reduced.Add(condition.Root);
        }

        return said.IsKept ? LayerVerdict.Kept.Instance
            : said.Value is not { } isShown ? new LayerVerdict.Reduced(Condition(said.Node))
            : isShown ? LayerVerdict.Shown.Instance
            : LayerVerdict.Hidden.Instance;
    }

    /// <summary>Has the layers decided that <paramref name="content"/> waits on stay, which <see cref="Kept"/> then holds.</summary>
    /// <remarks>What conditions share is gone through once for them all.</remarks>
    /// <param name="content">What a content, or an XObject, names.</param>
    /// <param name="weigh">Weighs what is gone through.</param>
    public void Keep(PdfObject content, Action<long> weigh)
    {
        if (reader.ConditionOf(content) is not { Root: not LayerExpressions.Nothing } condition)
        {
            return;
        }

        var expressions = condition.Expressions;
        _toKeep.Push(condition.Root);

        while (_toKeep.TryPop(out var node))
        {
            if (!_kept.Add(node))
            {
                continue;
            }

            if (expressions.OperatorOf(node) == LayerOperator.Layer)
            {
                if (expressions.LayerOf(node).Id is var layer && decided.ContainsKey(layer))
                {
                    _ = Kept.Add(layer);
                }

                continue;
            }

            var operands = expressions.OperandsOf(node);
            weigh(operands.Length * (long)OperandCost);

            foreach (var operand in operands)
            {
                _toKeep.Push(operand);
            }
        }
    }

    /// <summary>What says nothing: a content that waits on it alone is shown.</summary>
    private static readonly Said Unsaid = new(true, LayerExpressions.Nothing, IsKept: false, IsIgnored: true);

    private static Said Settled(bool value) => new(value, LayerExpressions.Nothing, IsKept: false, IsIgnored: false);

    private Said Say(LayerExpressions expressions, int node)
    {
        var @operator = expressions.OperatorOf(node);

        if (@operator == LayerOperator.Layer)
        {
            var layer = expressions.LayerOf(node);
            var saysNothing = ignored.Contains(layer.Id);
            return !decided.TryGetValue(layer.Id, out var isShown) ? new Said(null, _left.Add(layer), IsKept: true, saysNothing)
                : saysNothing ? Unsaid
                : Settled(isShown);
        }

        var operands = new List<int>();
        var (isKept, isUnsaid, isDecided, isIgnored) = (true, true, false, true);

        foreach (var operand in expressions.OperandsOf(node))
        {
            var said = _said[operand];
            isKept &= said.IsKept;

            if (said.IsUnsaid)
            {
                continue;
            }

            isUnsaid = false;

            if (said.Value is not { } value)
            {
                operands.Add(said.Node);
                isIgnored &= said.IsIgnored;
            }
            else if (@operator == LayerOperator.Not)
            {
                return Settled(!value);
            }
            else if (value != (@operator == LayerOperator.All))
            {
                return Settled(value);
            }
            else
            {
                isDecided = true;
            }
        }

        // The layers ignored, left alone, would say nothing, and their content would be shown: what was decided says it for good.
        return isUnsaid ? Unsaid
            : isDecided && isIgnored ? Settled(@operator == LayerOperator.All)
            : new Said(null, _left.Add(@operator, CollectionsMarshal.AsSpan(operands)), isKept, isIgnored);
    }

    /// <summary>Gives what a content that waits on <paramref name="node"/> names: the layer, or a membership.</summary>
    private PdfReference Condition(int node)
    {
        if (_left.OperatorOf(node) == LayerOperator.Layer)
        {
            return document.ReferenceTo(_left.LayerOf(node).Id);
        }

        if (!_conditions.TryGetValue(node, out var condition))
        {
            var membership = new PdfDictionary(3);
            membership.Set(PdfName.Type, LayerKeys.OCMD);

            // A viewer that knows no expression knows the older rules, which say as much of a list of layers.
            var isNegated = _left.OperatorOf(node) == LayerOperator.Not;
            var list = isNegated ? _left.OperandsOf(node)[0] : node;

            if (LayersIn(list) is { } layers)
            {
                membership.Set(LayerKeys.OCGs, layers);
                membership.Set(LayerKeys.P, PdfName.Get((_left.OperatorOf(list), isNegated) switch
                {
                    (LayerOperator.All, false) => "AllOn",
                    (LayerOperator.All, true) => "AnyOff",
                    (_, false) => "AnyOn",
                    (_, true) => "AllOff",
                }));
            }
            else
            {
                membership.Set(LayerKeys.VE, Expression(node));
                document.Require(PdfVersionRequirements.LayerExpression, "a visibility expression");
            }

            condition = document.AddObject(membership);
            _conditions.Add(node, condition);
        }

        return condition;
    }

    /// <summary>
    /// Gives the layers <paramref name="node"/> joins, or the one it is; null where it joins something else. A list is made once, however many memberships share it: a long one is an object they name.
    /// </summary>
    private PdfObject? LayersIn(int node)
    {
        if (!_lists.TryGetValue(node, out var layers))
        {
            layers = MakeList(node);
            _lists.Add(node, layers = layers is PdfArray { Count: > MostWritten } ? document.AddObject(layers) : layers);
        }

        return layers;
    }

    private PdfArray? MakeList(int node)
    {
        if (_left.OperatorOf(node) == LayerOperator.Layer)
        {
            return new PdfArray([document.ReferenceTo(_left.LayerOf(node).Id)]);
        }

        var layers = new PdfArray();

        foreach (var operand in _left.OperandsOf(node))
        {
            if (_left.OperatorOf(operand) != LayerOperator.Layer)
            {
                return null;
            }

            layers.Add(document.ReferenceTo(_left.LayerOf(operand).Id));
        }

        return _left.OperatorOf(node) == LayerOperator.Not ? null : layers;
    }

    /// <summary>Writes <paramref name="root"/> as an expression, its larger parts as objects of their own.</summary>
    private PdfObject Expression(int root)
    {
        var open = new Stack<int>();
        open.Push(root);

        while (open.TryPeek(out var node))
        {
            if (_parts.ContainsKey(node))
            {
                _ = open.Pop();
                continue;
            }

            if (_left.OperatorOf(node) == LayerOperator.Layer)
            {
                _parts.Add(node, new Part(document.ReferenceTo(_left.LayerOf(node).Id), 0, 1));
                continue;
            }

            var isReady = true;

            foreach (var operand in _left.OperandsOf(node))
            {
                if (!_parts.ContainsKey(operand))
                {
                    open.Push(operand);
                    isReady = false;
                }
            }

            if (isReady)
            {
                _parts.Add(node, Write(node));
            }
        }

        return _parts[root].Value;
    }

    private Part Write(int node)
    {
        var operands = _left.OperandsOf(node);
        var array = new PdfArray(operands.Length + 1);
        array.Add(PdfName.Get(_left.OperatorOf(node) switch
        {
            LayerOperator.All => "And",
            LayerOperator.Any => "Or",
            _ => "Not",
        }));
        var (depth, size) = (1, 1);

        foreach (var operand in operands)
        {
            var part = _parts[operand];
            array.Add(part.Value);
            (depth, size) = (Math.Max(depth, part.Depth + 1), size + part.Size);
        }

        return depth == MostNested || size > MostWritten ? new Part(document.AddObject(array), 0, 1) : new Part(array, depth, size);
    }
}
