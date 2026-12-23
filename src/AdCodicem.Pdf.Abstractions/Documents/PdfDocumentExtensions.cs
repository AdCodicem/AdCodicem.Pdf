namespace AdCodicem.Pdf.Documents;

/// <summary>Saves a document under options built in place, by the methods of <see cref="IPdfDocument"/> that take them.</summary>
public static class PdfDocumentExtensions
{
    /// <summary>
    /// Writes the document into <paramref name="output"/> as <see cref="IPdfDocument.Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// does, under the options <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="output">The stream to write to.</param>
    /// <param name="configure">Sets how to save, from <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">Where the save reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static PdfSaveResult Save(
        this IPdfDocument document, Stream output, Action<PdfSaveOptionsBuilder> configure, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Save(output, PdfSaveOptionsBuilder.Apply(PdfSaveOptions.Default, configure), progress, cancellationToken);
    }

    /// <summary>
    /// Writes the document into <paramref name="output"/> as <see cref="IPdfDocument.SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// does, under the options <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="output">The stream to write to.</param>
    /// <param name="configure">Sets how to save, from <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">Where the save reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static ValueTask<PdfSaveResult> SaveAsync(
        this IPdfDocument document, Stream output, Action<PdfSaveOptionsBuilder> configure, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.SaveAsync(output, PdfSaveOptionsBuilder.Apply(PdfSaveOptions.Default, configure), progress, cancellationToken);
    }

    /// <summary>
    /// Writes the document to <paramref name="path"/> as <see cref="IPdfDocument.Save(string, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// does, under the options <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="configure">Sets how to save, from <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">Where the save reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static PdfSaveResult Save(
        this IPdfDocument document, string path, Action<PdfSaveOptionsBuilder> configure, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Save(path, PdfSaveOptionsBuilder.Apply(PdfSaveOptions.Default, configure), progress, cancellationToken);
    }

    /// <summary>
    /// Writes the document to <paramref name="path"/> as <see cref="IPdfDocument.SaveAsync(string, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// does, under the options <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="configure">Sets how to save, from <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">Where the save reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static ValueTask<PdfSaveResult> SaveAsync(
        this IPdfDocument document, string path, Action<PdfSaveOptionsBuilder> configure, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.SaveAsync(path, PdfSaveOptionsBuilder.Apply(PdfSaveOptions.Default, configure), progress, cancellationToken);
    }
}
