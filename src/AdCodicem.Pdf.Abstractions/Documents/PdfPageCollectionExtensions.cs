namespace AdCodicem.Pdf.Documents;

/// <summary>Inserts and extracts pages, and inserts images, under options built in place, by the methods of <see cref="IPdfPageCollection"/> that take them.</summary>
public static class PdfPageCollectionExtensions
{
    /// <summary>
    /// Inserts pages of <paramref name="source"/> as <see cref="IPdfPageCollection.Insert"/> does, under its default
    /// policies.
    /// </summary>
    /// <param name="pages">The pages inserted into.</param>
    /// <param name="index">The index the first page inserted has.</param>
    /// <param name="source">The document the pages come from.</param>
    /// <param name="part">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/>, <paramref name="source"/> or <paramref name="part"/> is null.</exception>
    public static void Insert(this IPdfPageCollection pages, PdfPageIndex index, IPdfDocument source, Action<PdfAssemblyPartOptionsBuilder> part)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(part);
        pages.Insert(index, source, PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, part));
    }

    /// <summary>
    /// Inserts every page of <paramref name="source"/> as <see cref="IPdfPageCollection.Insert"/> does, under the
    /// policies <paramref name="options"/> builds.
    /// </summary>
    /// <remarks>
    /// Name the argument: <c>pages.Insert(index, source, options: insertion => insertion.NestFields())</c>. Without its
    /// name, a lambda whose parameter has no type is ambiguous with the one that sets what is taken, unless it calls a
    /// verb that only one of the two builders has.
    /// </remarks>
    /// <param name="pages">The pages inserted into.</param>
    /// <param name="index">The index the first page inserted has.</param>
    /// <param name="source">The document the pages come from.</param>
    /// <param name="options">Sets the policies, from <see cref="PdfPageInsertOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/>, <paramref name="source"/> or <paramref name="options"/> is null.</exception>
    public static void Insert(this IPdfPageCollection pages, PdfPageIndex index, IPdfDocument source, Action<PdfPageInsertOptionsBuilder> options)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(options);
        pages.Insert(index, source, options: PdfPageInsertOptionsBuilder.Apply(PdfPageInsertOptions.Default, options));
    }

    /// <summary>
    /// Inserts pages of <paramref name="source"/> as <see cref="IPdfPageCollection.Insert"/> does, under the policies
    /// <paramref name="options"/> builds.
    /// </summary>
    /// <param name="pages">The pages inserted into.</param>
    /// <param name="index">The index the first page inserted has.</param>
    /// <param name="source">The document the pages come from.</param>
    /// <param name="part">Sets what is taken of it, from <see cref="PdfAssemblyPartOptions.Default"/>.</param>
    /// <param name="options">Sets the policies, from <see cref="PdfPageInsertOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="pages"/>, <paramref name="source"/>, <paramref name="part"/> or <paramref name="options"/> is null.
    /// </exception>
    public static void Insert(
        this IPdfPageCollection pages, PdfPageIndex index, IPdfDocument source, Action<PdfAssemblyPartOptionsBuilder> part, Action<PdfPageInsertOptionsBuilder> options)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(options);
        pages.Insert(
            index,
            source,
            PdfAssemblyPartOptionsBuilder.Apply(PdfAssemblyPartOptions.Default, part),
            PdfPageInsertOptionsBuilder.Apply(PdfPageInsertOptions.Default, options));
    }

    /// <summary>
    /// Inserts the pages made of an image file as <see cref="IPdfPageCollection.InsertImage"/> does, under the options
    /// <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="pages">The pages inserted into.</param>
    /// <param name="index">The index the first page inserted has.</param>
    /// <param name="source">The image file.</param>
    /// <param name="configure">Sets how it becomes pages, from <see cref="PdfImagePageOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="pages"/> or <paramref name="configure"/> is null, or <paramref name="source"/> is its type's default.
    /// </exception>
    public static void InsertImage(this IPdfPageCollection pages, PdfPageIndex index, PdfImageSource source, Action<PdfImagePageOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(pages);
        pages.InsertImage(index, source, PdfImagePageOptionsBuilder.Apply(PdfImagePageOptions.Default, configure));
    }

    /// <summary>
    /// Writes the pages at <paramref name="indexes"/> as a new document, as <see cref="IPdfPageCollection.Extract"/> does,
    /// under the options <paramref name="configure"/> builds.
    /// </summary>
    /// <param name="pages">The pages extracted from.</param>
    /// <param name="output">The stream the new document is written to.</param>
    /// <param name="indexes">The pages to extract, each once.</param>
    /// <param name="configure">Sets the options of the file written, from <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">What receives the progress, or null.</param>
    /// <param name="cancellationToken">Cancels the extraction.</param>
    /// <returns>What was written, and the report of what was left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/>, <paramref name="output"/> or <paramref name="configure"/> is null.</exception>
    public static PdfSaveResult Extract(
        this IPdfPageCollection pages, Stream output, ReadOnlySpan<PdfPageIndex> indexes, Action<PdfSaveOptionsBuilder> configure, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return pages.Extract(output, indexes, PdfSaveOptionsBuilder.Apply(PdfSaveOptions.Default, configure), progress, cancellationToken);
    }
}
