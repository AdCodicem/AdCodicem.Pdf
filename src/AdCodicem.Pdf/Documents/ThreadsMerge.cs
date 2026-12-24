using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' articles (<c>/Threads</c>; M06, *Catalog structures*): each article carried with the beads that lie
/// on pages copied, those on pages left out cut from its ring.
/// </summary>
/// <remarks>
/// <para>
/// An article's beads are walked from its first (<c>/F</c>) along <c>/N</c>, each once: a ring that loops back elsewhere
/// than to its first bead ends where it would repeat one, so the walk reads at most one bead for each object of the part.
/// The beads kept are written anew in a ring of their own (<c>/N</c>, <c>/V</c>), the first naming its article
/// (<c>/T</c>), each with its page as the output numbers it and its rectangle; the article keeps every entry but
/// <c>/F</c>, its information dictionary (<c>/I</c>) among them. An article listed twice is written once.
/// </para>
/// <para>
/// An article with no bead on a page copied is left out, and one that lost beads is kept with the rest; each is reported
/// (<see cref="PdfOperationCode.ThreadShortened"/>). A page's own <c>/B</c>, the beads on it in reading order, is not
/// written: the copy of a page never follows it, and a viewer reaches the beads through the catalog.
/// </para>
/// </remarks>
internal sealed class ThreadsMerge : CatalogMerge
{
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName Bead = PdfName.Get("Bead");

    private readonly PdfArray _threads = new();

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Threads;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetArray(Threads) is not { } threads)
        {
            return;
        }

        if (part.Source.InPlace)
        {
            // The document pages are inserted into: its articles stay as they are, their beads named by its pages.
            for (var at = 0; at < threads.Count; at++)
            {
                if (threads[at] is PdfReference kept)
                {
                    _threads.Add(kept);
                }
            }

            return;
        }

        var copier = part.Copier;
        var visited = new HashSet<PdfObjectId>();

        for (var at = 0; at < threads.Count; at++)
        {
            copier.Check();

            if (threads[at] is not PdfReference reference || !copier.OfSource(reference) || !visited.Add(reference.Id) ||
                copier.Read(reference.Id) is not PdfDictionary thread)
            {
                continue;
            }

            var (beads, kept) = Beads(copier, thread);

            if (kept.Count == 0)
            {
                output.Report(
                    PdfOperationCode.ThreadShortened,
                    "No bead of an article lay on a page copied: the article was left out.",
                    part.Source.Reported,
                    id: reference.Id);
                continue;
            }

            _threads.Add(PdfObjectCopier.Own(Write(part, output, thread, kept)));

            if (kept.Count < beads)
            {
                output.Report(
                    PdfOperationCode.ThreadShortened,
                    string.Create(CultureInfo.InvariantCulture, $"{beads - kept.Count} bead(s) of an article lay on pages not copied: they were cut from it."),
                    part.Source.Reported,
                    id: reference.Id);
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_threads.Count > 0)
        {
            output.Catalog.Set(Threads, _threads);
        }
    }

    /// <summary>
    /// Walks an article's beads from its first, each once: how many there are, and those on a page copied, with the page's
    /// number in the output.
    /// </summary>
    private static (int Beads, List<(PdfDictionary Bead, PdfObjectId Page)> Kept) Beads(PdfObjectCopier copier, PdfDictionary thread)
    {
        var count = 0;
        var kept = new List<(PdfDictionary, PdfObjectId)>();
        var seen = new HashSet<PdfObjectId>();
        var next = thread.GetRaw(F) as PdfReference;

        while (next is not null && copier.OfSource(next) && seen.Add(next.Id) && copier.Read(next.Id) is PdfDictionary bead)
        {
            copier.Check();
            count++;

            if (bead.GetRaw(P) is PdfReference page && copier.TryMapPage(page, out var mapped))
            {
                kept.Add((bead, mapped));
            }

            next = bead.GetRaw(PdfName.N) as PdfReference;
        }

        return (count, kept);
    }

    /// <summary>Writes an article and the beads kept, in a ring of their own: the article's number in the output.</summary>
    private static PdfObjectId Write(in CatalogPart part, CatalogOutput output, PdfDictionary thread, List<(PdfDictionary Bead, PdfObjectId Page)> kept)
    {
        var writer = output.Writer;
        var copier = part.Copier;
        var target = writer.Reserve();
        var targets = new PdfObjectId[kept.Count];

        for (var i = 0; i < targets.Length; i++)
        {
            targets[i] = writer.Reserve();
        }

        for (var i = 0; i < targets.Length; i++)
        {
            var (source, page) = kept[i];
            var bead = new PdfDictionary(6);
            bead.Set(PdfName.Type, Bead);

            if (i == 0)
            {
                bead.Set(T, PdfObjectCopier.Own(target));
            }

            bead.Set(PdfName.N, PdfObjectCopier.Own(targets[(i + 1) % targets.Length]));
            bead.Set(V, PdfObjectCopier.Own(targets[(i - 1 + targets.Length) % targets.Length]));
            bead.Set(P, PdfObjectCopier.Own(page));

            if (source.GetRaw(R) is { } rectangle && copier.Carry(rectangle, part.Buffer) is not PdfNull and var carried)
            {
                bead.Set(R, carried);
            }

            writer.WriteObject(targets[i], bead, copier, output.ObjectStreams);
        }

        var article = new PdfDictionary(thread.Count);

        foreach (var (key, value) in thread)
        {
            if (key != F && copier.Carry(value, part.Buffer) is not PdfNull and var carried)
            {
                article.Set(key, carried);
            }
        }

        article.Set(F, PdfObjectCopier.Own(targets[0]));
        writer.WriteObject(target, article, copier, output.ObjectStreams);
        return target;
    }
}
