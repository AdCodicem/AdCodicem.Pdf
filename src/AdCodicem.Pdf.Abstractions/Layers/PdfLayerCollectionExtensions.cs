namespace AdCodicem.Pdf.Layers;

/// <summary>Adds layers, and evaluates them for a context, described in place, by the methods of <see cref="IPdfLayerCollection"/> that take the options and the context.</summary>
public static class PdfLayerCollectionExtensions
{
    /// <summary>Adds a layer as <see cref="IPdfLayerCollection.Add"/> does, with the options <paramref name="configure"/> builds.</summary>
    /// <param name="layers">The document's layers.</param>
    /// <param name="name">The layer's name.</param>
    /// <param name="configure">Says how it is added, from <see cref="PdfLayerOptions.Default"/>.</param>
    /// <returns>The layer, as the document now has it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layers"/>, <paramref name="name"/> or <paramref name="configure"/> is null.</exception>
    public static PdfLayer Add(this IPdfLayerCollection layers, string name, Action<PdfLayerOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(layers);
        return layers.Add(name, PdfLayerOptionsBuilder.Apply(PdfLayerOptions.Default, configure));
    }

    /// <summary>Tells what is shown as <see cref="IPdfLayerCollection.VisibilityFor"/> does, for the context <paramref name="configure"/> builds.</summary>
    /// <param name="layers">The document's layers.</param>
    /// <param name="event">What the document is opened for.</param>
    /// <param name="configure">Says who reads the document and how, from <see cref="PdfLayerContext.Default"/>.</param>
    /// <returns>What is shown, as the document is now.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layers"/> or <paramref name="configure"/> is null.</exception>
    public static PdfLayerVisibility VisibilityFor(this IPdfLayerCollection layers, PdfLayerEvent @event, Action<PdfLayerContextBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(layers);
        return layers.VisibilityFor(@event, context: PdfLayerContextBuilder.Apply(PdfLayerContext.Default, configure));
    }

    /// <summary>Tells what is shown as <see cref="IPdfLayerCollection.VisibilityFor"/> does, for the context <paramref name="configure"/> builds.</summary>
    /// <param name="layers">The document's layers.</param>
    /// <param name="event">What the document is opened for.</param>
    /// <param name="configuration">One of the document's configurations.</param>
    /// <param name="configure">Says who reads the document and how, from <see cref="PdfLayerContext.Default"/>.</param>
    /// <returns>What is shown, as the document is now.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="layers"/>, <paramref name="configuration"/> or <paramref name="configure"/> is null.
    /// </exception>
    public static PdfLayerVisibility VisibilityFor(
        this IPdfLayerCollection layers, PdfLayerEvent @event, PdfLayerConfiguration configuration, Action<PdfLayerContextBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(configuration);
        return layers.VisibilityFor(@event, configuration, PdfLayerContextBuilder.Apply(PdfLayerContext.Default, configure));
    }
}
