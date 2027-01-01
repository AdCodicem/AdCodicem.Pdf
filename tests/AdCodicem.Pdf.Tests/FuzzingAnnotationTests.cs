using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The target of the mutation campaign (<see cref="FuzzingTests"/>) that reads and edits annotations and layers: each mutant the reader opens has its own listed, then is edited in
/// one way, and saved. Reading throws nothing, and an edit or a save what it documents alone.
/// </summary>
public sealed class FuzzingAnnotationTests
{
    /// <summary>How many ways a mutation is made: each edit meets every one.</summary>
    private const int Mutations = 6;

    private static readonly PdfAnnotator Annotator = new(options: PdfAnnotatorOptions.CreateBuilder().RemoveBrokenClaims().Build());

    private static readonly Action<PdfDocument>[] Edits =
    [
        static document => Annotator.Remove(document, PdfAnnotationFilter.Default),
        static document => Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Popup)),
        static document => Annotator.Flatten(document),
        static document => Annotator.Flatten(document, static options => options.AsPrinted().ApplyLayers()),
        static document => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default),
        Answer,
        static document => document.Layers.Flatten(PdfLayerEvent.View),
        RemoveLayers,
    ];

    /// <summary>Gets the seed documents of the run that have annotations or layers.</summary>
    public static TheoryData<string> Documents => [.. FuzzingSeeds.ForRun(Environment.GetEnvironmentVariable(FuzzingSeeds.RotationVariable)).Where(HasAnnotationsOrLayers)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void The_annotations_and_layers_of_a_mutated_document_are_read_and_edited_or_refused(string file)
    {
        var original = Corpus.Read(file);

        for (var seed = 0; seed < FuzzingTests.Iterations; seed++)
        {
            var mutated = FuzzingTests.Mutate(original, seed);
            var edit = Edits[seed / Mutations % Edits.Length];
            var what = $"{Corpus.Get(file).Name}, seed {seed}";

            if (Open(mutated) is { } read)
            {
                using (read)
                {
                    FuzzingTests.Survives(() => List(read), mutated, $"listing {what}", allowTypedExceptions: false);
                }
            }

            // Opened again: an edit is made of a document nothing has read, as a caller makes it.
            if (Open(mutated) is { } edited)
            {
                using (edited)
                {
                    FuzzingTests.Survives(() => EditAndSave(edited, edit), mutated, $"editing {what}");
                }
            }
        }
    }

    [Fact]
    public void Annotations_and_layers_are_fuzzed_in_every_kind_of_seed()
    {
        var seeds = FuzzingSeeds.All.Where(HasAnnotationsOrLayers).SelectMany(static file => Corpus.Get(file).Features).ToHashSet(StringComparer.Ordinal);

        seeds.Should().Contain(["annotation-rich-text-rc", "annotation-with-popup", "reply-annotation", "ink-annotation", "link-annotation", "optional-content"]);
    }

    private static bool HasAnnotationsOrLayers(string file) =>
        Corpus.Get(file).Features.Any(static feature => feature.Contains("annotation", StringComparison.Ordinal) || feature.StartsWith("layer", StringComparison.Ordinal) || feature == "optional-content");

    private static PdfDocument? Open(byte[] mutated)
    {
        try
        {
            return (PdfDocument)new PdfReader(FuzzingTests.ReaderOptions).Open(mutated);
        }
        catch (PdfException)
        {
            // Refused at opening, which FuzzingTests holds to its own outcome.
            return null;
        }
    }

    private static void List(PdfDocument document)
    {
        _ = document.Annotations.Count();

        for (var page = 0; page < document.Pages.Count; page++)
        {
            _ = document.Annotations.OnPage((PdfPageIndex)page).Count();
        }

        _ = document.Annotations.ToJson();
        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.Print);
        _ = document.Layers.Count(visibility.Shows);
    }

    private static void EditAndSave(PdfDocument document, Action<PdfDocument> edit)
    {
        try
        {
            edit(document);
            document.Save(Stream.Null);
        }
        catch (InvalidOperationException exception) when (exception.Source == typeof(PdfAnnotator).Assembly.GetName().Name)
        {
            // What the library refuses, a page that is no object of its own among others: what the runtime throws is a fault.
        }
    }

    /// <summary>Marks the first page, and answers the first annotation that can be.</summary>
    private static void Answer(PdfDocument document)
    {
        // An edit settles the index first, which may leave fewer pages than were counted.
        document.SettleIndex();

        if (document.Pages.Count == 0)
        {
            return;
        }

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(10, 10, 90, 20), static highlight => highlight.InLayer("Fuzzed")));
        var answered = document.Annotations.OfType<PdfMarkupAnnotation>().First();
        _ = Annotator.Reply(document, answered, static reply => reply.Saying("Seen"));
        _ = Annotator.Review(document, added, PdfReviewState.Accepted);
    }

    private static void RemoveLayers(PdfDocument document)
    {
        document.Layers.RemoveUnused();

        if (document.Layers.FirstOrDefault() is { } layer)
        {
            document.Layers.Remove(layer);
        }

        _ = document.Layers.Add("Fuzzed");
    }
}
