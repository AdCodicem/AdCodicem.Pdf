using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>What of a document's layers is shown, for what the document is opened for (<see cref="IPdfLayerCollection.VisibilityFor"/>).</summary>
/// <remarks>
/// It says what held when it was made: a later change of the document changes nothing in it. It is not safe to share between threads, as the document is not.
/// </remarks>
public sealed class PdfLayerVisibility
{
    private readonly HashSet<PdfObjectId> _hidden;
    private readonly object? _owner;

    /// <summary>Whether each node is true, by its table: one table in all, but where the document changed since a condition was read.</summary>
    private readonly Dictionary<LayerExpressions, List<Truth>> _values = [];

    /// <summary>The layers whose intents the configuration does not have: each is shown, and a condition is what it would be without it.</summary>
    private readonly HashSet<PdfObjectId> _ignored;

    /// <summary>Initializes what is shown where some layers are hidden and every other is shown, for what stands in for <see cref="IPdfLayerCollection"/> in a test.</summary>
    /// <param name="hidden">The layers hidden.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hidden"/> is null, or holds null.</exception>
    public PdfLayerVisibility(params IEnumerable<PdfLayer> hidden)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        _hidden = [];
        _ignored = [];

        foreach (var layer in hidden)
        {
            ArgumentNullException.ThrowIfNull(layer, nameof(hidden));
            _ = _hidden.Add(layer.Id);
        }
    }

    /// <summary>Initializes what is shown of the document <paramref name="owner"/> stands for.</summary>
    internal PdfLayerVisibility(HashSet<PdfObjectId> hidden, HashSet<PdfObjectId> ignored, object owner) => (_hidden, _ignored, _owner) = (hidden, ignored, owner);

    /// <summary>What a node says.</summary>
    private enum Truth : byte
    {
        /// <summary>Nothing: it names only layers whose intents the configuration does not have.</summary>
        Unsaid,

        /// <summary>It is false.</summary>
        False,

        /// <summary>It is true.</summary>
        True,
    }

    /// <summary>Gets the layers whose intents the configuration does not have, which are shown, and which no condition takes into account.</summary>
    internal IReadOnlySet<PdfObjectId> Ignored => _ignored;

    /// <summary>Tells whether what is in <paramref name="layer"/> alone is shown.</summary>
    /// <param name="layer">A layer of the document.</param>
    /// <returns>True where it is shown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="layer"/> is another document's.</exception>
    public bool Shows(PdfLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);

        if (_owner is not null && layer.Owner is not null && !ReferenceEquals(_owner, layer.Owner))
        {
            throw new ArgumentException("The layer is another document's.", nameof(layer));
        }

        return !_hidden.Contains(layer.Id);
    }

    /// <summary>Tells whether a content that waits on <paramref name="condition"/> is shown, where nothing else hides it.</summary>
    /// <param name="condition">A condition of the document.</param>
    /// <returns>True where it is shown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="condition"/> is another document's.</exception>
    public bool Shows(PdfLayerCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);

        if (condition.Root == LayerExpressions.Nothing)
        {
            return true;
        }

        if (!_values.TryGetValue(condition.Expressions, out var values))
        {
            _values.Add(condition.Expressions, values = []);
        }

        for (var node = values.Count; node <= condition.Root; node++)
        {
            values.Add(Evaluate(condition.Expressions, node, values));
        }

        return values[condition.Root] != Truth.False;
    }

    private Truth Evaluate(LayerExpressions expressions, int node, List<Truth> values)
    {
        switch (expressions.OperatorOf(node))
        {
            case LayerOperator.Layer:
                var layer = expressions.LayerOf(node);
                return _ignored.Contains(layer.Id) ? Truth.Unsaid : Of(Shows(layer));
            case LayerOperator.Not:
                return values[expressions.OperandsOf(node)[0]] is var negated and not Truth.Unsaid ? Of(negated == Truth.False) : Truth.Unsaid;
            case var @operator:
                // The first operand that says otherwise decides.
                var usual = Of(@operator == LayerOperator.All);
                var said = Truth.Unsaid;

                foreach (var operand in expressions.OperandsOf(node))
                {
                    if (values[operand] == Truth.Unsaid)
                    {
                        continue;
                    }

                    said = values[operand];

                    if (said != usual)
                    {
                        break;
                    }
                }

                return said;
        }

        static Truth Of(bool isTrue) => isTrue ? Truth.True : Truth.False;
    }
}
