using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// What a content waits on to be shown: some layers of its document, and the rule that joins them (ISO 32000-1, 8.11.2.2). It never changes, and is not safe to share between threads.
/// </summary>
/// <remarks><see cref="PdfLayerVisibility.Shows(PdfLayerCondition)"/> tells whether the content is shown.</remarks>
public sealed class PdfLayerCondition
{
    /// <summary>Initializes a condition over layers, for what stands in for <see cref="IPdfLayerCollection"/> in a test.</summary>
    /// <param name="rule">How the layers decide together.</param>
    /// <param name="layers">The layers; none for a content that waits on nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layers"/> is null, or holds null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rule"/> is not one of <see cref="PdfLayerRule"/>'s, or is <see cref="PdfLayerRule.Expression"/>, which only a document gives.
    /// </exception>
    public PdfLayerCondition(PdfLayerRule rule, params IEnumerable<PdfLayer> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);

        if (!Enum.IsDefined(rule) || rule == PdfLayerRule.Expression)
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The value is no rule over a list of layers.");
        }

        (Rule, Expressions) = (rule, new LayerExpressions());
        var operands = new List<int>();

        foreach (var layer in layers)
        {
            ArgumentNullException.ThrowIfNull(layer, nameof(layers));
            operands.Add(Expressions.Add(layer));
        }

        Root = Expressions.Add(rule, CollectionsMarshal.AsSpan(operands));
    }

    internal PdfLayerCondition(PdfLayerRule rule, LayerExpressions expressions, int root) => (Rule, Expressions, Root) = (rule, expressions, root);

    /// <summary>Gets how the layers decide together. A content in one layer waits on <see cref="PdfLayerRule.AnyShown"/> of that one.</summary>
    public PdfLayerRule Rule { get; }

    /// <summary>
    /// Gets the layers, each once. Where there is none, the content waits on nothing and is shown: what the file names is no layer of the document.
    /// </summary>
    public IReadOnlyList<PdfLayer> Layers => Expressions.LayersOf(Root);

    /// <summary>Gets the table that holds the condition.</summary>
    internal LayerExpressions Expressions { get; }

    /// <summary>Gets the condition's node; <see cref="LayerExpressions.Nothing"/> where it waits on nothing.</summary>
    internal int Root { get; }
}
