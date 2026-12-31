using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// What the contents of a document wait on, every condition of the document in one table of nodes: a layer, or an operator over nodes that
/// come before it.
/// </summary>
/// <remarks>
/// What a file shares between conditions, a list of layers or a part of an expression, is one node, however many name it. A node comes after its operands, so that
/// one pass over the table evaluates every condition, with no recursion however deep an expression is, and none holds itself.
/// </remarks>
internal sealed class LayerExpressions
{
    /// <summary>The node of what waits on nothing.</summary>
    public const int Nothing = -1;

    private readonly List<Node> _nodes = [];
    private readonly List<int> _operands = [];
    private readonly List<PdfLayer> _layers = [];
    private readonly List<int> _met = [];
    private int _walks;

    /// <summary>The last layers asked for, and of what: thousands of conditions may share the same thousands of layers, and one is asked about at a time.</summary>
    private (int Root, IReadOnlyList<PdfLayer> Layers) _last = (Nothing, []);

    /// <summary>Adds a layer.</summary>
    /// <returns>Its node.</returns>
    public int Add(PdfLayer layer)
    {
        _nodes.Add(new Node(LayerOperator.Layer, _layers.Count, 1));
        _layers.Add(layer);
        return _nodes.Count - 1;
    }

    /// <summary>Adds an operator over <paramref name="operands"/>, none of them <see cref="Nothing"/>.</summary>
    /// <returns>Its node; <see cref="Nothing"/> where there is no operand, and the operand itself where one says the same.</returns>
    public int Add(LayerOperator @operator, ReadOnlySpan<int> operands)
    {
        if (operands.IsEmpty)
        {
            return Nothing;
        }

        if (operands.Length == 1 && @operator != LayerOperator.Not)
        {
            return operands[0];
        }

        _nodes.Add(new Node(@operator, _operands.Count, operands.Length));
        _operands.AddRange(operands);
        return _nodes.Count - 1;
    }

    /// <summary>Adds the condition <paramref name="rule"/>, no expression, makes of <paramref name="operands"/>.</summary>
    /// <returns>Its node; <see cref="Nothing"/> where there is no operand.</returns>
    public int Add(PdfLayerRule rule, ReadOnlySpan<int> operands) => Under(rule, Add(OperatorOf(rule), operands));

    /// <summary>Gives the operator <paramref name="rule"/>, no expression, joins its layers with, before <see cref="Under"/>.</summary>
    public static LayerOperator OperatorOf(PdfLayerRule rule) => rule is PdfLayerRule.AllShown or PdfLayerRule.AnyHidden ? LayerOperator.All : LayerOperator.Any;

    /// <summary>Gives the node of <paramref name="rule"/> over <paramref name="layers"/>, its layers joined by <see cref="OperatorOf(PdfLayerRule)"/>.</summary>
    public int Under(PdfLayerRule rule, int layers) =>
        layers != Nothing && rule is (PdfLayerRule.AnyHidden or PdfLayerRule.AllHidden) ? Add(LayerOperator.Not, [layers]) : layers;

    /// <summary>Gives what <paramref name="node"/> says of its operands.</summary>
    public LayerOperator OperatorOf(int node) => _nodes[node].Operator;

    /// <summary>Gives the operands of <paramref name="node"/>, which is no layer.</summary>
    public ReadOnlySpan<int> OperandsOf(int node) => CollectionsMarshal.AsSpan(_operands).Slice(_nodes[node].First, _nodes[node].Count);

    /// <summary>Gives the layer <paramref name="node"/> is.</summary>
    public PdfLayer LayerOf(int node) => _layers[_nodes[node].First];

    /// <summary>Gives the layers <paramref name="root"/> leads to, each once, in the order they are met.</summary>
    public IReadOnlyList<PdfLayer> LayersOf(int root)
    {
        if (root == _last.Root)
        {
            return _last.Layers;
        }

        if (root == Nothing)
        {
            return [];
        }

        // The table remembers in which walk each node was last met: a walk costs what it goes through, not a table of its own.
        var walk = ++_walks;
        CollectionsMarshal.SetCount(_met, _nodes.Count);
        var layers = new List<PdfLayer>();
        var pending = new Stack<int>();
        pending.Push(root);

        while (pending.TryPop(out var node))
        {
            if (_met[node] == walk)
            {
                continue;
            }

            _met[node] = walk;

            if (OperatorOf(node) == LayerOperator.Layer)
            {
                layers.Add(LayerOf(node));
                continue;
            }

            var operands = OperandsOf(node);

            for (var i = operands.Length - 1; i >= 0; i--)
            {
                pending.Push(operands[i]);
            }
        }

        _last = (root, layers.AsReadOnly());
        return _last.Layers;
    }

    /// <summary>A node.</summary>
    /// <param name="Operator">What it says of its operands.</param>
    /// <param name="First">Where its operands start; a layer's place among the layers.</param>
    /// <param name="Count">How many operands it has.</param>
    private readonly record struct Node(LayerOperator Operator, int First, int Count);
}
