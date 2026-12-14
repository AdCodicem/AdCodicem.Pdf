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
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            var output = new MemoryStream();
            var report = ApplyGuarded(repairer, plan, output, entry);
            report.BytesWritten.Should().Be(output.Length);

            if (IsSigned(entry))
            {
                output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is signed: a conservative repair keeps every byte it had");
            }

            using var repaired = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
            repaired.WasRepaired.Should().BeFalse($"{entry.Name} repaired ({repairer.Options.Mode}) opens without repair");
            HoldsItsRevision(report, repaired, entry);
            var again = repairer.Analyze(repaired, cancellationToken: TestContext.Current.CancellationToken);

            // Idempotent: a repaired document needs no repair again, but for what only a rebuild applies.
            again.Remedies.Should().OnlyContain(
                remedy => repairer.Options.Mode == PdfRepairMode.Conservative && remedy.RequiresRebuild,
                $"{entry.Name} repaired ({repairer.Options.Mode}) needs no repair again");

            // No error-severity finding is left, but for the three a repair has no way to answer, each held to what says so.
            foreach (var error in again.Validation.Findings.Where(finding => finding.Severity == PdfValidationSeverity.Error))
            {
                var because = $"{entry.Name} repaired ({repairer.Options.Mode}) still has {error}";

                if (error.RuleId == PdfValidationRuleId.StreamDataLost)
                {
                    // A stream's data the damage took: a repair mends the structure and never rewrites content (ADR 62), so the
                    // data stays lost, and the report records the loss.
                    report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData, because);
                    continue;
                }

                if (error.RuleId == PdfValidationRuleId.SignatureForbiddenChange)
                {
                    // A change a certification forbids, which the repair wrote only as a caller that insists (ApplyGuarded):
                    // the report names the signature it invalidated.
                    report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated, because);
                    continue;
                }

                // A fault only a rebuild answers, which a conservative repair leaves where the file's bytes hold it: the next
                // analysis plans the rebuild's remedy for it, and the report flags it.
                repairer.Options.Mode.Should().Be(PdfRepairMode.Conservative, because);
                again.Remedies.Should().Contain(remedy => remedy.Finding == error && remedy.RequiresRebuild, because);
                report.LeavesFaults.Should().BeTrue(because);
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
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Repaired_documents_match_their_original)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var original = Corpus.Get(entry.DerivedFrom!.File);
        using var source = new PdfReader(CorpusReadingTests.OptionsFor(original)).Open(Corpus.Read(original.File));
        var pages = PageTreeWalk.Run(source).PageCount;

        foreach (var repairer in RepairersFor(entry))
        {
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.Read(file));
            var output = new MemoryStream();
            var report = repairer.Apply(repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), output, cancellationToken: TestContext.Current.CancellationToken);

            if (report.LeftAlone.Any(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree))
            {
                // The page tree's root is lost: only a rebuild gathers its pages.
                continue;
            }

            using var repaired = new PdfReader().Open(output.ToArray());
            PageTreeWalk.Run(repaired).PageCount.Should().Be(pages, $"{entry.Name} repaired ({repairer.Options.Mode}) has the pages of {original.Name}");
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(SignedDamagedDocuments))]
    public void A_signed_document_is_not_rebuilt_unless_the_caller_insists(string file)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.Read(file));

        FluentActions.Invoking(() => Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<PdfSignatureInvalidationException>($"{entry.Name} is signed, and a rebuild rewrites the bytes its signature covers");

        var insisting = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild, AllowInvalidatingSignatures = true });
        var output = new MemoryStream();
        _ = insisting.Apply(insisting.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), output, cancellationToken: TestContext.Current.CancellationToken);
        using var rebuilt = new PdfReader().Open(output.ToArray());
        rebuilt.WasRepaired.Should().BeFalse($"{entry.Name} rebuilt at the caller's request opens without repair");
    }

    [Theory]
    [MemberData(nameof(SoundDocuments))]
    public void Repairing_a_sound_document_changes_nothing(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Repairing_a_sound_document_changes_nothing)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);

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
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var signatures = document.GetSignatures(cancellationToken: token);
        var history = document.GetRevisions(cancellationToken: token);
        var plan = Conservative.Analyze(document, cancellationToken: token);
        var expected = ExpectedCoverage(entry, signatures);

        // Every remedy names a revision of the file, or none where its finding locates no place in one.
        plan.Remedies.Should().OnlyContain(
            remedy => remedy.Revision == null || remedy.Revision >= 0 && remedy.Revision < history.Revisions.Count,
            $"{entry.Name}: every remedy lands in a revision of the history");

        var output = new MemoryStream();
        var report = ApplyGuarded(Conservative, plan, output, entry);

        var bytes = output.ToArray();
        bytes.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name}: a conservative repair keeps every byte the file had, every signed revision's among them");

        if (plan.IsEmpty)
        {
            bytes.Length.Should().Be(input.Length, $"{entry.Name} has nothing to repair");
            return;
        }

        using var repaired = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(bytes);
        var after = repaired.GetSignatures(cancellationToken: token);

        HoldsItsRevision(report, repaired, entry);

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
            using var source = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(derived.File))).Open(Corpus.Read(derived.File));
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
        using var document = new PdfReader().Open(Corpus.Read("documents/damaged/invoice-truncated-tail.pdf"));

        foreach (var repairer in new[] { Rebuild, Conservative })
        {
            var report = repairer.Apply(repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);

            report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData, "the file was cut inside a stream");
            report.Losses.Should().Contain(
                loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 0,
                "the only page draws with the fonts the lost tail held, and the loss names it");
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
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            plan.LeftAlone.Should().Contain(
                exclusion => exclusion.Finding.RuleId == PdfValidationRuleId.FileRootInvalid && exclusion.Reason == PdfRepairExclusionReason.NotRestorable,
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

    /// <summary>
    /// The damaged twins of a signed original that append to it after its signatures: pyHanko cannot list a signature of one
    /// whose index the damage broke, and the manifest holds them by the original's.
    /// </summary>
    public static TheoryData<string> TwinsDamagedAfterTheirSignature =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && document.Features.Contains("damage-after-signature"))];

    [Theory]
    [MemberData(nameof(TwinsDamagedAfterTheirSignature))]
    public void A_twin_damaged_after_its_signature_holds_the_signatures_of_its_original(string file)
    {
        var entry = Corpus.Get(file);
        var original = Corpus.Read(entry.DerivedFrom!.File);
        var input = Corpus.Read(file);
        var expected = Corpus.SignaturesOf(entry);

        // The twin starts with the original's bytes, the signed revisions pyHanko lists the signatures of.
        expected.Should().NotBeNullOrEmpty($"{entry.Name} is derived from a signed original");
        input.AsSpan().StartsWith(original).Should().BeTrue($"{entry.Name} appends to {entry.DerivedFrom.File}");

        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var found = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken);
        found.Select(signature => signature.FieldName).Should().Equal(expected!.Select(signature => signature.Field), $"{entry.Name} holds the signatures of its original");

        foreach (var signature in expected!)
        {
            found.Single(candidate => candidate.FieldName == signature.Field).ByteRange.ToArray().Should().Equal(signature.ByteRange, $"{entry.Name}: {signature.Field}");
        }
    }

    /// <summary>
    /// Holds where the remedies landed: a conservative repair that applied one appended a revision, the newest of the repaired
    /// file's history, which the report names; one that applied none, and a rebuild, which writes one revision afresh, name
    /// none.
    /// </summary>
    private static void HoldsItsRevision(PdfRepairReport report, PdfDocument repaired, CorpusDocument entry)
    {
        if (report.Mode == PdfRepairMode.Conservative && report.Applied.Count > 0)
        {
            report.Revision.Should().Be(
                repaired.GetRevisions(cancellationToken: TestContext.Current.CancellationToken).Revisions.Count - 1,
                $"{entry.Name}: the remedies land in the revision appended, the newest");
        }
        else
        {
            report.Revision.Should().BeNull($"{entry.Name} repaired ({report.Mode}) appended no revision");
        }
    }

    /// <summary>
    /// Applies <paramref name="plan"/>, or, where M04's write guard refuses a remedy that changes what a certification or a
    /// field lock the manifest records covers (<see cref="Corpus.Locks"/>), applies it as a caller that insists, and holds
    /// the report to saying so. A refusal where the manifest records no such lock fails.
    /// </summary>
    private static PdfRepairReport ApplyGuarded(PdfRepairer repairer, PdfRepairPlan plan, MemoryStream output, CorpusDocument entry)
    {
        try
        {
            return repairer.Apply(plan, output, cancellationToken: TestContext.Current.CancellationToken);
        }
        catch (PdfSignatureInvalidationException) when (Corpus.Locks(entry))
        {
            var insisting = new PdfRepairer(repairer.Options with { AllowInvalidatingSignatures = true });
            output.SetLength(0);
            var report = insisting.Apply(plan, output, cancellationToken: TestContext.Current.CancellationToken);
            report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated, $"{entry.Name}: the signature the repair invalidates is reported");
            return report;
        }
    }

    private static bool NeedsRepair(CorpusDocument document) =>
        document.Expect.Findings.Any(rule => RemedyCatalog.TryGetRemedy(PdfValidationRuleId.Create(rule), out var kind, out _) && kind != PdfRepairRemedyKind.ReattachPage);

    /// <summary>A signed document is repaired conservatively only: a rebuild is refused, as the threat to its signature asks.</summary>
    private static PdfRepairer[] RepairersFor(CorpusDocument document) => IsSigned(document) ? [Conservative] : [Rebuild, Conservative];

    /// <summary>
    /// Whether <paramref name="document"/> is signed: by the manifest (<see cref="Corpus.SignaturesOf"/>), or where pyHanko
    /// cannot list the signatures of a damaged file and the manifest holds them by no original, by the library.
    /// </summary>
    private static bool IsSigned(CorpusDocument document)
    {
        if (document.Expect.Encrypted || !document.Expect.CatalogRecoverable)
        {
            return false;
        }

        if (Corpus.SignaturesOf(document) is { Length: > 0 })
        {
            return true;
        }

        using var opened = new PdfReader(CorpusReadingTests.OptionsFor(document)).Open(Corpus.Read(document.File));
        return opened.GetSignatures().Count > 0;
    }

    private static bool IsDamaged(CorpusDocument document) =>
        document.UseCase == "damaged" || document.File.Contains("/damaged/", StringComparison.Ordinal);
}
