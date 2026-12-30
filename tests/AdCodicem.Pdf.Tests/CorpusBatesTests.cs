using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Bates numbers run across a set of the corpus's documents (M09, slice 8), as our own reader finds them.</summary>
public sealed class CorpusBatesTests
{
    /// <summary>In both modes of a save: each page has the number after the one before it, drawn once and in its label, and the map says which document has which.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Bates_numbers_run_across_the_set(PdfSaveMode mode)
    {
        var number = 0;
        var map = BatesSet.Write((file, document) =>
        {
            var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Mode = mode });
            using var saved = new PdfReader().Open(output.ToArray());
            saved.Pages.Count.Should().Be(Corpus.Get(file).Expect.Pages);

            for (var index = 0; index < saved.Pages.Count; index++)
            {
                var expected = string.Create(CultureInfo.InvariantCulture, $"ABC{++number:D6}");
                var page = StampedPage.Of(saved, index);
                var drawn = new[] { page.Prefix, page.Suffix }.Single(content => content.Contains("/Artifact", StringComparison.Ordinal));
                var line = ShownText.Of(drawn[drawn.IndexOf("/Artifact", StringComparison.Ordinal)..], page.Resources).Should().ContainSingle($"page {index} of {file}").Subject;
                line.Text.Should().Be(expected);
                saved.Pages.Labels.GetLabel((PdfPageIndex)index).Should().Be(expected);

                // At the bottom right of the page as its reader sees it.
                var original = document.Pages[(PdfPageIndex)index];
                var seen = ContentMatrix.OfPage(original);
                var end = seen.Apply(line.End, line.EndY);
                end.X.Should().BeApproximately(seen.Apply(original.CropBox).Width - 24, 0.05, $"page {index} of {file}");
                end.Y.Should().BeInRange(24, 24 + 7.2, $"page {index} of {file}");
            }
        });

        map.Entries.Select(entry => (entry.Name, entry.Range.Count)).Should().Equal(BatesSet.Files.Select(file => (file, Corpus.Get(file).Expect.Pages!.Value)));
        map.Entries[^1].Range.Next.Value.Should().Be(number + 1);
        PdfBatesMap.FromJson(Encoding.UTF8.GetBytes(map.ToJson())).Should().Be(map);
    }

    /// <summary>
    /// In both modes of a save: the numbers removed, each page has the contents and the resources it had, and the document rewritten is the one
    /// never numbered, rewritten; numbered from another start instead, it shows the new numbers alone.
    /// </summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Removing_bates_numbers_restores_every_content_stream(PdfSaveMode mode)
    {
        var stamper = new PdfStamper();
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Build();

        foreach (var file in BatesSet.Files)
        {
            using var original = new PdfReader().Open(Corpus.PathOf(file));
            using var document = new PdfReader().Open(Corpus.PathOf(file));
            var pages = stamper.Number(document, numbering, PdfBatesNumber.First).Count;
            using var numbered = Saved(document, mode);
            using var renumbered = Saved(document, mode);

            stamper.Remove(numbered, PdfMarkId.Bates).Should().Be((int)pages, file);
            using var removed = Saved(numbered, mode);

            if (mode == PdfSaveMode.Incremental)
            {
                for (var index = 0; index < original.Pages.Count; index++)
                {
                    var (before, after) = (original.Pages[(PdfPageIndex)index].Dictionary, removed.Pages[(PdfPageIndex)index].Dictionary);
                    Same(before.GetRaw(PdfName.Contents), after.GetRaw(PdfName.Contents)).Should().BeTrue($"page {index} of {file} has its contents");
                    Same(before.GetRaw(PdfName.Resources), after.GetRaw(PdfName.Resources)).Should().BeTrue($"page {index} of {file} has its resources");
                    StreamsOf(before).Zip(StreamsOf(after)).All(pair => pair.First.GetRawBytes().Span.SequenceEqual(pair.Second.GetRawBytes().Span)).Should().BeTrue($"page {index} of {file} has its streams");
                }
            }
            else
            {
                using var plain = Saved(original, mode);
                PdfGraphComparer.Compare(plain, removed).Should().BeNull($"{file} is what it was before it was numbered");
            }

            _ = stamper.Number(renumbered, numbering, PdfBatesNumber.Create(5001));
            using var again = Saved(renumbered, mode);

            for (var index = 0; index < again.Pages.Count; index++)
            {
                var page = StampedPage.Of(again, index);
                var ours = page.Prefix + page.Suffix;
                ours.Split("/Artifact").Should().HaveCount(2, $"page {index} of {file} has one number");
                var drawn = new[] { page.Prefix, page.Suffix }.Single(content => content.Contains("/Artifact", StringComparison.Ordinal));
                ShownText.Of(drawn[drawn.IndexOf("/Artifact", StringComparison.Ordinal)..], page.Resources).Select(line => line.Text)
                    .Should().Equal([string.Create(CultureInfo.InvariantCulture, $"ABC{5001 + index:D6}")], $"page {index} of {file}");
                page.Between.Count.Should().Be(StreamsOf(original.Pages[(PdfPageIndex)index].Dictionary).Count(), $"page {index} of {file} has no stream of the first numbers");
            }
        }

        static PdfDocument Saved(PdfDocument document, PdfSaveMode mode)
        {
            using var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Mode = mode });
            return new PdfReader().Open(output.ToArray());
        }

        static bool Same(PdfObject? before, PdfObject? after) =>
            before is null ? after is null : after is not null && PdfObjectComparer.Compare(before, after) == PdfObjectComparison.Identical;

        static IEnumerable<PdfStream> StreamsOf(PdfDictionary page) => page.Get(PdfName.Contents) switch
        {
            PdfStream one => [one],
            PdfArray several => several.Select(item => item.Resolve()).OfType<PdfStream>(),
            _ => [],
        };
    }

    /// <summary>What a numbering holds, measured alone: it is the heap of the whole process.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>What the save of the journal's 1,000 pages, a footer and a number on each, may hold at any later checkpoint over a tenth of it: some numbers for each page.</summary>
        private const long Held = 1024 * 1024;

        /// <summary>The saves the throughput guard is held to the fastest of.</summary>
        private const int Saves = 5;

        /// <summary>
        /// The coarse throughput guard: three times the processor time the fastest of five saves took on 2026-12-30, 400 ms rounded up from
        /// 312 to 362 ms in a process that has just started, in the thread's own time (<see cref="ThreadCpuTime"/>): warm, <c>StampBenchmarks</c>
        /// has it at 89. Measured without coverage instrumentation, which CI runs the test under.
        /// </summary>
        private static readonly TimeSpan Throughput = TimeSpan.FromMilliseconds(3 * 400);

        /// <summary>The marks of a case file on each of the 1,000 pages cost one pass over their content, and what is alike on every page is written once.</summary>
        [Fact]
        public void Numbering_the_largest_document_holds_its_throughput_and_writes_one_font()
        {
            var token = TestContext.Current.CancellationToken;
            using var document = new PdfReader().Open(Corpus.PathOf(CorpusReadingTests.LargestDocument), cancellationToken: token);
            var stamper = new PdfStamper();
            stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{page} / {pages}")).Build());
            _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Build(), PdfBatesNumber.First);
            var options = new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite };
            using var output = new MemoryStream();
            _ = document.Save(output, options, cancellationToken: token);
            var fastest = TimeSpan.MaxValue;

            for (var i = 0; i < Saves; i++)
            {
                var started = ThreadCpuTime.Used;
                _ = document.Save(Stream.Null, options, cancellationToken: token);
                var used = ThreadCpuTime.Used - started;
                fastest = used < fastest ? used : fastest;
            }

            TestContext.Current.TestOutputHelper?.WriteLine($"The fastest save took {fastest.TotalMilliseconds:N1} ms.");
            using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: token);
            FontFiles(saved).Should().Be(FontFiles(document) + 1, "both marks draw with one subset");
            fastest.Should().BeLessThan(Throughput, "a footer and a number on each page of the journal stay within their throughput guard");

            static int FontFiles(PdfDocument document) => document.Pages
                .SelectMany(static page => page.Resources.GetDictionary(PdfName.Get("Font")) is { } fonts ? fonts.Select(static font => font.Value) : [])
                .OfType<PdfReference>().Select(static font => font.Id).Distinct().Count();
        }

        [Fact]
        public void Numbering_the_largest_documents_holds_memory_flat() => HoldsFlat(CorpusReadingTests.LargestDocument, PdfSaveMode.FullRewrite);

        /// <summary>The largest document whose signature allows an update alone. Absent unless the remote corpus is fetched (ADR 32).</summary>
        [Fact]
        public void Numbering_the_us_code_holds_memory_flat()
        {
            const string File = "remote/govinfo/us-code-2023-title42.pdf";
            Assert.SkipUnless(System.IO.File.Exists(Corpus.PathOf(File)), "The remote corpus is not fetched (ADR 32).");
            HoldsFlat(File, PdfSaveMode.Incremental);
        }

        private static void HoldsFlat(string file, PdfSaveMode mode)
        {
            var token = TestContext.Current.CancellationToken;
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: token);
            var stamper = new PdfStamper();
            stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{page} / {pages}")).Build());
            _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build(), PdfBatesNumber.First);
            var options = new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };

            // The first save fills the caches, and gives the output's length.
            var length = document.Save(Stream.Null, options, cancellationToken: token).BytesWritten;
            using var output = new CheckpointStream(length, [10, 25, 50, 75, 100]);

            _ = document.Save(output, options, cancellationToken: token);

            TestContext.Current.TestOutputHelper?.WriteLine($"{length:N0} B written; the retained heap at each checkpoint: {string.Join(", ", output.Checkpoints.Select(held => $"{held:N0}"))}.");
            output.Checkpoints.Should().HaveCount(5);
            (output.Checkpoints.Max() - output.Checkpoints[0]).Should().BeLessThan(Held);
        }
    }
}
