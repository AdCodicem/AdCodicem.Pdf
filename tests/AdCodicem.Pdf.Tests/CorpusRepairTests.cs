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
public sealed class CorpusRepairTests
{
    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    private static readonly PdfRepairer Conservative = new();

    public static TheoryData<string> DamagedDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    public static TheoryData<string> SignedDamagedDocuments =>
        [.. Corpus.PathsWhere(document => IsDamaged(document) && IsSigned(document))];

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
