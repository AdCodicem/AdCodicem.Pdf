using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Where a repair's plan stops being the whole of what it changes, and how its report says so (ADR 62, as amended for
/// #817 and #818): a rebuild's plan cannot take out what the full rewrite applies anyway; a fault the repair leaves is
/// flagged; what was lost is reckoned before anything is written.
/// </summary>
public sealed class RepairBoundaryTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static readonly PdfRepairer Conservative = new();

    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A document whose plan holds a remedy of each kind the full rewrite applies whatever the plan says.</summary>
    public static TheoryData<string, PdfRepairRemedyKind> Inevitable => new()
    {
        { "junk", PdfRepairRemedyKind.RewriteHeader },
        { "no-xref", PdfRepairRemedyKind.RebuildIndex },
        { "length", PdfRepairRemedyKind.RecomputeStreamLength },
        { "endobj", PdfRepairRemedyKind.ReconstructObject },
        { "dangling", PdfRepairRemedyKind.NullReference },
        { "root", PdfRepairRemedyKind.AdoptCatalog },
        { "size", PdfRepairRemedyKind.RecomputeSize },
        { "id", PdfRepairRemedyKind.DeriveId },
    };

    [Theory]
    [MemberData(nameof(Inevitable))]
    public void A_rebuild_plan_refuses_to_take_out_a_remedy_the_full_rewrite_applies_anyway(string damage, PdfRepairRemedyKind kind)
    {
        using var document = new PdfReader().Open(Input(damage));

        var rebuild = Rebuild.Analyze(document, cancellationToken: Token);
        var inevitable = rebuild.Remedies.First(remedy => remedy.Kind == kind);

        inevitable.IsInevitable.Should().BeTrue($"a rebuild applies {kind} whatever the plan says");
        FluentActions.Invoking(() => rebuild.Without(inevitable)).Should().Throw<ArgumentException>()
            .WithParameterName("remedy");

        var conservative = Conservative.Analyze(document, cancellationToken: Token);
        var optional = conservative.Remedies.First(remedy => remedy.Kind == kind);

        optional.IsInevitable.Should().BeFalse("a conservative repair applies only what its plan holds");
        conservative.Without(optional).Remedies.Should().NotContain(optional);
    }

    [Theory]
    [MemberData(nameof(Inevitable))]
    public void A_rebuild_refuses_a_plan_whose_caller_took_out_what_the_full_rewrite_applies_anyway(string damage, PdfRepairRemedyKind kind)
    {
        using var document = new PdfReader().Open(Input(damage));
        var conservative = Conservative.Analyze(document, cancellationToken: Token);
        var narrowed = conservative.Without(conservative.Remedies.First(remedy => remedy.Kind == kind));
        var output = new MemoryStream();

        FluentActions.Invoking(() => Rebuild.Apply(narrowed, output, cancellationToken: Token))
            .Should().Throw<InvalidOperationException>($"a rebuild would apply {kind}, which the caller took out")
            .WithMessage($"*{kind}*");
        output.Length.Should().Be(0, "nothing is written");
    }

    [Fact]
    public void A_rebuild_plan_lets_the_page_tree_remedies_go()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 4 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var tree = plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);

        plan.Remedies.Should().OnlyContain(remedy => !remedy.IsInevitable, "the rewrite derives no page tree of its own accord");
        var narrowed = plan.Without(tree);
        var report = Rebuild.Apply(narrowed, new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree || remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller && exclusion.Remedy == tree);

        // A conservative plan narrowed of the page tree's remedies applies under a rebuild too.
        var conservative = Conservative.Analyze(document, cancellationToken: Token);
        _ = Rebuild.Apply(conservative.Without(conservative.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree)), new MemoryStream(), cancellationToken: Token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    public void A_rebuild_reports_the_bytes_before_the_header_it_drops_and_no_others(int prefix)
    {
        byte[] input = [.. Enumerable.Repeat((byte)'j', prefix), .. Sound().BuildClassic(1, trailerEntries: Id)];
        using var document = new PdfReader().Open(input);

        var report = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        if (prefix == 0)
        {
            report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.LeadingBytes, "the header starts the file");
        }
        else
        {
            report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.LeadingBytes)
                .Which.Description.Should().Contain($"{prefix} bytes");
        }

        report.LeavesFaults.Should().BeFalse();
    }

    [Fact]
    public void A_fault_a_conservative_repair_leaves_because_its_caller_took_the_remedy_out_is_flagged()
    {
        using var document = new PdfReader().Open(Input("no-xref"));
        var plan = Conservative.Analyze(document, cancellationToken: Token);

        var report = Conservative.Apply(plan.Without(plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex)), new MemoryStream(), cancellationToken: Token);

        report.IsEmpty.Should().BeTrue("nothing was applied, and nothing lost");
        report.LeavesFaults.Should().BeTrue("the file still has no index the reader can follow");
    }

    [Fact]
    public void A_fault_a_conservative_repair_leaves_for_a_rebuild_is_flagged_by_its_severity()
    {
        // The update cannot put right what the signed revision's trailer writes: its /Root names no catalog, an error.
        var signed = SignedHistory.Signed();
        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(signed).Replace("/Root 1 0 R", "/Rxxx 1 0 R", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Finding.Severity == PdfValidationSeverity.Error);
        report.LeavesFaults.Should().BeTrue("the error stays in the signed revision's bytes");
    }

    [Fact]
    public void A_warning_a_conservative_repair_leaves_for_a_rebuild_is_flagged()
    {
        // Bytes before the header: the file reads as written, a warning, and only a rebuild moves the header to the start.
        using var document = new PdfReader().Open(Input("junk"));

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild)
            .Which.Finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        report.LeftAlone.Should().NotContain(exclusion => exclusion.Finding.Severity == PdfValidationSeverity.Error);
        report.LeavesFaults.Should().BeTrue("the warning stays in the file's bytes");
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void An_informational_finding_whose_remedy_the_caller_took_out_leaves_no_fault(PdfRepairMode mode)
    {
        // A tree whose count is wrong is derived again, and the orphan beside it would be attached: the orphan's finding
        // informs, and reports no fault.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var orphan = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);

        var report = repairer.Apply(plan.Without(orphan), new MemoryStream(), cancellationToken: Token);

        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller)
            .Which.Finding.Severity.Should().Be(PdfValidationSeverity.Information);
        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.LeavesFaults.Should().BeFalse("an informational finding reports no fault");
    }

    [Fact]
    public void A_document_without_a_catalog_is_left_with_its_fault_or_refused()
    {
        var input = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(9, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        plan.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.AdoptCatalog, "there is no catalog to adopt");
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId == PdfValidationRuleIds.FileRootInvalid)
            .Which.Reason.Should().Be(PdfRepairExclusionReason.NotRestorable);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
        report.LeavesFaults.Should().BeTrue("the repaired file still has no catalog");
        output.ToArray().Should().Equal(input, "nothing a conservative repair applies puts it right");

        FluentActions.Invoking(() => Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token))
            .Should().Throw<PdfWriteException>("a file written without a catalog is no PDF");

        // Its other faults keep their remedies: the lost catalog is only its own finding's.
        using var unindexed = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(9, includeXRef: false));
        var unindexedPlan = Conservative.Analyze(unindexed, cancellationToken: Token);
        unindexedPlan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        unindexedPlan.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.NotRestorable);
    }

    [Theory]
    [InlineData("page", PdfRepairMode.Conservative)]
    [InlineData("page", PdfRepairMode.Rebuild)]
    [InlineData("other", PdfRepairMode.Conservative)]
    [InlineData("other", PdfRepairMode.Rebuild)]
    public void A_root_naming_a_dictionary_that_is_no_catalog_is_not_adopted(string root, PdfRepairMode mode)
    {
        // The file holds no catalog for the reader's search to find: /Root names a page, or a dictionary of no known type.
        var builder = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        var input = root == "page" ? builder.BuildClassic(3, trailerEntries: Id) : builder.WithObject(5, "<< /Foo 1 >>").BuildClassic(5, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var plan = repairer.Analyze(document, cancellationToken: Token);
        var report = repairer.Apply(plan, new MemoryStream(), cancellationToken: Token);

        plan.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.AdoptCatalog, "there is no catalog to adopt");
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId == PdfValidationRuleIds.FileRootInvalid)
            .Which.Reason.Should().Be(PdfRepairExclusionReason.NotRestorable);
        report.LeavesFaults.Should().BeTrue("the repaired file still has no catalog");
    }

    [Fact]
    public void A_conservative_repair_reports_no_lost_definition_where_it_drops_none()
    {
        // Object 3 written twice, and no index: the rebuilt index keeps the second.
        var whole = Encoding.ASCII.GetString(Sound().BuildClassic(1, includeXRef: false));
        var input = Encoding.ASCII.GetBytes(whole + "\n3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Contents 4 0 R >>\nendobj\n");
        using var document = new PdfReader().Open(input);

        var conservative = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
        var rebuild = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.ObjectRedefined);
        conservative.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Definition, "the copied bytes keep both definitions");
        rebuild.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Definition, "the rewrite writes the one the reader kept");
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void A_repair_canceled_while_it_reckons_its_losses_has_written_nothing(PdfRepairMode mode)
    {
        // A content stream the file was cut inside: its loss is placed on its page, which reads the page tree and the index.
        var whole = Sound().Stream(8, string.Empty, "BT /F1 12 Tf (Cut) Tj ET").BuildClassic(1, includeXRef: false);
        var text = Encoding.Latin1.GetString(whole).Replace("/Contents 4 0 R", "/Contents 8 0 R", StringComparison.Ordinal);
        var input = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("Tj ET", StringComparison.Ordinal)]);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        long checks;

        using (var document = new PdfReader().Open(input))
        {
            var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
            report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == 0);
            checks = document.Reader.LastOperationChecks;
        }

        var sites = new HashSet<int>();

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = new PdfReader().Open(input);
            var plan = repairer.Analyze(document, cancellationToken: Token);
            var output = new MemoryStream();

            try
            {
                _ = repairer.ApplyUnder(plan, new OperationMonitor(null, default, cancelAt), (opened, options, saving) => opened.SaveUnder(output, options, saving));
            }
            catch (OperationCanceledException canceled)
            {
                foreach (var frame in new System.Diagnostics.StackTrace(canceled, fNeedFileInfo: true).GetFrames())
                {
                    if (frame.GetMethod() is { DeclaringType: { } type } && (type == typeof(LossAccounting) || type.DeclaringType == typeof(LossAccounting)))
                    {
                        sites.Add(frame.GetFileLineNumber());
                        output.Length.Should().Be(0, $"a repair canceled at check {cancelAt}, reckoning its losses, has written nothing");
                        break;
                    }
                }
            }
        }

        sites.Should().HaveCount(4, "the reckoning checks the token once a remedy, once a page, once a stored /Contents the pages name, and once an entry of the index");
    }

    [Fact]
    public void A_loss_a_finding_left_alone_reports_is_placed_on_its_page_or_on_none()
    {
        // A page whose /Resources reference loops: the finding is the page's own.
        var looping = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources 9 0 R >>")
            .WithObject(9, "10 0 R")
            .WithObject(10, "9 0 R")
            .BuildClassic(1, trailerEntries: Id);

        using (var document = new PdfReader().Open(looping))
        {
            var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
            report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference).Which.PageIndex.Should().Be((PdfPageIndex)0);
        }

        // A trailer with no /Root: the finding names no object, and no page.
        var rootless = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(9, trailerEntries: Id)).Replace("/Root 9 0 R", "/Rxxx 9 0 R", StringComparison.Ordinal));

        using (var document = new PdfReader().Open(rootless))
        {
            var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
            report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference).Which.PageIndex.Should().BeNull();
            report.LeavesFaults.Should().BeTrue();
        }
    }

    [Fact]
    public void A_loss_the_reader_reports_after_the_reckoning_read_the_file_is_still_reported()
    {
        // The analysis reads every object the index lists, so no file makes the remedies or the save first meet a loss: the
        // reader's report is made here by hand, after the reckoning before the save.
        using (var sound = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id)))
        {
            var monitor = default(OperationMonitor);
            var accounting = LossAccounting.Before(sound, Conservative.Analyze(sound, cancellationToken: Token), rebuild: false, ref monitor);
            sound.Diagnostics.RecordRepair(PdfDiagnosticCodes.StreamTruncated, "Cut.", 40);
            sound.Diagnostics.RecordRepair(PdfDiagnosticCodes.SyntaxTruncatedObject, "Cut somewhere.");

            var losses = accounting.After(sound, [], 0, new PdfDiagnostics());

            losses.Should().HaveCount(2);
            losses.Should().OnlyContain(loss => loss.PageIndex == null, "no walk was made before the save to place them");
            losses[0].Position.Should().Be(40);
            losses[1].Position.Should().BeNull();
        }

        // A content stream the file was cut inside: the reckoning walked the pages, which places a later loss too.
        var whole = Sound().Stream(8, string.Empty, "BT /F1 12 Tf (Cut) Tj ET").BuildClassic(1, includeXRef: false);
        var text = Encoding.Latin1.GetString(whole).Replace("/Contents 4 0 R", "/Contents 8 0 R", StringComparison.Ordinal);
        using var cut = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..text.LastIndexOf("Tj ET", StringComparison.Ordinal)]));
        var walked = default(OperationMonitor);
        var reckoned = LossAccounting.Before(cut, Conservative.Analyze(cut, cancellationToken: Token), rebuild: false, ref walked);
        var first = cut.Diagnostics.First(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamTruncated);
        cut.Diagnostics.RecordRepair(PdfDiagnosticCodes.StreamTruncated, "Cut again.", first.Position);

        reckoned.After(cut, [], 0, new PdfDiagnostics()).Should().HaveCount(2)
            .And.OnlyContain(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == 0);
    }

    private static TestPdfBuilder Sound() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
        .Stream(4, string.Empty, "BT ET");

    private static byte[] Input(string damage)
    {
        var sound = Encoding.ASCII.GetString(Sound().BuildClassic(1, trailerEntries: Id));

        return damage switch
        {
            "junk" => [.. "junk junk junk\n"u8, .. Encoding.ASCII.GetBytes(sound)],
            "no-xref" => Sound().BuildClassic(1, includeXRef: false),
            "length" => Sound()
                .WithObject(5, "<< /Length 2 >>\nstream\nBT ET\nendstream")
                .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
                .BuildClassic(6, trailerEntries: Id),
            "endobj" => Encoding.ASCII.GetBytes(sound.Replace("/Count 1 >>\nendobj", "/Count 1 >>\n      ", StringComparison.Ordinal)),
            "dangling" => new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
                .BuildClassic(1, trailerEntries: Id),
            "root" => Sound().BuildClassic(2, trailerEntries: Id),
            "size" => Encoding.ASCII.GetBytes(sound.Replace("/Size 5 ", "/Size 9 ", StringComparison.Ordinal)),
            _ => Sound().BuildClassic(1, version: "2.0"),
        };
    }
}
