using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

public partial class CorpusAssemblyTests
{
    /// <summary>
    /// M06's memory test: ten, fifty, then one hundred committed documents assembled, the retained heap measured inside the
    /// write at every tenth of the output. A nested class, so that it runs alone in the <see cref="TimingCollection"/>: it
    /// measures the heap of the whole process, which a test running beside it would move.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// The most the retained heap may stand above what it was before the write, at any checkpoint: about twice the highest
        /// measured on 2026-12-15, 4.5 MB for one hundred documents, while one of the largest parts was open. The peak follows
        /// the part open, one at a time, not the number of parts written before it.
        /// </summary>
        private const long Ceiling = 10 * 1024 * 1024;

        /// <summary>
        /// What each document assembled may leave held once it is written, at the write's end — the plan's metadata: its
        /// names, fields, outline and labels, and the writer's offsets. 13.5 KB measured on 2026-12-15 for one hundred
        /// documents, under a bound close enough to see a part keep what it was read through: about 38 KB a part, when the
        /// destinations' map kept its reader and copier.
        /// </summary>
        private const long PerDocument = 20 * 1024;

        /// <summary>The checkpoints inside the write: every tenth of the output.</summary>
        private static readonly int[] Tenths = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

        /// <summary>The committed documents that assemble with the default options, in the manifest's order.</summary>
        private static IReadOnlyList<string> Assembled => Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.Clean
            && !document.Expect.Encrypted && document.Expect.CatalogRecoverable && document.Expect.Unsupported is null);

        [Theory]
        [InlineData(10)]
        [InlineData(50)]
        [InlineData(100)]
        public void Assembling_one_hundred_documents_holds_its_memory_budget(int count)
        {
            var token = TestContext.Current.CancellationToken;
            var files = Assembled;
            var parts = new List<PdfAssemblyPart>();

            for (var i = 0; i < count; i++)
            {
                parts.Add(PdfAssemblyPart.FromFile(Corpus.PathOf(files[i])));
            }

            var assembler = new PdfAssembler(new PdfAssemblyOptions { CertifiedParts = PdfCertifiedPartPolicy.Insist });
            var plan = assembler.Analyze(parts, cancellationToken: token);

            // A first write reads every part, fills the shared pools, and gives the output's length.
            var counting = new CheckpointStream(long.MaxValue, []);
            _ = assembler.Write(plan, counting, cancellationToken: token);
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(counting.Length, Tenths);

            _ = assembler.Write(plan, output, cancellationToken: token);

            output.Checkpoints.Should().HaveCount(Tenths.Length);
            var held = output.Checkpoints[^1] - before;
            held.Should().BeLessThan(count * PerDocument, $"{count} documents written leave what their plan holds, {held:N0} B, not what reading them held");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(Ceiling, $"the write of {count} documents holds one part at a time over the {before:N0} B retained before it");
            }
        }
    }
}
