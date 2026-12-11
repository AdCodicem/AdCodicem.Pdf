using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The hostile shapes M05 holds the repair to (R-12): a plan over a document whose every object is damaged, a page tree that
/// is one cycle, a million orphaned pages. Each ends in a report, inside a budget on the processor time and on the bytes the
/// analysis and the application allocate on the test's thread, which a walk or a lookup made once an object again, in place
/// of once, would pass many times over.
/// </summary>
/// <remarks>
/// Each budget is set from what the shape took on 2026-12-11, measured once a run as <see cref="Measured{T}"/> says, with
/// the headroom its own documentation gives: allocations, which a run repeats to within a few kilobytes, at two to two and a half
/// times what was measured; processor time, which coverage instrumentation and a loaded runner slow, at five times and more. The class
/// runs in the <see cref="TimingCollection"/>, alone: a million orphans hold some two gigabytes of heap.
/// </remarks>
[Collection(TimingCollection.Name)]
public sealed class RepairHostileTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    /// <summary>Pages of the document whose every object is damaged, its findings within the validation's cap.</summary>
    private const int DamagedPages = 100;

    /// <summary>Pages of the document whose every object is damaged, its findings past the validation's cap.</summary>
    private const int ManyDamagedPages = 4_000;

    /// <summary>Nodes of the page tree that is one cycle.</summary>
    private const int CycleNodes = 50_000;

    /// <summary>The orphaned pages.</summary>
    private const int Orphans = 1_000_000;

    /// <summary>
    /// The most the repair of the document whose every object is damaged, its findings within the cap, may allocate an
    /// object: 3.2 KB measured for a rebuild, 4.8 KB for a conservative repair.
    /// </summary>
    private const long DamagedAllocationPerObject = 12 * 1024;

    /// <summary>
    /// The most the repair of the document whose every object is damaged, its findings past the cap, may allocate an object:
    /// 1.3 KB measured for a rebuild, 1.6 KB for a conservative repair.
    /// </summary>
    private const long ManyDamagedAllocationPerObject = 4 * 1024;

    /// <summary>
    /// The most the repair of the page tree that is one cycle may allocate a node: 8.2 KB measured for a rebuild, 9.1 KB for
    /// a conservative repair — the validation's walks, the repair's walk and a save of every node again.
    /// </summary>
    private const long CycleAllocationPerNode = 20 * 1024;

    /// <summary>
    /// The most the repair of the cycle may grow, in processor time, from a quarter of its nodes to all of them: 4.5 to 6.7
    /// times measured, the reader's cache of objects serving fewer of the longer cycle's reads, where work quadratic in the
    /// objects it reads grows sixteen times. Work as cheap as a scan of a list of numbers once a node is not told apart:
    /// a set of the nodes visited made a list grew 7 to 8 times.
    /// </summary>
    private const double CycleGrowth = 10;

    /// <summary>
    /// The most the repair of a million orphans may allocate an orphan: 3.9 KB measured for a rebuild, 5.1 KB for a
    /// conservative repair, of which about 1 KB is the analysis — the reader indexing and the validation reading each page.
    /// </summary>
    private const long OrphanAllocation = 10 * 1024;

    /// <summary>
    /// The processor time the repair of the document whose every object is damaged, its findings within the cap, may take:
    /// 3 ms measured after other tests, 22 to 150 ms as the first test of a run, which compiles the code it runs.
    /// </summary>
    private static readonly TimeSpan DamagedTime = TimeSpan.FromMilliseconds(750);

    /// <summary>
    /// The processor time the repair of the document whose every object is damaged, its findings past the cap, may take:
    /// 200 to 235 ms measured, under coverage instrumentation as well.
    /// </summary>
    private static readonly TimeSpan ManyDamagedTime = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// The processor time the repair of the page tree that is one cycle may take: 0.8 to 1.1 s measured, 1.2 to 1.5 s under
    /// coverage instrumentation.
    /// </summary>
    private static readonly TimeSpan CycleTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The processor time the repair of a million orphans may take: 14 to 15 s measured, 18 to 20 s under coverage
    /// instrumentation.
    /// </summary>
    private static readonly TimeSpan OrphanTime = TimeSpan.FromSeconds(90);

    public static TheoryData<PdfRepairMode> Modes => [PdfRepairMode.Conservative, PdfRepairMode.Rebuild];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_plan_over_a_document_whose_every_object_is_damaged_answers_each_and_the_repair_ends_in_a_sound_file(PdfRepairMode mode)
    {
        var input = EveryObjectDamaged(DamagedPages);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var (allocated, time, (plan, report)) = Measured(() =>
        {
            var plan = repairer.Analyze(document, cancellationToken: Token);
            return (plan, repairer.Apply(plan, output, cancellationToken: Token));
        });

        plan.Remedies.Select(remedy => remedy.Kind).Distinct().Should().BeEquivalentTo(
            [
                PdfRepairRemedyKind.RebuildIndex,
                PdfRepairRemedyKind.ReconstructObject,
                PdfRepairRemedyKind.RecomputeStreamLength,
                PdfRepairRemedyKind.NullReference,
                PdfRepairRemedyKind.RederivePageTree,
            ],
            "every object is damaged, each kind of damage within the validation's cap");
        plan.Remedies.Count(remedy => remedy.Kind == PdfRepairRemedyKind.ReconstructObject).Should().Be((2 * DamagedPages) + 2, "no object ends with endobj");
        plan.LeftAlone.Should().BeEmpty();
        report.Applied.Should().HaveCount(plan.Remedies.Count);
        report.LeavesFaults.Should().BeFalse();
        allocated.Should().BeLessThan(DamagedAllocationPerObject * ((2 * DamagedPages) + 2), $"the repair ({mode}) allocates within its budget");
        time.Should().BeLessThan(DamagedTime, $"the repair ({mode}) stays within its time budget");

        using var repaired = PdfDocument.Open(output.ToArray());
        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(DamagedPages);
        repairer.Analyze(repaired, cancellationToken: Token).Remedies.Should().BeEmpty("a repaired document needs no repair again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_plan_over_thousands_of_objects_all_damaged_answers_the_findings_within_the_cap_and_holds_its_budgets(PdfRepairMode mode)
    {
        var input = EveryObjectDamaged(ManyDamagedPages);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var (allocated, time, (plan, report)) = Measured(() =>
        {
            var plan = repairer.Analyze(document, cancellationToken: Token);
            return (plan, repairer.Apply(plan, output, cancellationToken: Token));
        });

        // A remedy for one object needs its finding, and those past the cap wait for a repair of the repaired document
        // (PdfRepairPlan.Validation): the plan holds what the cap kept, the index written again among it.
        plan.Validation.SuppressedCount.Should().BePositive("the findings outnumber the validation's cap");
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        report.Applied.Should().HaveCount(plan.Remedies.Count);
        allocated.Should().BeLessThan(ManyDamagedAllocationPerObject * ((2 * ManyDamagedPages) + 2), $"the repair ({mode}) allocates within its budget");
        time.Should().BeLessThan(ManyDamagedTime, $"the repair ({mode}) stays within its time budget");

        using var repaired = PdfDocument.Open(output.ToArray());
        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(ManyDamagedPages);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_that_is_one_cycle_of_fifty_thousand_nodes_is_cut_where_it_closes_within_its_budgets(PdfRepairMode mode)
    {
        var input = OneCycle(CycleNodes);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var (allocated, time, report) = Measured(() => repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token));

        report.Applied.Should().OnlyContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).And.NotBeEmpty();
        report.Losses.Should().BeEmpty("the cycle holds no page");
        allocated.Should().BeLessThan(CycleAllocationPerNode * CycleNodes, $"the repair ({mode}) allocates within its budget");
        time.Should().BeLessThan(CycleTime, $"the repair ({mode}) stays within its time budget");

        using var repaired = PdfDocument.Open(output.ToArray());
        repaired.Catalog!.GetDictionary(PdfName.Pages)!.ContainsKey(PdfName.Parent).Should().BeFalse("the root names no parent");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(0);
        repairer.Analyze(repaired, cancellationToken: Token).Remedies.Should().BeEmpty("a repaired document needs no repair again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_repair_of_a_cycle_four_times_as_long_takes_less_than_eight_times_as_long(PdfRepairMode mode)
    {
        // Linear work takes four times as long, quadratic sixteen: the fastest of three runs of each size, a document opened
        // for each, so that the caches of one run do not serve the next.
        // A first repair, unmeasured, has the code compiled at its last tier.
        var quarter = OneCycle(CycleNodes / 4);
        _ = Fastest(quarter, mode);
        var shorter = Fastest(quarter, mode);
        var longer = Fastest(OneCycle(CycleNodes), mode);

        (longer / shorter).Should().BeLessThan(CycleGrowth, $"the repair ({mode}) of {CycleNodes} nodes against {CycleNodes / 4}: {longer.TotalMilliseconds:F0} ms against {shorter.TotalMilliseconds:F0} ms");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_million_orphaned_pages_are_attached_within_the_repairs_budgets(PdfRepairMode mode)
    {
        // Made as it is read: the file's 116 MB are never held. The repaired file goes to a temporary file, read back lazily.
        var path = Path.GetTempFileName();

        try
        {
            using (var source = new OrphanedPagesSource(Orphans))
            using (var document = PdfDocument.Open(source, null, ownsSource: false))
            using (var output = File.Create(path))
            {
                var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

                var (allocated, time, (plan, report)) = Measured(() =>
                {
                    var plan = repairer.Analyze(document, cancellationToken: Token);
                    return (plan, repairer.Apply(plan, output, cancellationToken: Token));
                });

                plan.Validation.SuppressedCount.Should().BePositive("the orphans outnumber the validation's cap");
                report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);

                // A rebuild leaves out the empty node the orphans named as their parent, which nothing written refers to.
                report.Losses.Should().OnlyContain(loss => loss.Kind == PdfRepairLossKind.UnreferencedObjects, "no page or reference is lost");
                allocated.Should().BeLessThan(OrphanAllocation * Orphans, $"the repair ({mode}) allocates within its budget");
                time.Should().BeLessThan(OrphanTime, $"the repair ({mode}) stays within its time budget");
            }

            using var repaired = PdfDocument.Open(PdfFileSource.FromFile(path), null, ownsSource: true);
            repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
            PageTreeWalk.Run(repaired).PageCount.Should().Be(Orphans + 1, "every orphan is attached beside the tree's one page");
            repaired.Catalog!.GetDictionary(PdfName.Pages)!.GetInteger(PdfName.Count).Should().Be(Orphans + 1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The least processor time of three repairs of <paramref name="input"/>, each of a document opened for it.</summary>
    private static TimeSpan Fastest(byte[] input, PdfRepairMode mode)
    {
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var fastest = TimeSpan.MaxValue;

        for (var run = 0; run < 3; run++)
        {
            using var document = PdfDocument.Open(input);
            var (_, time, _) = Measured(() => repairer.Apply(repairer.Analyze(document, cancellationToken: Token), Stream.Null, cancellationToken: Token));
            fastest = time < fastest ? time : fastest;
        }

        return fastest;
    }

    /// <summary>
    /// Runs <paramref name="work"/> once, and gives what it allocated on this thread and the processor time the thread took.
    /// A collection in the run can add one allocation quantum, some 8 KB, that the thread did not use (<see cref="Allocations"/>):
    /// against budgets of a megabyte and more, nothing a budget notices.
    /// </summary>
    private static (long Allocated, TimeSpan Time, T Result) Measured<T>(Func<T> work)
    {
        var started = ThreadCpuTime.Used;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = work();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return (allocated, ThreadCpuTime.Used - started, result);
    }

    /// <summary>
    /// A document of <paramref name="pages"/> pages none of whose objects is sound: the file has no index; no object ends
    /// with <c>endobj</c>; the catalog and each page name an object the file lacks; the root's <c>/Count</c> lies; each
    /// content stream's <c>/Length</c> falls short of its data.
    /// </summary>
    private static byte[] EveryObjectDamaged(int pages)
    {
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 9999999 0 R >>");
        var kids = new StringBuilder();

        for (var index = 0; index < pages; index++)
        {
            var page = 3 + (2 * index);
            _ = kids.Append(CultureInfo.InvariantCulture, $"{page} 0 R ");
            builder.WithObject(page, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9999998 0 R >> >> /Contents {page + 1} 0 R >>"));
            builder.WithObject(page + 1, "<< /Length 2 >>\nstream\nBT /F1 12 Tf (x) Tj ET\nendstream");
        }

        builder.WithObject(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {pages + 7} >>"));
        var bytes = Encoding.Latin1.GetString(builder.BuildClassic(1, includeXRef: false));
        return Encoding.Latin1.GetBytes(bytes.Replace("\nendobj", "\n      ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A page tree that is one cycle of <paramref name="nodes"/> nodes and nothing else: each lists the next as its one kid,
    /// the last the root, and names the one before as its parent, the root the last; every <c>/Count</c> lies.
    /// </summary>
    private static byte[] OneCycle(int nodes)
    {
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");

        for (var index = 0; index < nodes; index++)
        {
            var number = 2 + index;
            var next = index == nodes - 1 ? 2 : number + 1;
            var parent = index == 0 ? 1 + nodes : number - 1;
            builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Parent {parent} 0 R /Kids [{next} 0 R] /Count {nodes} >>"));
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }
}
