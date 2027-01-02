using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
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
    /// <summary>What the places of a document with no name are in, and those of the head of one given in sections (<see cref="HtmlLocation.Source"/>).</summary>
    private const string Whole = "document";
    private const string Head = "head";

    private readonly LimitGuard _guard;
    private readonly NodeBudget _budget;
    private readonly HtmlParser _parser;

    /// <summary>One that counts the comments, which costs a token more for each of a document.</summary>
    private readonly Lazy<HtmlParser> _countingParser;

    /// <summary>Makes a reader for one render.</summary>
    /// <param name="guard">The limits, and what is told when one is reached.</param>
    public DocumentReader(LimitGuard guard)
    {
        _guard = guard;
        _budget = new NodeBudget(guard.Limits.MaxNodes);
        _parser = NewParser(countsComments: false);
        _countingParser = new Lazy<HtmlParser>(() => NewParser(countsComments: true), LazyThreadSafetyMode.None);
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
                yield return PartOf(await ReadTextAsync(text.Html, Whole, cancellationToken).ConfigureAwait(false), Whole);
                break;

            case HtmlFile file:
                yield return PartOf(await ReadFileAsync(file, cancellationToken).ConfigureAwait(false), file.Path);
                break;

            case HtmlStream stream:
                yield return await ReadStreamAsync(stream, cancellationToken).ConfigureAwait(false);
                break;

            case HtmlSections sections:
                var head = await ReadTextAsync(sections.Head, Head, cancellationToken).ConfigureAwait(false);
                yield return PartOf(head, Head);

                var lead = LeadOf(head);
                var count = 0;

                await foreach (var section in sections.Sections.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    // By a method of its own, whose variables do not outlive the section.
                    count++;
                    yield return await ReadSectionAsync(section, count, lead, cancellationToken).ConfigureAwait(false);
                }

                break;
        }
    }

    private HtmlParser NewParser(bool countsComments) => new(
        new HtmlParserOptions
        {
            // Scripts are not run, so the content of a noscript is the document's.
            IsScripting = false,

            // Where an element is, for what is said of it: some 150 bytes each, a quarter of what the elements of a report take without.
            IsKeepingSourceReferences = true,

            // Its lines and its columns stop being right at 65,536: SourceLines has them of the index.
            DisableElementPositionTracking = true,

            // Of their text alone: the parser makes a node of each all the same.
            SkipComments = true,
            OnToken = countsComments ? _budget.AddToken : null,
            OnCreated = _budget.AddElement,
            ShouldEmitAttribute = _budget.AddAttribute,

            // One more than allowed, so that what is too deep is seen where it is (DocumentPart.Depth), and never so few that a section is beside its body.
            MaximumDepth = (int)Math.Clamp((long)_guard.Limits.MaxBoxDepth + 1, 3, int.MaxValue),
        },
        BrowsingContext.New(_budget.Configure()));

    /// <summary>Gives the parser for a document: the one that counts comments where its length leaves room for too many.</summary>
    /// <param name="length">Its length, in characters, or in bytes, of which each of these characters takes one or more.</param>
    private HtmlParser ParserOf(long length) => _budget.MayHaveTooManyComments(length) ? _countingParser.Value : _parser;

    private static DocumentPart PartOf(IHtmlDocument document, string source) => new(document, source, new SourceLines(() => document.Source.Text, SourceLines.HtmlEnds), document.CharacterSet ?? string.Empty);

    /// <summary>
    /// Gives what is read before each section: it is in the body of the document the head starts, whose class, language and direction selectors see from it. A
    /// document with no doctype is read as the browsers of the 1990s did, its sections with it.
    /// </summary>
    private static string LeadOf(IHtmlDocument head)
    {
        var lead = new StringBuilder(head.CompatMode == "CSS1Compat" ? "<!DOCTYPE html>" : string.Empty);
        AppendTag(lead, TagNames.Html, head.DocumentElement);
        AppendTag(lead, TagNames.Body, head.Body);

        return lead.ToString();
    }

    private static void AppendTag(StringBuilder lead, string name, IElement? element)
    {
        lead.Append('<').Append(name);

        foreach (var attribute in element?.Attributes ?? Enumerable.Empty<IAttr>())
        {
            // A name is read again as it was, whatever is in it. A line break the parser would make another is one that was written as a reference.
            lead.Append(' ').Append(attribute.Name).Append("=\"");
            lead.Append(attribute.Value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal).Replace("\r", "&#13;", StringComparison.Ordinal));
            lead.Append('"');
        }

        lead.Append('>');
    }

    private async Task<DocumentPart> ReadSectionAsync(string? section, int number, string lead, CancellationToken cancellationToken)
    {
        var part = string.Create(CultureInfo.InvariantCulture, $"section {number}");
        var text = Cut(section ?? throw new InvalidOperationException($"Section {number} of the document is null."), part);
        var document = await ParseAsync(lead + text, part, cancellationToken).ConfigureAwait(false);

        // No body where the limits leave no room for one: nothing is shown of what comes before it.
        return PartOf(document, part) with { Body = document.Body, Lead = lead.Length };
    }

    private Task<IHtmlDocument> ReadTextAsync(string html, string part, CancellationToken cancellationToken) => ParseAsync(Cut(html, part), part, cancellationToken);

    private async Task<IHtmlDocument> ParseAsync(string text, string part, CancellationToken cancellationToken)
    {
        try
        {
            return await ParserOf(text.Length).ParseDocumentAsync(text, cancellationToken).ConfigureAwait(false);
        }
        catch (NodeBudget.SpentException)
        {
            return await ReadSoFarAsync(part, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _budget.Reset();
        }
    }

    private async Task<IHtmlDocument> ReadFileAsync(HtmlFile file, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file.Path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });

        await using (stream.ConfigureAwait(false))
        {
            return await ReadBytesAsync(stream, file.Path, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<DocumentPart> ReadStreamAsync(HtmlStream source, CancellationToken cancellationToken)
    {
        var stream = source.Open() ?? throw new InvalidOperationException("The function that opens the document gave no stream.");

        await using (stream.ConfigureAwait(false))
        {
            if (source.Encoding is null)
            {
                return PartOf(await ReadBytesAsync(stream, Whole, cancellationToken).ConfigureAwait(false), Whole);
            }

            // A byte order mark wins over the encoding a caller names, as it does over the one a server does (Encoding Standard, 6).
            var capped = new CappedStream(stream, _guard.Limits.MaxDocumentLength);
            using var reader = new StreamReader(capped, source.Encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            ReportLength(capped.IsCut, "bytes", Whole);
            return PartOf(await ParseAsync(text, Whole, cancellationToken).ConfigureAwait(false), Whole) with { Encoding = reader.CurrentEncoding.WebName };
        }
    }

    private async Task<IHtmlDocument> ReadBytesAsync(Stream stream, string part, CancellationToken cancellationToken)
    {
        var capped = new CappedStream(stream, _guard.Limits.MaxDocumentLength);

        // One that says less than it gives, as a file that grows, is read by the parser that does not count: it is the application's.
        var length = stream.CanSeek ? stream.Length : _guard.Limits.MaxDocumentLength;

        try
        {
            var document = await ParserOf(length).ParseDocumentAsync(capped, cancellationToken).ConfigureAwait(false);
            ReportLength(capped.IsCut, "bytes", part);
            return document;
        }
        catch (NodeBudget.SpentException)
        {
            return await ReadSoFarAsync(part, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _budget.Reset();
        }
    }

    /// <summary>Gives what was made of a document before its nodes were too many; one with nothing in it where its first tag is not read for its attributes.</summary>
    private async Task<IHtmlDocument> ReadSoFarAsync(string part, CancellationToken cancellationToken)
    {
        ReportNodes(part);

        if (_budget.Document is IHtmlDocument { DocumentElement: not null } read)
        {
            return read;
        }

        var doctype = _budget.Document is IHtmlDocument { CompatMode: "CSS1Compat" } ? "<!DOCTYPE html>" : string.Empty;

        return await new HtmlParser().ParseDocumentAsync(doctype, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gives a text, or as much of its start as is allowed.</summary>
    private string Cut(string html, string part)
    {
        var limit = _guard.Limits.MaxDocumentLength;

        if (html.Length <= limit)
        {
            return html;
        }

        ReportLength(isCut: true, "characters", part);

        // Not between the two halves of a character past U+FFFF.
        return html[..(char.IsHighSurrogate(html[limit - 1]) ? limit - 1 : limit)];
    }

    private void ReportLength(bool isCut, string units, string part)
    {
        if (isCut)
        {
            var limit = _guard.Limits.MaxDocumentLength;
            _guard.Report(
                PdfDiagnosticCode.LimitDocumentLength,
                nameof(PdfRenderLimits.MaxDocumentLength),
                limit,
                string.Create(CultureInfo.InvariantCulture, $"The document, or a section of it, is longer than {limit} {units}: what comes after is not read."),
                new HtmlLocation(part, 1, 1));
        }
    }

    private void ReportNodes(string part)
    {
        var limit = _guard.Limits.MaxNodes;
        _guard.Report(
            PdfDiagnosticCode.LimitNodes,
            nameof(PdfRenderLimits.MaxNodes),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The document, or a section of it, has more than {limit} elements and attributes, or comments: what comes after is not read."),
            new HtmlLocation(part, 1, 1));
    }
}
