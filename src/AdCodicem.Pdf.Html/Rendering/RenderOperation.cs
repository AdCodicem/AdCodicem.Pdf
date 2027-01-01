using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Parsing;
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
    private OperationMonitor _monitor;

    public RenderOperation(PdfRenderOptions options, PdfFontRegistry fonts, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        (_options, _fonts, _progress, _cancellationToken) = (options, fonts, progress, cancellationToken);
        _findings = new RenderFindings(options.FindingCapacity);
        _guard = new LimitGuard(options, _findings);
        _monitor = new OperationMonitor(progress, cancellationToken);
    }

    /// <summary>Renders a document.</summary>
    /// <param name="source">The HTML.</param>
    /// <param name="output">Where the PDF is written.</param>
    public async ValueTask<PdfRenderResult> RunAsync(HtmlSource source, Stream output)
    {
        using var document = new PdfGenerator(_options.Generation, _fonts).Begin(output);
        var pages = new PageFlow(document, _options, _cancellationToken);
        var lines = new LineFlow(pages, _fonts, _options);
        _monitor.Start(PdfProgressStage.LayingOut, -1);

        await foreach (var part in new DocumentReader(_guard).ReadAsync(source, _cancellationToken).ConfigureAwait(false))
        {
            if (!await LayOutAsync(part, lines, pages).ConfigureAwait(false))
            {
                break;
            }
        }

        if (pages.Count == 0)
        {
            await pages.AddAsync().ConfigureAwait(false);
        }

        _monitor.End(pages.Count);
        _findings.Record(await document.FinishAsync(_progress, _cancellationToken).ConfigureAwait(false));
        return new PdfRenderResult(pages.Count, layoutPasses: 1, [], _findings.ToReport());
    }

    /// <summary>Lays out a part of the document.</summary>
    /// <returns>Whether there was room for it all, under <see cref="PdfRenderLimits.MaxPages"/>.</returns>
    private async ValueTask<bool> LayOutAsync(DocumentPart part, LineFlow lines, PageFlow pages)
    {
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
                RefusePages(part.LocationOf(walk.Current));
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
            RefusePages(null);
            return false;
        }

        return true;
    }

    private void RefusePages(HtmlLocation? location)
    {
        var limit = _options.Limits.MaxPages;
        _guard.Report(
            PdfDiagnosticCode.LimitPages,
            nameof(PdfRenderLimits.MaxPages),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The document has more than {limit} pages: what comes after is left out."),
            location);
    }

    private void ReportDepth(HtmlLocation? location)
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
