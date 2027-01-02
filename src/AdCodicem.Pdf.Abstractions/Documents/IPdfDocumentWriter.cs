using System.ComponentModel;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Writes a new document, a page after another (<see cref="IPdfGenerator.Begin"/>).</summary>
/// <remarks>
/// <para>
/// Adding a page finishes the one before, which is written and let go of: memory follows the heaviest page, not their number, but for
/// a few dozen bytes a page. What is written goes to the stream some 64 KB at a time, and the rest when the document is finished, so
/// that a stream that fails may be noticed some pages later. The
/// synchronous and the asynchronous methods write the same bytes, and may be mixed.
/// </para>
/// <para>
/// A document is not safe to share between threads, and refuses every call until the task of an asynchronous one completes. One never finished is no document: what the stream was given is to be discarded, as
/// it is where a write to the stream failed or was canceled, after which every call is refused.
/// </para>
/// <para>
/// Disposing of a document writes nothing and leaves the stream open: it lets go of the fonts and buffers of one left unfinished, as
/// finishing does of the others', and does not finish it. Every later call throws <see cref="ObjectDisposedException"/>. It does not stop
/// the task of an asynchronous call still under way: <see cref="FinishAsync"/>'s completes the document, and <see cref="AddPageAsync"/>'s fails so.
/// </para>
/// </remarks>
public interface IPdfDocumentWriter : IDisposable
{
    /// <summary>Adds a page, finishing the one before.</summary>
    /// <param name="size">The page's size.</param>
    /// <returns>What draws on the page, until the next is added or the document finished.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="size"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The content of the page before draws an object that is not this document's. It cannot be taken back: neither can the document be
    /// finished.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The document is finished, or an earlier write failed; or the content of the page before leaves something open
    /// (<see cref="PdfContentWriter.Finish"/>), and stays the document's page, to be completed.
    /// </exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    IPdfPageWriter AddPage(PdfPageSize size);

    /// <summary>Adds a page as <see cref="AddPage"/> does, giving the stream what is written through its asynchronous writes.</summary>
    /// <param name="size">The page's size.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's.</param>
    /// <returns>The task, whose result draws on the page; it fails as <see cref="AddPage"/> throws.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    ValueTask<IPdfPageWriter> AddPageAsync(PdfPageSize size, CancellationToken cancellationToken = default);

    /// <summary>Adds a form, which any number of pages then draw (<see cref="PdfContentWriter.DrawForm"/>), written once.</summary>
    /// <remarks>
    /// The form is written with the pages: at once where the last page was added by <see cref="AddPage"/>, otherwise held until the next is
    /// added.
    /// </remarks>
    /// <param name="form">The form, which this finishes.</param>
    /// <returns>What draws the form in the content of this document's pages and forms.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
    /// <exception cref="ArgumentException">The form draws an object that is not this document's.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is finished, or an earlier write failed; or the form is finished already, or its content leaves something open.
    /// </exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    PdfFormReference AddForm(PdfFormWriter form);

    /// <summary>
    /// Adds a form drawn as a page is, text included, as <see cref="AddForm(PdfFormWriter)"/> adds one made beforehand, which a matrix or a
    /// transparency group takes.
    /// </summary>
    /// <remarks>
    /// The colors and the text settings of its text are the style's, whatever was set where the form is shown; the transformation, the
    /// clipping and the opacity are those in force there. An exception <paramref name="draw"/> throws leaves the form out and the document
    /// as usable as it was, though the fonts it drew with stay in it and the characters they lack in its report.
    /// </remarks>
    /// <param name="box">What the form shows, in its own coordinates: what is drawn past it is not shown.</param>
    /// <param name="draw">Draws the form, which is finished when this returns; an <c>async</c> lambda does not compile.</param>
    /// <returns>What draws the form in the content of this document's pages and forms.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area; or the form draws an object that is not this document's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="box"/> is no number a reader holds.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is finished, or an earlier write failed; or the content of the form was finished, or leaves something open.
    /// </exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    /// <example>
    /// <code>
    /// var letterhead = document.AddForm(new PdfRectangle(0, 0, 595, 60), form =&gt; form.DrawText("ACME", 40, 24, heading));
    /// page.Content.DrawForm(letterhead);
    /// </code>
    /// </example>
    PdfFormReference AddForm(PdfRectangle box, Action<IPdfCanvas> draw);

    /// <summary>Refuses, as the caller compiles, a drawing that awaits: the form is finished when the call returns.</summary>
    /// <remarks>
    /// Without it an <c>async</c> lambda would be an <see cref="Action{T}"/>, whose drawing past its first <c>await</c> is lost. The compiler
    /// chooses it too for a lambda that does nothing but throw, which a method says instead.
    /// </remarks>
    /// <param name="box">What the form shows.</param>
    /// <param name="draw">The drawing.</param>
    /// <returns>Nothing: it throws.</returns>
    /// <exception cref="NotSupportedException">Always, where a caller reaches it all the same.</exception>
    [Obsolete("A form is drawn at once: await the data before the call, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    PdfFormReference AddForm(PdfRectangle box, Func<IPdfCanvas, Task> draw) =>
        throw new NotSupportedException("A form is drawn at once: await the data before the call, then draw.");

    /// <summary>
    /// Gives a form that pages draw before what it shows is known, as how many pages there are: <see cref="PdfReservedForm.Fill(Action{IPdfCanvas})"/> draws it,
    /// before the document is finished.
    /// </summary>
    /// <param name="box">What the form shows, in its own coordinates: what is drawn past it is not shown.</param>
    /// <returns>The form.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="box"/> is no number a reader holds.</exception>
    /// <exception cref="InvalidOperationException">The document is finished, or an earlier write failed.</exception>
    /// <example>
    /// <code>
    /// var total = document.ReserveForm(new PdfRectangle(0, 0, 40, 12));
    /// page.Content.DrawForm(total.Form);
    /// // Once every page is added:
    /// total.Fill(form =&gt; form.DrawText($"{count}", 0, 2, small));
    /// </code>
    /// </example>
    PdfReservedForm ReserveForm(PdfRectangle box);

    /// <summary>Finishes the last page and the document: nothing is written to it after.</summary>
    /// <param name="progress">Where the write reports how far it has gone, one unit a page listed, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>What was drawn otherwise than asked, as diagnostics.</returns>
    /// <exception cref="ArgumentException">The content of the last page draws an object that is not this document's.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document has no page, is finished, or an earlier write failed; or the content of the last page leaves something open, and stays
    /// to be completed; or a form that was reserved is not filled, and is still to be.
    /// </exception>
    /// <exception cref="IOException">The stream cannot be written, or the file of a registered font can no longer be read.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">
    /// The file of a font the document draws with was cut since: its letters would be blank. The document has failed.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled: what was written so far stays in the stream.</exception>
    PdfOperationReport Finish(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Finishes the document as <see cref="Finish"/> does, giving it to the stream through its asynchronous writes.</summary>
    /// <param name="progress">Where the write reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's.</param>
    /// <returns>The task, whose result is <see cref="Finish"/>'s report; it fails as <see cref="Finish"/> throws.</returns>
    ValueTask<PdfOperationReport> FinishAsync(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
