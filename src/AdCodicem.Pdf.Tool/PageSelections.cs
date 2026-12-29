using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The pages a verb acts on, as the command line writes them: the library's <see cref="PdfPageSelection"/>, its refusals worded
/// for the command line.
/// </summary>
internal static class PageSelections
{
    private const string NoPage = "no page is left.";

    /// <summary>What pages by number are written with.</summary>
    private static readonly SearchValues<char> Numbered = SearchValues.Create("0123456789zr-");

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
    /// The document lacks a page, a label or a bookmark named, the selection names no page, or it names one twice where
    /// <paramref name="refuseRepeats"/> is set.
    /// </exception>
    public static IReadOnlyList<PdfPageIndex> ResolveIn(this PdfPageSelection selection, IPdfDocument document, bool refuseRepeats = false)
    {
        var pages = selection.ResolveIn(document, selection, out var repeated);

        if (refuseRepeats && repeated is { } page)
        {
            throw Invalid(selection, string.Create(CultureInfo.InvariantCulture, $"page {(int)page + 1} is named twice."));
        }

        return pages.Count > 0 ? pages : throw Invalid(selection, NoPage);
    }

    /// <summary>
    /// The places <paramref name="selection"/> names in <paramref name="document"/>, in no order, each once, as
    /// <see cref="ResolveIn"/> gives pages, or the place after the last page, where a page can be added: a page number may
    /// go one past the last, alone or at an end of a run.
    /// </summary>
    /// <exception cref="ToolUsageException">The document lacks a page, a label or a bookmark named, or the selection names no place.</exception>
    public static IReadOnlyList<PdfPageIndex> PlacesIn(this PdfPageSelection selection, IPdfDocument document)
    {
        var count = document.Pages.Count;
        var after = (count + 1L).ToString(CultureInfo.InvariantCulture);
        var last = count.ToString(CultureInfo.InvariantCulture);
        var kept = new List<PdfPageSelectionItem>();
        var past = false;

        foreach (var item in selection)
        {
            // Only pages by number: a label may well hold a hyphen and a number.
            var text = item.ToString();
            var ends = text.AsSpan().IndexOfAnyExcept(Numbered) < 0 ? text.Split('-') : [];

            // A run that goes further names a page past that place, which the document refuses.
            if (!ends.Contains(after) || Array.Exists(ends, end => long.TryParse(end, NumberStyles.None, CultureInfo.InvariantCulture, out var page) && page > count + 1L))
            {
                kept.Add(item);
                continue;
            }

            past = true;

            // The run without the place past the last page, where it holds a page: a document with none has only the place.
            if (count > 0 && Array.Exists(ends, end => end != after))
            {
                kept.AddRange(Parse(string.Join('-', ends.Select(end => end == after ? last : end))).Items);
            }
        }

        var places = kept.Count > 0 ? PdfPageSelection.Create([.. kept]).ResolveIn(document, selection, out _) : [];
        return past ? [.. places, (PdfPageIndex)count] : places.Count > 0 ? places : throw Invalid(selection, NoPage);
    }

    /// <summary>
    /// The message of <paramref name="exception"/> without what a caller of the library alone knows: the parameter's name and the value the
    /// runtime ends it with, or the value object's name it starts with.
    /// </summary>
    public static string WithoutParameter(this Exception exception)
    {
        const string Rejected = " rejected the supplied value: ";

        // The tool runs with invariant globalization: the runtime words it so.
        return exception switch
        {
            ArgumentException { ParamName: { } name } => exception.Message.Split($" (Parameter '{name}')", 2)[0],
            ValueObjectException => exception.Message[(exception.Message.IndexOf(Rejected, StringComparison.Ordinal) is var at and >= 0 ? at + Rejected.Length : 0)..],
            _ => exception.Message,
        };
    }

    /// <summary>Resolves <paramref name="selection"/>, a refusal quoting <paramref name="written"/>, what the command line wrote.</summary>
    private static IReadOnlyList<PdfPageIndex> ResolveIn(this PdfPageSelection selection, IPdfDocument document, PdfPageSelection written, out PdfPageIndex? repeated)
    {
        try
        {
            return selection.Resolve(document, out repeated);
        }
        catch (ArgumentException exception)
        {
            throw Invalid(written, exception.WithoutParameter());
        }
    }

    private static ToolUsageException Invalid(PdfPageSelection selection, string message) =>
        new($"Invalid pages '{selection.ToString().Printable()}': {message}");
}
