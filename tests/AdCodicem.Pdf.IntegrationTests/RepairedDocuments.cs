using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The damaged committed documents M05's repair is put to the referees with, and the repair itself: each written into the
/// run's output directory for a container to read, in each mode it is allowed.
/// </summary>
/// <remarks>
/// A damaged document is one the manifest files under the <c>damaged</c> use case or the <c>damaged/</c> directory, as the
/// unit suite's <c>CorpusRepairTests</c> chooses them, and the reader can open: not encrypted, its catalog recoverable. A
/// signed one is repaired conservatively only, since a rebuild rewrites the bytes its signature covers and is refused. The
/// remote damaged documents join on the nightly job, which fetches them (ADR 32): every <c>damaged/*</c> meets the
/// referees, as M05's acceptance asks, and one a referee cannot judge yet is named in the manifest's
/// <c>unsupportedTests</c>, with the issue that will let it.
/// </remarks>
internal static class RepairedDocuments
{
    /// <summary>Every damaged document of the corpus, with each mode it is repaired in.</summary>
    public static TheoryData<string, PdfRepairMode> Damaged() => Where(static _ => true);

    /// <summary>The damaged documents the manifest derives from an undamaged original, with each mode.</summary>
    public static TheoryData<string, PdfRepairMode> Derived() => Where(static document => document.DerivedFrom is not null);

    /// <summary>The damaged committed documents that are signed, which pyHanko and pdfsig judge before and after a repair.</summary>
    /// <remarks>
    /// The remote ones are left to the unit suite's coverage check (<c>CorpusRepairTests.Repair_never_rewrites_a_signed_revision</c>):
    /// pyHanko cannot read the damaged DSS widget, so it gives no coverage before the repair to hold the repair to, and the
    /// certification of the damaged Foxit file forbids the repair's change, which is written only at the caller's insistence
    /// and invalidates it on purpose.
    /// </remarks>
    public static TheoryData<string> Signed()
    {
        var data = new TheoryData<string>();

        foreach (var file in Corpus.PathsWhere(static document => document.Origin != "remote" && IsRepairable(document)))
        {
            if (IsSigned(Corpus.Get(file)))
            {
                data.Add(file);
            }
        }

        return data;
    }

    /// <summary>
    /// Repairs <paramref name="file"/> in <paramref name="mode"/>, writing the result into the output directory under a name
    /// that starts with <paramref name="prefix"/>, and gives the path written and the repair's report.
    /// </summary>
    public static (string Written, PdfRepairReport Report) Repair(RefereeOutput output, string file, PdfRepairMode mode, string prefix)
    {
        var written = output.PathOf($"{prefix}-{Name(mode)}-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);

        try
        {
            return (written, repairer.Apply(plan, written, cancellationToken: TestContext.Current.CancellationToken));
        }
        catch (PdfSignatureInvalidationException) when (Corpus.Locks(Corpus.Get(file)))
        {
            // M04's write guard refused a remedy that changes what a certification or a field lock the manifest records
            // covers: the repair is judged as a caller that insists has it written, which the report then says. Where the
            // manifest records no such lock, the refusal is a failure.
            var insisting = new PdfRepairer(repairer.Options with { AllowInvalidatingSignatures = true });
            var report = insisting.Apply(plan, written, cancellationToken: TestContext.Current.CancellationToken);
            report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteSignatureInvalidated, $"{file}: the signature the repair invalidates is reported");
            return (written, report);
        }
    }

    /// <summary>
    /// The pages of <paramref name="file"/> repaired, as a referee must count them: those of the undamaged original where the
    /// manifest derives it from one, which the referee counts; otherwise those the library counts in the repaired file,
    /// which no referee has an original to count — the referee then confirms the repair's own count.
    /// </summary>
    public static async Task<string> ExpectedPagesAsync(RefereeContainer referee, string file, string written)
    {
        if (Corpus.Get(file).DerivedFrom is { } derived)
        {
            var (exitCode, pages, stderr) = await referee.RunAsync("qpdf", "--show-npages", RefereeContainer.PathInContainer(derived.File));
            exitCode.Should().Be(0, $"qpdf counts the pages of {derived.File}: {stderr}");
            return pages.Trim();
        }

        using var repaired = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(written);
        return PageTreeWalk.Run(repaired).PageCount.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Holds a repair with no original to compare it with to the pages an independent tool counted in the damaged file: a
    /// repair may find pages the damaged tree lost, never drop one without the report naming the page; and where the tool
    /// recovers no page count at all, the repair recovers at least one page.
    /// </summary>
    public static void HoldsTheRecordedPages(string file, PdfRepairMode mode, string counted, PdfRepairReport report)
    {
        var entry = Corpus.Get(file);
        var pages = int.Parse(counted, CultureInfo.InvariantCulture);

        if (entry.DerivedFrom is not null)
        {
            return;
        }

        if (entry.Expect.Pages is not { } recorded)
        {
            pages.Should().BeGreaterThanOrEqualTo(1, $"{file} repaired ({mode}) has a page, where no independent tool recovers a page count from it damaged");
        }
        else if (pages < recorded)
        {
            report.Losses.Should().Contain(
                loss => loss.PageIndex != null,
                $"{file} repaired ({mode}) has {counted} of the {recorded} pages an independent tool counts in it damaged: the report names the page it lost");
        }
    }

    /// <summary>Whether the repair left alone, for a rebuild to apply, a finding whose remedy needs bytes moved.</summary>
    public static bool LeftToRebuild(PdfRepairReport report) =>
        report.LeftAlone.Any(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);

    /// <summary>
    /// Whether the repair left the page tree for a rebuild to derive again: its root is lost, and only a rebuild gathers the
    /// pages it held, so the conservative output has none a referee can count.
    /// </summary>
    public static bool PageTreeLeftToRebuild(PdfRepairReport report) =>
        report.LeftAlone.Any(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy?.Kind == PdfRepairRemedyKind.RederivePageTree);

    /// <summary>
    /// Whether the report records content the damage took — a stream's data, the rest of an object, an object references
    /// named, a page the page tree dropped —, which no structural change brings back: the page that drew it draws less.
    /// </summary>
    public static bool LostContent(PdfRepairReport report) =>
        report.Losses.Any(loss => loss.Kind is PdfRepairLossKind.StreamData or PdfRepairLossKind.ObjectContent or PdfRepairLossKind.Reference or PdfRepairLossKind.Page);

    /// <summary>Whether the repair took, of a stream the file was cut inside, data a conservative repair keeps where it was.</summary>
    public static bool LostStreamData(PdfRepairReport report) =>
        report.Losses.Any(loss => loss.Kind == PdfRepairLossKind.StreamData);

    private static TheoryData<string, PdfRepairMode> Where(Func<CorpusDocument, bool> predicate)
    {
        var data = new TheoryData<string, PdfRepairMode>();

        foreach (var file in Corpus.PathsWhere(document => IsRepairable(document) && predicate(document)))
        {
            data.Add(file, PdfRepairMode.Conservative);

            if (!IsSigned(Corpus.Get(file)))
            {
                data.Add(file, PdfRepairMode.Rebuild);
            }
        }

        return data;
    }

    private static bool IsRepairable(CorpusDocument document) =>
        (document.UseCase == "damaged" || document.File.Contains("/damaged/", StringComparison.Ordinal))
        && !document.Expect.Encrypted
        && document.Expect.CatalogRecoverable;

    /// <summary>
    /// Whether <paramref name="entry"/> is signed: by the manifest (<see cref="Corpus.SignaturesOf"/>), or, where pyHanko
    /// cannot list the signatures of a damaged file and the manifest holds them by no original, by the library.
    /// </summary>
    private static bool IsSigned(CorpusDocument entry)
    {
        if (Corpus.SignaturesOf(entry) is { Length: > 0 })
        {
            return true;
        }

        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(entry.File));
        return document.GetSignatures().Count > 0;
    }

    private static string Name(PdfRepairMode mode) => mode == PdfRepairMode.Rebuild ? "rebuild" : "conservative";
}
