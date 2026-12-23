using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The pages a verb acts on, as the command line writes them: the library's <see cref="PdfPageSelection"/>, its refusals worded
/// for the command line.
/// </summary>
internal static class PageSelections
{
    /// <summary>Reads <paramref name="text"/>.</summary>
    /// <exception cref="ToolUsageException">The text is no selection.</exception>
    public static PdfPageSelection Parse(string text) =>
        PdfPageSelection.TryParse(text, out var selection, out var error)
            ? selection
            : throw new ToolUsageException(string.Create(CultureInfo.InvariantCulture, $"Invalid pages '{text.Printable()}', at character {error.Position + 1}: {error.Message}"));

    /// <summary>
    /// The pages <paramref name="selection"/> names in <paramref name="document"/>, as indexes counted from 0, in the order
    /// written, each once: a page named again is skipped, or refused when <paramref name="refuseRepeats"/> is set, where its place
    /// in the order would be ambiguous.
    /// </summary>
    /// <exception cref="ToolUsageException">
    /// The document lacks a page or a label named, the selection names no page, or it names one twice where
    /// <paramref name="refuseRepeats"/> is set.
    /// </exception>
    public static IReadOnlyList<PdfPageIndex> ResolveIn(this PdfPageSelection selection, IPdfDocument document, bool refuseRepeats = false)
    {
        IReadOnlyList<PdfPageIndex> pages;
        PdfPageIndex? repeated;

        try
        {
            pages = selection.Resolve(document, out repeated);
        }
        catch (ArgumentException exception)
        {
            throw Invalid(selection, exception.WithoutParameter());
        }

        if (refuseRepeats && repeated is { } page)
        {
            throw Invalid(selection, string.Create(CultureInfo.InvariantCulture, $"page {(int)page + 1} is named twice."));
        }

        return pages.Count > 0 ? pages : throw Invalid(selection, "no page is left.");
    }

    /// <summary>
    /// The places <paramref name="selection"/> names in <paramref name="document"/>, in no order, each once, as
    /// <see cref="ResolveIn"/> gives pages, or the place after the last page, where a page can be added: a page number may
    /// go one past the last, alone or at an end of a run.
    /// </summary>
    /// <exception cref="ToolUsageException">The document lacks a page or a label named, or the selection names no place.</exception>
    public static IReadOnlyList<PdfPageIndex> PlacesIn(this PdfPageSelection selection, IPdfDocument document)
    {
        var count = document.Pages.Count;
        var after = (count + 1L).ToString(CultureInfo.InvariantCulture);
        var last = count.ToString(CultureInfo.InvariantCulture);
        var kept = new List<PdfPageSelectionItem>();
        var past = false;

        foreach (var item in selection)
        {
            // Only a plain item is written with digits and a hyphen alone: what follows a label or a title is no page number.
            var text = item.ToString();
            var dash = text.IndexOf('-', StringComparison.Ordinal);
            var (from, to) = dash < 0 ? (text, text) : (text[..dash], text[(dash + 1)..]);

            if (from != after && to != after)
            {
                kept.Add(item);
                continue;
            }

            past = true;

            // The run without the place past the last page, where it holds a page: a document with none has only the place.
            if (from != to && count > 0)
            {
                kept.AddRange(Parse(from == after ? $"{last}-{to}" : $"{from}-{last}").Items);
            }
        }

        IReadOnlyList<PdfPageIndex> places = kept.Count > 0 ? PdfPageSelection.Create([.. kept]).ResolveIn(document) : [];
        return past ? [.. places, (PdfPageIndex)count] : places;
    }

    /// <summary>The message of <paramref name="exception"/> without the parameter's name the runtime ends it with, which no command line gives.</summary>
    public static string WithoutParameter(this ArgumentException exception) =>
        // The tool runs with invariant globalization: the runtime words it so.
        exception.Message.Replace($" (Parameter '{exception.ParamName}')", string.Empty, StringComparison.Ordinal);

    private static ToolUsageException Invalid(PdfPageSelection selection, string message) =>
        new($"Invalid pages '{selection.ToString().Printable()}': {message}");
}
