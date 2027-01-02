using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.IO;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>A document read, laid out and written, page by page, once: <see cref="RenderPasses"/> does it again where it has to.</summary>
internal sealed class RenderOperation : IDisposable
{
    private readonly PdfRenderOptions _options;
    private readonly PdfFontRegistry _fonts;
    private readonly IProgress<PdfProgress>? _progress;
    private readonly CancellationToken _cancellationToken;
    private readonly RenderFindings _findings;
    private readonly LimitGuard _guard;
    private readonly ResourceLoader _resources;
    private readonly TotalInText _total;
    private readonly StylesheetReader _stylesheets;
    private readonly CssFindingReport _report;

    /// <summary>The stylesheets of the options, then those of the document or of the head of its sections.</summary>
    private readonly CssRuleSet _sheets = new(new CssLayers());

    /// <summary>The rules of <see cref="_sheets"/>, which hold for each section. Null until these are read.</summary>
    private DocumentRules? _common;
    private OperationMonitor _monitor;

    /// <summary>Where the document's addresses start, which is said once: by the document, or by the head of one given in sections. Null until that is read.</summary>
    private ResourceAddress? _start;

    /// <summary>How many pages were written.</summary>
    private int _pages;

    /// <summary>What is written. Null until the text of the document is known to say how many pages there are, or not to.</summary>
    private GeneratedDocument? _document;

    /// <summary>How many parts the source gave.</summary>
    private int _parts;

    /// <summary>Makes ready to lay out a document.</summary>
    /// <param name="options">The options.</param>
    /// <param name="fonts">The fonts.</param>
    /// <param name="loaded">What was loaded for the document the time before.</param>
    /// <param name="total">How many pages there are, where the text says it.</param>
    /// <param name="progress">Where it reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels it.</param>
    public RenderOperation(PdfRenderOptions options, PdfFontRegistry fonts, LoadedResources loaded, TotalInText total, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        (_options, _fonts, _total, _progress, _cancellationToken) = (options, fonts, total, progress, cancellationToken);
        _findings = new RenderFindings(options.FindingCapacity);
        _guard = new LimitGuard(options, _findings);
        _resources = new ResourceLoader(loaded, _guard, _findings);
        _stylesheets = new StylesheetReader(_resources, _guard, _findings, new CssConditions(new CssMediaQueries(CssMedia.Of(options)), new DeclaredCssSupport(_guard.Limits.MaxSelectorDepth)));
        _report = new CssFindingReport(_findings, _guard);
        _monitor = new OperationMonitor(progress, cancellationToken);
    }

    /// <summary>Gets what was found.</summary>
    public RenderFindings Findings => _findings;

    /// <summary>Gets what says that a limit is reached.</summary>
    public LimitGuard Guard => _guard;

    /// <summary>Renders the document.</summary>
    /// <param name="source">The HTML.</param>
    /// <param name="open">
    /// Gives where the PDF is written, asked once before any of it is: from whether the text says how many pages there are, or may where it is not all read yet.
    /// </param>
    /// <returns>How many pages there are, and how many parts the source gave.</returns>
    public async ValueTask<(int Pages, int Parts)> RunAsync(HtmlSource source, Func<bool, Stream> open)
    {
        _monitor.Start(PdfProgressStage.LayingOut, -1);

        await ReadStylesheetsAsync(_sheets).ConfigureAwait(false);

        // Those of the document count apart.
        _sheets.Length = 0;
        var parts = new DocumentReader(_guard).ReadAsync(source, _cancellationToken).GetAsyncEnumerator(_cancellationToken);

        try
        {
            await using (parts.ConfigureAwait(false))
            {
                await LayOutAsync(parts, open, source is HtmlSections).ConfigureAwait(false);
            }

            _monitor.End(_pages);
            _findings.Record(await _document!.FinishAsync(_progress, _cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            _document?.Dispose();
        }

        return (_pages, _parts);
    }

    /// <summary>Gives what the render came to.</summary>
    /// <param name="passes">How many times the document was laid out.</param>
    /// <returns>The result.</returns>
    public PdfRenderResult ToResult(int passes) => new(_pages, passes, _resources.Uses, _findings.ToReport());

    /// <inheritdoc/>
    public void Dispose()
    {
        _sheets.Dispose();
        _stylesheets.Dispose();
    }

    /// <summary>Reads the stylesheets of the options, which go before those of every document.</summary>
    private async ValueTask ReadStylesheetsAsync(CssRuleSet rules)
    {
        for (var index = 0; index < _options.Stylesheets.Count; index++)
        {
            switch (_options.Stylesheets[index])
            {
                case HtmlStylesheetText text:
                    var source = new CssSource(string.Create(CultureInfo.InvariantCulture, $"stylesheet {index + 1}"));
                    await _stylesheets.ReadAsync(text.Css, source, ResourceAddress.Root, string.Empty, rules, _cancellationToken).ConfigureAwait(false);
                    break;

                case HtmlStylesheetFile file:
                    // The application names this one file: what it imports beside it is allowed as anything else is.
                    var bytes = await File.ReadAllBytesAsync(file.Path, _cancellationToken).ConfigureAwait(false);
                    var address = AddressResolver.Resolve(new Uri(Path.GetFullPath(file.Path)).AbsoluteUri, ResourceAddress.Root);
                    await _stylesheets.ReadFileAsync(bytes, file.Path, address, rules, _cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }

    /// <summary>Reads the stylesheets a part of the document names or has, in their order.</summary>
    private async ValueTask ReadStylesheetsAsync(DocumentPart part, StyleElements styles, CssRuleSet rules)
    {
        _start ??= styles.Base;

        foreach (var element in styles.Stylesheets)
        {
            _cancellationToken.ThrowIfCancellationRequested();

            if (!_stylesheets.Applies(element.GetAttribute("media")))
            {
                continue;
            }

            var location = part.LocationOf(element);

            if (element.LocalName == "style")
            {
                var source = new CssSource(part.Source, location.Line, location.Column + StyleElements.LengthOfTag(element));
                await _stylesheets.ReadAsync(StyleElements.TextOf(element), source, _start, part.Encoding, rules, _cancellationToken).ConfigureAwait(false);
            }
            else if (element.GetAttribute("href") is { } href)
            {
                // Obsolete, and still what a browser asks first (HTML Standard, 4.6.8.23).
                await _stylesheets.ReadAsync(href, _start, location, element.GetAttribute("charset") is { } charset && CssEncoding.Find(charset) is not null ? charset : part.Encoding, rules, _cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Reads the rules a part of the document has: those of the first hold for the sections that come after it, which may have their own.</summary>
    private async ValueTask<DocumentRules> ReadRulesAsync(DocumentPart part, bool hasSections)
    {
        var styles = StyleElements.Of(part.Nodes);

        if (_common is not { } common)
        {
            await ReadStylesheetsAsync(part, styles, _sheets).ConfigureAwait(false);
            var isQuirky = part.Document.CompatMode == "BackCompat";
            common = new DocumentRules(new CssNames(), isQuirky, _sheets, _guard.Limits.MaxSelectorDepth, _report, _cancellationToken);
            _common = common;

            if (hasSections)
            {
                _stylesheets.KeepLoaded();
            }
            else
            {
                Dispose();
            }

            return common;
        }

        if (styles.Stylesheets.Count == 0)
        {
            return common;
        }

        using var sheets = _sheets.Copy();
        await ReadStylesheetsAsync(part, styles, sheets).ConfigureAwait(false);
        var rules = common.With(sheets, _cancellationToken);
        _stylesheets.EndPart();
        return rules;
    }

    /// <summary>Lays out the document, and writes each page once it is.</summary>
    private async ValueTask LayOutAsync(IAsyncEnumerator<DocumentPart> parts, Func<bool, Stream> open, bool hasSections)
    {
        // Held by nothing once the last page is laid out.
        var boxes = new DocumentBoxes(_options, new RegisteredFontMeasures(_fonts), _guard, _findings, _report, _total, _cancellationToken);

        // A source gives one part at least.
        await parts.MoveNextAsync().ConfigureAwait(false);
        var root = await ReadFirstAsync(boxes, parts, hasSections).ConfigureAwait(false);

        var document = _document = (GeneratedDocument)new PdfGenerator(_options.Generation, _fonts).Begin(open(_total.IsAsked || (hasSections && _common!.MayAskForTotal())));
        using var lines = new InlineLayout(_fonts, _options.Hyphenator, _guard, _findings, cache: null, _cancellationToken);
        var blocks = new BlockLayout(lines, _cancellationToken) { MostAgain = _guard.Limits.MaxNodes };
        var frames = boxes.FramesWith(blocks);
        var totals = new PageTotalForms(document);

        if (root is null)
        {
            // Nothing shows, and what is wrong in it is told all the same.
            while (!boxes.Sections.IsComplete)
            {
                await ReadNextAsync(boxes, parts).ConfigureAwait(false);
            }

            await WriteAsync(document, boxes.BlankPage, frames, totals, backdrop: null).ConfigureAwait(false);
            FillTotals();
            return;
        }

        var paginator = new Paginator(blocks, boxes, new BreakReport(_findings, boxes.Locate), _guard, boxes.Locate, boxes.Fixed);
        await paginator.PaginateAsync(root, boxes.Sections, () => ReadNextAsync(boxes, parts), page => WriteAsync(document, page, frames, totals, FragmentPainter.BackdropOf(root))).ConfigureAwait(false);
        FillTotals();

        void FillTotals()
        {
            frames.End(_pages);
            totals.Fill(frames.TakeEnded(), frames.Fill, _cancellationToken);
        }
    }

    private async ValueTask<Box?> ReadFirstAsync(DocumentBoxes boxes, IAsyncEnumerator<DocumentPart> parts, bool hasSections)
    {
        var part = parts.Current;
        _parts++;
        var rules = await ReadRulesAsync(part, hasSections).ConfigureAwait(false);
        var root = boxes.AddDocument(part, rules, hasSections);
        rules.EndPart();

        return root;
    }

    private async ValueTask ReadNextAsync(DocumentBoxes boxes, IAsyncEnumerator<DocumentPart> parts)
    {
        _monitor.Check();

        if (!await parts.MoveNextAsync().ConfigureAwait(false))
        {
            boxes.EndSections();
            return;
        }

        // By the reader alone, which lets go of it as it reads the next.
        var part = parts.Current;
        _parts++;
        var rules = await ReadRulesAsync(part, hasSections: true).ConfigureAwait(false);
        boxes.AddSection(part, rules);
        rules.EndPart();
    }

    private async ValueTask WriteAsync(GeneratedDocument document, LaidOutPage page, PageFrames frames, PageTotalForms totals, Box? backdrop)
    {
        var (sheet, content, around) = (page.Sheet, page.Sheet.Content, frames.Of(page));

        // Those of the groups that end before this page: a run of a thousand invoices keeps none of them.
        totals.Fill(frames.TakeEnded(), frames.Fill, _cancellationToken);
        var canvas = await document.AddPageAsync(new PdfPageSize(PointsOf(sheet.Width), PointsOf(sheet.Height)), sheet.Rotation, _cancellationToken).ConfigureAwait(false);
        var margins = new MarginPainter(document, canvas, sheet, totals, _cancellationToken);
        margins.PaintSheet(around.Context);
        margins.Paint(around.Under);
        var painter = PainterOn(canvas, backdrop);
        painter.PaintBackdrop(sheet);
        margins.PaintBorders(around.Context);
        painter.Paint(page.Root, page.Fixed, DrawingOf);
        margins.Paint(around.Over);

        _monitor.Advance(++_pages);

        FragmentPainter PainterOn(GeneratedCanvas on, Box? behind) =>
            new(on, content.Left / CssMedia.PixelsPerPoint, (sheet.Height - content.Top) / CssMedia.PixelsPerPoint, behind, totals, _cancellationToken);

        // Where the page has it, and as large as the page: it is drawn on the others without a move.
        PdfFormReference DrawingOf(FixedPart part) => part.Drawing ??= document.AddForm(
            new PdfRectangle(0, 0, PointsOf(sheet.Width), PointsOf(sheet.Height)),
            on =>
            {
                var one = PainterOn((GeneratedCanvas)on, behind: null);

                foreach (var box in part.Boxes)
                {
                    one.Paint(box);
                }
            });

        // A size is as near as can be to what it was before it was in pixels: the least and the greatest are allowed.
        static double PointsOf(double pixels) => Math.Clamp(Math.Round(pixels / CssMedia.PixelsPerPoint, 9), PdfPageSize.Least, PdfPageSize.Greatest);
    }
}
