using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// A layer of a document (an optional content group, ISO 32000-1, 8.11.2): what is in it is shown or hidden together. Immutable: it says what the
/// document held when it was read.
/// </summary>
/// <remarks>Whether it is shown depends on what the document is opened for: <see cref="IPdfLayerCollection.VisibilityFor"/> tells it.</remarks>
public sealed class PdfLayer
{
    /// <summary>Initializes a layer, for what stands in for <see cref="IPdfLayerCollection"/> in a test.</summary>
    /// <param name="id">The layer's object.</param>
    /// <param name="name">Its name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public PdfLayer(PdfObjectId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        (Id, Name) = (id, name);
    }

    /// <summary>Gets the layer's object, which tells it from another of the same name.</summary>
    public PdfObjectId Id { get; }

    /// <summary>Gets the layer's name, as viewers list it; empty where the file gives none. Several layers may have the same.</summary>
    public string Name { get; }

    /// <summary>Gets what the layer is meant for: <see cref="PdfLayerIntent.View"/> alone where the file does not say.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public IReadOnlyList<PdfLayerIntent> Intents
    {
        get;
        init => field = Kept(value);
    } = ViewAlone;

    /// <summary>Gets what the layer is used for.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfLayerUsage Usage
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Usage));
    } = PdfLayerUsage.None;

    /// <summary>Gets the intents of a layer, or a configuration, that says none.</summary>
    internal static ReadOnlyCollection<PdfLayerIntent> ViewAlone { get; } = Array.AsReadOnly([PdfLayerIntent.View]);

    /// <summary>Gets what stands for the document that has the layer; null for one a caller made.</summary>
    internal object? Owner { get; init; }

    /// <summary>Gives <paramref name="list"/>, copied where its holder may change it: the reader's own lists, which it shares, are read-only.</summary>
    internal static ReadOnlyCollection<T> Kept<T>(IEnumerable<T> list, [CallerMemberName] string name = "")
    {
        ArgumentNullException.ThrowIfNull(list, name);
        return list as ReadOnlyCollection<T> ?? list.ToList().AsReadOnly();
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Name} ({Id})";
}
