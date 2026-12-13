using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Writes each revision of a corpus document as a file of its own (<see cref="PdfRevision.CopyTo"/>), with what our view of
/// it (<see cref="PdfRevision.Open"/>) reports: its page count and the object numbers its index holds in use.
/// </summary>
/// <remarks>
/// Every committed document is copied, encrypted ones included: a revision needs no key, and a referee opens its copy with
/// the password the manifest records, empty or not. Only <see cref="UnknownPassword"/>, whose password nobody recorded, is
/// left out. Only a revision a referee can open on its own is written: one of a history the chain gave whole
/// (<see cref="PdfRevisionHistory.IsReliable"/>), whose tail holds its <c>startxref</c> and its <c>%%EOF</c> — not Word's
/// table that an empty one names, which ends where the next save starts. What is not written is said, with its reason.
/// </remarks>
internal static class RevisionCopies
{
    /// <summary>The one committed document no referee can open: nobody recorded its open password.</summary>
    public const string UnknownPassword = "vendor/opf-format-corpus/pdfmaker9-word-distiller-aes128-unknown-open-password.pdf";

    /// <summary>Gets every committed document but <see cref="UnknownPassword"/>.</summary>
    public static IReadOnlyList<string> CommittedFiles =>
        Corpus.PathsWhere(document => document.Origin != "remote" && document.File != UnknownPassword);

    /// <summary>
    /// Writes the revisions of <paramref name="file"/> a referee can open, under names <paramref name="prefix"/> starts, and
    /// adds to <paramref name="leftOut"/> each one it does not write, with the reason.
    /// </summary>
    public static List<RevisionCopy> Write(RefereeOutput output, string file, string prefix, List<string> leftOut)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var history = document.GetRevisions();
        var copies = new List<RevisionCopy>();

        if (!history.IsReliable)
        {
            leftOut.Add($"{file}: its history is not reliable, the chain did not give it whole");
            return copies;
        }

        foreach (var revision in history.Revisions)
        {
            if (revision.End is null || revision.StartXRef is null)
            {
                leftOut.Add($"{file}: revision {revision.Index} ends with no startxref of its own");
                continue;
            }

            var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}.{revision.Index}.pdf");

            using (var stream = File.Create(path))
            {
                revision.CopyTo(stream);
            }

            using var view = revision.Open();
            var objects = new List<int>();

            foreach (var (number, entry) in view.Reader.Index)
            {
                if (number > 0 && entry.Kind is XRefEntryKind.Regular or XRefEntryKind.Compressed)
                {
                    objects.Add(number);
                }
            }

            objects.Sort();
            var pages = view.Catalog?.GetDictionary(PdfName.Get("Pages"))?.GetRaw(PdfName.Get("Count")) is PdfInteger count ? (int)count.Value : -1;
            copies.Add(new RevisionCopy(revision.Index, path, pages, objects));
        }

        return copies;
    }

    /// <summary>Writes what a check left out, and why, to the test's output: a skip is said, never silent.</summary>
    public static void Report(string judged, IReadOnlyList<string> leftOut)
    {
        var said = TestContext.Current.TestOutputHelper;
        said?.WriteLine(judged);

        foreach (var line in leftOut)
        {
            said?.WriteLine($"left out: {line}");
        }
    }
}

/// <summary>One revision written on its own, and what our view of it reports.</summary>
internal sealed record RevisionCopy(int Index, string Path, int Pages, IReadOnlyList<int> Objects);
