using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.IO;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>One render: a document read, laid out and written, page by page.</summary>
internal sealed class RenderOperation : IDisposable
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
    private readonly StylesheetReader _stylesheets;
    private readonly CssFindingReport _report;
    private readonly StylePage _page;

    /// <summary>The stylesheets of the options, then those of the document or of the head of its sections.</summary>
    private readonly CssRuleSet _sheets = new(new CssLayers());

    /// <summary>The rules of <see cref="_sheets"/>, which hold for each section, and what reads the attributes of them all. Null until these are read.</summary>
    private (DocumentRules Rules, StyleAttributes Attributes)? _common;
    private OperationMonitor _monitor;

    /// <summary>Where the document's addresses start, which is said once: by the document, or by the head of one given in sections. Null until that is read.</summary>
    private ResourceAddress? _start;

    public RenderOperation(PdfRenderOptions options, PdfFontRegistry fonts, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
    {
        (_options, _fonts, _progress, _cancellationToken) = (options, fonts, progress, cancellationToken);
        _findings = new RenderFindings(options.FindingCapacity);
        _guard = new LimitGuard(options, _findings);
        _resources = new ResourceLoader(options.Resources, _guard, _findings);
        _stylesheets = new StylesheetReader(_resources, _guard, _findings, new CssConditions(new CssMediaQueries(CssMedia.Of(options)), new DeclaredCssSupport(_guard.Limits.MaxSelectorDepth)));
        _report = new CssFindingReport(_findings, _guard);
        _page = new StylePage(
            new RegisteredFontMeasures(fonts),
            (options.PageSize.Width - options.Margins.Left - options.Margins.Right) * CssMedia.PixelsPerPoint,
            (options.PageSize.Height - options.Margins.Top - options.Margins.Bottom) * CssMedia.PixelsPerPoint);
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

        await ReadStylesheetsAsync(_sheets).ConfigureAwait(false);

        // Those of the document count apart.
        _sheets.Length = 0;
        var parts = new DocumentReader(_guard).ReadAsync(source, _cancellationToken).GetAsyncEnumerator(_cancellationToken);

        await using (parts.ConfigureAwait(false))
        {
            // A part is held by nothing here, where the variable of a foreach would keep it while the next is read.
            while (await parts.MoveNextAsync().ConfigureAwait(false) && await LayOutNextAsync(parts, pages, source is HtmlSections).ConfigureAwait(false))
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

        if (_common is not { Rules: var common })
        {
            await ReadStylesheetsAsync(part, styles, _sheets).ConfigureAwait(false);
            var isQuirky = part.Document.CompatMode == "BackCompat";
            common = new DocumentRules(new CssNames(), isQuirky, _sheets, _guard.Limits.MaxSelectorDepth, _report, _cancellationToken);
            _common = (common, new StyleAttributes(isQuirky, _report));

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

    /// <summary>Gives the walk through a part of the document, which styles its elements as it comes to them.</summary>
    private ContentWalk WalkThrough(DocumentPart part, DocumentRules rules)
    {
        var tree = ElementTree.Read(part.Document, rules.Names);
        var styles = new DocumentStyles(tree, rules, _common!.Value.Attributes, Locate, part.Source, new StyleEnvironment(_guard, _report), _page);
        return new ContentWalk(part, tree, styles);

        CssSource Locate(int element)
        {
            var source = tree[element].Source;
            var location = part.LocationOf(source);
            return new CssSource(location.Source, location.Line, location.Column + (part.HasPlace(source) ? StyleElements.LengthBeforeStyle(source) : 0));
        }
    }

    /// <summary>Lays out the part of the document its reader is at, which no caller sees.</summary>
    /// <returns>Whether there was room for it all, under <see cref="PdfRenderLimits.MaxPages"/>.</returns>
    private async ValueTask<bool> LayOutNextAsync(IAsyncEnumerator<DocumentPart> parts, PageFlow pages, bool hasSections)
    {
        var part = parts.Current;
        var rules = await ReadRulesAsync(part, hasSections).ConfigureAwait(false);

        // Its own, since it holds nodes.
        var lines = new LineFlow(pages, _fonts, _options);
        var walk = WalkThrough(part, rules);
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

        rules.EndPart();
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
