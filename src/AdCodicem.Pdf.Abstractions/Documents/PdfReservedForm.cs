using System.ComponentModel;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A form that pages show before what it holds is known, as how many pages there are: it is drawn once that is (<see cref="IPdfDocumentWriter.ReserveForm"/>).</summary>
public abstract class PdfReservedForm
{
    private protected PdfReservedForm()
    {
    }

    /// <summary>Gets what draws the form in the content of this document's pages and forms, before <see cref="Fill(Action{IPdfCanvas})"/> as after it.</summary>
    public abstract PdfFormReference Form { get; }

    /// <summary>Draws the form, once, and writes it: every page that shows it shows that.</summary>
    /// <remarks>An exception <paramref name="draw"/> throws leaves the form to be filled, and the document as usable as it was.</remarks>
    /// <param name="draw">Draws the form, as in <see cref="IPdfDocumentWriter.AddForm(PdfRectangle, Action{IPdfCanvas})"/>; an <c>async</c> lambda does not compile.</param>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    /// <exception cref="ArgumentException">The form draws an object that is not this document's, or draws itself, if only through another form.</exception>
    /// <exception cref="InvalidOperationException">
    /// The form is filled already; the document is finished, or an earlier write failed; or the content of the form was finished, or leaves something open.
    /// </exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    public abstract void Fill(Action<IPdfCanvas> draw);

    /// <summary>Refuses, as the caller compiles, a drawing that awaits: the form is finished when the call returns.</summary>
    /// <param name="draw">The drawing.</param>
    /// <exception cref="NotSupportedException">Always, where a caller reaches it all the same.</exception>
    [Obsolete("A form is drawn at once: await the data before the call, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Fill(Func<IPdfCanvas, Task> draw) =>
        throw new NotSupportedException("A form is drawn at once: await the data before the call, then draw.");
}
