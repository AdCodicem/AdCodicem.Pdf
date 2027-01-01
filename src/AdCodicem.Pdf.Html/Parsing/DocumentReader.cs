using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Reads the HTML of a source, as the HTML Standard has it read: no document is refused, and what is past the limits is left out.</summary>
internal sealed class DocumentReader
{
    private readonly LimitGuard _guard;
    private readonly NodeBudget _budget;
    private readonly HtmlParser _parser;

    /// <summary>Makes a reader for one render.</summary>
    /// <param name="guard">The limits, and what is told when one is reached.</param>
    public DocumentReader(LimitGuard guard)
    {
        _guard = guard;
        _budget = new NodeBudget(guard.Limits.MaxNodes);
        _parser = new HtmlParser(
            new HtmlParserOptions
            {
                // Scripts are not run, so the content of a noscript is the document's.
                IsScripting = false,
                IsKeepingSourceReferences = true,
                SkipComments = true,
                OnCreated = _budget.AddElement,
                ShouldEmitAttribute = _budget.AddAttribute,

                // One more than allowed, so that what is too deep is seen where it is (DocumentPart.Depth).
                MaximumDepth = (int)Math.Min((long)guard.Limits.MaxBoxDepth + 1, int.MaxValue),
            },
            BrowsingContext.New(_budget.Configure()));
    }

    /// <summary>Reads a source, a part at a time, each of which its caller is done with before the next is read.</summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The parts: the document whole, or the head of <see cref="HtmlSections"/> and each of its sections.</returns>
    public async IAsyncEnumerable<DocumentPart> ReadAsync(HtmlSource source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        switch (source)
        {
            case HtmlText text:
                yield return new DocumentPart((await ReadTextAsync(text.Html, cancellationToken).ConfigureAwait(false)).ChildNodes, "document");
                break;

            case HtmlFile file:
                yield return new DocumentPart((await ReadFileAsync(file, cancellationToken).ConfigureAwait(false)).ChildNodes, file.Path);
                break;

            case HtmlStream stream:
                yield return new DocumentPart((await ReadStreamAsync(stream, cancellationToken).ConfigureAwait(false)).ChildNodes, "document");
                break;

            case HtmlSections sections:
                var head = await ReadTextAsync(sections.Head, cancellationToken).ConfigureAwait(false);
                yield return new DocumentPart(head.ChildNodes, "head");

                // A document with no doctype is read as the browsers of the 1990s did, its sections with it.
                var lead = head.CompatMode == "CSS1Compat" ? "<!DOCTYPE html><body>" : "<body>";
                var count = 0;

                await foreach (var section in sections.Sections.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    count++;
                    var text = Cut(section ?? throw new InvalidOperationException($"Section {count} of the document is null."));
                    var document = await ParseAsync(lead + text, cancellationToken).ConfigureAwait(false);

                    // No body where the limits leave no room for one: nothing is shown of what comes before it.
                    var nodes = (document.Body ?? (INode)document).ChildNodes;
                    yield return new DocumentPart(nodes, string.Create(CultureInfo.InvariantCulture, $"section {count}"), 3, lead.Length);
                }

                break;
        }
    }

    private Task<IHtmlDocument> ReadTextAsync(string html, CancellationToken cancellationToken) => ParseAsync(Cut(html), cancellationToken);

    private async Task<IHtmlDocument> ParseAsync(string text, CancellationToken cancellationToken)
    {
        _budget.Reset();

        try
        {
            return await _parser.ParseDocumentAsync(text, cancellationToken).ConfigureAwait(false);
        }
        catch (NodeBudget.SpentException)
        {
            return await ReadSoFarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IHtmlDocument> ReadFileAsync(HtmlFile file, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file.Path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });

        await using (stream.ConfigureAwait(false))
        {
            return await ReadBytesAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IHtmlDocument> ReadStreamAsync(HtmlStream source, CancellationToken cancellationToken)
    {
        var stream = source.Open() ?? throw new InvalidOperationException("The function that opens the document gave no stream.");

        await using (stream.ConfigureAwait(false))
        {
            if (source.Encoding is null)
            {
                return await ReadBytesAsync(stream, cancellationToken).ConfigureAwait(false);
            }

            // A byte order mark wins over the encoding a caller names, as it does over the one a server does (Encoding Standard, 6).
            var capped = new CappedStream(stream, _guard.Limits.MaxDocumentLength);
            using var reader = new StreamReader(capped, source.Encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            ReportLength(capped.IsCut, "bytes");
            return await ParseAsync(text, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IHtmlDocument> ReadBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        var capped = new CappedStream(stream, _guard.Limits.MaxDocumentLength);
        _budget.Reset();

        try
        {
            var document = await _parser.ParseDocumentAsync(capped, cancellationToken).ConfigureAwait(false);
            ReportLength(capped.IsCut, "bytes");
            return document;
        }
        catch (NodeBudget.SpentException)
        {
            return await ReadSoFarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Gives what was made of a document before its nodes were too many; one with nothing in it where its first tag has more attributes than that.</summary>
    private async Task<IHtmlDocument> ReadSoFarAsync(CancellationToken cancellationToken)
    {
        ReportNodes();
        return _budget.Document as IHtmlDocument ?? await new HtmlParser().ParseDocumentAsync(string.Empty, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gives a text, or as much of its start as is allowed.</summary>
    private string Cut(string html)
    {
        var limit = _guard.Limits.MaxDocumentLength;

        if (html.Length <= limit)
        {
            return html;
        }

        ReportLength(isCut: true, "characters");

        // Not between the two halves of a character past U+FFFF.
        return html[..(char.IsHighSurrogate(html[limit - 1]) ? limit - 1 : limit)];
    }

    private void ReportLength(bool isCut, string units)
    {
        if (isCut)
        {
            var limit = _guard.Limits.MaxDocumentLength;
            _guard.Report(
                PdfDiagnosticCode.LimitDocumentLength,
                nameof(PdfRenderLimits.MaxDocumentLength),
                limit,
                string.Create(CultureInfo.InvariantCulture, $"The document, or a section of it, is longer than {limit} {units}: what comes after is not read."),
                null);
        }
    }

    private void ReportNodes()
    {
        var limit = _guard.Limits.MaxNodes;
        _guard.Report(
            PdfDiagnosticCode.LimitNodes,
            nameof(PdfRenderLimits.MaxNodes),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The document, or a section of it, has more than {limit} elements and attributes: what comes after is not read."),
            null);
    }
}
