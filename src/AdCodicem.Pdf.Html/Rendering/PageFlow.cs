using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Draws lines one under the other, on as many pages as they take.</summary>
/// <param name="document">The document the pages are added to.</param>
/// <param name="options">The size of the pages, their margins, and how many there may be.</param>
/// <param name="cancellationToken">Given to the writes of the output.</param>
internal sealed class PageFlow(IPdfDocumentWriter document, PdfRenderOptions options, CancellationToken cancellationToken)
{
    /// <summary>The height of a line, to the size of its largest text: what <c>line-height: normal</c> gives with the usual fonts, near enough.</summary>
    private const double LineSpacing = 1.2;

    /// <summary>How far above and under its baseline the letters of the Liberation fonts go, to the size of the text.</summary>
    private const double Ascent = 0.905;
    private const double Descent = 0.212;

    private IPdfPageWriter? _page;

    /// <summary>What the lines of the page have taken of its height.</summary>
    private double _used;

    /// <summary>Gets how many pages there are.</summary>
    public int Count { get; private set; }

    /// <summary>Adds a page, under the last.</summary>
    public async ValueTask AddAsync()
    {
        _page = await document.AddPageAsync(options.PageSize, cancellationToken).ConfigureAwait(false);
        _used = 0;
        Count++;
    }

    /// <summary>Draws a line under the last, on a new page where it does not fit in what is left of this one.</summary>
    /// <param name="line">The line.</param>
    /// <returns>Whether it was drawn: false where that page would be one more than the options allow.</returns>
    public async ValueTask<bool> AddLineAsync(IReadOnlyList<LinePiece> line)
    {
        var size = line.Max(static piece => (double)piece.Style.Size);
        var height = size * LineSpacing;
        var (margins, page) = (options.Margins, options.PageSize);

        // A line higher than a page goes on one all the same, where nothing is above it.
        if (_page is null || (_used > 0 && _used + height > page.Height - margins.Top - margins.Bottom))
        {
            if (Count >= options.Limits.MaxPages)
            {
                return false;
            }

            await AddAsync().ConfigureAwait(false);
        }

        var x = margins.Left;
        var y = page.Height - margins.Top - _used - ((height - ((Ascent + Descent) * size)) / 2) - (Ascent * size);

        foreach (var piece in line)
        {
            // What follows a word wider than the page starts out of it, where nobody sees it.
            if (x >= page.Width)
            {
                break;
            }

            _page!.DrawText(piece.Text, x, y, piece.Style);
            x += piece.Width;
        }

        _used += height;
        return true;
    }
}
