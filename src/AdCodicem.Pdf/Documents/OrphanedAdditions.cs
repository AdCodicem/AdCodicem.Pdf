using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Takes out of a document's change set the objects added there that an edit let go and nothing else reaches (#958): an
/// incremental update writes every object the change set holds (ADR 59), so that an object added, then let go by a later edit
/// of the same session, would be written — its bytes readable by anyone who parses the revision, the caller's file among
/// them —, where a full rewrite, which writes what the trailer reaches, leaves it out.
/// </summary>
/// <remarks>
/// <para>
/// An object added is numbered above every number the file names (<see cref="PdfDocument.AddObject"/>): only a value the
/// change set holds, or the trailer's <c>/Info</c> it records, can refer to it. The walk starts from the values the edit let
/// go — an entry taken out of a name tree, an array or a dictionary, the root of a tree written anew — and takes each object
/// added they reach, then each one those reach; it then walks every other value the change set holds for references to
/// them, and keeps what one reaches, with what that reaches in turn. The rest is removed
/// (<see cref="PdfDocument.RemoveObject"/>): an update lists its number free and writes none of its bytes, and no later save
/// reads the content it held.
/// </para>
/// <para>
/// Nothing is read from the file: every value walked is held in memory, the caller's or the library's. Each value's direct
/// containers are walked once, with an explicit stack (<see cref="ContainerWalk"/>), so that a value a caller made hold
/// itself ends; references are followed only to the objects the change set records as added, each taken once. The walk of
/// the other values runs only when the edit let go an object added, and costs the size of the change set.
/// </para>
/// </remarks>
internal static class OrphanedAdditions
{
    /// <summary>
    /// Removes from <paramref name="document"/>'s change set each object added there that a value of
    /// <paramref name="letGo"/> reaches and no other value the change set holds does; empties <paramref name="letGo"/>.
    /// </summary>
    /// <param name="document">The document edited.</param>
    /// <param name="letGo">The values the edit took out of the document: references, or containers holding them.</param>
    public static void Withdraw(PdfDocument document, List<PdfObject> letGo)
    {
        if (letGo.Count == 0 || document.Changes is not { } changes)
        {
            letGo.Clear();
            return;
        }

        var walk = new ContainerWalk();
        var found = new List<PdfObjectId>();
        var orphans = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObjectId>();

        foreach (var value in letGo)
        {
            References(walk, value, found);
        }

        letGo.Clear();
        Take(changes, found, orphans, pending);

        // Every object added that what was let go reaches, through the objects added it reaches.
        while (pending.TryPop(out var id))
        {
            References(walk, changes.TryGet(id.Number, out var change) ? change.Value : null, found);
            Take(changes, found, orphans, pending);
        }

        if (orphans.Count == 0)
        {
            return;
        }

        // What another value reaches stays, and so does what that reaches.
        var reached = new HashSet<PdfObjectId>();

        foreach (var change in changes.Recorded)
        {
            if (change.Kind != PdfChangeKind.Removed && !orphans.Contains(change.Id))
            {
                References(walk, change.Value, found);
            }
        }

        if (changes.Info is { } info)
        {
            found.Add(info.Id);
        }

        Keep(found, orphans, reached, pending);

        while (pending.TryPop(out var id))
        {
            References(walk, changes.TryGet(id.Number, out var change) ? change.Value : null, found);
            Keep(found, orphans, reached, pending);
        }

        foreach (var id in orphans)
        {
            if (!reached.Contains(id))
            {
                document.RemoveObject(id);
            }
        }
    }

    /// <summary>Adds to <paramref name="found"/> the identifier of each reference <paramref name="value"/> is or holds.</summary>
    private static void References(ContainerWalk walk, PdfObject? value, List<PdfObjectId> found)
    {
        switch (value)
        {
            case PdfReference reference:
                found.Add(reference.Id);
                return;
            case PdfStream stream:
                walk.Push(stream.Dictionary);
                break;
            case PdfDictionary or PdfArray:
                walk.Push(value);
                break;
            default:
                return;
        }

        while (walk.TryPop(out var container))
        {
            if (container is PdfDictionary dictionary)
            {
                foreach (var (_, entry) in dictionary)
                {
                    Visit(walk, entry, found);
                }
            }
            else
            {
                foreach (var item in (PdfArray)container)
                {
                    Visit(walk, item, found);
                }
            }
        }

        walk.End();

        static void Visit(ContainerWalk walk, PdfObject entry, List<PdfObjectId> found)
        {
            if (entry is PdfReference reference)
            {
                found.Add(reference.Id);
            }
            else
            {
                // A direct stream, which only the caller's value holds, is walked by its dictionary.
                walk.Push(entry is PdfStream stream ? stream.Dictionary : entry);
            }
        }
    }

    /// <summary>Takes each object of <paramref name="found"/> the change set records as added, not taken yet; empties it.</summary>
    private static void Take(PdfChangeSet changes, List<PdfObjectId> found, HashSet<PdfObjectId> orphans, Stack<PdfObjectId> pending)
    {
        foreach (var id in found)
        {
            if (changes.TryGet(id.Number, out var change) && change.Kind == PdfChangeKind.Added && change.Id == id && orphans.Add(id))
            {
                pending.Push(id);
            }
        }

        found.Clear();
    }

    /// <summary>Marks reached each object of <paramref name="found"/> among <paramref name="orphans"/>, not marked yet; empties it.</summary>
    private static void Keep(List<PdfObjectId> found, HashSet<PdfObjectId> orphans, HashSet<PdfObjectId> reached, Stack<PdfObjectId> pending)
    {
        foreach (var id in found)
        {
            if (orphans.Contains(id) && reached.Add(id))
            {
                pending.Push(id);
            }
        }

        found.Clear();
    }
}
