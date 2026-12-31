using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The annotations of every document of the corpus the library opens, against what the manifest says pikepdf counts.</summary>
public sealed class CorpusAnnotationTests
{
    public static TheoryData<string> Documents => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Documents))]
    public void Annotations_are_those_the_manifest_counts_and_their_json_follows_its_schema(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        var counts = document.Annotations.GroupBy(annotation => annotation.Subtype?.Value ?? string.Empty).ToDictionary(group => group.Key, group => group.Count());

        // A damaged file pikepdf cannot open has no count: what the library recovers of it, no referee says. Nor has a remote one that was not at hand when they were counted.
        if (Corpus.Get(file) is { Expect.Annotations: not null } or { Origin: not "remote", Expect.RefereeCheckSucceeds: not false })
        {
            counts.Should().BeEquivalentTo(Corpus.Get(file).Expect.Annotations ?? [], file);
        }

        var json = document.Annotations.ToJson();
        AnnotationJsonTests.Follows(json);
        document.Annotations.ToJson().Should().Be(json);
        using var parsed = JsonDocument.Parse(json);
        Count(parsed.RootElement.GetProperty("annotations")).Should().Be(counts.Values.Sum());
    }

    /// <summary>Every kind of annotation, its answers, a stamp and the removal of a layer, then a removal of some and a flattening of the rest with the layers, on an untagged page, a tagged one and one that has a layer of its own.</summary>
    [Theory]
    [InlineData("documents/contract/chromium-contract-fr.pdf", PdfSaveMode.FullRewrite)]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", PdfSaveMode.Incremental)]
    [InlineData("vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf", PdfSaveMode.FullRewrite)]
    public void Annotation_and_layer_edits_are_deterministic(string file, PdfSaveMode mode)
    {
        var first = Saved();

        Saved().AsSpan().SequenceEqual(first).Should().BeTrue();

        byte[] Saved()
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file));
            var annotator = new PdfAnnotator(static options => options.RemoveBrokenClaims());
            var over = new PdfRectangle(80, 80, 180, 92);
            PdfPoint[] points = [new(80, 120), new(120, 160), new(160, 120)];
            var page = (PdfPageIndex)0;

            foreach (var annotation in (PdfAnnotationSpec[])
            [
                PdfHighlight.Over(over), PdfUnderline.Over(over), PdfStrikeOut.Over(over), PdfSquiggly.Over(over), PdfCaret.At(100, 100), PdfFreeText.In(over, "Typed"),
                PdfFreeText.In(over, "Shown") with { Kind = new PdfCalloutFreeText(new PdfPoint(20, 20)) }, PdfSquare.In(over), PdfCircle.In(over), PdfLine.Between(points[0], points[1]),
                PdfPolygon.Through(points), PdfPolyline.Through(points), PdfInk.Along([points]), PdfLink.In(over, PdfLinkTarget.ToPage(new PdfDestination(page))) with { Contents = "First page" },
            ])
            {
                _ = annotator.Add(document, page, annotation with { Layer = (PdfLayerName)"Review" });
            }

            var note = annotator.Add(document, page, PdfNote.At(20, 100) with { Contents = "To be checked" });
            _ = annotator.Review(document, annotator.Reply(document, note, PdfReply.CreateBuilder().Build() with { Contents = "Checked" }), PdfReviewState.Accepted, PdfReply.CreateBuilder().Build());
            _ = annotator.Stamp(document, PdfStamp.CreateBuilder().Line("RECEIVED").AtTopRight().Build());

            if (document.Layers.Count > 1)
            {
                document.Layers.Remove(document.Layers.First());
            }

            var annotated = Written(document, mode);
            using var again = new PdfReader().Open(annotated);
            annotator.Remove(again, PdfAnnotationFilter.CreateBuilder().OfSubtype(PdfAnnotationSubtype.Highlight, PdfAnnotationSubtype.Text).Build()).Should().BeGreaterThan(1);
            annotator.Flatten(again, static options => options.ApplyLayers()).Should().BeGreaterThan(10);
            again.Layers.Flatten(PdfLayerEvent.View);
            return [.. annotated, .. Written(again, mode)];
        }
    }

    private static byte[] Written(PdfDocument document, PdfSaveMode mode)
    {
        var saved = new MemoryStream();
        _ = document.Save(saved, new PdfSaveOptions { Mode = mode });
        return saved.ToArray();
    }

    private static int Count(JsonElement annotations) =>
        annotations.EnumerateArray().Sum(annotation => 1 + (annotation.TryGetProperty("replies", out var replies) ? Count(replies) : 0));

    /// <summary>What an edit of the largest document costs, measured alone. <see cref="AnnotationMemoryTests"/> has what it holds.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// The coarse throughput guard: three times the processor time the fastest of three runs took on 2026-12-31, rounded up, in the thread's own time
        /// (<see cref="ThreadCpuTime"/>). Measured without coverage instrumentation, which CI runs the test under.
        /// </summary>
        private static readonly TimeSpan Throughput = TimeSpan.FromMilliseconds(3 * 1100);

        [Fact]
        public void Annotating_and_flattening_a_thousand_pages_holds_its_budget()
        {
            var token = TestContext.Current.CancellationToken;
            var annotator = new PdfAnnotator();
            var fastest = TimeSpan.MaxValue;

            for (var run = 0; run < 3; run++)
            {
                var started = ThreadCpuTime.Used;
                using var document = new PdfReader().Open(Corpus.PathOf(CorpusReadingTests.LargestDocument), cancellationToken: token);

                for (var page = 0; page < document.Pages.Count; page++)
                {
                    _ = annotator.Add(document, (PdfPageIndex)page, PdfNote.At(20, 800) with { Contents = "To be checked" });
                    _ = annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(new PdfRectangle(72, 700, 300, 712)) with { Layer = (PdfLayerName)"Review" });
                }

                annotator.Flatten(document).Should().Be(2000);
                _ = document.Save(Stream.Null, cancellationToken: token);
                var used = ThreadCpuTime.Used - started;
                fastest = used < fastest ? used : fastest;
                document.Annotations.Should().NotContain(static annotation => annotation.Contents == "To be checked");
            }

            TestContext.Current.TestOutputHelper?.WriteLine($"The fastest run took {fastest.TotalMilliseconds:N1} ms.");
            fastest.Should().BeLessThan(Throughput, "a note and a highlight on each page of the journal, drawn into it, stay within their throughput guard");
        }
    }
}
