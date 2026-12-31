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
/// The editor — the code that calls this, the attachment collection — names the objects it added for its edits: only those
/// are taken, never an object the library's user added. An object added is numbered above every number the file names
/// (<see cref="PdfDocument.AddObject"/>): only a value the change set holds can refer to it — an information dictionary
/// set anew among them, which is an object added (<see cref="PdfDocument.SetInfo"/>). The walk starts from the values the
/// edit let go — an entry taken out of a name tree, an array or a dictionary, the root of a tree written anew — and takes
/// each of the editor's objects they reach, then each one those reach. It then walks every other value the change set
/// holds for references to them, and keeps what one reaches, with what that reaches in turn. The rest is removed (<see cref="PdfDocument.RemoveObject"/>): an update lists its number free
/// and writes none of its bytes, and no later save reads the content it held.
/// </para>
/// <para>
/// An object the edit released — the array of associated files of an annotation taken out, which the editor changed and nothing did since — keeps its
/// number: what its value reaches is let go too, and it keeps nothing unless another value reaches it. Where none does, it keeps its change, every other
/// edit made to it included, but the objects withdrawn are taken out of it by the editor. An object of the file the change set does not hold, which
/// nothing here reads, may still refer to it, and finds it so: what is kept whatever else is what the editor says the document still holds.
/// </para>
/// <para>
/// Nothing is read from the file: every value walked is held in memory, the user's or the library's. Each value's direct
/// containers are walked once, with an explicit stack (<see cref="ContainerWalk"/>), so that a value a user made hold
/// itself ends; references are followed only to the objects the change set records as added, and to those released, each
/// taken once. The walk of the other values runs only when what the edit let go, or released, reaches an object added, and
/// costs the size of the change set, and, for one released, of what the editor says the document holds, each part of it
/// given once.
/// </para>
/// </remarks>
internal static class OrphanedAdditions
{
    /// <summary>
    /// Removes from <paramref name="document"/>'s change set each object added there that a value of
    /// <paramref name="letGo"/> or of <paramref name="released"/> reaches and no other value the change set holds does, nor
    /// <paramref name="kept"/>, and takes them out of each object of <paramref name="released"/> none of those reaches;
    /// empties <paramref name="letGo"/>.
    /// </summary>
    /// <param name="document">The document edited.</param>
    /// <param name="letGo">The values the edit took out of the document: references, or containers holding them.</param>
    /// <param name="released">
    /// The objects the edit took out whose values the editor changed last: what they reach is let go, and they keep
    /// nothing unless another value reaches them. Emptied.
    /// </param>
    /// <param name="made">The objects the editor added for the edits withdrawn: no other object added is taken.</param>
    /// <param name="kept">Values that stay whatever else, walked only where <paramref name="released"/> names an object.</param>
    /// <param name="takeOut">
    /// Takes out of an object of <paramref name="released"/> nothing reaches the objects withdrawn it names, given as the
    /// second argument.
    /// </param>
    public static void Withdraw(
        PdfDocument document,
        List<PdfObject> letGo,
        List<PdfObjectId> released,
        HashSet<PdfObjectId> made,
        Func<List<PdfObject>> kept,
        Action<PdfObjectId, HashSet<PdfObjectId>> takeOut)
    {
        if ((letGo.Count == 0 && released.Count == 0) || document.Changes is not { } changes)
        {
            letGo.Clear();
            released.Clear();
            return;
        }

        var walk = new ContainerWalk();
        var found = new List<PdfObjectId>();
        var orphans = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObjectId>();
        var freed = new HashSet<PdfObjectId>(released);
        released.Clear();

        foreach (var value in letGo)
        {
            References(walk, value, found);
        }

        foreach (var id in freed)
        {
            References(walk, changes.TryGet(id.Number, out var change) ? change.Value : null, found);
        }

        letGo.Clear();
        Take(changes, found, made, orphans, pending);

        // Every object added that what was let go reaches, through the objects added it reaches.
        while (pending.TryPop(out var id))
        {
            References(walk, changes.TryGet(id.Number, out var change) ? change.Value : null, found);
            Take(changes, found, made, orphans, pending);
        }

        // Nothing to withdraw: a released object keeps its change whole.
        if (orphans.Count == 0)
        {
            return;
        }

        // What another value reaches stays, and so does what that reaches.
        var reached = new HashSet<PdfObjectId>();

        foreach (var change in changes.Recorded)
        {
            if (change.Kind != PdfChangeKind.Removed && !orphans.Contains(change.Id) && !freed.Contains(change.Id))
            {
                References(walk, change.Value, found);
            }
        }

        if (freed.Count > 0)
        {
            foreach (var value in kept())
            {
                References(walk, value, found);
            }
        }

        Keep(found, orphans, freed, reached, pending);

        while (pending.TryPop(out var id))
        {
            References(walk, changes.TryGet(id.Number, out var change) ? change.Value : null, found);
            Keep(found, orphans, freed, reached, pending);
        }

        var withdrawn = new HashSet<PdfObjectId>();

        foreach (var id in orphans)
        {
            if (!reached.Contains(id))
            {
                document.RemoveObject(id);
                _ = withdrawn.Add(id);
            }
        }

        // A released object nothing reaches keeps its change, but not the objects withdrawn it names.
        if (withdrawn.Count > 0)
        {
            foreach (var id in freed)
            {
                if (!reached.Contains(id))
                {
                    takeOut(id, withdrawn);
                }
            }
        }
    }

    /// <summary>Gives those of <paramref name="objects"/> that the changes of <paramref name="document"/> name once.</summary>
    /// <remarks>A caller may have given another object what an edit made for one: what is named again is not that one's to take back.</remarks>
    public static HashSet<PdfObjectId> NamedOnce(PdfDocument document, HashSet<PdfObjectId> objects)
    {
        var once = new HashSet<PdfObjectId>();

        if (objects.Count == 0 || document.Changes is not { } changes)
        {
            return once;
        }

        var walk = new ContainerWalk();
        var found = new List<PdfObjectId>();
        var again = new HashSet<PdfObjectId>();

        foreach (var change in changes.Recorded)
        {
            References(walk, change.Value, found);

            foreach (var id in found)
            {
                if (objects.Contains(id) && !once.Add(id))
                {
                    _ = again.Add(id);
                }
            }

            found.Clear();
        }

        once.ExceptWith(again);
        return once;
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

    /// <summary>
    /// Takes each object of <paramref name="found"/> the change set records as added, among <paramref name="made"/>, not taken
    /// yet; empties it.
    /// </summary>
    private static void Take(PdfChangeSet changes, List<PdfObjectId> found, HashSet<PdfObjectId> made, HashSet<PdfObjectId> orphans, Stack<PdfObjectId> pending)
    {
        foreach (var id in found)
        {
            if (changes.TryGet(id.Number, out var change) && change.Kind == PdfChangeKind.Added && made.Contains(id) && orphans.Add(id))
            {
                pending.Push(id);
            }
        }

        found.Clear();
    }

    /// <summary>
    /// Marks reached each object of <paramref name="found"/> among <paramref name="orphans"/> or <paramref name="freed"/>, not
    /// marked yet; empties it.
    /// </summary>
    private static void Keep(
        List<PdfObjectId> found, HashSet<PdfObjectId> orphans, HashSet<PdfObjectId> freed, HashSet<PdfObjectId> reached, Stack<PdfObjectId> pending)
    {
        foreach (var id in found)
        {
            if ((orphans.Contains(id) || freed.Contains(id)) && reached.Add(id))
            {
                pending.Push(id);
            }
        }

        found.Clear();
    }
}
