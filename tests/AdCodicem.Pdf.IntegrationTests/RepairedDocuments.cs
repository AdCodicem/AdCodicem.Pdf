using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The damaged committed documents M05's repair is put to the referees with, and the repair itself: each written into the
/// run's output directory for a container to read, in each mode it is allowed.
/// </summary>
/// <remarks>
/// A damaged document is one the manifest files under the <c>damaged</c> use case or the <c>damaged/</c> directory, as the
/// unit suite's <c>CorpusRepairTests</c> chooses them, and the reader can open: not encrypted, its catalog recoverable. A
/// signed one is repaired conservatively only, since a rebuild rewrites the bytes its signature covers and is refused. The
/// remote documents are left to the unit suite on the nightly job: the referees judge what is committed.
/// </remarks>
internal static class RepairedDocuments
{
    /// <summary>Every damaged committed document, with each mode it is repaired in.</summary>
    public static TheoryData<string, PdfRepairMode> Damaged() => Where(static _ => true);

    /// <summary>The damaged committed documents the manifest derives from an undamaged original, with each mode.</summary>
    public static TheoryData<string, PdfRepairMode> Derived() => Where(static document => document.DerivedFrom is not null);

    /// <summary>The damaged committed documents the library finds a signature in.</summary>
    public static TheoryData<string> Signed()
    {
        var data = new TheoryData<string>();

        foreach (var file in Corpus.PathsWhere(IsRepairable))
        {
            if (IsSigned(file))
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
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var report = repairer.Apply(plan, written, cancellationToken: TestContext.Current.CancellationToken);
        return (written, report);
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
    /// named —, which no structural change brings back: the page that drew it draws less.
    /// </summary>
    public static bool LostContent(PdfRepairReport report) =>
        report.Losses.Any(loss => loss.Kind is PdfRepairLossKind.StreamData or PdfRepairLossKind.ObjectContent or PdfRepairLossKind.Reference);

    /// <summary>Whether the repair took, of a stream the file was cut inside, data a conservative repair keeps where it was.</summary>
    public static bool LostStreamData(PdfRepairReport report) =>
        report.Losses.Any(loss => loss.Kind == PdfRepairLossKind.StreamData);

    private static TheoryData<string, PdfRepairMode> Where(Func<CorpusDocument, bool> predicate)
    {
        var data = new TheoryData<string, PdfRepairMode>();

        foreach (var file in Corpus.PathsWhere(document => IsRepairable(document) && predicate(document)))
        {
            data.Add(file, PdfRepairMode.Conservative);

            if (!IsSigned(file))
            {
                data.Add(file, PdfRepairMode.Rebuild);
            }
        }

        return data;
    }

    private static bool IsRepairable(CorpusDocument document) =>
        document.Origin != "remote"
        && (document.UseCase == "damaged" || document.File.Contains("/damaged/", StringComparison.Ordinal))
        && !document.Expect.Encrypted
        && document.Expect.CatalogRecoverable;

    /// <summary>Whether the library finds a signature in <paramref name="file"/>: pyHanko cannot list those of every damaged file.</summary>
    private static bool IsSigned(string file)
    {
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)));
        return document.GetSignatures().Count > 0;
    }

    private static string Name(PdfRepairMode mode) => mode == PdfRepairMode.Rebuild ? "rebuild" : "conservative";
}
