using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.Tests;

public sealed partial class CorpusRepairTests
{
    /// <summary>
    /// The repair of the corpus's largest document held to M05's budget (slice 5): what the plan retains, the heap the
    /// application holds over what was retained before it, and the time each takes under a coarse guard. A nested class, so
    /// that it runs alone, in the <see cref="TimingCollection"/>, as M03's budgets do: the heap of the whole process is what
    /// it measures.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// The most the plan may retain, the document's caches warmed by an analysis before: its validation report, its
        /// remedies and its exclusions, none of which grows with the pages of a document with nothing to repair. 33 KB at most
        /// on 2026-12-10.
        /// </summary>
        private const long PlanCeiling = 256 * 1024;

        /// <summary>
        /// The most the retained heap may stand above what it was before the application, at the output's 10, 50 and 100 %:
        /// M03's ceiling for a save, which the application is with the remedies recorded around it. 182 KB at most on
        /// 2026-12-10 — the rebuild's, the copy buffer and the rewrite's map —, 1 KB for a conservative copy of the file.
        /// </summary>
        private const long Ceiling = 512 * 1024;

        /// <summary>The repairs the throughput guards are held to the fastest of.</summary>
        private const int Repairs = 5;

        /// <summary>The pages nothing reaches, attached again under the root or gathered under a new one.</summary>
        private const int Orphans = 100_000;

        /// <summary>
        /// The most the retained heap may stand above what it was before a repair that attaches pages again, at the output's 10,
        /// 50 and 100 %, an orphan (#849), over <see cref="OrphanFixed"/>: 84 to 101 B on 2026-12-11, none of it the pages' —
        /// a full rewrite's map of the objects it writes, some 70 B an object, an update's revision, held whole until it is
        /// committed, some 80 B a page of these, and the pages' identifiers, 16 B. A copy of each page held until the save
        /// ends takes some 770 B an orphan of these, the smallest a page is, and many times that of a page with more entries.
        /// </summary>
        private const long OrphanCeiling = 128;

        /// <summary>What the retained heap may stand above its start whatever the orphans: buffers, pools, the scan of the numbers.</summary>
        private const long OrphanFixed = 4 * 1024 * 1024;

        /// <summary>The orphans beside the one page of many entries.</summary>
        private const int SmallOrphans = 60_000;

        /// <summary>The entries of the one large page.</summary>
        private const int LargePage = 1_000_000;

        /// <summary>
        /// The processor time the application of a repair of <see cref="SmallOrphans"/> orphans beside one page of
        /// <see cref="LargePage"/> entries may take: 3.5 to 4.5 s measured on 2026-12-11, most of it reading the large page;
        /// each orphan emptying a dictionary grown for the large page took 35 to 38 s.
        /// </summary>
        private static readonly TimeSpan LargePageTime = TimeSpan.FromSeconds(15);

        /// <summary>
        /// The coarse guard on the analysis: three times the processor time the fastest of five took on 2026-12-10, 70 ms
        /// rounded up from 25 to 67 ms — a structural validation of the thousand pages — in the thread's own time
        /// (<see cref="ThreadCpuTime"/>). Measured without coverage instrumentation, which CI runs the test under.
        /// </summary>
        private static readonly TimeSpan AnalysisThroughput = TimeSpan.FromMilliseconds(3 * 70);

        /// <summary>
        /// The coarse guard on the application: three times the processor time the fastest of five took on 2026-12-10, 20 ms
        /// rounded up from 0.2 ms for a conservative copy, 1.6 ms for one that appends the index, and 8 to 10 ms for a rebuild —
        /// M03's guard on the rewrite.
        /// </summary>
        private static readonly TimeSpan ApplyThroughput = TimeSpan.FromMilliseconds(3 * 20);

        /// <summary>The journal as ReportLab wrote it, and with its <c>startxref</c> naming its first byte; each repaired in each mode.</summary>
        public static TheoryData<bool, PdfRepairMode> Cases => new()
        {
            { false, PdfRepairMode.Conservative },
            { false, PdfRepairMode.Rebuild },
            { true, PdfRepairMode.Conservative },
            { true, PdfRepairMode.Rebuild },
        };

        /// <summary>The orphans attached again under the root in each mode, and gathered under a new root by a rebuild.</summary>
        public static TheoryData<bool, PdfRepairMode> OrphanCases => new()
        {
            { false, PdfRepairMode.Conservative },
            { false, PdfRepairMode.Rebuild },
            { true, PdfRepairMode.Rebuild },
        };

        [Theory]
        [MemberData(nameof(Cases))]
        public void Repair_holds_its_memory_budget(bool damaged, PdfRepairMode mode)
        {
            var token = TestContext.Current.CancellationToken;
            var bytes = Corpus.Read(CorpusReadingTests.LargestDocument);
            using var document = PdfDocument.Open(damaged ? Damage.StartXRefWrong(bytes) : bytes);
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

            // A first repair reads every object, the history and the signatures, fills the shared pools, and gives the output's
            // length.
            var total = repairer.Apply(repairer.Analyze(document, cancellationToken: token), Stream.Null, cancellationToken: token).BytesWritten;
            var beforeAnalysis = CheckpointStream.Retained();
            var plan = repairer.Analyze(document, cancellationToken: token);
            var planned = CheckpointStream.Retained() - beforeAnalysis;
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(total);

            var report = repairer.Apply(plan, output, cancellationToken: token);

            plan.Remedies.Should().HaveCount(damaged ? 1 : 0, "the damaged journal needs its index rebuilt, and nothing else");
            report.Applied.Should().HaveCount(plan.Remedies.Count);
            planned.Should().BeLessThan(PlanCeiling, "the plan of the journal's repair holds no more than its ceiling");
            output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(Ceiling, $"the repair ({mode}) holds no more than its ceiling over the {before:N0} B retained before it");
            }

            var fastestAnalysis = TimeSpan.MaxValue;
            var fastestApply = TimeSpan.MaxValue;

            for (var i = 0; i < Repairs; i++)
            {
                var started = ThreadCpuTime.Used;
                var again = repairer.Analyze(document, cancellationToken: token);
                var analyzed = ThreadCpuTime.Used;
                _ = repairer.Apply(again, Stream.Null, cancellationToken: token);
                var applied = ThreadCpuTime.Used;
                fastestAnalysis = analyzed - started < fastestAnalysis ? analyzed - started : fastestAnalysis;
                fastestApply = applied - analyzed < fastestApply ? applied - analyzed : fastestApply;
            }

            fastestAnalysis.Should().BeLessThan(AnalysisThroughput, "the analysis of the journal stays within its throughput guard");
            fastestApply.Should().BeLessThan(ApplyThroughput, $"the application ({mode}) to the journal stays within its throughput guard");
        }

        [Theory]
        [MemberData(nameof(OrphanCases))]
        public void Attaching_pages_again_holds_them_by_number_not_by_copy(bool lostRoot, PdfRepairMode mode)
        {
            var token = TestContext.Current.CancellationToken;
            using var document = PdfDocument.Open(WithOrphans(Orphans, lostRoot));
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

            var total = repairer.Apply(repairer.Analyze(document, cancellationToken: token), Stream.Null, cancellationToken: token).BytesWritten;
            var plan = repairer.Analyze(document, cancellationToken: token);
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(total);

            var report = repairer.Apply(plan, output, cancellationToken: token);

            report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
            output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(
                    OrphanFixed + (OrphanCeiling * Orphans),
                    $"attaching {Orphans:N0} pages ({(lostRoot ? "lost root" : "orphans")}, {mode}) holds no copy of each over the {before:N0} B retained before it");
            }
        }

        [Theory]
        [InlineData(PdfRepairMode.Conservative)]
        [InlineData(PdfRepairMode.Rebuild)]
        public void A_page_of_many_entries_among_the_pages_attached_costs_what_it_holds_once(PdfRepairMode mode)
        {
            // A small page, then the large one, in the file's order and by number: each page after the large one put together
            // where it was would empty a dictionary grown for it.
            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
                .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
                .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
                .WithObject(6, $"<< /Type /Page /Parent 4 0 R {string.Concat(Enumerable.Range(0, LargePage).Select(index => $"/K{index} 1 "))}>>");

            for (var index = 0; index < SmallOrphans; index++)
            {
                builder.WithObject(10 + index, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
            }

            var token = TestContext.Current.CancellationToken;
            using var document = PdfDocument.Open(builder.BuildClassic(1, trailerEntries: "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]"));
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
            var plan = repairer.Analyze(document, cancellationToken: token);
            var started = ThreadCpuTime.Used;

            var report = repairer.Apply(plan, Stream.Null, cancellationToken: token);

            (ThreadCpuTime.Used - started).Should().BeLessThan(LargePageTime, $"each page attached ({mode}) costs what it holds, not what the largest held");
            report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        }

        /// <summary>
        /// A page tree whose root's <c>/Count</c> lies, beside <paramref name="orphans"/> pages nothing reaches, each under a
        /// node that gives it a rotation; or, for <paramref name="lostRoot"/>, a catalog whose <c>/Pages</c> names nothing.
        /// </summary>
        private static byte[] WithOrphans(int orphans, bool lostRoot)
        {
            var builder = new TestPdfBuilder()
                .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
                .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>");

            for (var index = 0; index < orphans; index++)
            {
                builder.WithObject(10 + index, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
            }

            return builder.BuildClassic(1, trailerEntries: "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]");
        }
    }
}
