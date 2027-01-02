using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html;

/// <summary>Renders HTML documents and their styles as PDF (ADR 77).</summary>
/// <remarks>
/// <c>PdfRenderer</c>, of the package <c>AdCodicem.Pdf.Html</c>, implements it; a caller depends on the interface, which a test substitutes, and registers
/// the implementation as a singleton: it holds its options and its fonts, which do not change, and serves any number of threads.
/// </remarks>
public interface IPdfRenderer
{
    /// <summary>Gets how this renderer renders.</summary>
    PdfRenderOptions Options { get; }

    /// <summary>Renders a document.</summary>
    /// <remarks>What the functions, the sections and the streams of the caller throw comes out as it is.</remarks>
    /// <param name="source">The HTML.</param>
    /// <param name="output">
    /// The stream the PDF is written to, from where it stands, forward only, by asynchronous writes alone, and left open. Where the text of the
    /// document says how many pages there are, one that can seek and ends there is cut back to there, and written again (<see cref="PdfRenderResult.LayoutPasses"/>). A render that fails or is
    /// canceled leaves in it what was written, which is no document.
    /// </param>
    /// <param name="progress">Where the render reports the pages laid out (<see cref="PdfProgressStage.LayingOut"/>), then written, both again from zero each time the document is laid out, or null.</param>
    /// <param name="cancellationToken">Cancels the render, and is given to what opens the source, to the streams' reads and writes and to the resolvers.</param>
    /// <returns>The task, whose result says what was rendered, what was loaded for it, and what of the document the PDF does not show as it asks.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; or the document has a character no font has, and <see cref="PdfRenderOptions.Generation"/> refuses those
    /// (<see cref="PdfMissingCharacterPolicy.Refuse"/>).
    /// </exception>
    /// <exception cref="IOException">The source or a stylesheet of <see cref="Options"/> cannot be read, or the output written.</exception>
    /// <exception cref="UnauthorizedAccessException">The source, or a stylesheet of <see cref="Options"/>, is a file that may not be read, or a folder.</exception>
    /// <exception cref="InvalidOperationException">What the source was made with gives a null stream, or a null section.</exception>
    /// <exception cref="PdfLimitExceededException">A limit was reached, and <see cref="PdfRenderOptions.ThrowOnLimit"/> is set.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    ValueTask<PdfRenderResult> RenderAsync(HtmlSource source, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
