using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Writes each revision of a corpus document as a file of its own (<see cref="PdfRevision.CopyTo"/>), with what our view of
/// it (<see cref="PdfRevision.Open"/>) reports: its page count and the object numbers its index holds in use.
/// </summary>
/// <remarks>
/// Only a revision a referee can open on its own is written: one of a history the chain gave whole
/// (<see cref="PdfRevisionHistory.IsReliable"/>), whose tail holds its <c>startxref</c> and its <c>%%EOF</c> — not Word's
/// table that an empty one names, which ends where the next save starts.
/// </remarks>
internal static class RevisionCopies
{
    public static TheoryData<string> CommittedFiles
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.Password is null &&
                document.File != "vendor/opf-format-corpus/pdfmaker9-word-distiller-aes128-unknown-open-password.pdf"))
            {
                data.Add(path);
            }

            return data;
        }
    }

    /// <summary>Writes the revisions of <paramref name="file"/> a referee can open, under names <paramref name="prefix"/> starts.</summary>
    public static List<RevisionCopy> Write(RefereeOutput output, string file, string prefix)
    {
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)));
        var history = document.GetRevisions();
        var copies = new List<RevisionCopy>();

        if (!history.IsReliable)
        {
            return copies;
        }

        foreach (var revision in history.Revisions)
        {
            if (revision.End is null || revision.StartXRef is null)
            {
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
}

/// <summary>One revision written on its own, and what our view of it reports.</summary>
internal sealed record RevisionCopy(int Index, string Path, int Pages, IReadOnlyList<int> Objects);
