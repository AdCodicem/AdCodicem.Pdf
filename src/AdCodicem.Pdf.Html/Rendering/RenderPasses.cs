using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Renders a document, and again where its text says how many pages there are until it says what there is (ADR 39).</summary>
/// <remarks>
/// The text is first laid out as that of a document of one page, then with the number the time before came to. Most documents ask for nothing of the kind, and are
/// laid out once. What is written each time goes over what was before where the output allows it; where it does not, nothing is written until the number is the one
/// there is, and the document is then laid out once more. Of a document given in sections, the rules of its head say whether the text may ask: one asked for first by a
/// section's own stylesheet comes when what is before it is written, and can be made right only where that can be written again.
/// </remarks>
/// <param name="options">The options.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="progress">Where the render reports how far it has gone, or null.</param>
/// <param name="cancellationToken">Cancels the render.</param>
internal sealed class RenderPasses(PdfRenderOptions options, PdfFontRegistry fonts, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
{
    private const string Circle = "laid out with the numbers found, it comes back to one it had, so that none is right.";
    private const string Changed = "what the source gave as it was written is not what it was the time before.";
    private const string Late = "what is before it was written already. Asked for by a rule of the head of the document, it would be right.";

    /// <summary>Renders a document.</summary>
    /// <param name="source">The HTML.</param>
    /// <param name="output">Where the PDF is written.</param>
    /// <returns>What the last time came to.</returns>
    public async ValueTask<PdfRenderResult> RunAsync(HtmlSource source, Stream output)
    {
        var resources = new LoadedResources(options.Resources);
        var place = new OutputPlace(output);

        // The numbers the text was laid out with: once it comes to one of them again, so would all that came after it.
        var tried = new HashSet<int>(SeededComparer.Instance);
        var count = 1;

        // How many parts the source gave the first time, and another number that it gave since.
        var (first, other) = ((int?)null, (int?)null);
        var isCircle = false;
        var isLast = options.Limits.MaxLayoutPasses == 1;

        for (var pass = 1; ; pass++)
        {
            tried.Add(count);
            var isWritten = true;
            var total = new TotalInText(count, options.FindingCapacity);
            using var operation = new RenderOperation(options, fonts, resources, total, progress, cancellationToken);
            var (pages, parts) = await operation.RunAsync(source, asks => (isWritten = isLast || !asks || place.CanStartAgain) ? output : Stream.Null).ConfigureAwait(false);
            var isSettled = !total.IsAsked || pages == count;
            isCircle |= !isSettled && tried.Contains(pages);
            first ??= parts;
            other = parts == first ? other : parts;

            if (isWritten && (isSettled || isCircle || isLast || !place.CanStartAgain))
            {
                if (!isSettled)
                {
                    Tell(operation, total, pages, isCircle ? Circle : pass == options.Limits.MaxLayoutPasses ? null : isLast ? Changed : Late);
                }

                if (other is not null)
                {
                    operation.Findings.Record(
                        PdfDiagnosticSeverity.Warning,
                        PdfDiagnosticCode.LayoutSourceChanged,
                        string.Create(CultureInfo.InvariantCulture, $"The source gave {first - 1} sections, and {other - 1} when the document was laid out again: it is what the source gave last."));
                }

                return operation.ToResult(pass);
            }

            // What was not written is, as it was found.
            (count, isLast) = isSettled || isCircle ? (count, true) : (pages, pass + 1 == options.Limits.MaxLayoutPasses);

            if (isWritten)
            {
                place.StartAgain();
            }
        }
    }

    /// <summary>Says where the text has another number than that of the pages.</summary>
    /// <param name="operation">The time the document was laid out last.</param>
    /// <param name="total">What the text says.</param>
    /// <param name="pages">How many pages there are.</param>
    /// <param name="reason">Why it is not laid out again; null where the limit alone keeps it from being.</param>
    private void Tell(RenderOperation operation, TotalInText total, int pages, string? reason)
    {
        var what = string.Create(CultureInfo.InvariantCulture, $"The text says here that there are {total.Count} pages, and there are {pages}:");

        foreach (var place in total.Places)
        {
            if (reason is not null)
            {
                operation.Findings.Record(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCode.LayoutForwardReferenceUnsettled,
                    $"{what} {reason}",
                    place);
            }
            else
            {
                operation.Guard.Report(
                    PdfDiagnosticCode.LayoutForwardReferenceUnsettled,
                    nameof(PdfRenderLimits.MaxLayoutPasses),
                    options.Limits.MaxLayoutPasses,
                    $"{what} the document was laid out as many times as it may be.",
                    place);
            }
        }
    }
}
