using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The corpus repaired (M05): every damaged document comes out a sound one, with the pages of the original it was derived
/// from, and needs no repair again; a sound document repaired conservatively is written byte for byte; what the damage took
/// is reported as lost.
/// </summary>
public sealed partial class CorpusRepairTests
{
    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    private static readonly PdfRepairer Conservative = new();

    public static TheoryData<string> DamagedDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    /// <summary>The damaged documents whose catalog the reader cannot find: a repair fails loudly on them.</summary>
    public static TheoryData<string> UnrecoverableDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && !document.Expect.Encrypted && !document.Expect.CatalogRecoverable)];

    public static TheoryData<string> SignedDamagedDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && IsSigned(document))];

    /// <summary>
    /// The documents the library finds a signature in, damaged or sound: the corpus's signed ones, and the damaged ones whose
    /// signature pyHanko cannot list.
    /// </summary>
    public static TheoryData<string> SignedReadableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && (document.Expect.Signatures is { Length: > 0 } || IsDamaged(document)) && IsSigned(document))];

    public static TheoryData<string> DerivedDamagedDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && document.DerivedFrom is not null)];

    /// <summary>
    /// The documents with nothing to repair: read without repair, and with no finding a remedy answers — an orphaned page
    /// beside a sound tree is left alone. A well-formed document may still earn a warning a remedy answers, a <c>/Size</c>
    /// one too large, an offset a byte off: a repair of it is justified, and is not a no-op.
    /// </summary>
    public static TheoryData<string> SoundDocuments =>
        [.. Corpus.PathsWhere(document => !IsDamaged(document) && document.Expect.Clean && !document.Expect.Encrypted && !NeedsRepair(document))];

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public void Damaged_documents_repair_into_sound_ones(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Damaged_documents_repair_into_sound_ones)), $"{entry.Name}: {entry.Expect.Unsupported}");

        var input = Corpus.Read(file);

        foreach (var repairer in RepairersFor(entry))
        {
            using var document = PdfDocument.Open(input, CorpusReadingTests.OptionsFor(entry));
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            var output = new MemoryStream();
            var report = repairer.Apply(plan, output, cancellationToken: TestContext.Current.CancellationToken);
            report.BytesWritten.Should().Be(output.Length);

            if (IsSigned(entry))
            {
                output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is signed: a conservative repair keeps every byte it had");
            }

            using var repaired = PdfDocument.Open(output.ToArray(), CorpusReadingTests.OptionsFor(entry));
            repaired.WasRepaired.Should().BeFalse($"{entry.Name} repaired ({repairer.Options.Mode}) opens without repair");
            var again = repairer.Analyze(repaired, cancellationToken: TestContext.Current.CancellationToken);
            again.Validation.Findings.Should().NotContain(
                finding => finding.Severity == PdfValidationSeverity.Error && RepairCovers(finding),
                $"{entry.Name} repaired ({repairer.Options.Mode}) has no structural error a remedy answers");

            // Idempotent: a repaired document needs no repair again, but for what only a rebuild applies.
            again.Remedies.Should().OnlyContain(
                remedy => repairer.Options.Mode == PdfRepairMode.Conservative && remedy.RequiresRebuild,
                $"{entry.Name} repaired ({repairer.Options.Mode}) needs no repair again");

            // An error a rebuild would still answer is a fault the report flags; one it does not flag is none the repair
            // could have answered.
            if (again.Remedies.Any(remedy => remedy.Finding.Severity == PdfValidationSeverity.Error))
            {
                report.LeavesFaults.Should().BeTrue($"{entry.Name} repaired ({repairer.Options.Mode}) still needs a rebuild");
            }

            // A rebuild applies every remedy: where nothing is beyond restoring, it leaves no fault.
            if (repairer.Options.Mode == PdfRepairMode.Rebuild && !plan.LeftAlone.Any(exclusion => exclusion.Reason == PdfRepairExclusionReason.NotRestorable))
            {
                report.LeavesFaults.Should().BeFalse($"{entry.Name} rebuilt has every finding answered");
            }
        }
    }

    [Theory]
    [MemberData(nameof(DerivedDamagedDocuments))]
    public void Repaired_documents_match_their_original(string file)
    {
        var entry = Corpus.Get(file);
        var original = Corpus.Get(entry.DerivedFrom!.File);
        using var source = PdfDocument.Open(Corpus.Read(original.File), CorpusReadingTests.OptionsFor(original));
        var pages = PageTreeWalk.Run(source).PageCount;

        foreach (var repairer in RepairersFor(entry))
        {
            using var document = PdfDocument.Open(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry));
            var output = new MemoryStream();
            var report = repairer.Apply(repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), output, cancellationToken: TestContext.Current.CancellationToken);

            if (report.LeftAlone.Any(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree))
            {
                // The page tree's root is lost: only a rebuild gathers its pages.
                continue;
            }

            using var repaired = PdfDocument.Open(output.ToArray());
            PageTreeWalk.Run(repaired).PageCount.Should().Be(pages, $"{entry.Name} repaired ({repairer.Options.Mode}) has the pages of {original.Name}");
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(SignedDamagedDocuments))]
    public void A_signed_document_is_not_rebuilt_unless_the_caller_insists(string file)
    {
        var entry = Corpus.Get(file);
        using var document = PdfDocument.Open(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry));

        FluentActions.Invoking(() => Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<PdfSignatureInvalidationException>($"{entry.Name} is signed, and a rebuild rewrites the bytes its signature covers");

        var insisting = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild, AllowInvalidatingSignatures = true });
        var output = new MemoryStream();
        _ = insisting.Apply(insisting.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), output, cancellationToken: TestContext.Current.CancellationToken);
        using var rebuilt = PdfDocument.Open(output.ToArray());
        rebuilt.WasRepaired.Should().BeFalse($"{entry.Name} rebuilt at the caller's request opens without repair");
    }

    [Theory]
    [MemberData(nameof(SoundDocuments))]
    public void Repairing_a_sound_document_changes_nothing(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Repairing_a_sound_document_changes_nothing)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = PdfDocument.Open(input, CorpusReadingTests.OptionsFor(entry));

        var plan = Conservative.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: TestContext.Current.CancellationToken);

        plan.IsEmpty.Should().BeTrue($"{entry.Name} is sound: {string.Join("; ", plan.Remedies)}");
        report.IsEmpty.Should().BeTrue($"{entry.Name} repaired loses nothing: {string.Join("; ", report.Losses)}");
        report.Revision.Should().BeNull();
        output.ToArray().Should().Equal(input, $"{entry.Name} repaired conservatively is written byte for byte");
    }

    [Theory]
    [MemberData(nameof(SignedReadableDocuments))]
    public void Repair_never_rewrites_a_signed_revision(string file)
    {
        var entry = Corpus.Get(file);
        var token = TestContext.Current.CancellationToken;
        var input = Corpus.Read(file);
        using var document = PdfDocument.Open(input, CorpusReadingTests.OptionsFor(entry));
        var signatures = document.GetSignatures(cancellationToken: token);
        var history = document.GetRevisions(cancellationToken: token);
        var plan = Conservative.Analyze(document, cancellationToken: token);
        var expected = ExpectedCoverage(entry, signatures);

        // Every remedy names a revision of the file, or none where its finding locates no place in one.
        plan.Remedies.Should().OnlyContain(
            remedy => remedy.Revision == null || remedy.Revision >= 0 && remedy.Revision < history.Revisions.Count,
            $"{entry.Name}: every remedy lands in a revision of the history");

        var output = new MemoryStream();
        PdfRepairReport report;

        try
        {
            report = Conservative.Apply(plan, output, cancellationToken: token);
        }
        catch (PdfSignatureInvalidationException)
        {
            // M04's write guard refused a remedy that changes what a certification or a lock covers: written only when the
            // caller insists, and then reported.
            var insisting = new PdfRepairer(new PdfRepairOptions { AllowInvalidatingSignatures = true });
            output = new MemoryStream();
            report = insisting.Apply(plan, output, cancellationToken: token);
            report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteSignatureInvalidated, $"{entry.Name}: the loss is reported");
        }

        var bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name}: a conservative repair keeps every byte the file had, every signed revision's among them");

        if (plan.IsEmpty)
        {
            bytes.Length.Should().Be(input.Length, $"{entry.Name} has nothing to repair");
            return;
        }

        using var repaired = PdfDocument.Open(bytes, CorpusReadingTests.OptionsFor(entry));
        var after = repaired.GetSignatures(cancellationToken: token);
        var repairedHistory = repaired.GetRevisions(cancellationToken: token);

        if (report.Revision is { } appended)
        {
            appended.Should().Be(repairedHistory.Revisions.Count - 1, $"{entry.Name}: the remedies land in the revision appended, the newest");
        }

        // A conservative repair needs no repair again, but for what only a rebuild applies: a fault the signed bytes hold.
        Conservative.Analyze(repaired, cancellationToken: token).Remedies.Should().OnlyContain(
            remedy => remedy.RequiresRebuild, $"{entry.Name} repaired needs no repair a conservative one applies");

        foreach (var (signature, revision) in expected)
        {
            var match = after.Single(candidate => candidate.FieldName == signature.FieldName && candidate.ByteRange.SequenceEqual(signature.ByteRange));
            var because = $"{entry.Name}: {signature.FieldName} covered revision {revision} before the repair";

            if (revision is { } signed)
            {
                match.Coverage.Should().BeOneOf([PdfSignatureCoverage.WholeRevision, PdfSignatureCoverage.WholeFile], because);
                match.Revision.Should().Be(signed, because);
                (report.Revision is null || report.Revision > signed).Should().BeTrue($"{because}: the remedies land after it");
            }
            else
            {
                match.Coverage.Should().Be(signature.Coverage, because);
            }
        }
    }

    /// <summary>
    /// What each signature covered before the repair, by the library's own check: the revision it closes, or null where it
    /// closes none; for a damaged document whose history the reader rebuilt, which leaves its coverage undecidable, the
    /// revision the same signature closes in the undamaged original it was derived from.
    /// </summary>
    private static List<(PdfSignatureInfo Signature, int? Revision)> ExpectedCoverage(CorpusDocument entry, IReadOnlyList<PdfSignatureInfo> signatures)
    {
        IReadOnlyList<PdfSignatureInfo>? original = null;

        if (entry.DerivedFrom is { } derived && signatures.Any(signature => signature.Coverage == PdfSignatureCoverage.Undecidable))
        {
            using var source = PdfDocument.Open(Corpus.Read(derived.File), CorpusReadingTests.OptionsFor(Corpus.Get(derived.File)));
            original = source.GetSignatures(cancellationToken: TestContext.Current.CancellationToken);
        }

        var expected = new List<(PdfSignatureInfo, int?)>();

        foreach (var signature in signatures)
        {
            var revision = signature.Coverage is PdfSignatureCoverage.WholeRevision or PdfSignatureCoverage.WholeFile ? signature.Revision : null;

            if (signature.Coverage == PdfSignatureCoverage.Undecidable && original is not null)
            {
                revision = original.Single(candidate => candidate.FieldName == signature.FieldName).Revision;
            }

            expected.Add((signature, revision));
        }

        return expected;
    }

    [Fact]
    public void Lost_content_is_reported()
    {
        using var document = PdfDocument.Open(Corpus.Read("documents/damaged/invoice-truncated-tail.pdf"));

        foreach (var repairer in new[] { Rebuild, Conservative })
        {
            var report = repairer.Apply(repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);

            report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData, "the file was cut inside a stream");
            report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference, "the fonts the lost tail held are referred to");
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(UnrecoverableDocuments))]
    public void A_document_whose_catalog_is_lost_fails_loudly(string file)
    {
        var entry = Corpus.Get(file);
        var input = Corpus.Read(file);

        foreach (var repairer in new[] { Rebuild, Conservative })
        {
            using var document = PdfDocument.Open(input, CorpusReadingTests.OptionsFor(entry));
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            plan.LeftAlone.Should().Contain(
                exclusion => exclusion.Finding.RuleId == PdfValidationRuleIds.FileRootInvalid && exclusion.Reason == PdfRepairExclusionReason.NotRestorable,
                $"{entry.Name}: there is no catalog to adopt");

            if (repairer.Options.Mode == PdfRepairMode.Rebuild)
            {
                FluentActions.Invoking(() => repairer.Apply(plan, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
                    .Should().Throw<PdfWriteException>($"{entry.Name}: a rewrite refuses to write a file without a catalog");
                continue;
            }

            var report = repairer.Apply(plan, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
            report.LeavesFaults.Should().BeTrue($"{entry.Name} repaired conservatively still has no catalog");
        }
    }

    private static bool NeedsRepair(CorpusDocument document) =>
        document.Expect.Findings.Any(rule => RemedyCatalog.TryGetRemedy(rule, out var kind, out _) && kind != PdfRepairRemedyKind.ReattachPage);

    /// <summary>A signed document is repaired conservatively only: a rebuild is refused, as the threat to its signature asks.</summary>
    private static PdfRepairer[] RepairersFor(CorpusDocument document) => IsSigned(document) ? [Conservative] : [Rebuild, Conservative];

    /// <summary>Whether the library finds a signature in <paramref name="document"/>: pyHanko cannot list those of a damaged file.</summary>
    private static bool IsSigned(CorpusDocument document)
    {
        if (document.Expect.Encrypted || !document.Expect.CatalogRecoverable)
        {
            return false;
        }

        using var opened = PdfDocument.Open(Corpus.Read(document.File), CorpusReadingTests.OptionsFor(document));
        return opened.GetSignatures().Count > 0;
    }

    private static bool IsDamaged(CorpusDocument document) =>
        document.UseCase == "damaged" || document.File.Contains("/damaged/", StringComparison.Ordinal);

    private static bool RepairCovers(PdfValidationFinding finding) => RemedyCatalog.TryGetRemedy(finding.RuleId, out _, out _);
}
