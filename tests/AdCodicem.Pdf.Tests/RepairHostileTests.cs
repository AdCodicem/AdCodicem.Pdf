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
/// of once, would pass many times over. The pages attached again are held to a budget on the retained heap as well, which a
/// copy of each would pass (#849), and to one on processor time beside a page of many entries.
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

    /// <summary>The pages nothing reaches whose retained heap is measured, attached again under the root or gathered under a new one.</summary>
    private const int HeldOrphans = 100_000;

    /// <summary>
    /// The most the retained heap may stand above what it was before a repair that attaches pages again, at the output's 10,
    /// 50 and 100 %, an orphan (#849), over <see cref="HeldOrphansFixed"/>: 84 to 101 B on 2026-12-11, none of it the pages' —
    /// a full rewrite's map of the objects it writes, some 70 B an object, an update's revision, held whole until it is
    /// committed, some 80 B a page of these, and the pages' identifiers, 16 B. A copy of each page held until the save ends
    /// takes some 770 B an orphan of these, the smallest a page is, and many times that of a page with more entries.
    /// </summary>
    private const long HeldOrphanCeiling = 128;

    /// <summary>What the retained heap may stand above its start whatever the orphans: buffers, pools, the scan of the numbers.</summary>
    private const long HeldOrphansFixed = 4 * 1024 * 1024;

    /// <summary>The orphans beside the one page of many entries.</summary>
    private const int SmallOrphans = 60_000;

    /// <summary>The entries of the one large page.</summary>
    private const int LargePage = 1_000_000;

    /// <summary>
    /// The processor time the application of a repair of <see cref="SmallOrphans"/> orphans beside one page of
    /// <see cref="LargePage"/> entries may take: 3.5 to 4.5 s measured on 2026-12-11, 3.9 to 4.8 s under coverage
    /// instrumentation, most of it reading the large page; each orphan emptying a dictionary grown for the large page took 35
    /// to 38 s.
    /// </summary>
    private static readonly TimeSpan LargePageTime = TimeSpan.FromSeconds(25);

    /// <summary>The nodes of the chain of generation 1, each the parent of the next.</summary>
    private const int ChainNodes = 5_000;

    /// <summary>The orphaned pages under the chain's last node.</summary>
    private const int ChainPages = 4_000;

    /// <summary>
    /// The processor time the application of a repair of <see cref="ChainPages"/> orphans under a chain of
    /// <see cref="ChainNodes"/> nodes of generation 1 may take: 126 to 162 ms measured on 2026-12-11; each page walking the
    /// chain again, its nodes looked up under generation 0, took 4 to 5 s.
    /// </summary>
    private static readonly TimeSpan ChainTime = TimeSpan.FromMilliseconds(1500);

    /// <summary>The orphans under the node whose resources, written in it, weigh.</summary>
    private const int HeavyOrphans = 20_000;

    /// <summary>The fonts the node's resources name, some 300 KB written.</summary>
    private const int HeavyFonts = 20_000;

    /// <summary>
    /// The most the repaired file may weigh, against the file repaired, for orphans under a node whose resources weigh: 1.3
    /// times measured on 2026-12-11 for a rebuild, 2.3 for an update, which copies the file. A copy of the resources in each
    /// orphan writes some 6 GB, 3,000 times the file.
    /// </summary>
    private const double HeavyGrowth = 4;

    /// <summary>
    /// The processor time the application of a repair of <see cref="HeavyOrphans"/> orphans under a node whose resources
    /// weigh may take: 0.5 to 0.8 s measured on 2026-12-11; the resources looked through for a reference to nothing once a
    /// page rather than once a repair took 9 to 11 s.
    /// </summary>
    private static readonly TimeSpan HeavyTime = TimeSpan.FromSeconds(5);

    /// <summary>The nodes, each above one orphan, that give resources that weigh.</summary>
    private const int HeavyNodes = 50_000;

    /// <summary>
    /// The most the retained heap may stand above what it was before the repair, a node that gives resources that weigh and
    /// the orphan under it, over <see cref="HeldOrphansFixed"/>: 310 B for a rebuild, 520 B for an update, measured on
    /// 2026-12-11 — the save's own map of the objects it writes and an update's revision, held whole until committed, for
    /// the page and the object its resources are written as, the node's identifiers in the repair, and the number reserved
    /// in the change set —, none of it the resources. The value each node gives, held in the change set until the save, took
    /// some 2.5 KB a node.
    /// </summary>
    private const long HeavyNodeCeiling = 640;

    /// <summary>The object streams of the file whose every object stream can be read only in part.</summary>
    private const int BrokenStreams = 1_000;

    /// <summary>The members each of those streams lists, beside the one its header lacks.</summary>
    private const int BrokenStreamMembers = 100;

    /// <summary>
    /// The most the retained heap may stand above what it was before a conservative repair writes again the members of object
    /// streams it could read only in part, at the output's 10, 50 and 100 %, a member (#856), over
    /// <see cref="HeldOrphansFixed"/>: 84 B on 2026-12-11, none of it the members' values — the update's revision, held whole
    /// until it is committed, and the members' numbers. A copy of each member's value held until the save ends took 1,253 B a
    /// member of these.
    /// </summary>
    private const long RestatedMemberCeiling = 256;

    /// <summary>
    /// The most the conservative repair of the broken object streams may grow, in processor time, from a quarter of the streams
    /// to all of them: 4.5 to 5.1 times measured on 2026-12-11; work quadratic in the members grows sixteen times.
    /// </summary>
    private const double RestatedGrowth = 10;

    /// <summary>The pages that name one array of content streams, whose finding the cap keeps or not.</summary>
    private const int SharedContentsPages = 8_000;

    /// <summary>The items of the array those pages share, where it is long; beside it, the same pages share one of two.</summary>
    private const int SharedContentsItems = 32_000;

    /// <summary>
    /// The most the repair of the pages sharing the long array may take, in processor time, times that of as many pages
    /// sharing the short one: 0.4 to 1.7 times measured on 2026-12-24, where the array is looked through once, and 9 to 70
    /// times where it is looked through once a page that names it (#859, #872).
    /// </summary>
    /// <remarks>
    /// Both documents hold the same objects but for the array, so that the reader's cache serves both alike. It did not serve
    /// alike the documents of a quarter of the pages and of all of them that the test compared before: it held every object of
    /// the shorter, but not of the longer, whose pages took up to three times as long each, and the measure passed its bound
    /// now and then (#1134).
    /// </remarks>
    private const double SharedContentsRatio = 4;

    public static TheoryData<PdfRepairMode> Modes => [PdfRepairMode.Conservative, PdfRepairMode.Rebuild];

    /// <summary>Orphans attached again under the root in each mode, and gathered under a new root by a rebuild.</summary>
    public static TheoryData<bool, PdfRepairMode> HeldOrphanCases => new()
    {
        { false, PdfRepairMode.Conservative },
        { false, PdfRepairMode.Rebuild },
        { true, PdfRepairMode.Rebuild },
    };

    private static readonly PdfRepairer Conservative = new(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_plan_over_a_document_whose_every_object_is_damaged_answers_each_and_the_repair_ends_in_a_sound_file(PdfRepairMode mode)
    {
        var input = EveryObjectDamaged(DamagedPages);
        using var document = new PdfReader().Open(input);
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

        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(DamagedPages);
        repairer.Analyze(repaired, cancellationToken: Token).Remedies.Should().BeEmpty("a repaired document needs no repair again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_plan_over_thousands_of_objects_all_damaged_answers_the_findings_within_the_cap_and_holds_its_budgets(PdfRepairMode mode)
    {
        var input = EveryObjectDamaged(ManyDamagedPages);
        using var document = new PdfReader().Open(input);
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

        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(ManyDamagedPages);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_that_is_one_cycle_of_fifty_thousand_nodes_is_cut_where_it_closes_within_its_budgets(PdfRepairMode mode)
    {
        var input = OneCycle(CycleNodes);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var (allocated, time, report) = Measured(() => repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token));

        report.Applied.Should().OnlyContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).And.NotBeEmpty();
        report.Losses.Should().BeEmpty("the cycle holds no page");
        allocated.Should().BeLessThan(CycleAllocationPerNode * CycleNodes, $"the repair ({mode}) allocates within its budget");
        time.Should().BeLessThan(CycleTime, $"the repair ({mode}) stays within its time budget");

        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.Catalog!.GetDictionary(PdfName.Pages)!.ContainsKey(PdfName.Parent).Should().BeFalse("the root names no parent");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(0);
        repairer.Analyze(repaired, cancellationToken: Token).Remedies.Should().BeEmpty("a repaired document needs no repair again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_repair_of_a_cycle_four_times_as_long_takes_less_than_ten_times_as_long(PdfRepairMode mode)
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
            using (var document = new PdfReader().Open(source, ownsSource: false))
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

            using var repaired = new PdfReader().Open(PdfFileSource.FromFile(path), ownsSource: true);
            repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
            PageTreeWalk.Run(repaired).PageCount.Should().Be(Orphans + 1, "every orphan is attached beside the tree's one page");
            repaired.Catalog!.GetDictionary(PdfName.Pages)!.GetInteger(PdfName.Count).Should().Be(Orphans + 1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [MemberData(nameof(HeldOrphanCases))]
    public void Attaching_pages_again_holds_them_by_number_not_by_copy(bool lostRoot, PdfRepairMode mode)
    {
        using var document = new PdfReader().Open(WithOrphans(HeldOrphans, lostRoot));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var total = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), Stream.Null, cancellationToken: Token).BytesWritten;
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var before = CheckpointStream.Retained();
        var output = new CheckpointStream(total);

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

        foreach (var checkpoint in output.Checkpoints)
        {
            (checkpoint - before).Should().BeLessThan(
                HeldOrphansFixed + (HeldOrphanCeiling * HeldOrphans),
                $"attaching {HeldOrphans:N0} pages ({(lostRoot ? "lost root" : "orphans")}, {mode}) holds no copy of each over the {before:N0} B retained before it");
        }
    }

    [Fact]
    public void Writing_again_the_members_of_broken_object_streams_holds_them_by_number_not_by_copy()
    {
        using var document = new PdfReader().Open(BrokenObjectStreams(BrokenStreams));
        var total = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), Stream.Null, cancellationToken: Token).BytesWritten;
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var before = CheckpointStream.Retained();
        var output = new CheckpointStream(total);

        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        report.Applied.Count(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken).Should().Be(BrokenStreams);
        output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

        foreach (var checkpoint in output.Checkpoints)
        {
            (checkpoint - before).Should().BeLessThan(
                HeldOrphansFixed + (RestatedMemberCeiling * BrokenStreams * BrokenStreamMembers),
                $"writing again {BrokenStreams * BrokenStreamMembers:N0} members holds no copy of each over the {before:N0} B retained before it");
        }
    }

    [Fact]
    public void Writing_again_the_members_of_four_times_as_many_broken_object_streams_takes_less_than_ten_times_as_long()
    {
        // A first repair, unmeasured, has the code compiled at its last tier.
        var quarter = BrokenObjectStreams(BrokenStreams / 4);
        _ = Fastest(quarter, PdfRepairMode.Conservative);
        var shorter = Fastest(quarter, PdfRepairMode.Conservative);
        var longer = Fastest(BrokenObjectStreams(BrokenStreams), PdfRepairMode.Conservative);

        (longer / shorter).Should().BeLessThan(RestatedGrowth, $"{BrokenStreams} broken object streams against {BrokenStreams / 4}: {longer.TotalMilliseconds:F0} ms against {shorter.TotalMilliseconds:F0} ms");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_sharing_a_long_array_of_content_streams_past_the_cap_take_little_longer_than_pages_sharing_a_short_one(PdfRepairMode mode) =>
        // The references to nothing in the array are counted, and left out, once an array, not once a page that names it (#859).
        LongSharedContentsTakeLittleLonger(pastTheCap: true, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_sharing_a_long_array_of_content_streams_a_remedy_names_take_little_longer_than_pages_sharing_a_short_one(PdfRepairMode mode) =>
        // The array's finding is kept, and its remedy has the loss accounting read which page each content stream belongs to:
        // the array is walked once, not once a page that names it (#872).
        LongSharedContentsTakeLittleLonger(pastTheCap: false, mode);

    [Theory]
    [InlineData(SharedContentsPages / 4)]
    [InlineData(SharedContentsPages)]
    public void The_loss_accounting_walks_an_array_of_content_streams_many_pages_share_once(int pages)
    {
        // The array holds as many items as there are pages, each of which names it: walked once a page that names it, its
        // items would be walked the square of the pages (#872).
        using var document = new PdfReader().Open(SharedContents(pages, items: pages, pastTheCap: false));
        var monitor = default(OperationMonitor);

        var contents = LossAccounting.PageContents.Of(document, ref monitor);

        contents.ItemsWalked.Should().Be(pages, "the one array the pages share is walked once");
        contents.PageOf(4).Should().Be(0, "the first page draws with the array's streams");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_of_many_entries_among_the_pages_attached_costs_what_it_holds_once(PdfRepairMode mode)
    {
        // A small page, then the large one, in the file's order and by number: each page after the large one put together
        // where it was would empty a dictionary grown for it. Its million keys are taken back out of the interned names once
        // the test is done: left in, every forced collection of the timing collection's later tests walked their three
        // million objects, and a walk sampling memory every sixteen reads took seven minutes instead of one.
        using var keyNames = new ForgottenNames("K", LargePage);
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

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var started = ThreadCpuTime.Used;

        var report = repairer.Apply(plan, Stream.Null, cancellationToken: Token);

        (ThreadCpuTime.Used - started).Should().BeLessThan(LargePageTime, $"each page attached ({mode}) costs what it holds, not what the largest held");
        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Orphans_under_a_deep_chain_of_nodes_of_a_later_generation_resolve_each_node_once(PdfRepairMode mode)
    {
        using var document = new PdfReader().Open(GenerationOneChain(ChainNodes, ChainPages));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();
        var started = ThreadCpuTime.Used;

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        (ThreadCpuTime.Used - started).Should().BeLessThan(ChainTime, $"each node of the chain ({mode}) is resolved once a repair, whatever its generation");
        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(ChainPages + 1);
        saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == ChainPages).Key).AsDictionary()!.GetInteger(PdfName.Rotate)
            .Should().Be(90, "the chain's top node gives its rotation to the last page");
    }

    [Theory]
    [MemberData(nameof(HeldOrphanCases))]
    public void Values_that_weigh_given_by_many_nodes_are_held_by_number_not_by_copy(bool lostRoot, PdfRepairMode mode)
    {
        using var document = new PdfReader().Open(UnderHeavyNodes(HeavyNodes, lostRoot));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var total = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), Stream.Null, cancellationToken: Token).BytesWritten;
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var before = CheckpointStream.Retained();
        var output = new CheckpointStream(total);

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

        foreach (var checkpoint in output.Checkpoints)
        {
            (checkpoint - before).Should().BeLessThan(
                HeldOrphansFixed + (HeavyNodeCeiling * HeavyNodes),
                $"the resources {HeavyNodes:N0} nodes give ({(lostRoot ? "lost root" : "orphans")}, {mode}) are held by number over the {before:N0} B retained before");
        }
    }

    [Theory]
    [MemberData(nameof(HeldOrphanCases))]
    public void Orphans_under_a_node_whose_resources_weigh_name_one_copy_of_them_whatever_their_number(bool lostRoot, PdfRepairMode mode)
    {
        var fonts = string.Concat(Enumerable.Range(0, HeavyFonts).Select(index => $"/F{index} 3 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, $"<< /Type /Pages /Kids [] /Count 0 /Resources << /Font << {fonts}>> >> >>");

        for (var index = 0; index < HeavyOrphans; index++)
        {
            builder.WithObject(10 + index, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>");
        }

        var input = builder.BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var plan = repairer.Analyze(document, cancellationToken: Token);

        var (_, time, report) = Measured(() => repairer.Apply(plan, Stream.Null, cancellationToken: Token));

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Should().NotContain(loss => loss.PageIndex != null, "the pages draw with all they inherited");
        time.Should().BeLessThan(HeavyTime, $"the resources the {HeavyOrphans:N0} pages ({(lostRoot ? "lost root" : "orphans")}, {mode}) name are looked through once");
        ((double)report.BytesWritten / input.Length).Should().BeLessThan(
            HeavyGrowth, $"the {HeavyOrphans:N0} pages ({(lostRoot ? "lost root" : "orphans")}, {mode}) name the resources they inherit, written once (#853)");
    }

    /// <summary>
    /// A page tree whose root's <c>/Count</c> lies, beside <paramref name="pages"/> orphaned pages under the last of
    /// <paramref name="nodes"/> nodes of generation 1, each the parent of the next, the first rotating.
    /// </summary>
    private static byte[] GenerationOneChain(int nodes, int pages)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var rows = new List<(int Number, long Offset, int Generation)>();

        void Add(int number, int generation, string body)
        {
            rows.Add((number, text.Length, generation));
            _ = text.Append(CultureInfo.InvariantCulture, $"{number} {generation} obj\n{body}\nendobj\n");
        }

        Add(1, 0, "<< /Type /Catalog /Pages 2 0 R >>");
        Add(2, 0, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>");
        Add(3, 0, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        Add(10, 1, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>");

        for (var number = 11; number < 10 + nodes; number++)
        {
            Add(number, 1, $"<< /Type /Pages /Parent {number - 1} 1 R /Kids [] /Count 0 >>");
        }

        for (var number = 10 + nodes; number < 10 + nodes + pages; number++)
        {
            Add(number, 0, $"<< /Type /Page /Parent {9 + nodes} 1 R /Resources << >> >>");
        }

        var size = 10 + nodes + pages;
        var placed = new (long Offset, int Generation)?[size];

        foreach (var (number, offset, generation) in rows)
        {
            placed[number] = (offset, generation);
        }

        var xref = text.Length;
        _ = text.Append(CultureInfo.InvariantCulture, $"xref\n0 {size}\n");

        foreach (var row in placed)
        {
            _ = text.Append(row is { } entry
                ? string.Create(CultureInfo.InvariantCulture, $"{entry.Offset:D10} {entry.Generation:D5} n \n")
                : "0000000000 65535 f \n");
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root 1 0 R {Id} >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>
    /// A page tree whose root's <c>/Count</c> lies, beside <paramref name="nodes"/> pages nothing reaches, each under a node of
    /// its own that gives it resources naming thirty fonts; or, for <paramref name="lostRoot"/>, a catalog whose
    /// <c>/Pages</c> names nothing.
    /// </summary>
    private static byte[] UnderHeavyNodes(int nodes, bool lostRoot)
    {
        var fonts = string.Concat(Enumerable.Range(0, 30).Select(index => $"/F{index} 3 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < nodes; index++)
        {
            builder.WithObject(10 + (2 * index), $"<< /Type /Pages /Kids [] /Count 0 /Resources << /Font << {fonts}>> >> >>");
            builder.WithObject(11 + (2 * index), $"<< /Type /Page /Parent {10 + (2 * index)} 0 R /MediaBox [0 0 200 200] >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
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

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    /// <summary>
    /// A document of <paramref name="pages"/> pages, objects 2,000 onward, each naming as its <c>/Contents</c> the one array
    /// that follows them, of <paramref name="items"/> items: object 9, which the file lacks, then stream 4 again
    /// and again. Where <paramref name="pastTheCap"/>, the 1,001 objects from 100, which array 5 the catalog names lists,
    /// each name an object the file lacks: their findings fill the validation's cap before the array's.
    /// </summary>
    private static byte[] SharedContents(int pages, int items, bool pastTheCap)
    {
        var array = 2000 + pages;
        var builder = new TestPdfBuilder()
            .WithObject(1, pastTheCap ? "<< /Type /Catalog /Pages 2 0 R /Junk 5 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(2000, pages).Select(number => $"{number} 0 R "))}] /Count {pages} >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"[{string.Concat(Enumerable.Range(100, 1001).Select(number => $"{number} 0 R "))}]")
            .WithObject(array, $"[9 0 R {string.Concat(Enumerable.Repeat("4 0 R ", items - 1))}]");

        for (var number = 100; number < 1101; number++)
        {
            builder.WithObject(number, $"<< /X {number + 50000} 0 R >>");
        }

        for (var index = 0; index < pages; index++)
        {
            builder.WithObject(2000 + index, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {array} 0 R >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    /// <summary>
    /// Holds the repair of the pages sharing the long array of content streams to <see cref="SharedContentsRatio"/>.
    /// </summary>
    private static void LongSharedContentsTakeLittleLonger(bool pastTheCap, PdfRepairMode mode)
    {
        // A first measure, dropped, has the code compiled at its last tier.
        var many = SharedContents(SharedContentsPages, SharedContentsItems, pastTheCap);
        _ = Fastest(many, mode);
        var shorter = Fastest(SharedContents(SharedContentsPages, items: 2, pastTheCap), mode);
        var longer = Fastest(many, mode);

        (longer / shorter).Should().BeLessThan(SharedContentsRatio, $"{SharedContentsPages} pages sharing {SharedContentsItems} items against 2 ({mode}): {longer.TotalMilliseconds:F0} ms against {shorter.TotalMilliseconds:F0} ms");
    }

    /// <summary>The least processor time of three repairs of <paramref name="input"/>, each of a document opened for it.</summary>
    private static TimeSpan Fastest(byte[] input, PdfRepairMode mode)
    {
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var fastest = TimeSpan.MaxValue;

        for (var run = 0; run < 3; run++)
        {
            using var document = new PdfReader().Open(input);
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
    /// A document of one page and <paramref name="streams"/> object streams, indexed by a cross-reference stream, each of which
    /// the index places <see cref="BrokenStreamMembers"/> + 1 objects in and whose header lists the first
    /// <see cref="BrokenStreamMembers"/> of them, dictionaries of twenty entries each: every stream can be read only in part.
    /// </summary>
    private static byte[] BrokenObjectStreams(int streams)
    {
        var text = new StringBuilder("%PDF-1.5\n");
        var perStream = BrokenStreamMembers + 1;
        var firstStream = 10 + (streams * perStream);
        var size = firstStream + streams + 1;
        var rows = new (int Type, long Second, int Third)[size];
        rows[0] = (0, 0, 65_535);

        foreach (var (number, body) in new[]
        {
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>"),
        })
        {
            rows[number] = (1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var member = string.Concat(Enumerable.Range(0, 20).Select(static entry => string.Create(CultureInfo.InvariantCulture, $"/K{entry} {entry} ")));

        for (var k = 0; k < streams; k++)
        {
            var header = new StringBuilder();
            var contents = new StringBuilder();

            for (var i = 0; i < perStream; i++)
            {
                var number = 10 + (k * perStream) + i;
                rows[number] = (2, firstStream + k, i);

                if (i < BrokenStreamMembers)
                {
                    header.Append(CultureInfo.InvariantCulture, $"{number} {contents.Length} ");
                    contents.Append("<< ").Append(member).Append(">>\n");
                }
            }

            rows[firstStream + k] = (1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{firstStream + k} 0 obj\n<< /Type /ObjStm /N {perStream} /First {header.Length} /Length {header.Length + contents.Length} >>\nstream\n")
                .Append(header).Append(contents).Append("\nendstream\nendobj\n");
        }

        var xref = text.Length;
        rows[size - 1] = (1, xref, 0);
        var data = new StringBuilder();

        foreach (var (type, second, third) in rows)
        {
            data.Append((char)type);

            for (var shift = 24; shift >= 0; shift -= 8)
            {
                data.Append((char)((second >> shift) & 0xFF));
            }

            data.Append((char)((third >> 8) & 0xFF)).Append((char)(third & 0xFF));
        }

        text.Append(CultureInfo.InvariantCulture, $"{size - 1} 0 obj\n<< /Type /XRef /W [1 4 2] /Size {size} /Root 1 0 R {Id} /Length {data.Length} >>\nstream\n")
            .Append(data).Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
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
