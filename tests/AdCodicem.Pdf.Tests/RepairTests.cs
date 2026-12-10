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

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null, "the references written null are counted");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 0, "the page draws with the font it lost");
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
        conservative.Losses.Should().BeEmpty("a conservative repair drops no byte");
        conservative.LeavesFaults.Should().BeFalse("a header after bytes of another kind is a warning, not an error");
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

    [Fact]
    public void A_page_tree_whose_root_is_lost_is_derived_again_from_the_pages_the_file_holds_by_a_rebuild_only()
    {
        const PdfRepairMode mode = PdfRepairMode.Rebuild;
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R /AcroForm 8 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 7 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "<< /Type /Pages /Parent 9 0 R /Kids [5 0 R] /Count 1 /Rotate 90 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using (var repaired = Repaired(input, mode, out _))
        {
            var walk = PageTreeWalk.Run(repaired);
            var second = repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!;
            second.GetInteger(PdfName.Rotate).Should().Be(90, "a gathered page keeps what the node it hung under gave it");
        }

        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference, "the catalog's finding asks for the tree, which nulls the rest");
        PagesAfter(input, mode).Should().Be(2, "both pages are gathered under the new root");

        using var document = PdfDocument.Open(input);
        var conservative = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
        conservative.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree,
            "the pages a lost root held were out of the analysis's reach");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_trailer_information_dictionary_the_file_lacks_is_removed(PdfRepairMode mode)
    {
        var input = Sound().BuildClassic(1, trailerEntries: Id + " /Info 9 0 R");

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Fact]
    public void A_chain_of_references_that_loops_is_left_alone_as_not_restorable()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources 6 0 R >>")
            .WithObject(6, "7 0 R")
            .WithObject(7, "6 0 R")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);

        plan.LeftAlone.Should().Contain(exclusion =>
            exclusion.Finding.RuleId == PdfValidationRuleIds.ObjectReferenceChainUnresolved && exclusion.Reason == PdfRepairExclusionReason.NotRestorable);
        plan.Remedies.Should().NotContain(remedy => remedy.Finding.RuleId == PdfValidationRuleIds.ObjectReferenceChainUnresolved);
        var report = Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference, "a chain that never reaches a value reads as null");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Dangling_references_are_nulled_inside_streams_arrays_and_nested_values(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 6 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 5 /Extra [9 0 R << /X 9 0 R >> [9 0 R]] >>\nstream\nBT ET\nendstream")
            .WithObject(6, "[9 0 R 3 0 R [9 0 R] << /Y 9 0 R >>]")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Fact]
    public void A_document_with_edits_pending_is_refused_by_the_analysis()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 2 /Extra 9 0 R >>\nstream\nBT ET\nendstream")
            .BuildClassic(1, trailerEntries: Id);

        using (var document = PdfDocument.Open(input))
        {
            var page = document.GetObject(new PdfObjectId(3, 0)).AsDictionary()!.Clone();
            page.Set(PdfName.Get("Edited"), PdfBoolean.True);
            document.SetObject(new PdfObjectId(3, 0), page);

            FluentActions.Invoking(() => Conservative.Analyze(document, cancellationToken: Token))
                .Should().Throw<InvalidOperationException>("the repair's save would write the edit, which no finding justifies")
                .WithMessage("*edits not yet saved*");
            document.Changes!.Count.Should().Be(1, "the caller's edit is still the document's");
        }

        using (var document = PdfDocument.Open(input))
        {
            document.SetInfo(new PdfDictionary());

            FluentActions.Invoking(() => Rebuild.Analyze(document, cancellationToken: Token))
                .Should().Throw<InvalidOperationException>("an information dictionary set is an edit too");
        }
    }

    [Fact]
    public void Two_remedies_on_one_object_both_land_in_what_is_written()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 2 /Extra 9 0 R >>\nstream\nBT ET\nendstream")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);

        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RecomputeStreamLength, "both remedies act on the stream, the second on what the first wrote");
        (document.Changes?.IsEmpty ?? true).Should().BeTrue("the repair's edits are taken back");
        using var repaired = PdfDocument.Open(output.ToArray());
        repaired.GetObject(new PdfObjectId(4, 0)).AsStream()!.Dictionary.ContainsKey(PdfName.Get("Extra")).Should().BeFalse();
        repaired.GetObject(new PdfObjectId(4, 0)).AsStream()!.Dictionary.GetInteger(PdfName.Length).Should().Be(5);
    }

    [Fact]
    public void A_repair_refuses_an_output_it_cannot_write()
    {
        using var document = PdfDocument.Open(Sound().BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream([], writable: false), cancellationToken: Token))
            .Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_report_whose_remedies_were_all_taken_out_still_reports_what_was_lost()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var remedy = plan.Remedies.Single();

        var report = Conservative.Apply(plan.Without(remedy), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().BeEmpty();
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller)
            .Which.ToString().Should().Contain(PdfValidationRuleIds.ObjectReferenceMissing);
        remedy.ToString().Should().Contain(nameof(PdfRepairRemedyKind.NullReference));
    }

    [Fact]
    public void A_loss_names_its_kind()
    {
        using var document = PdfDocument.Open(Corpus.Read("documents/damaged/invoice-truncated-tail.pdf"));
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.IsEmpty.Should().BeFalse();
        report.Losses[0].ToString().Should().StartWith(report.Losses[0].Kind.ToString());
    }

    [Fact]
    public void A_conservative_repair_that_writes_the_index_again_names_the_one_revision_the_file_then_has()
    {
        var input = Sound().BuildClassic(1, offsetError: 7, trailerEntries: Id);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Revision.Should().Be(0);
        repaired.GetRevisions(cancellationToken: Token).Revisions.Should().ContainSingle("the section written lists every object and names no previous one");
    }

    [Fact]
    public void Taking_out_a_page_tree_remedy_leaves_the_whole_tree_as_it_was()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [4 0 R] /Count 9 >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 5 >>")
            .WithObject(3, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var trees = plan.Remedies.Where(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).ToList();
        trees.Should().HaveCountGreaterThan(1, "both nodes miscount");
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);

        var narrowed = plan.Without(trees[^1]);
        var output = new MemoryStream();
        var report = Conservative.Apply(narrowed, output, cancellationToken: Token);

        narrowed.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree || remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        narrowed.LeftAlone.Count(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller).Should().Be(trees.Count + 1);
        report.Applied.Should().BeEmpty();
        output.ToArray().Should().Equal(input, "the tree the caller kept is not mended");
    }

    [Fact]
    public void Taking_out_an_index_remedy_takes_out_every_remedy_that_writes_the_index()
    {
        var input = Sound().WithObject(5, "<< /Dangling 9 0 R >>").WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>").BuildClassic(6, offsetError: 7);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var narrowed = plan.Without(plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex));
        var output = new MemoryStream();
        _ = Conservative.Apply(narrowed, output, cancellationToken: Token);

        narrowed.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference, "the reference is not the index's");
        narrowed.Without(narrowed.Remedies[0]).Remedies.Should().BeEmpty();
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_trailer_root_that_names_no_catalog_adopts_the_one_the_file_holds(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(2, trailerEntries: Id), PdfRepairRemedyKind.AdoptCatalog, mode);

    [Fact]
    public void Pages_gathered_under_a_long_chain_of_nodes_walk_it_once()
    {
        const int Depth = 8000;
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");

        // A chain of nodes whose top names the lost root, and as many pages under its bottom, none inheriting anything.
        for (var index = 0; index < Depth; index++)
        {
            var parent = index == 0 ? 2 : 10 + index - 1;
            builder.WithObject(10 + index, $"<< /Type /Pages /Parent {parent} 0 R /Kids [] /Count 0 >>");
            builder.WithObject(10 + Depth + index, $"<< /Type /Page /Parent {10 + Depth - 1} 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var document = PdfDocument.Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = Rebuild.Apply(plan, new MemoryStream(), cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "each node of the chain is resolved once, not once a page");
    }

    [Fact]
    public void Orphans_attached_again_under_a_long_chain_of_nodes_walk_it_once()
    {
        const int Depth = 20000;
        const int Orphans = 1000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < Depth; index++)
        {
            var parent = index == 0 ? "" : $"/Parent {10 + index - 1} 0 R ";
            builder.WithObject(10 + index, $"<< /Type /Pages {parent}/Kids [] /Count 0 >>");
        }

        for (var index = 0; index < Orphans; index++)
        {
            builder.WithObject(10 + Depth + index, $"<< /Type /Page /Parent {10 + Depth - 1} 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var document = PdfDocument.Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "each node of the chain is resolved once, not once an orphan");
    }

    [Fact]
    public void Taking_out_a_page_a_lost_root_gathers_takes_out_the_tree_with_it()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var orphan = plan.Remedies.FirstOrDefault(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        Assert.SkipWhen(orphan is null, "the structural profile reports no orphan beside a lost root");

        var narrowed = plan.Without(orphan!);

        narrowed.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree || remedy.Kind == PdfRepairRemedyKind.ReattachPage);
    }

    [Fact]
    public void A_catalog_written_as_a_stream_whose_root_is_lost_has_the_reference_nulled()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R /Length 0 >>\nstream\n\nendstream")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree, "a stream is not the catalog's shape to gather pages under");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_its_tree_names_under_another_generation_is_attached_again(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 1 R 4 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        PageTreeWalk.Run(repaired).PageCount.Should().Be(2, "the page the stale reference missed is attached again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_object_whose_value_is_a_reference_to_nothing_is_written_null(PdfRepairMode mode)
    {
        var input = Sound()
            .WithObject(7, "9 0 R")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 7 0 R >>")
            .BuildClassic(6, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Orphans_with_no_parent_or_a_parent_chain_that_loops_are_attached_with_what_they_hold(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Resources << >> /Contents 4 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 7 0 R /Resources << >> >>")
            .WithObject(7, "<< /Type /Pages /Parent 8 0 R /Kids [6 0 R] /Count 1 >>")
            .WithObject(8, "<< /Type /Pages /Parent 7 0 R /Kids [7 0 R] /Count 1 /Rotate 180 >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);
        var walk = PageTreeWalk.Run(repaired);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        walk.PageCount.Should().Be(3, "both orphans are attached at the end");
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 2).Key).AsDictionary()!
            .GetInteger(PdfName.Rotate).Should().Be(180, "a chain that loops still gives what lies above the page");
    }

    [Fact]
    public void Taking_out_a_remedy_outside_every_group_takes_out_that_remedy_alone()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 9 0 R >> >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var orphan = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        var reference = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);

        orphan.RequiresRebuild.Should().BeFalse("the root survives");
        plan.Without(orphan).Remedies.Should().HaveCount(plan.Remedies.Count - 1).And.NotContain(orphan);
        plan.Without(reference).Remedies.Should().HaveCount(plan.Remedies.Count - 1).And.NotContain(reference);
    }

    [Fact]
    public void A_conservative_repair_places_a_finding_on_a_compressed_object_in_the_revision_of_its_stream()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildWithXRefStream(1, compressedObjects: [3]);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Revision.Should().NotBeNull();
        repaired.GetObject(3).AsDictionary()!.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("F1")).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_an_object_stream_holds_is_attached_where_its_stream_lies(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .BuildWithXRefStream(1, compressedObjects: [3, 4]);

        PagesAfter(input, mode).Should().Be(2, "the orphan in the object stream is attached at the end");
    }

    [Fact]
    public void Nulling_gives_back_a_value_that_holds_no_dangling_reference_as_it_is()
    {
        using var document = PdfDocument.Open(Sound().BuildClassic(1, trailerEntries: Id));
        var nulled = 0;
        PdfObject[] values =
        [
            document.GetObject(new PdfObjectId(3, 0)),
            document.GetObject(new PdfObjectId(4, 0)),
            document.GetObject(new PdfObjectId(2, 0)).AsDictionary()!.GetRaw(PdfName.Kids)!,
            new PdfReference(new PdfObjectId(3, 0), document.ObjectSource),
            PdfInteger.Create(5),
        ];

        foreach (var value in values)
        {
            ReferenceNulling.Null(document, value, ref nulled).Should().BeSameAs(value);
        }

        nulled.Should().Be(0);
        ReferenceNulling.Dangles(document, new PdfReference(new PdfObjectId(3, 0))).Should().BeTrue("a reference no document reads names nothing");
    }

    /// <summary>Two pages, the second drawn by the content stream <paramref name="second"/> names, after its object 8.</summary>
    private static TestPdfBuilder TwoPages(string second) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
        .Stream(4, string.Empty, "BT ET")
        .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {second} >>");

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_whose_content_names_an_object_the_file_lacks_is_reported_by_its_index(PdfRepairMode mode)
    {
        var input = TwoPages("[4 0 R 9 0 R]").BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().ContainSingle(loss => loss.PageIndex != null)
            .Which.Should().Match<PdfRepairLoss>(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 1, "the second page lost part of its content");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_whose_content_stream_the_file_cut_short_is_reported_by_its_index(PdfRepairMode mode)
    {
        var whole = TwoPages("8 0 R").Stream(8, string.Empty, "BT /F1 12 Tf (A page cut short) Tj ET").BuildClassic(1, includeXRef: false);
        var cut = Encoding.Latin1.GetString(whole).LastIndexOf("Tj ET", StringComparison.Ordinal);
        var input = whole.AsSpan(0, cut).ToArray();
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == 1, "the second page's content stream lost its end");
        report.Losses.Should().NotContain(loss => loss.PageIndex == 0, "the first page lost nothing");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_the_file_writes_first_and_cut_short_is_reported_on_its_page(PdfRepairMode mode)
    {
        // As pdfTeX writes a page: its content stream first, here with no endstream, its endobj after the data it declared.
        var input = new TestPdfBuilder()
            .WithObject(4, "<< /Length 5 >>\nstream\nBT ET\n")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be(0, "the file's first object is the page's content");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_an_array_names_on_a_page_an_object_stream_holds_is_reported_on_its_page(PdfRepairMode mode)
    {
        // The pages packed in an object stream, the second drawing an array of contents — one part a direct integer, which
        // names nothing — whose last part does not decode.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [4 0 R 7 8 0 R] >>")
            .Stream(8, "/Filter /FlateDecode", "not deflated data")
            .BuildWithXRefStream(1, compressedObjects: [2, 3, 5]);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be(1);
    }

    [Fact]
    public void A_content_stream_two_pages_draw_is_reported_on_the_first()
    {
        var whole = TwoPages("8 0 R").Stream(8, string.Empty, "BT /F1 12 Tf (Drawn twice) Tj ET").BuildClassic(1, includeXRef: false);
        var text = Encoding.Latin1.GetString(whole).Replace("/Contents 4 0 R", "/Contents 8 0 R", StringComparison.Ordinal);
        var cut = text.LastIndexOf("Tj ET", StringComparison.Ordinal);
        using var document = PdfDocument.Open(Encoding.Latin1.GetBytes(text[..cut]));

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_whose_data_does_not_decode_is_reported_on_its_page(PdfRepairMode mode)
    {
        var input = TwoPages("8 0 R").Stream(8, "/Filter /FlateDecode", "not deflated data").BuildClassic(1, trailerEntries: Id);
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be(1);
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
        report.LeavesFaults.Should().BeFalse("the repair answered every finding");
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
