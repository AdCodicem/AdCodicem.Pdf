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
    private readonly Dictionary<LayerExpressions, List<bool>> _values = [];

    /// <summary>Initializes what is shown where some layers are hidden and every other is shown, for what stands in for <see cref="IPdfLayerCollection"/> in a test.</summary>
    /// <param name="hidden">The layers hidden.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hidden"/> is null, or holds null.</exception>
    public PdfLayerVisibility(params IEnumerable<PdfLayer> hidden)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        _hidden = [];

        foreach (var layer in hidden)
        {
            ArgumentNullException.ThrowIfNull(layer, nameof(hidden));
            _ = _hidden.Add(layer.Id);
        }
    }

    /// <summary>Initializes what is shown of the document <paramref name="owner"/> stands for.</summary>
    internal PdfLayerVisibility(HashSet<PdfObjectId> hidden, object owner) => (_hidden, _owner) = (hidden, owner);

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

        return values[condition.Root];
    }

    private bool Evaluate(LayerExpressions expressions, int node, List<bool> values)
    {
        switch (expressions.OperatorOf(node))
        {
            case LayerOperator.Layer:
                return Shows(expressions.LayerOf(node));
            case LayerOperator.Not:
                return !values[expressions.OperandsOf(node)[0]];
            case var @operator:
                // The first operand that says otherwise decides.
                var isAll = @operator == LayerOperator.All;

                foreach (var operand in expressions.OperandsOf(node))
                {
                    if (values[operand] != isAll)
                    {
                        return !isAll;
                    }
                }

                return isAll;
        }
    }
}
