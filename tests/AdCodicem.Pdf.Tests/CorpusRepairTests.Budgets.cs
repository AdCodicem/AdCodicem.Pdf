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

        /// <summary>
        /// The most the retained heap may stand above what it was before a repair that writes every page of the journal again,
        /// its tree derived again (R-11): the pages attached again held by number, none copied (#849). 111 to 211 KB at the
        /// first checkpoint past 0 on 2026-12-11 — the update's revision, or the rewrite's map —, where a copy of each page
        /// held in the change set until the save ends took 1.18 to 1.29 MB, some 1.2 KB a page, and would pass it.
        /// </summary>
        private const long TreeCeiling = 512 * 1024;

        /// <summary>The repairs the throughput guards are held to the fastest of.</summary>
        private const int Repairs = 5;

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

        /// <summary>
        /// The coarse guard on an application that derives the journal's tree again: three times the processor time the fastest
        /// of five took on 2026-12-11, 20 ms rounded up from 9.5 to 14 ms, and 12 to 17 ms under coverage instrumentation.
        /// </summary>
        private static readonly TimeSpan TreeApplyThroughput = TimeSpan.FromMilliseconds(3 * 20);

        /// <summary>The journal as ReportLab wrote it, and with its <c>startxref</c> naming its first byte; each repaired in each mode.</summary>
        public static TheoryData<bool, PdfRepairMode> Cases => new()
        {
            { false, PdfRepairMode.Conservative },
            { false, PdfRepairMode.Rebuild },
            { true, PdfRepairMode.Conservative },
            { true, PdfRepairMode.Rebuild },
        };

        [Theory]
        [MemberData(nameof(Cases))]
        public void Repair_holds_its_memory_budget(bool damaged, PdfRepairMode mode)
        {
            var token = TestContext.Current.CancellationToken;
            var bytes = Corpus.Read(CorpusReadingTests.LargestDocument);
            using var document = new PdfReader().Open(damaged ? Damage.StartXRefWrong(bytes) : bytes);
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

        /// <summary>
        /// The journal with every page out of its tree — the root's <c>/Kids</c> blanked, its <c>/Count</c> left at 1,000 —,
        /// each mode attaching them again; and with its catalog's <c>/Pages</c> naming an object the file lacks, a rebuild
        /// gathering them under a new root. Either way the repair writes every page again, its <c>/Parent</c> changed.
        /// </summary>
        public static TheoryData<string, PdfRepairMode> TreeCases => new()
        {
            { "orphaned", PdfRepairMode.Conservative },
            { "orphaned", PdfRepairMode.Rebuild },
            { "lost-root", PdfRepairMode.Rebuild },
        };

        [Theory]
        [MemberData(nameof(TreeCases))]
        public void A_page_tree_rebuild_of_the_journal_holds_its_memory_budget(string damage, PdfRepairMode mode)
        {
            var token = TestContext.Current.CancellationToken;
            var bytes = Corpus.Read(CorpusReadingTests.LargestDocument);
            using var document = new PdfReader().Open(damage == "orphaned" ? Damage.KidsBlanked(bytes, 1006) : Damage.PagesNamingNothing(bytes));
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

            var total = repairer.Apply(repairer.Analyze(document, cancellationToken: token), Stream.Null, cancellationToken: token).BytesWritten;
            var plan = repairer.Analyze(document, cancellationToken: token);
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(total);

            var report = repairer.Apply(plan, output, cancellationToken: token);

            plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree, $"the journal's tree ({damage}) is derived again");
            report.Applied.Should().HaveCount(plan.Remedies.Count);
            output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(TreeCeiling, $"the tree rebuild ({damage}, {mode}) holds no more than its ceiling over the {before:N0} B retained before it");
            }

            var fastest = TimeSpan.MaxValue;

            for (var i = 0; i < Repairs; i++)
            {
                var again = repairer.Analyze(document, cancellationToken: token);
                var started = ThreadCpuTime.Used;
                _ = repairer.Apply(again, Stream.Null, cancellationToken: token);
                var applied = ThreadCpuTime.Used - started;
                fastest = applied < fastest ? applied : fastest;
            }

            fastest.Should().BeLessThan(TreeApplyThroughput, $"the tree rebuild ({damage}, {mode}) stays within its throughput guard");
        }
    }
}
