using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>What the options the verbs that edit a document share ask of the save and of the annotations.</summary>
internal static class Edits
{
    /// <summary>The kinds of annotation taken; every one but links by default.</summary>
    public static readonly ToolOption Type = new("--type", "The kind of annotation taken, as Highlight; given again for another.", "T") { Repeats = true };

    /// <summary>The authors whose annotations are taken.</summary>
    public static readonly ToolOption By = new("--by", "Whose annotations are taken, as the annotations name their author; given again for another.", "AUTHOR") { Repeats = true };

    /// <summary>The pages whose annotations are taken.</summary>
    public static readonly ToolOption Pages = new("--pages", "The pages whose annotations are taken, as in 1-3,r1; every page by default.", "PAGES");

    /// <summary>Gives how <paramref name="arguments"/> have a document saved.</summary>
    public static PdfSaveOptions Saving(ToolArguments arguments) => new()
    {
        Mode = arguments.Has("--incremental") ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
        Signatures = arguments.Has("--allow-invalidating-signatures") ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
    };

    /// <summary>Gives what <paramref name="arguments"/> have the annotator do with an annotation that breaks the conformance the document claims.</summary>
    public static PdfAnnotatorOptions Annotating(ToolArguments arguments) => new()
    {
        Conformance = arguments.Has("--remove-broken-claims") ? PdfConformancePolicy.RemoveBrokenClaims : PdfConformancePolicy.RefuseConformanceLoss,
    };

    /// <summary>Gives the annotations <see cref="Type"/>, <see cref="By"/> and <see cref="Pages"/> take.</summary>
    /// <exception cref="ToolUsageException">A kind is no name of one, or the pages are no selection.</exception>
    public static PdfAnnotationFilter Taken(ToolArguments arguments) => PdfAnnotationFilter.Default with
    {
        Subtypes = [.. arguments.Values(Type.Name).Select(SubtypeOf)],
        Authors = arguments.Values(By.Name),
        Pages = arguments.Value(Pages.Name) is { } pages ? PageSelections.Parse(pages) : PdfPageSelection.EveryPage,
    };

    /// <summary>Gives the moment <paramref name="option"/> names; null where it is not given.</summary>
    /// <exception cref="ToolUsageException">The value is no date.</exception>
    public static DateTimeOffset? Moment(ToolArguments arguments, ToolOption option)
    {
        if (arguments.Value(option.Name) is not { } text)
        {
            return null;
        }

        // A day alone starts at midnight UTC: the same command takes the same annotations wherever it is run.
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? new DateTimeOffset(day, TimeOnly.MinValue, TimeSpan.Zero)
            : PlanReader.TryReadDate(text, out var moment) ? moment
            : throw new ToolUsageException($"Invalid value '{text.Shortened(PlanReader.Shown).Printable()}' of {option.Name}: a day, 2026-12-18, or a moment with its offset, 2026-12-18T10:30:00+01:00.");
    }

    /// <summary>
    /// Edits <paramref name="document"/>, read from <paramref name="input"/>, by the annotations <paramref name="filter"/> takes, what the library refuses turned into the exit
    /// code's exception.
    /// </summary>
    /// <exception cref="ToolUsageException">The filter's pages name what the document lacks.</exception>
    /// <exception cref="ToolRefusedException">The edit breaks the conformance the document claims.</exception>
    /// <exception cref="ToolInputException">The document cannot be edited as it is.</exception>
    public static int Edit(IPdfDocument document, PdfAnnotationFilter filter, string input, Func<int> edit)
    {
        // Said as for every verb, before the library refuses it as the caller of an API.
        _ = filter.Pages.ResolveIn(document);

        try
        {
            return edit();
        }
        catch (PdfConformanceException exception)
        {
            throw new ToolRefusedException($"{input}: {MarkRefusals.PagesFromOne(MarkRefusals.OfClaim(exception))}", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {MarkRefusals.PagesFromOne(exception.Message)}", exception);
        }
    }

    /// <summary>
    /// Gives the kinds and the authors <paramref name="filter"/> names that no annotation of <paramref name="document"/> has, a line each: a name written wrong takes nothing, and
    /// a file is not to be sent out on the belief that it took all.
    /// </summary>
    public static IReadOnlyList<string> Unmatched(IPdfDocument document, PdfAnnotationFilter filter)
    {
        if (filter.Subtypes.Count == 0 && filter.Authors.Count == 0)
        {
            return [];
        }

        HashSet<PdfAnnotationSubtype> kinds = [.. filter.Subtypes];
        var authors = new HashSet<string>(filter.Authors, StringComparer.Ordinal);

        foreach (var annotation in document.Annotations)
        {
            if (annotation.Subtype is { } kind)
            {
                _ = kinds.Remove(kind);
            }

            if (annotation is PdfMarkupAnnotation { Author: { } author })
            {
                _ = authors.Remove(author);
            }
        }

        return
        [
            .. filter.Subtypes.Where(kinds.Remove).Select(static kind => $"No annotation of the document is of the kind {kind.Value.Printable()}."),
            .. filter.Authors.Where(authors.Remove).Select(static author => $"No annotation of the document is by {author.Shortened(PlanReader.Shown).Printable()}."),
        ];
    }

    extension(PdfSaveResult saved)
    {
        /// <summary>Gets how the document was saved, as a line says it.</summary>
        public string ModeInWords => saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
    }

    extension(Utf8JsonWriter writer)
    {
        /// <summary>Writes what a save gave, as the members every edit ends with.</summary>
        public void WriteSaved(PdfSaveResult saved)
        {
            writer.WriteString("mode", saved.Mode.ToCamelCase());
            writer.WriteString("version", saved.Version.Value);
            writer.WriteNumber("bytesWritten", saved.BytesWritten);
            writer.WriteOperationEntries("report", saved.Report);
            writer.WriteDiagnostics("diagnostics", saved.Diagnostics);
        }
    }

    /// <summary>Gives the kind <paramref name="text"/> names, one the format knows whatever its case.</summary>
    private static PdfAnnotationSubtype SubtypeOf(string text)
    {
        foreach (var known in PdfAnnotationSubtype.KnownValues)
        {
            if (string.Equals(known.Value, text, StringComparison.OrdinalIgnoreCase))
            {
                return known != PdfAnnotationSubtype.Widget
                    ? known
                    : throw new ToolUsageException($"Invalid value '{text}' of {Type.Name}: the face of a form field stays, or the field would have none.");
            }
        }

        return PdfAnnotationSubtype.TryCreate(text, out var subtype)
            ? subtype
            : throw new ToolUsageException($"Invalid value '{text.Shortened(PlanReader.Shown).Printable()}' of {Type.Name}: no kind of annotation has that name.");
    }
}
