using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The files marks are drawn from: documents, each opened once and held until the document marked is written, and images, each read once. An
/// output that is one of them would replace it.
/// </summary>
internal sealed class StampSources(IDocumentOpener opener, bool unbounded) : IDisposable
{
    private readonly Dictionary<string, IPdfDocument> _documents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PdfImageSource> _images = new(StringComparer.Ordinal);
    private readonly List<string> _paths = [];

    /// <summary>The files, as the command line or the plan names them.</summary>
    public IReadOnlyList<string> Paths => _paths;

    /// <summary>The image a mark opened last, or null before the first: the one its refusal is of, which the library names no file of.</summary>
    public string? LastImage { get; private set; }

    /// <summary>Gives the page numbered <paramref name="number"/>, from 1, of the document at <paramref name="path"/>.</summary>
    /// <exception cref="ToolInputException">The document cannot be read.</exception>
    /// <exception cref="ToolUsageException">It has no such page.</exception>
    public PdfStampPage Page(string path, int number, PdfStampSize size)
    {
        var document = Open(path);

        return number <= document.Pages.Count
            ? new PdfStampPage(document, (PdfPageIndex)(number - 1), size)
            : throw new ToolUsageException(string.Create(CultureInfo.InvariantCulture, $"{path}: has no page {number}, of {document.Pages.Count}."));
    }

    /// <summary>Gives the page <paramref name="argument"/> names: <c>FILE</c>, its first page, or <c>FILE:PAGE</c>.</summary>
    /// <exception cref="ToolInputException">The document cannot be read.</exception>
    /// <exception cref="ToolUsageException">It has no such page, or several are named.</exception>
    public PdfStampPage Page(string argument)
    {
        var (path, pages) = AssemblyParts.Split(argument);

        if (pages is null)
        {
            return Page(path, 1, PdfStampSize.TrueSize);
        }

        var document = Open(path);

        try
        {
            return pages.ResolveIn(document) is [var only]
                ? new PdfStampPage(document, only, PdfStampSize.TrueSize)
                : throw new ToolUsageException($"a stamp draws one page, and '{pages.ToString().Printable()}' names several.");
        }
        catch (ToolUsageException exception)
        {
            throw new ToolUsageException($"{path}: {exception.Message}");
        }
    }

    /// <summary>Gives the image at <paramref name="path"/>, opened once a mark is put.</summary>
    public PdfStampImage Image(string path, PdfStampSize size)
    {
        if (!_images.TryGetValue(path, out var source))
        {
            source = PdfImageSource.FromStream(() =>
            {
                LastImage = path;
                return File.OpenRead(path);
            });
            _images.Add(path, source);
            _paths.Add(path);
        }

        return new PdfStampImage(source, size);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var document in _documents.Values)
        {
            document.Dispose();
        }
    }

    private IPdfDocument Open(string path)
    {
        if (!_documents.TryGetValue(path, out var document))
        {
            document = opener.Open(path, allowEncrypted: false, unbounded);
            _documents.Add(path, document);
            DocumentOpener.Settle(document);
            _paths.Add(path);
        }

        return document;
    }
}
