using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>The pages of other documents and the images a stamp draws, brought into the document it is put on (<see cref="PageOverlay"/>).</summary>
internal static class StampForms
{
    /// <summary>Refuses a stamp that draws a page it cannot, before anything is changed.</summary>
    /// <param name="document">The document stamped.</param>
    /// <param name="stamp">The stamp.</param>
    /// <exception cref="ArgumentException">A page is of the document itself, or of one the library's reader did not open.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A page is past the last of its document.</exception>
    /// <exception cref="InvalidOperationException">Marks were put on the pages of its document.</exception>
    /// <exception cref="ObjectDisposedException">Either document was disposed.</exception>
    public static void Check(PdfDocument document, PdfStamp stamp)
    {
        document.ThrowIfDisposed();

        foreach (var element in stamp.Elements)
        {
            if (element is not PdfStampPage page)
            {
                continue;
            }

            var from = PdfDocument.Of(page.Document, nameof(stamp));
            from.ThrowIfDisposed();

            if (ReferenceEquals(from, document))
            {
                throw new ArgumentException("The stamp draws a page of the document it is put on: open the file a second time, and take the page from there.", nameof(stamp));
            }

            from.ThrowIfMarked();

            // Before its pages are counted: reading one could rebuild the index, and leave fewer.
            from.SettleIndex();

            if (page.Index >= from.Pages.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(stamp), page.Index, string.Create(
                    CultureInfo.InvariantCulture, $"The stamp draws the page at index {page.Index} of a document of {from.Pages.Count}."));
            }
        }
    }

    /// <summary>Brings what <paramref name="stamp"/> draws, all or, where one is refused, none.</summary>
    /// <param name="document">The document stamped, which <see cref="Check"/> let through.</param>
    /// <param name="stamp">The stamp.</param>
    /// <param name="judge">What judges them by what the document claims; null where it claims nothing.</param>
    /// <returns>The form each of its pages and images became, in their order.</returns>
    /// <exception cref="Diagnostics.PdfConformanceException">One breaks a claim, and the policy refuses it.</exception>
    public static PageEdit.BroughtForms Bring(PdfDocument document, PdfStamp stamp, ClaimJudge? judge)
    {
        var count = stamp.Elements.Count(static element => element is PdfStampPage or PdfStampImage);

        if (count == 0)
        {
            return PageEdit.BroughtForms.None;
        }

        // One is refused whole by itself, and the changes, as many as the pages brought before it, need no copy to go back to.
        PdfDocument.ChangesMark? before = count > 1 ? document.MarkChanges() : null;
        var opened = new List<PdfDocument>();
        var forms = new List<PageForm>(count);
        var carried = new List<PageEdit.Carried>(count);

        try
        {
            foreach (var element in stamp.Elements)
            {
                switch (element)
                {
                    case PdfStampPage page:
                        judge?.Page(PdfDocument.Of(page.Document).Claims.Read());
                        forms.Add(PageOverlay.Bring(document, PdfDocument.Of(page.Document), page.Index, carried));
                        break;
                    case PdfStampImage image:
                        forms.Add(PageOverlay.BringImage(document, image.Source, image.Size is not PdfTrueStampSize, opened, judge, carried));
                        break;
                    case PdfStampLine or PdfStampRule or PdfStampDrawing:
                        break;
                }
            }

            if (document.Changes is { } changes && !forms.TrueForAll(changes.HoldsForm))
            {
                throw new InvalidOperationException(
                    "What the stamp draws was let go of while it was put: a mark, or a page that has one, was removed from the callback of an image. Nothing was stamped.");
            }
        }
        catch
        {
            if (before is { } mark)
            {
                document.RestoreChanges(mark);
            }

            foreach (var image in opened)
            {
                image.Dispose();
            }

            throw;
        }

        // The saves read the images' data from them.
        foreach (var image in opened)
        {
            document.Own(image);
        }

        return new PageEdit.BroughtForms([.. forms], [.. carried]);
    }
}
