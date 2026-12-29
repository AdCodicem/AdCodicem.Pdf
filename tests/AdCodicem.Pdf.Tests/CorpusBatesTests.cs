using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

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

    /// <summary>What a numbering holds, measured alone: it is the heap of the whole process.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>What the save of the journal's 1,000 pages, a footer and a number on each, may hold at any later checkpoint over a tenth of it: some numbers for each page.</summary>
        private const long Held = 1024 * 1024;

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
