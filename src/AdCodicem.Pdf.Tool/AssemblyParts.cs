using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>The parts of an assembly, as a command line names them: <c>IN[:PAGES]</c>, each a file and the pages it gives.</summary>
internal static class AssemblyParts
{
    /// <summary>What the parts' links to one another's files become.</summary>
    public static readonly ToolOption Links =
        new("--links", "What a link that opens another part's file becomes: internal, the default, which leads to that part's pages in OUT, or keep, as it is.", "POLICY");

    /// <summary>What <see cref="Links"/> asks for, the library's default without it.</summary>
    /// <exception cref="ToolUsageException">The value is no policy.</exception>
    public static PdfPieceLinks LinksOf(ToolArguments arguments) => arguments.Value(Links.Name) switch
    {
        null or "internal" => PdfPieceLinks.Internal(),
        "keep" => PdfPieceLinks.Untouched,
        var value => throw new ToolUsageException($"Invalid value '{value.Printable()}' of {Links.Name}: internal or keep."),
    };

    /// <summary>The parts the command line names, each with the library's default options.</summary>
    public static List<MergePlanPart> Named(IReadOnlyList<string> arguments)
    {
        var parts = new List<MergePlanPart>(arguments.Count);

        foreach (var argument in arguments)
        {
            var (path, pages) = Split(argument);
            parts.Add(new MergePlanPart(path, new PdfAssemblyPartOptions { Pages = pages }));
        }

        return parts;
    }

    /// <summary>The library's parts for <paramref name="inputs"/>, the pages each names checked against its file.</summary>
    /// <exception cref="ToolInputException">A file whose pages are named cannot be read, or has no page.</exception>
    /// <exception cref="ToolUsageException">A file lacks a page named, or one is named twice.</exception>
    public static List<PdfAssemblyPart> From(IReadOnlyList<MergePlanPart> inputs, IDocumentOpener opener, bool unbounded)
    {
        var parts = new List<PdfAssemblyPart>(inputs.Count);

        foreach (var (path, options) in inputs)
        {
            if (options.Pages is { } pages)
            {
                Check(path, pages, opener, unbounded);
            }

            parts.Add(PdfAssemblyPart.FromFile(path, options));
        }

        return parts;
    }

    /// <summary>
    /// Splits <c>IN:PAGES</c>: an argument that names a file as it stands is the whole file, so that a path holding a colon —
    /// <c>C:\case\a.pdf</c> — is read as a path; otherwise the text after the longest start that names a file gives the pages,
    /// or, where none does, after the first colon a selection follows, so that the refusal names the file.
    /// </summary>
    /// <exception cref="ToolUsageException">What follows a file is no selection.</exception>
    public static (string Path, PdfPageSelection? Pages) Split(string argument)
    {
        if (File.Exists(argument))
        {
            return (argument, null);
        }

        for (var colon = argument.LastIndexOf(':'); colon > 0; colon = argument.LastIndexOf(':', colon - 1))
        {
            if (colon < argument.Length - 1 && File.Exists(argument[..colon]))
            {
                return (argument[..colon], PageSelections.Parse(argument[(colon + 1)..]));
            }
        }

        for (var colon = argument.IndexOf(':', StringComparison.Ordinal); colon >= 0; colon = argument.IndexOf(':', colon + 1))
        {
            if (colon > 0 && PdfPageSelection.TryParse(argument[(colon + 1)..], out var pages))
            {
                return (argument[..colon], pages);
            }
        }

        return (argument, null);
    }

    /// <summary>
    /// Checks <paramref name="pages"/> against the file at <paramref name="path"/>, so that pages it lacks, or named twice, are
    /// refused as the command line's fault. The file is opened for that alone, and closed before the next: one part open at a
    /// time.
    /// </summary>
    private static void Check(string path, PdfPageSelection pages, IDocumentOpener opener, bool unbounded)
    {
        using var document = opener.Open(path, allowEncrypted: false, unbounded);

        if (document.Pages.Count == 0)
        {
            throw new ToolInputException($"{path}: the document has no page to take.");
        }

        try
        {
            _ = pages.ResolveIn(document, refuseRepeats: true);
        }
        catch (ToolUsageException exception)
        {
            throw new ToolUsageException($"{path}: {exception.Message}");
        }
    }
}
