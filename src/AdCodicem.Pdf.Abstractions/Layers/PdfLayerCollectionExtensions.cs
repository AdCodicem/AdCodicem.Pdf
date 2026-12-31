namespace AdCodicem.Pdf.Layers;

/// <summary>Evaluates layers for a context described in place, by the method of <see cref="IPdfLayerCollection"/> that takes one.</summary>
public static class PdfLayerCollectionExtensions
{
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
