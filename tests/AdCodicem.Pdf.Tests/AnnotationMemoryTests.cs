using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What annotating a thousand pages holds, and the save of it: what was added, which is kept until the document is saved, and nothing that grows with what is written. In the
/// <see cref="TimingCollection"/>: it measures the heap of the whole process.
/// </summary>
[Collection(TimingCollection.Name)]
public sealed class AnnotationMemoryTests
{
    /// <summary>What the save may hold at a checkpoint over what it held after a tenth of it, on the journal's 1,000 pages, as marks are held to (<see cref="StampMemoryTests"/>).</summary>
    private const long Held = 1024 * 1024;

    /// <summary>What an edit may keep for each page, its annotations and their appearances: some objects of some hundred bytes each.</summary>
    private const long KeptPerPage = 24 * 1024;

    /// <summary>What reading 65,542 objects of one stream may hold: the stream decoded, its index, and the objects the reader keeps.</summary>
    private const long HeldByObjects = 32 * 1024 * 1024;

    /// <summary>What a removal may keep for each annotation it takes out: that it is gone, and what named it, written again.</summary>
    private const long KeptPerRemoval = 2 * 1024;

    [Theory]
    [InlineData("note and highlight")]
    [InlineData("stamp")]
    [InlineData("layer removed")]
    [InlineData("annotations removed")]
    [InlineData("flattened")]
    [InlineData("flattened with the layers")]
    public void Annotating_a_thousand_pages_holds_memory_flat(string edit)
    {
        var token = TestContext.Current.CancellationToken;
        var journal = Corpus.PathOf("documents/stress/reportlab-journal-1000-pages.pdf");
        using var directory = new TempDirectory();

        if (edit is not ("note and highlight" or "stamp"))
        {
            using var layered = new PdfReader().Open(journal);
            Annotate(layered);
            journal = Path.Combine(directory.Path, "layered.pdf");
            _ = layered.Save(journal, cancellationToken: token);
        }

        using var document = new PdfReader().Open(journal);
        document.Pages.Count.Should().Be(1000);
        _ = document.Pages.Select(static page => page.Dictionary.Count).Sum();
        var before = GC.GetTotalMemory(forceFullCollection: true);

        switch (edit)
        {
            case "note and highlight":
                Annotate(document);
                break;
            case "stamp":
                _ = new PdfAnnotator().Stamp(document, PdfStamp.CreateBuilder().Line("RECEIVED {page}").AtTopRight().Build());
                break;
            case "annotations removed":
                new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default).Should().Be(3000, "the window of each note goes with it");
                break;
            case "flattened":
                new PdfAnnotator().Flatten(document).Should().Be(2000);
                break;
            case "flattened with the layers":
                new PdfAnnotator().Flatten(document, static options => options.ApplyLayers()).Should().Be(2000);
                document.Layers.Flatten(PdfLayerEvent.View);
                document.Layers.Should().BeEmpty();
                break;
            default:
                document.Layers.Remove(document.Layers.First());
                document.Layers.Should().BeEmpty();
                break;
        }

        var kept = GC.GetTotalMemory(forceFullCollection: true) - before;
        var options = new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite };
        using var measured = new CheckpointStream(long.MaxValue, []);
        _ = document.Save(measured, options, cancellationToken: token);
        var length = measured.Length;
        using var output = new CheckpointStream(length, [10, 25, 50, 75, 90, 100]);

        _ = document.Save(output, options, cancellationToken: token);

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{kept / 1000:N0} B kept for each page; {length:N0} B written; the retained heap at each checkpoint: {string.Join(", ", output.Checkpoints.Select(held => $"{held:N0}"))}.");
        (kept / 1000).Should().BeLessThan(KeptPerPage);
        (output.Checkpoints.Max() - output.Checkpoints[0]).Should().BeLessThan(Held);
    }

    /// <summary>A page whose annotations lie with 65,542 objects in one object stream: what listing them, removing them and saving hold.</summary>
    [Fact]
    public void Listing_and_removing_the_annotations_of_a_page_of_many_objects_holds_memory_bounded()
    {
        const string File = "remote/pdfjs/cairo-firefox-objstm-index-overflow-bug1978317.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Corpus.PathOf(File), cancellationToken: token);
        document.Pages.Should().ContainSingle();
        var opened = CheckpointStream.Retained();

        var annotations = document.Annotations.Count();
        var listed = CheckpointStream.Retained() - opened;

        new PdfAnnotator().Remove(document, PdfAnnotationFilter.CreateBuilder().OfSubtype(PdfAnnotationSubtype.Link).Build()).Should().Be(annotations).And.BeGreaterThan(100);
        document.Annotations.Should().BeEmpty();
        var removed = CheckpointStream.Retained() - opened;

        var options = new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite };
        using var measured = new CheckpointStream(long.MaxValue, []);
        _ = document.Save(measured, options, cancellationToken: token);
        using var output = new CheckpointStream(measured.Length, [10, 25, 50, 75, 90, 100]);
        _ = document.Save(output, options, cancellationToken: token);
        var saving = output.Checkpoints.ConvertAll(held => held - opened);

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{annotations:N0} annotations; {listed:N0} B held by the listing, {removed:N0} B with the removal; {string.Join(", ", saving.Select(held => $"{held:N0}"))} B at each checkpoint of the save.");
        listed.Should().BeLessThan(HeldByObjects);
        removed.Should().BeLessThan(HeldByObjects + (annotations * KeptPerRemoval));
        saving.Max().Should().BeLessThan(HeldByObjects + (annotations * KeptPerRemoval));
    }

    private static void Annotate(IPdfDocument document)
    {
        var annotator = new PdfAnnotator();

        for (var page = 0; page < document.Pages.Count; page++)
        {
            _ = annotator.Add(document, (PdfPageIndex)page, PdfNote.At(20, 800) with { Contents = "To be checked" });
            _ = annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(new PdfRectangle(72, 700, 300, 712)) with { Layer = (PdfLayerName)"Review" });
        }
    }
}
