using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Makes the boxes of a document from its parts, as they are read, and gives the sheets of its pages. A part is kept for as long as a box of it is.</summary>
/// <param name="options">The options.</param>
/// <param name="fonts">The measures of the fonts.</param>
/// <param name="guard">The limits.</param>
/// <param name="findings">Where findings go.</param>
/// <param name="report">Where those of stylesheets go.</param>
/// <param name="total">How many pages there are, where the text says it.</param>
/// <param name="cancellationToken">Checked as boxes are made.</param>
internal sealed class DocumentBoxes(PdfRenderOptions options, IFontMeasures fonts, LimitGuard guard, RenderFindings findings, CssFindingReport report, TotalInText total, CancellationToken cancellationToken) : IPageSheets
{
    /// <summary>What is known of the parts, by their documents: an element gives its own, and no part lives on by being here.</summary>
    private readonly ConditionalWeakTable<IDocument, Place> _places = [];

    /// <summary>What gives the sheets of the pages that are held, so that the margins of one are those of its sheet.</summary>
    private readonly ConditionalWeakTable<PageTraits, DocumentPages> _pages = [];

    private readonly CounterScopes _counters = new();
    private readonly ReadElements _written = new();
    private PlainBlocks? _plain;

    /// <summary>The document the sections are in, which is held as long as they come; null before it is read.</summary>
    private IDocument? _headDocument;

    /// <summary>How many boxes were made.</summary>
    private int _order;

    /// <summary>Whether a table with more columns than there may be was told of.</summary>
    private bool _hasToldTooWide;

    /// <summary>Whether a table whose rows are left out was told of.</summary>
    private bool _hasToldTooLong;

    /// <summary>Whether a part read has children of the body.</summary>
    private bool _hasBodyChildren;

    /// <summary>What made the boxes around the sections, and is to end them; null where there are none: what it knows of the elements of a document given whole is let go once its boxes are made.</summary>
    private BoxBuilder? _head;

    private Opening? _first;

    /// <summary>Gets the blocks of the sections. It is complete where the document is given whole.</summary>
    internal SectionBlocks Sections { get; } = new();

    /// <summary>Gets the boxes that are at one place of each page.</summary>
    internal FixedBoxes Fixed { get; } = new();

    /// <summary>Gets the one page of a document that shows nothing.</summary>
    internal LaidOutPage BlankPage
    {
        get
        {
            var traits = new PageTraits(string.Empty, 1, PageSide.Right, IsBlank: false, []);

            _pages.Add(traits, _first!.Pages);

            return new LaidOutPage(traits, _first.Pages.Of(traits), Root: null, []);
        }
    }

    /// <summary>Makes the boxes of a document, or of the one the sections are in.</summary>
    /// <param name="part">The document.</param>
    /// <param name="rules">Its rules.</param>
    /// <param name="hasSections">Whether sections come after it.</param>
    /// <returns>Its box; null where none of it is displayed.</returns>
    internal Box? AddDocument(DocumentPart part, DocumentRules rules, bool hasSections)
    {
        var tree = ElementTree.Read(part.Document, rules.Names);
        ShareBody(tree, hasSections);
        Look(part, tree);
        var attributes = new StyleAttributes(tree.IsQuirky, report);
        var area = AreaFor(part, tree, rules);
        var environment = new StyleEnvironment(guard, report);
        var builder = BuilderFor(part, tree, rules, attributes, area, environment);
        var place = new Place { Part = part };
        _places.Add(part.Document, place);
        _headDocument = hasSections ? part.Document : null;
        var root = tree[0].Source;
        var box = hasSections ? builder.BuildHead(root, Sections) : builder.Build(root);
        _order = builder.Order;
        Fixed.Add(builder.Fixed, after: 0);
        place.Pages = new DocumentPages(rules.Pages, environment, fonts, options, tree.IsQuirky, builder.RootStyle!);
        _first = new Opening(rules, attributes, area, place.Pages, StylesOfNone(part, rules, attributes, area), new BoxSource(root, tree.Names[tree[0].Language]));

        if (hasSections)
        {
            _head = builder;
        }
        else
        {
            Sections.Complete();
        }

        return box;
    }

    /// <summary>Makes the boxes of a section.</summary>
    /// <param name="part">The section.</param>
    /// <param name="rules">Its rules: those of the document, or others it has with them.</param>
    internal void AddSection(DocumentPart part, DocumentRules rules)
    {
        // The limits left no room for anything of it.
        if (part.Body is not { } body)
        {
            return;
        }

        var (common, attributes, area) = (_first!.Rules, _first.Attributes, _first.Area);
        var tree = ElementTree.Read(part.Document, rules.Names);
        ShareBody(tree, hasSections: true);
        Look(part, tree);
        var environment = new StyleEnvironment(guard, report);
        var builder = BuilderFor(part, tree, rules, attributes, area, environment);

        // Its body is let go of with its boxes, and not with its document, which an element that runs from it holds.
        var place = new Place { Part = part with { Body = null } };
        _places.Add(part.Document, place);
        var before = Sections.Count;
        builder.BuildSection(tree[0].Source, body, Sections, part.HasPlace);
        place.Pages = ReferenceEquals(rules, common) ? _first.Pages : new DocumentPages(rules.Pages, environment, fonts, options, tree.IsQuirky, builder.RootStyle!);
        _order = builder.Order;
        Fixed.Add(builder.Fixed, after: before);

        foreach (var box in builder.Fixed)
        {
            // Every page from here on has it: out of its section, it holds nothing of that one.
            _headDocument!.AdoptNode(box.Box.Source.Element);
        }
    }

    /// <summary>Ends the document, once its last section was added.</summary>
    internal void EndSections()
    {
        var builder = _head!;
        var count = builder.Fixed.Count;
        builder.Order = _order;
        builder.EndSections();
        Fixed.Add([.. builder.Fixed.Skip(count)], after: Sections.Count);
    }

    /// <summary>Gives where an element is.</summary>
    /// <param name="element">The element.</param>
    /// <returns>Its place.</returns>
    internal HtmlLocation Locate(IElement element) => PlaceOf(element).Part.LocationOf(element);

    /// <inheritdoc/>
    public PageSheet Of(PageTraits page, IElement first)
    {
        var pages = PlaceOf(first).Pages!;
        _pages.AddOrUpdate(page, pages);

        return pages.Of(page);
    }

    /// <summary>Gives what lays out what is around the content of the pages, whose counters and quotes are those of the whole document.</summary>
    /// <param name="blocks">What lays out blocks.</param>
    /// <returns>It, which is asked for each page once.</returns>
    internal PageFrames FramesWith(BlockLayout blocks)
    {
        var totals = new PageTotals(options.ReservedCounterDigits, blocks, _first!.Styles, _first.Root, findings, Locate);
        var contents = new PageMarginContents(_first.Styles, new CounterStyles(_first.Rules.CounterStyles), guard, Locate, totals, _first.Root);

        return new PageFrames(PagesOf, contents, totals, blocks, _first.Styles, _first.Root);

        DocumentPages PagesOf(PageTraits page) => _pages.TryGetValue(page, out var pages) ? pages : throw new InvalidOperationException("A page has a sheet before it has margins.");
    }

    /// <inheritdoc/>
    public void LetGoBefore(IElement first) => _written.LetGoBefore(first);

    private Place PlaceOf(IElement element) =>
        element.Owner is { } document && _places.TryGetValue(document, out var place) ? place : throw new InvalidOperationException("An element is of a part that was read.");

    private BoxBuilder BuilderFor(DocumentPart part, ElementTree tree, DocumentRules rules, StyleAttributes attributes, StylePage area, StyleEnvironment environment)
    {
        var styles = new DocumentBoxStyles(tree, StylesFor(part, tree, rules, attributes, area, environment));
        var generated = new GeneratedContent(styles, new CounterStyles(rules.CounterStyles), guard, Locate, _counters) { Total = total, Findings = findings };

        return new BoxBuilder(styles, generated, cancellationToken)
        {
            Order = _order,
            PlainBlocks = _plain ??= new PlainBlocks(findings, Locate),
            Tables = new TableBuilder(styles, new TableLimits(guard.Limits.MaxTableColumns, guard.Limits.MaxNodes, TellTooWide, TellTooLong), cancellationToken),
        };
    }

    /// <summary>Gives the styles of what has no element, in the margins of the pages: those of the document know all its elements, and are let go before its pages are written.</summary>
    private DocumentBoxStyles StylesOfNone(DocumentPart part, DocumentRules rules, StyleAttributes attributes, StylePage area)
    {
        var none = ElementTree.Read(part.Document.Implementation.CreateHtmlDocument(string.Empty), rules.Names);
        var environment = new StyleEnvironment(new LimitGuard(options, new RenderFindings(0)), SilentCssReport.Instance);

        return new DocumentBoxStyles(none, StylesFor(part, none, rules, attributes, area, environment));
    }

    private void TellTooWide(IElement table)
    {
        if (!_hasToldTooWide)
        {
            _hasToldTooWide = true;
            guard.Report(
                PdfDiagnosticCode.LimitTableColumns,
                nameof(PdfRenderLimits.MaxTableColumns),
                guard.Limits.MaxTableColumns,
                string.Create(CultureInfo.InvariantCulture, $"A table has more than {guard.Limits.MaxTableColumns} columns: those past it are not shown."),
                Locate(table));
        }
    }

    private void TellTooLong(IElement table)
    {
        if (!_hasToldTooLong)
        {
            _hasToldTooLong = true;
            guard.Report(
                PdfDiagnosticCode.LimitNodes,
                nameof(PdfRenderLimits.MaxNodes),
                guard.Limits.MaxNodes,
                string.Create(CultureInfo.InvariantCulture, $"The cells of tables go through more than {guard.Limits.MaxNodes} places of the rows under theirs: the rows that come after are not shown."),
                Locate(table));
        }
    }

    private static DocumentStyles StylesFor(DocumentPart part, ElementTree tree, DocumentRules rules, StyleAttributes attributes, StylePage area, StyleEnvironment environment)
    {
        return new DocumentStyles(tree, rules, attributes, Locate, part.Source, environment, area);

        CssSource Locate(int element)
        {
            var source = tree[element].Source;
            var location = part.LocationOf(source);

            return new CssSource(location.Source, location.Line, location.Column + (part.HasPlace(source) ? StyleElements.LengthBeforeStyle(source) : 0));
        }
    }

    /// <summary>
    /// Gives the area of the first page, which <c>vw</c> and <c>vh</c> are shares of (CSS Paged Media 3, section 7.1): that of the options, unless a rule says
    /// otherwise, whose lengths may be of the font of the root. What is wrong in all this is said when it is read for good.
    /// </summary>
    private StylePage AreaFor(DocumentPart part, ElementTree tree, DocumentRules rules)
    {
        var (size, margins) = (options.PageSize, options.Margins);
        var area = new StylePage(
            fonts,
            (size.Width - margins.Left - margins.Right) * CssMedia.PixelsPerPoint,
            (size.Height - margins.Top - margins.Bottom) * CssMedia.PixelsPerPoint);

        if (rules.Pages.Count == 0)
        {
            return area;
        }

        var environment = new StyleEnvironment(new LimitGuard(options, new RenderFindings(0)), SilentCssReport.Instance);
        var root = StylesFor(part, tree, rules, new StyleAttributes(tree.IsQuirky, SilentCssReport.Instance), area, environment).Of(0, parent: null).Style;
        var content = new DocumentPages(rules.Pages, environment, fonts, options, tree.IsQuirky, root).Of(new PageTraits(string.Empty, 1, root.IsRightToLeft ? PageSide.Left : PageSide.Right, IsBlank: false, [])).Content;

        return area with { Width = content.Width, Height = content.Height };
    }

    /// <summary>Has the body of a part know that others have children of it.</summary>
    private void ShareBody(ElementTree tree, bool hasSections)
    {
        if (hasSections)
        {
            tree.ShareBody(_hasBodyChildren);
            _hasBodyChildren |= tree.SharedBody >= 0 && tree[tree.SharedBody].ChildCount > 0;
        }
    }

    /// <summary>Looks for what is reported of the elements themselves: scripts, and those nested too deep.</summary>
    private void Look(DocumentPart part, ElementTree tree)
    {
        var around = new Stack<int>();
        var isTooDeep = false;

        for (var index = 0; index < tree.Count; index++)
        {
            while (around.TryPeek(out var last) && tree[last].End <= index)
            {
                around.Pop();
            }

            around.Push(index);
            var element = tree[index].Source;

            if (ScriptFinder.Find(element) is { } script)
            {
                findings.Record(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.HtmlScriptIgnored, script, part.LocationOf(element));
            }

            if (!isTooDeep && around.Count > guard.Limits.MaxBoxDepth)
            {
                isTooDeep = true;
                guard.Report(
                    PdfDiagnosticCode.LimitBoxDepth,
                    nameof(PdfRenderLimits.MaxBoxDepth),
                    guard.Limits.MaxBoxDepth,
                    string.Create(CultureInfo.InvariantCulture, $"Elements are nested more than {guard.Limits.MaxBoxDepth} deep: those deeper are laid out side by side."),
                    part.LocationOf(element));
            }
        }
    }

    /// <summary>What of the document itself its sections and its margins are made with.</summary>
    private sealed record Opening(DocumentRules Rules, StyleAttributes Attributes, StylePage Area, DocumentPages Pages, DocumentBoxStyles Styles, BoxSource Root);

    /// <summary>A part, and the pages that start with something of it.</summary>
    private sealed class Place
    {
        public required DocumentPart Part { get; init; }

        /// <summary>Gets or sets what gives their sheets; null until the style of the root is known.</summary>
        public DocumentPages? Pages { get; set; }
    }
}
