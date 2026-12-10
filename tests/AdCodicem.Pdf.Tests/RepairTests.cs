using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The repair of a document (M05, ADR 62): each remedy on a document that needs exactly it, in both modes; nothing changed
/// that no finding justifies; a repaired document needing no repair again; the caller's document left as it was.
/// </summary>
public sealed class RepairTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static readonly PdfRepairer Conservative = new();

    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    public static TheoryData<PdfRepairMode> Modes => [PdfRepairMode.Conservative, PdfRepairMode.Rebuild];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A one-page document every reader takes as sound.</summary>
    private static TestPdfBuilder Sound() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
        .Stream(4, string.Empty, "BT ET");

    [Fact]
    public void A_sound_document_gives_an_empty_plan_and_is_written_byte_for_byte()
    {
        var input = Sound().BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        plan.IsEmpty.Should().BeTrue(string.Join("; ", plan.Validation.Findings));
        report.IsEmpty.Should().BeTrue();
        report.Revision.Should().BeNull();
        output.ToArray().Should().Equal(input);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_missing_index_is_rebuilt(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(1, includeXRef: false), PdfRepairRemedyKind.RebuildIndex, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_whose_offsets_are_wrong_is_rebuilt(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(1, offsetError: 7, trailerEntries: Id), PdfRepairRemedyKind.RebuildIndex, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_stream_whose_length_lies_is_written_under_its_real_length(PdfRepairMode mode)
    {
        var input = Sound()
            .WithObject(5, "<< /Length 2 >>\nstream\nBT ET\nendstream")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .BuildClassic(6, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RecomputeStreamLength, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_reference_to_an_object_the_file_lacks_is_written_null(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_object_without_endobj_is_written_as_recovered(PdfRepairMode mode)
    {
        var input = Encoding.ASCII.GetString(Sound().BuildClassic(1, trailerEntries: Id));
        var damaged = Encoding.ASCII.GetBytes(input.Replace("/Count 1 >>\nendobj", "/Count 1 >>\n      ", StringComparison.Ordinal));

        RepairsExactly(damaged, PdfRepairRemedyKind.ReconstructObject, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_size_too_large_is_computed_again(PdfRepairMode mode)
    {
        var input = Encoding.ASCII.GetString(Sound().BuildClassic(1, trailerEntries: Id));
        var damaged = Encoding.ASCII.GetBytes(input.Replace("/Size 5 ", "/Size 9 ", StringComparison.Ordinal));

        RepairsExactly(damaged, PdfRepairRemedyKind.RecomputeSize, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_missing_identifier_is_derived(PdfRepairMode mode) =>
        // A 2.0 file requires one.
        RepairsExactly(Sound().BuildClassic(1, version: "2.0"), PdfRepairRemedyKind.DeriveId, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_count_that_lies_is_derived_again(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 4 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_that_is_one_cycle_is_cut_where_it_closes(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Pages /Parent 2 0 R /Kids [2 0 R 5 0 R] /Count 1 >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        PagesAfter(input, mode).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphaned_page_beside_a_broken_tree_is_attached_at_its_end(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 /MediaBox [0 0 300 300] >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using var repaired = Repaired(input, mode, out _);
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(2, "the orphan is attached at the end");

        // The page keeps what it inherited through its own parent, which the root it moves under does not give.
        var number = walk.PageIndexes.Single(entry => entry.Value == 1).Key;
        var page = repaired.GetObject(number).AsDictionary()!;
        page.GetInteger(PdfName.Rotate).Should().Be(90);
        page.GetArray(PdfName.MediaBox)![2].AsNumber().Should().Be(300);
    }

    [Fact]
    public void An_orphaned_page_beside_a_sound_tree_is_left_alone()
    {
        var input = Sound()
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);

        plan.IsEmpty.Should().BeTrue();
        plan.LeftAlone.Should().ContainSingle(exclusion =>
            exclusion.Finding.RuleId == PdfValidationRuleIds.PageTreePageOrphaned && exclusion.Reason == PdfRepairExclusionReason.Informational);
    }

    [Fact]
    public void A_page_written_as_a_stream_with_no_data_becomes_the_dictionary_it_is()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .Stream(3, "/Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >>", string.Empty)
            .BuildClassic(1, trailerEntries: Id);

        foreach (var mode in new[] { PdfRepairMode.Conservative, PdfRepairMode.Rebuild })
        {
            RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
            PagesAfter(input, mode).Should().Be(1, $"the page is kept ({mode})");
        }
    }

    [Fact]
    public void Bytes_before_the_header_are_dropped_by_a_rebuild_only()
    {
        byte[] input = [.. "junk junk junk\n"u8, .. Sound().BuildClassic(1, trailerEntries: Id)];
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RewriteHeader && remedy.RequiresRebuild);

        var kept = new MemoryStream();
        var conservative = Conservative.Apply(plan, kept, cancellationToken: Token);
        conservative.Applied.Should().BeEmpty();
        conservative.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);
        kept.ToArray().Should().Equal(input, "a conservative repair moves no byte");

        var rebuilt = new MemoryStream();
        var rebuild = Rebuild.Apply(plan, rebuilt, cancellationToken: Token);
        rebuild.Applied.Should().ContainSingle();
        rebuild.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.LeadingBytes);
        rebuilt.ToArray().AsSpan(0, 5).SequenceEqual("%PDF-"u8).Should().BeTrue();
    }

    [Fact]
    public void A_remedy_the_caller_removes_is_not_applied()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var remedy = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);

        var narrowed = plan.Without(remedy);
        var output = new MemoryStream();
        var report = Conservative.Apply(narrowed, output, cancellationToken: Token);

        plan.Remedies.Should().Contain(remedy, "the plan narrowed is a new one");
        narrowed.Remedies.Should().NotContain(remedy);
        narrowed.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller && exclusion.Remedy == remedy);
        report.Applied.Should().BeEmpty();
        output.ToArray().Should().Equal(input, "nothing else needed a change");
        FluentActions.Invoking(() => narrowed.Without(remedy)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Every_remedy_answers_a_finding_of_the_plan()
    {
        byte[] input = [.. "junk\n"u8, .. Sound().WithObject(5, "<< /Type /Pages /Kids [9 0 R] /Count 3 >>").BuildClassic(1, offsetError: 3)];
        using var document = PdfDocument.Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().NotBeEmpty();
        plan.Remedies.Should().OnlyContain(remedy => plan.Validation.Findings.Contains(remedy.Finding));
        plan.Remedies.Select(remedy => remedy.Finding).Concat(plan.LeftAlone.Select(exclusion => exclusion.Finding))
            .Should().BeEquivalentTo(plan.Validation.Findings, "every finding has one remedy or one reason");
    }

    [Fact]
    public void A_plan_of_a_document_changed_since_is_refused()
    {
        using var document = PdfDocument.Open(Sound().BuildClassic(1));
        var plan = Conservative.Analyze(document, cancellationToken: Token);

        document.SetInfo(new PdfDictionary());

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token))
            .Should().Throw<InvalidOperationException>().WithMessage("*changed since the plan was made*");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_document_repaired_is_left_as_it_was(PdfRepairMode mode)
    {
        var input = Sound().BuildClassic(1, includeXRef: false);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);

        var first = new MemoryStream();
        _ = repairer.Apply(plan, first, cancellationToken: Token);
        var second = new MemoryStream();
        _ = repairer.Apply(plan, second, cancellationToken: Token);

        second.ToArray().Should().Equal(first.ToArray(), "the plan applies again, to the same bytes");
        var unchanged = new MemoryStream();
        _ = document.Save(unchanged, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: Token);
        unchanged.ToArray().Should().Equal(input, "the remedies were taken back from the change set");
    }

    [Fact]
    public void A_canceled_repair_leaves_the_document_as_it_was()
    {
        var input = Sound().BuildClassic(1, includeXRef: false);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: canceled.Token))
            .Should().Throw<OperationCanceledException>();

        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: Token);
        report.Applied.Should().NotBeEmpty("the plan still applies");
        var unchanged = new MemoryStream();
        _ = document.Save(unchanged, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: Token);
        unchanged.ToArray().Should().Equal(input);
    }

    [Fact]
    public void The_options_refuse_a_mode_they_do_not_know() =>
        FluentActions.Invoking(() => new PdfRepairOptions { Mode = (PdfRepairMode)7 }).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void A_repairer_takes_the_default_options_when_given_none()
    {
        new PdfRepairer().Options.Should().BeSameAs(PdfRepairOptions.Default);
        PdfRepairOptions.Default.Mode.Should().Be(PdfRepairMode.Conservative);
        Rebuild.Options.Mode.Should().Be(PdfRepairMode.Rebuild);
    }

    [Fact]
    public void A_repair_to_a_path_writes_the_file()
    {
        using var document = PdfDocument.Open(Sound().BuildClassic(1, includeXRef: false));
        var path = Path.Combine(Path.GetTempPath(), $"repair-{Guid.NewGuid():N}.pdf");

        try
        {
            var report = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), path, cancellationToken: Token);
            new FileInfo(path).Length.Should().Be(report.BytesWritten);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_repair_reports_its_remedies_as_it_prepares_them()
    {
        using var document = PdfDocument.Open(Sound().BuildClassic(1, includeXRef: false));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var reports = new List<PdfProgress>();

        _ = Conservative.Apply(plan, new MemoryStream(), new SynchronousProgress(reports.Add), Token);

        reports.Should().Contain(report => report.Stage == PdfProgressStage.Repairing && report.Total == plan.Remedies.Count);
    }

    private static PdfRepairReport RepairsExactly(byte[] input, PdfRepairRemedyKind kind, PdfRepairMode mode)
    {
        using var repaired = Repaired(input, mode, out var report);
        report.Applied.Should().Contain(remedy => remedy.Kind == kind, $"the document needs {kind}");
        report.Mode.Should().Be(mode);

        if (mode == PdfRepairMode.Conservative && report.Applied.Count > 0)
        {
            report.Revision.Should().NotBeNull("the remedies land in the revision the update appends");
        }

        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"a repaired document needs no repair again: {string.Join("; ", again.Remedies)}");
        return report;
    }

    private static PdfDocument Repaired(byte[] input, PdfRepairMode mode, out PdfRepairReport report)
    {
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();
        report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        if (mode == PdfRepairMode.Conservative)
        {
            output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("a conservative repair copies the file's bytes unchanged");
        }

        return PdfDocument.Open(output.ToArray());
    }

    private static int PagesAfter(byte[] input, PdfRepairMode mode)
    {
        using var repaired = Repaired(input, mode, out _);
        return PageTreeWalk.Run(repaired).PageCount;
    }

    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
