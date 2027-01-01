using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.IO;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>One render: a document read, laid out and written, page by page.</summary>
internal sealed class RenderOperation
{
    /// <summary>The nodes walked between two checks of the token: a page holds fewer, a document with nothing to draw has no page to check at.</summary>
    private const int NodesPerCheck = 4096;

    private readonly PdfRenderOptions _options;
    private readonly PdfFontRegistry _fonts;
    private readonly IProgress<PdfProgress>? _progress;
    private readonly CancellationToken _cancellationToken;
    private readonly RenderFindings _findings;
    private readonly LimitGuard _guard;
    private readonly ResourceLoader _resources;
    private OperationMonitor _monitor;

    /// <summary>Where the document's addresses start, which is said once: by the document, or by the head of one given in sections. Null until that is read.</summary>
    private ResourceAddress? _start;

    public RenderOperation(PdfRenderOptions options, PdfFontRegistry fonts, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        (_options, _fonts, _progress, _cancellationToken) = (options, fonts, progress, cancellationToken);
        _findings = new RenderFindings(options.FindingCapacity);
        _guard = new LimitGuard(options, _findings);
        _resources = new ResourceLoader(options.Resources, _guard, _findings);
        _monitor = new OperationMonitor(progress, cancellationToken);
    }

    /// <summary>Renders a document.</summary>
    /// <param name="source">The HTML.</param>
    /// <param name="output">Where the PDF is written.</param>
    public async ValueTask<PdfRenderResult> RunAsync(HtmlSource source, Stream output)
    {
        using var document = new PdfGenerator(_options.Generation, _fonts).Begin(output);
        var pages = new PageFlow(document, _options, _cancellationToken);
        _monitor.Start(PdfProgressStage.LayingOut, -1);

        var parts = new DocumentReader(_guard).ReadAsync(source, _cancellationToken).GetAsyncEnumerator(_cancellationToken);

        await using (parts.ConfigureAwait(false))
        {
            // A part is held by nothing here, where the variable of a foreach would keep it while the next is read.
            while (await parts.MoveNextAsync().ConfigureAwait(false) && await LayOutNextAsync(parts, pages).ConfigureAwait(false))
            {
            }
        }

        if (pages.Count == 0)
        {
            await pages.AddAsync().ConfigureAwait(false);
        }

        _monitor.End(pages.Count);
        _findings.Record(await document.FinishAsync(_progress, _cancellationToken).ConfigureAwait(false));
        return new PdfRenderResult(pages.Count, layoutPasses: 1, _resources.Uses, _findings.ToReport());
    }

    /// <summary>Loads the stylesheets a part of the document links to. Nothing reads them yet: they are asked for, and said to have come or not.</summary>
    private async ValueTask LoadStylesheetsAsync(DocumentPart part)
    {
        var styles = StyleElements.Of(part.Nodes);
        _start ??= styles.Base;

        foreach (var link in styles.Links)
        {
            if (link.GetAttribute("href") is { } href)
            {
                await _resources.LoadAsync(href, _start, HtmlResourceKind.Stylesheet, part.LocationOf(link), _cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Lays out the part of the document its reader is at, which no caller sees.</summary>
    /// <returns>Whether there was room for it all, under <see cref="PdfRenderLimits.MaxPages"/>.</returns>
    private async ValueTask<bool> LayOutNextAsync(IAsyncEnumerator<DocumentPart> parts, PageFlow pages)
    {
        var part = parts.Current;
        await LoadStylesheetsAsync(part).ConfigureAwait(false);

        // Its own, since it holds nodes.
        var lines = new LineFlow(pages, _fonts, _options);
        var walk = new ContentWalk(part.Nodes);
        var (walked, reported, isTooDeep) = (0, pages.Count, false);

        while (walk.MoveNext())
        {
            if (++walked % NodesPerCheck == 0)
            {
                _monitor.Check();
            }

            if (walk is { Current: IElement element, IsEnd: false })
            {
                if (ScriptFinder.Find(element) is { } script)
                {
                    _findings.Record(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.HtmlScriptIgnored, script, part.LocationOf(element));
                }

                if (!isTooDeep && part.Depth + walk.Depth > _options.Limits.MaxBoxDepth)
                {
                    isTooDeep = true;
                    ReportDepth(part.LocationOf(element));
                }
            }

            if (walk.IsShown && !await lines.AddAsync(walk).ConfigureAwait(false))
            {
                RefusePages(part, lines);
                return false;
            }

            if (pages.Count > reported)
            {
                reported = pages.Count;
                _monitor.Advance(reported);
            }
        }

        // What follows a part starts a line of its own: a section is a block.
        if (!await lines.EndLineAsync().ConfigureAwait(false))
        {
            RefusePages(part, lines);
            return false;
        }

        return true;
    }

    /// <summary>Reports the pages left out, from the line that was to be on the first of them.</summary>
    private void RefusePages(DocumentPart part, LineFlow lines)
    {
        var limit = _options.Limits.MaxPages;
        _guard.Report(
            PdfDiagnosticCode.LimitPages,
            nameof(PdfRenderLimits.MaxPages),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The document has more than {limit} pages: what comes after is left out."),
            part.LocationOf(lines.LineStart!));
    }

    private void ReportDepth(HtmlLocation location)
    {
        var limit = _options.Limits.MaxBoxDepth;
        _guard.Report(
            PdfDiagnosticCode.LimitBoxDepth,
            nameof(PdfRenderLimits.MaxBoxDepth),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"Elements are nested more than {limit} deep: those deeper are laid out side by side."),
            location);
    }
}
