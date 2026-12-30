using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>A mark <c>adpdf stamp</c> puts, from its options or from a plan: one of the kinds a plan names.</summary>
/// <param name="Mark">What every kind of mark says.</param>
/// <param name="Kind">The kind's name, in a plan and in the JSON.</param>
internal closed record PlannedMark(PdfMark Mark, string Kind)
{
    /// <summary>Puts the mark on <paramref name="document"/> through <paramref name="stamper"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="stamper">What puts it.</param>
    /// <param name="where">The mark's place in the plan, which a refusal of its pages names; empty for one the options give.</param>
    /// <exception cref="ToolUsageException">The document lacks a page the mark names.</exception>
    public abstract MarkPut PutOn(IPdfDocument document, IPdfStamper stamper, string where);

    /// <summary>Gives the pages <paramref name="selection"/> names in <paramref name="document"/>, a refusal naming <paramref name="where"/>.</summary>
    protected static IReadOnlyList<PdfPageIndex> PagesOf(PdfPageSelection selection, IPdfDocument document, string where)
    {
        try
        {
            return selection.ResolveIn(document);
        }
        catch (ToolUsageException exception) when (where.Length > 0)
        {
            throw new ToolUsageException($"{where}: {exception.Message}");
        }
    }

    /// <summary>Gives the place of a member of the mark at <paramref name="where"/>.</summary>
    protected static string At(string where, string member) => where.Length > 0 ? $"{where}.{member}" : where;
}

/// <summary>A stamp.</summary>
/// <param name="Stamp">The stamp.</param>
internal sealed record PlannedStamp(PdfStamp Stamp) : PlannedMark(Stamp, "stamp")
{
    /// <inheritdoc/>
    public override MarkPut PutOn(IPdfDocument document, IPdfStamper stamper, string where)
    {
        var pages = PagesOf(Stamp.Pages, document, At(where, "pages"));
        stamper.Stamp(document, Stamp);
        return new MarkPut(pages, []);
    }
}

/// <summary>A header, a footer or both.</summary>
/// <param name="HeaderFooter">The two.</param>
internal sealed record PlannedHeaderFooter(PdfHeaderFooter HeaderFooter) : PlannedMark(HeaderFooter, "headerFooter")
{
    /// <inheritdoc/>
    public override MarkPut PutOn(IPdfDocument document, IPdfStamper stamper, string where)
    {
        var pages = PagesOf(HeaderFooter.Pages, document, At(where, "pages"));
        stamper.Stamp(document, HeaderFooter);
        return new MarkPut(HeaderFooter.SkipFirstPage ? [.. pages.Where(static page => page != default)] : pages, []);
    }
}

/// <summary>The stamp of the pieces of a case file.</summary>
/// <param name="Exhibit">The stamp.</param>
/// <param name="Pieces">The pieces the document holds.</param>
internal sealed record PlannedExhibit(PdfExhibitStamp Exhibit, IReadOnlyList<PdfPiece> Pieces) : PlannedMark(Exhibit, "exhibit")
{
    /// <inheritdoc/>
    public override MarkPut PutOn(IPdfDocument document, IPdfStamper stamper, string where)
    {
        // Looked at first, each piece by its place: the library's refusal names a page, and not whose it is.
        for (var at = 0; at < Pieces.Count; at++)
        {
            _ = PagesOf(Pieces[at].Pages, document, At(where, string.Create(CultureInfo.InvariantCulture, $"pieces[{at}].pages")));
        }

        try
        {
            var stamped = stamper.Stamp(document, Exhibit, Pieces);
            var marked = new List<PdfPageIndex>();

            foreach (var piece in stamped)
            {
                // A page number stands on every page of the piece; a stamp without one may stand on its first alone.
                marked.AddRange(Exhibit.Extent == PdfExhibitExtent.EveryPage || Exhibit.PageNumbers is not null ? piece.Pages : piece.Pages.Take(1));

                if (Exhibit.Separators is not null && piece.Separator is { } separator)
                {
                    marked.Add(separator);
                }
            }

            return new MarkPut(marked, stamped);
        }
        catch (ArgumentException exception)
        {
            throw new ToolUsageException($"{(where.Length > 0 ? $"{where}.pieces: " : string.Empty)}{MarkRefusals.PagesFromOne(exception.WithoutParameter())}");
        }
    }
}

/// <summary>What putting a mark did.</summary>
/// <param name="Pages">The pages that have it, as they are now.</param>
/// <param name="Pieces">Where each piece now is, for an exhibit stamp; none for another mark.</param>
internal sealed record MarkPut(IReadOnlyList<PdfPageIndex> Pages, IReadOnlyList<PdfStampedPiece> Pieces);
