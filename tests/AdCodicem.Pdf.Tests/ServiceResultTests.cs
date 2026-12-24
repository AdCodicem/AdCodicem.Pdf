using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The results a service returns, built by a caller's test so that a substitute of the service returns them (ADR 64): the
/// validation's report, findings and locations, and the repair's report, remedies, exclusions and losses.
/// </summary>
public class ServiceResultTests
{
    private static readonly PdfValidationFinding Error =
        new(PdfValidationRuleId.FileEofMissing, PdfValidationSeverity.Error, PdfValidationLocation.AtPosition(120), "No %%EOF.");

    private static readonly PdfValidationFinding Warning = new(
        PdfValidationRuleId.ObjectReferenceMissing,
        PdfValidationSeverity.Warning,
        PdfValidationLocation.OnPage((PdfPageIndex)0, new PdfObjectId(3)),
        "A reference to nothing.",
        "Remove the reference.");

    private static readonly PdfValidationFinding Information =
        new(PdfValidationRuleId.FileHeaderOffset, PdfValidationSeverity.Information, default, "Bytes before the header.");

    [Fact]
    public void A_report_a_caller_builds_counts_its_findings_by_severity_and_keeps_them_all()
    {
        var skipped = ValidationProfile.Structural.ContentRuleIds[0];

        var report = new PdfValidationReport(ValidationProfile.Structural, [Error, Warning, Information, Error], [skipped]);

        report.ProfileName.Should().Be("structural");
        report.ProfileVersion.Should().Be(1);
        report.Findings.Should().Equal(Error, Warning, Information, Error);
        (report.ErrorCount, report.WarningCount, report.InformationCount, report.SuppressedCount).Should().Be((2, 1, 1, 0));
        report.HasErrors.Should().BeTrue();
        report.HasWarnings.Should().BeTrue();
        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeTrue();
        report.Contains(PdfValidationRuleId.FileHeaderMissing).Should().BeFalse();
        report.SkippedRuleIds.Should().Equal(skipped);

        var empty = new PdfValidationReport(ValidationProfile.Structural, []);
        empty.HasErrors.Should().BeFalse();
        empty.HasWarnings.Should().BeFalse();
        empty.SkippedRuleIds.Should().BeEmpty();
        empty.ToString().Should().Be("structural 1: errors 0, warnings 0, information 0");
    }

    [Fact]
    public void A_report_built_from_a_validation_s_findings_writes_the_json_the_validation_wrote()
    {
        var file = PdfTemplate.SoundWith("/Resources << >>", "/Resources << /XObject << /Im0 9 0 R >> >>");
        using var document = new PdfReader().Open(file);
        var validated = new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false }).Validate(document);

        var built = new PdfValidationReport(ValidationProfile.Structural, validated.Findings, validated.SkippedRuleIds);

        Json(built).Should().Be(Json(validated));
        validated.Findings.Should().NotBeEmpty();
        validated.SkippedRuleIds.Should().NotBeEmpty();
    }

    [Fact]
    public void A_report_refuses_a_finding_or_a_skipped_rule_its_profile_does_not_run()
    {
        var profile = ValidationProfile.Structural;
        var foreign = new PdfValidationFinding(PdfValidationRuleId.Create("pdfa.font-not-embedded"), PdfValidationSeverity.Error, default, "Not embedded.");
        var skipped = profile.ContentRuleIds[0];
        var reported = new PdfValidationFinding(skipped, PdfValidationSeverity.Warning, default, "Found.");

        FluentActions.Invoking(() => new PdfValidationReport(null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfValidationReport(profile, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfValidationReport(profile, [null!])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfValidationReport(profile, [foreign])).Should().Throw<ArgumentException>()
            .WithParameterName("findings");
        FluentActions.Invoking(() => new PdfValidationReport(profile, [], [PdfValidationRuleId.Create("pdfa.font-not-embedded")])).Should().Throw<ArgumentException>()
            .WithParameterName("skippedRuleIds");
        FluentActions.Invoking(() => new PdfValidationReport(profile, [reported], [skipped])).Should().Throw<ArgumentException>()
            .WithParameterName("skippedRuleIds");
    }

    [Fact]
    public void A_finding_a_caller_builds_says_what_a_rule_s_would()
    {
        Warning.ToString().Should().Be("Warning object.reference-missing at page 1, object 3 0: A reference to nothing.");
        Warning.Remedy.Should().Be("Remove the reference.");
        Error.Remedy.Should().BeNull();
        Information.Location.IsDocument.Should().BeTrue();

        FluentActions.Invoking(() => new PdfValidationFinding(PdfValidationRuleId.Create("r"), PdfValidationSeverity.Error, default, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfValidationFinding(PdfValidationRuleId.Create("r"), (PdfValidationSeverity)3, default, "m")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfValidationFinding(PdfValidationRuleId.Create("r"), (PdfValidationSeverity)(-1), default, "m")).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_location_a_caller_builds_is_one_a_rule_gives()
    {
        PdfValidationLocation.AtPosition(0).ToString().Should().Be("offset 0");
        PdfValidationLocation.OfObject(new PdfObjectId(7, 1)).ToString().Should().Be("object 7 1");
        PdfValidationLocation.OfObject(new PdfObjectId(7), 42).ToString().Should().Be("object 7 0, at offset 42");
        PdfValidationLocation.OnPage((PdfPageIndex)2, new PdfObjectId(5), 9).ToString().Should().Be("page 3, object 5 0, at offset 9");

        FluentActions.Invoking(() => PdfValidationLocation.AtPosition(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfValidationLocation.OfObject(new PdfObjectId(1), -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfValidationLocation.OnPage((PdfPageIndex)0, new PdfObjectId(1), -1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_substitute_of_the_validator_returns_the_report_a_test_built()
    {
        var report = new PdfValidationReport(ValidationProfile.Structural, [Error]);
        var validator = Substitute.For<IPdfValidator>();
        validator.Validate(Arg.Any<PdfDocument>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>()).Returns(report);
        using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound));

        Accepts(validator, document).Should().BeFalse();
        validator.Received(1).Validate(document, null, TestContext.Current.CancellationToken);

        // What a caller writes: refuse a document with an error.
        static bool Accepts(IPdfValidator validator, PdfDocument document) =>
            !validator.Validate(document, null, TestContext.Current.CancellationToken).HasErrors;
    }

    [Fact]
    public void A_repair_report_a_caller_builds_says_what_the_repairer_s_would()
    {
        var remedy = new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, Warning, "Writes null.", "The reference.", revision: 0);
        var header = new PdfRepairRemedy(PdfRepairRemedyKind.RewriteHeader, Information, "Writes the header.");
        var applied = new List<PdfRepairRemedy> { remedy };
        var loss = new PdfRepairLoss(PdfRepairLossKind.Reference, "One reference.", position: 10, pageIndex: (PdfPageIndex)0);

        var report = new PdfRepairReport(
            PdfRepairMode.Conservative,
            applied,
            [new PdfRepairExclusion(Error, PdfRepairExclusionReason.NeedsRebuild, header)],
            [loss],
            revision: 1,
            bytesWritten: 2048);
        applied.Clear();

        report.Mode.Should().Be(PdfRepairMode.Conservative);
        report.Applied.Should().Equal(remedy);
        report.LeftAlone.Should().ContainSingle().Which.Remedy.Should().BeSameAs(header);
        report.Losses.Should().Equal(loss);
        report.Diagnostics.Count.Should().Be(0);
        (report.Revision, report.BytesWritten, report.IsEmpty, report.LeavesFaults).Should().Be((1, 2048L, false, true));

        remedy.Object.Should().Be(new PdfObjectId(3));
        remedy.Revision.Should().Be(0);
        remedy.LossDescription.Should().Be("The reference.");
        remedy.RequiresRebuild.Should().BeFalse();
        header.RequiresRebuild.Should().BeTrue("a header moves bytes, which only a rebuild does");
        new PdfRepairRemedy(PdfRepairRemedyKind.RebuildIndex, Error, "Writes the index.", isInevitable: true).IsInevitable.Should().BeTrue();
        loss.ToString().Should().Be("Reference: One reference.");

        var rebuilt = new PdfRepairReport(PdfRepairMode.Rebuild, [], [], [], new PdfDiagnostics());
        (rebuilt.Revision, rebuilt.IsEmpty, rebuilt.LeavesFaults).Should().Be(((int?)null, true, false));
        rebuilt.SkippedRuleIds.Should().BeEmpty("none was given");

        var skipped = new List<PdfValidationRuleId>(ValidationProfile.Structural.ContentRuleIds);
        var quick = new PdfRepairReport(PdfRepairMode.Rebuild, [], [], [], skippedRuleIds: skipped);
        skipped.Clear();
        quick.SkippedRuleIds.Should().Equal(ValidationProfile.Structural.ContentRuleIds);
        new PdfRepairReport(
                PdfRepairMode.Rebuild,
                [new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, Warning, "Writes null.")],
                [new PdfRepairExclusion(Error, PdfRepairExclusionReason.NeedsRebuild)],
                [],
                skippedRuleIds: ValidationProfile.Structural.ContentRuleIds)
            .SkippedRuleIds.Should().Equal(ValidationProfile.Structural.ContentRuleIds, "the findings are of rules that ran");
    }

    [Fact]
    public void The_repair_s_results_refuse_what_no_repair_gives()
    {
        var remedy = new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, Warning, "Writes null.");

        FluentActions.Invoking(() => new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, null!, "d")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, Warning, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairRemedy((PdfRepairRemedyKind)10, Warning, "d")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairRemedy((PdfRepairRemedyKind)(-1), Warning, "d")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, Warning, "d", revision: -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairRemedy(PdfRepairRemedyKind.ReattachPage, Warning, "d", isInevitable: true)).Should().Throw<ArgumentException>()
            .WithParameterName("isInevitable");

        FluentActions.Invoking(() => new PdfRepairExclusion(null!, PdfRepairExclusionReason.OutOfScope)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairExclusion(Error, (PdfRepairExclusionReason)6)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairExclusion(Error, (PdfRepairExclusionReason)(-1))).Should().Throw<ArgumentOutOfRangeException>();

        FluentActions.Invoking(() => new PdfRepairLoss(PdfRepairLossKind.Page, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairLoss((PdfRepairLossKind)7, "d")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairLoss((PdfRepairLossKind)(-1), "d")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairLoss(PdfRepairLossKind.Page, "d", position: -1)).Should().Throw<ArgumentOutOfRangeException>();

        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, null!, [], [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [null!], [], [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [remedy], null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [remedy], [], [null!])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfRepairReport((PdfRepairMode)2, [], [], [])).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairReport((PdfRepairMode)(-1), [], [], [])).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [], [], [], revision: -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Rebuild, [], [], [], revision: 0)).Should().Throw<ArgumentException>()
            .WithParameterName("revision");
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [], [], [], bytesWritten: -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Conservative, [], [], [], skippedRuleIds: [PdfValidationRuleId.ObjectReferenceMissing]))
            .Should().Throw<ArgumentException>().WithParameterName("skippedRuleIds");

        var lost = new PdfValidationFinding(
            PdfValidationRuleId.StreamDataLost, PdfValidationSeverity.Error, PdfValidationLocation.OnPage((PdfPageIndex)1, new PdfObjectId(8)), "Data lost.");
        var content = ValidationProfile.Structural.ContentRuleIds;
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Rebuild, [], [new PdfRepairExclusion(lost, PdfRepairExclusionReason.NotRestorable)], [], skippedRuleIds: content))
            .Should().Throw<ArgumentException>().WithParameterName("skippedRuleIds").WithMessage("*has a finding left alone*");
        FluentActions.Invoking(() => new PdfRepairReport(PdfRepairMode.Rebuild, [new PdfRepairRemedy(PdfRepairRemedyKind.NullReference, lost, "d")], [], [], skippedRuleIds: content))
            .Should().Throw<ArgumentException>().WithParameterName("skippedRuleIds").WithMessage("*has a remedy applied*");
    }

    [Fact]
    public void A_substitute_of_the_repairer_returns_the_report_a_test_built()
    {
        var report = new PdfRepairReport(PdfRepairMode.Rebuild, [], [new PdfRepairExclusion(Warning, PdfRepairExclusionReason.NotRestorable)], []);
        var repairer = Substitute.For<IPdfRepairer>();
        repairer.Apply(Arg.Any<PdfRepairPlan>(), Arg.Any<Stream>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>()).Returns(report);

        repairer.Apply(null!, Stream.Null).LeavesFaults.Should().BeTrue();
    }

    private static string Json(PdfValidationReport report)
    {
        using var output = new MemoryStream();
        report.WriteJson(output);
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    [Fact]
    public void A_split_s_result_is_built_by_a_caller_and_keeps_its_own_copy()
    {
        var pages = new List<PdfPageIndex> { (PdfPageIndex)0 };
        var part = new PdfSplitPart(0, "Page 1", pages, "1.pdf");
        var written = new List<PdfSplitPartResult> { new(part, 12, new PdfOperationReport([])) };

        var result = new PdfSplitResult(written);
        written.Clear();

        result.Parts.Should().ContainSingle().Which.Should().Match<PdfSplitPartResult>(one => one.Part == part && one.BytesWritten == 12);
        FluentActions.Invoking(() => new PdfSplitResult(null!)).Should().Throw<ArgumentNullException>().WithParameterName("parts");
        FluentActions.Invoking(() => new PdfSplitResult([null!])).Should().Throw<ArgumentNullException>().WithParameterName("parts");
    }
}
