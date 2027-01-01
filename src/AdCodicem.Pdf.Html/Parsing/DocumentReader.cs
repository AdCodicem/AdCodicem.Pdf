using System.Globalization;
using System.Runtime.CompilerServices;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Reads the HTML of a source, as the HTML Standard has it read: no document is refused.</summary>
internal static class DocumentReader
{
    /// <summary>How documents are parsed: scripts are not run, so the content of a <c>noscript</c> is the document's.</summary>
    private static readonly HtmlParserOptions ParserOptions = new() { IsScripting = false, IsKeepingSourceReferences = true };

    /// <summary>Reads a source, a part at a time, each of which its caller is done with before the next is read.</summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The parts: the document whole, or the head of <see cref="HtmlSections"/> and each of its sections.</returns>
    public static async IAsyncEnumerable<DocumentPart> ReadAsync(HtmlSource source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parser = new HtmlParser(ParserOptions);

        switch (source)
        {
            case HtmlText text:
                yield return Whole(await parser.ParseDocumentAsync(text.Html, cancellationToken).ConfigureAwait(false), "document");
                break;

            case HtmlFile file:
                yield return Whole(await ReadFileAsync(parser, file, cancellationToken).ConfigureAwait(false), file.Path);
                break;

            case HtmlStream stream:
                yield return Whole(await ReadStreamAsync(parser, stream, cancellationToken).ConfigureAwait(false), "document");
                break;

            case HtmlSections sections:
                var head = await parser.ParseDocumentAsync(sections.Head, cancellationToken).ConfigureAwait(false);
                yield return Whole(head, "head");
                var count = 0;

                await foreach (var section in sections.Sections.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    count++;
                    var nodes = parser.ParseFragment(section ?? throw new InvalidOperationException($"Section {count} of the document is null."), head.Body!);
                    yield return new DocumentPart(nodes, string.Create(CultureInfo.InvariantCulture, $"section {count}"));
                }

                break;
        }
    }

    private static DocumentPart Whole(IHtmlDocument document, string source) => new(document.ChildNodes, source);

    private static async Task<IHtmlDocument> ReadFileAsync(HtmlParser parser, HtmlFile file, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file.Path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });

        await using (stream.ConfigureAwait(false))
        {
            return await parser.ParseDocumentAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<IHtmlDocument> ReadStreamAsync(HtmlParser parser, HtmlStream source, CancellationToken cancellationToken)
    {
        var stream = source.Open() ?? throw new InvalidOperationException("The function that opens the document gave no stream.");

        await using (stream.ConfigureAwait(false))
        {
            if (source.Encoding is null)
            {
                return await parser.ParseDocumentAsync(stream, cancellationToken).ConfigureAwait(false);
            }

            // A byte order mark wins over the encoding a caller names, as it does over the one a server does (Encoding Standard, 6).
            using var reader = new StreamReader(stream, source.Encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            return await parser.ParseDocumentAsync(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }
    }
}
