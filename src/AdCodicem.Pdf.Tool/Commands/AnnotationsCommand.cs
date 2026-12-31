using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf annotations FILE list|add|remove</c>: M11's annotations — those of a document listed, as text or as the JSON <c>annotations-1.json</c>
/// describes, those of such a file written on its pages (<see cref="AnnotationList"/>), and those a few conditions take removed.
/// </summary>
internal sealed class AnnotationsCommand(IDocumentOpener opener, Func<PdfAnnotatorOptions, IPdfAnnotator> annotators) : IToolCommand
{
    /// <summary>The schema the JSON of an edit follows; a listing follows <c>annotations-1.json</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-annotations-1.json";

    /// <summary>How many annotations are indented, as the library's own JSON is: past it, the indentation outweighs what it says.</summary>
    private const int IndentedCount = 10_000;

    /// <summary>How much of what an annotation says its line shows.</summary>
    private const int ShownLength = 80;

    private static readonly ToolOption Output = new("--output", "add, remove: the file to write, which may be FILE.", "OUT", "-o");
    private static readonly ToolOption RemoveBrokenClaims =
        new("--remove-broken-claims", "add: write an annotation that breaks the PDF/A or PDF/UA conformance the document claims, and take the claim out.");
    private static readonly ToolOption Incremental = new("--incremental", "add, remove: save as an incremental update, which leaves the signed revisions as they are, and in the file what is removed.");
    private static readonly ToolOption AllowInvalidating = new("--allow-invalidating-signatures", "add, remove: write the edit even where it voids a signature.");
    private static readonly ToolOption NoLimits =
        ToolOption.NoLimits with { Description = "Read without the reader's limits, nor those of NOTES.json but its depth, for files you trust." };

    private static readonly ToolOption Before = new("--before", "remove: the annotations changed before a day or a moment alone, as 2026-12-18 or 2026-12-18T10:30:00+01:00; a day starts at midnight UTC.", "DATE");
    private static readonly ToolOption After = new("--after", "remove: those changed after it alone, as --before takes it.", "DATE");

    /// <summary>What goes with an edit only.</summary>
    private static readonly ToolOption[] OfEdit = [Output, OutputFile.Overwrite, Incremental, AllowInvalidating];

    /// <summary>What goes with a removal only: the annotations it takes.</summary>
    private static readonly ToolOption[] OfRemoval = [Edits.Type, Edits.By, Before, After, Edits.Pages];

    /// <inheritdoc/>
    public string Name => "annotations";

    /// <inheritdoc/>
    public string Summary => "List the annotations of a document, add those a JSON file describes, or remove some.";

    /// <inheritdoc/>
    public string Synopsis => "annotations FILE list | add NOTES.json -o OUT | remove -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("FILE needs no asking, NOTES.json is never replaced", "add, remove: replace"), RemoveBrokenClaims, .. OfRemoval.Select(OfRemove), Incremental, AllowInvalidating, NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var positionals = arguments.Positionals;

        if (positionals.Count < 2)
        {
            throw new ToolUsageException(positionals.Count == 0 ? "Missing arguments: FILE, then the action." : "Missing argument: the action, list, add or remove.");
        }

        var expected = positionals[1] switch
        {
            "list" => 2,
            "add" => 3,
            "remove" => 2,
            _ => throw new ToolUsageException($"Unknown action '{positionals[1].Printable()}': list, add or remove."),
        };

        if (positionals.Count > expected)
        {
            throw new ToolUsageException($"Unexpected argument '{positionals[expected].Printable()}'.");
        }

        var isRemoval = positionals[1] == "remove";

        if (!isRemoval && Array.Find(OfRemoval, option => arguments.Has(option.Name)) is { } condition)
        {
            throw new ToolUsageException($"Option '{condition.Name}' goes with remove only.");
        }

        if (expected == 2 && arguments.Has(RemoveBrokenClaims.Name))
        {
            throw new ToolUsageException($"Option '{RemoveBrokenClaims.Name}' goes with add only.");
        }

        if (isRemoval)
        {
            return Remove(positionals[0], arguments, console, cancellationToken);
        }

        if (expected == 3)
        {
            return positionals.Count == expected
                ? Add(positionals[0], positionals[2], arguments, console, cancellationToken)
                : throw new ToolUsageException("Missing argument: the JSON file of the annotations to add.");
        }

        if (Array.Find(OfEdit, option => arguments.Has(option.Name)) is { } stray)
        {
            throw new ToolUsageException($"Option '{stray.Name}' goes with add and remove only.");
        }

        return List(positionals[0], arguments, console);
    }

    private ToolExitCode List(string input, ToolArguments arguments, ToolConsole console)
    {
        using var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));

        if (arguments.Has(ToolOption.Json.Name))
        {
            var isShort = document.Annotations.Take(IndentedCount + 1).Count() <= IndentedCount;
            console.WriteJson(document.Annotations, static (writer, annotations) => annotations.WriteJson(writer), isShort);

            // The standard output is the list alone, which add reads: what the reader met goes beside it.
            console.Error.WriteDiagnosticLines(document.Diagnostics);
            return ToolExitCode.Success;
        }

        var (count, pages) = (0, 0);
        PdfPageIndex? last = null;

        // Each is written as it is read: a document may have hundreds of thousands. The window of a note says nothing of its own.
        foreach (var annotation in document.Annotations.Where(static annotation => annotation is not PdfPopupAnnotation))
        {
            console.Out.WriteLine(Describe(annotation));
            count++;
            pages += annotation.Page == last ? 0 : 1;
            last = annotation.Page;
        }

        console.Out.WriteLine(count == 0
            ? $"No annotation in {input.Printable()}."
            : $"{Counted(count, "annotation")} on {Counted(pages, "page")} of {input.Printable()}.");
        console.Out.WriteDiagnosticLines(document.Diagnostics);
        return ToolExitCode.Success;
    }

    private ToolExitCode Add(string input, string json, ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var output = arguments.Required(Output);

        if (OutputFile.SameFile(json, output))
        {
            throw new ToolUsageException($"{output}: is the list of the annotations to add, which the document would replace.");
        }

        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var planned = AnnotationList.Read(json, unbounded);
        var options = Edits.Saving(arguments);
        var annotator = annotators(Edits.Annotating(arguments));
        using var file = OutputFile.For(output, arguments, console, input);
        AddResult result;

        using (var document = opener.Open(input, allowEncrypted: false, unbounded))
        {
            DocumentOpener.RequirePages(document, input);
            var addition = new Addition(annotator, document, input, json, [.. planned.LeftOut]);

            foreach (var annotation in planned.Annotations)
            {
                addition.Put(annotation);
            }

            if (addition.Annotations == 0)
            {
                throw new ToolUsageException(addition.LeftOut is [var first, ..]
                    ? $"{json}: holds no annotation that is written: {first.Where}: {first.Reason}{(addition.LeftOut.Count > 1 ? $", and {addition.LeftOut.Count - 1} more" : string.Empty)}."
                    : $"{json}: holds no annotation that is written.");
            }

            result = new AddResult(addition.Annotations, addition.Replies, addition.LeftOut, DocumentSaver.Save(document, file, options, input, cancellationToken));
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            WriteText(console.Out, result, output);
        }

        return ToolExitCode.Success;
    }

    private ToolExitCode Remove(string input, ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var output = arguments.Required(Output);
        var filter = Edits.Taken(arguments) with { Before = Edits.Moment(arguments, Before), After = Edits.Moment(arguments, After) };

        if (filter is { After: { } after, Before: { } before } && after >= before)
        {
            throw new ToolUsageException($"Options '{After.Name}' and '{Before.Name}' leave no moment between them.");
        }

        using var file = OutputFile.For(output, arguments, console, input);
        int removed;
        IReadOnlyList<string> unmatched;
        PdfSaveResult saved;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            DocumentOpener.RequirePages(document, input);
            unmatched = Edits.Unmatched(document, filter);
            removed = Edits.Edit(document, filter, input, () => annotators(PdfAnnotatorOptions.Default).Remove(document, filter));
            saved = DocumentSaver.Save(document, file, Edits.Saving(arguments), input, cancellationToken);
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((removed, saved), static (writer, result) =>
            {
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", "remove");
                writer.WriteNumber("removed", result.removed);
                writer.WriteSaved(result.saved);
                writer.WriteEndObject();
            });
        }
        else
        {
            console.Out.WriteLine($"Removed {(removed == 0 ? "no annotation" : Counted(removed, "annotation"))} from {output.Printable()}: {saved.ModeInWords}, {saved.BytesWritten} bytes.");
            console.Out.WriteCountsByCode(saved);
        }

        foreach (var line in unmatched)
        {
            console.Error.WriteLine(line);
        }

        return ToolExitCode.Success;
    }

    /// <summary>Gives <paramref name="option"/> as the help of this verb says it.</summary>
    private static ToolOption OfRemove(ToolOption option) =>
        option.Description.StartsWith("remove: ", StringComparison.Ordinal) ? option : option with { Description = $"remove: {char.ToLowerInvariant(option.Description[0])}{option.Description[1..]}" };

    private static void WriteText(TextWriter writer, AddResult result, string output)
    {
        var mode = result.Saved.ModeInWords;
        writer.WriteLine(
            $"Added {Counted(result.Annotations, "annotation")}{(result.Replies == 0 ? string.Empty : $" and {(result.Replies == 1 ? "1 reply" : $"{result.Replies} replies")}")} into {output.Printable()}: {mode}, {result.Saved.BytesWritten} bytes.");

        // One line a reason: the list of a document may have thousands of form fields.
        foreach (var reason in result.LeftOut.GroupBy(static left => left.Reason, StringComparer.Ordinal))
        {
            var count = reason.Count();
            writer.WriteLine($"  left out: {reason.First().Where}{(count == 1 ? string.Empty : $" and {count - 1} more")}: {reason.Key.Printable()}");
        }

        writer.WriteCountsByCode(result.Saved);
    }

    private static void WriteJson(Utf8JsonWriter writer, AddResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("action", "add");
        writer.WriteNumber("annotations", result.Annotations);
        writer.WriteNumber("replies", result.Replies);
        writer.WriteStartArray("leftOut");

        foreach (var (where, reason) in result.LeftOut)
        {
            writer.WriteStartObject();
            writer.WriteString("where", where);
            writer.WriteString("reason", reason);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteSaved(result.Saved);
        writer.WriteEndObject();
    }

    private static string Describe(PdfAnnotation annotation)
    {
        var markup = annotation as PdfMarkupAnnotation;
        var kind = markup?.Parent is { Relation: PdfAnnotationRelation.Reply } ? "reply" : annotation.Subtype?.Value.Printable().Shortened(ShownLength) ?? "no type";
        var by = markup?.Author is { Length: > 0 } author ? $"  {OnOneLine(author)}" : string.Empty;
        var said = markup?.State is { } state ? state.Value : annotation.Contents;
        return $"  page {annotation.Page.Value + 1L,-4} {kind,-14}{by}{(string.IsNullOrWhiteSpace(said) ? string.Empty : $"{(by.Length > 0 ? ":" : " ")} {OnOneLine(said)}")}".TrimEnd();
    }

    /// <summary>Gives the start of <paramref name="text"/>, its lines one after the other.</summary>
    private static string OnOneLine(string text) => text.Shortened(ShownLength).ReplaceLineEndings(" ").Printable();

    private static string Counted(int count, string noun) => string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");

    /// <summary>What an addition did.</summary>
    /// <param name="Annotations">How many annotations were added, their answers aside.</param>
    /// <param name="Replies">How many answers.</param>
    /// <param name="LeftOut">What of the list is not in the document.</param>
    /// <param name="Saved">What the save gave.</param>
    private sealed record AddResult(int Annotations, int Replies, IReadOnlyList<LeftOut> LeftOut, PdfSaveResult Saved);

    /// <summary>Puts the annotations of a list on a document, one after the other.</summary>
    private sealed class Addition(IPdfAnnotator annotator, IPdfDocument document, string input, string json, List<LeftOut> leftOut)
    {
        public int Annotations { get; private set; }

        public int Replies { get; private set; }

        public List<LeftOut> LeftOut => leftOut;

        public void Put(PlannedAnnotation planned)
        {
            if (planned.Page.Value >= document.Pages.Count)
            {
                throw new ToolUsageException($"{json}: {planned.Where}.page: page {planned.Page.Value + 1L} is past the {Counted(document.Pages.Count, "page")} of {input}.");
            }

            if (planned.Annotation is PdfLink { Target: PdfPageTarget { Destination.Page: var led } } && led.Value >= document.Pages.Count)
            {
                leftOut.Add(new LeftOut(planned.Where, string.Create(CultureInfo.InvariantCulture, $"it leads to page {led.Value + 1L}, which the document does not have")));
                return;
            }

            if (Made(planned.Where, () => annotator.Add(document, planned.Page, planned.Annotation)) is not { } added)
            {
                Unanswer(planned.Where, planned.Answers);
                return;
            }

            Annotations++;
            Answer(added, planned.Answers);
        }

        private void Answer(PdfAnnotation answered, IReadOnlyList<PlannedAnswer> answers)
        {
            foreach (var planned in answers)
            {
                var added = Made(planned.Where, () => planned switch
                {
                    PlannedReply said => annotator.Reply(document, answered, said.Reply),
                    PlannedReview review => annotator.Review(document, answered, review.State, review.Reply),
                });

                if (added is not null)
                {
                    Replies++;
                    Answer(added, planned.Answers);
                }
                else
                {
                    Unanswer(planned.Where, planned.Answers);
                }
            }
        }

        private void Unanswer(string where, IReadOnlyList<PlannedAnswer> answers)
        {
            if (answers.Count > 0)
            {
                leftOut.Add(new LeftOut($"{where}.replies", AnnotationList.Unanswered));
            }
        }

        /// <summary>Gives what <paramref name="add"/> added; null for what the library does not write, which is left out.</summary>
        private PdfAnnotation? Made(string where, Func<PdfAnnotation> add)
        {
            try
            {
                return add();
            }
            catch (ArgumentException exception)
            {
                leftOut.Add(new LeftOut(where, AnnotationList.Reason(exception)));
                return null;
            }
            catch (PdfConformanceException exception)
            {
                throw new ToolRefusedException($"{json}: {where}: {MarkRefusals.OfClaim(exception)}", exception);
            }
            catch (InvalidOperationException exception)
            {
                var message = MarkRefusals.PagesFromOne(exception.Message);

                // A name of the list that the document has: the list was added already, or was made of this document.
                throw message.Contains(" has an annotation known as ", StringComparison.Ordinal)
                    ? new ToolUsageException($"{json}: {where}.name: {message.Shortened(2 * PlanReader.Shown)}")
                    : new ToolInputException($"{input}: {message}", exception);
            }
        }
    }
}
