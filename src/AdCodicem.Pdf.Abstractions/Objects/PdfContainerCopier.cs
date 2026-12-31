namespace AdCodicem.Pdf.Objects;

/// <summary>
/// Copies a dictionary's or an array's direct content into writable containers, for <see cref="PdfDictionary.Clone"/> and
/// <see cref="PdfArray.Clone"/>, and words the refusal a read-only container gives (ADR 59).
/// </summary>
/// <remarks>
/// The copy follows the containers with a work list of its own, never by recursion: an object read under a raised
/// <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/> may nest deeper than a thread's stack. Each container is copied
/// once, remembered by identity, so that one held twice is held twice by the copy and one a caller made hold itself is
/// copied as a copy that holds itself, rather than followed forever. Not a hot path: it allocates the copy, the memory of
/// what it copied and its work list.
/// </remarks>
internal static class PdfContainerCopier
{
    /// <summary>Words the refusal a change to a read-only <paramref name="kind"/> meets, naming the way to make the change.</summary>
    public static string ReadOnlyMessage(string kind) =>
        $"This {kind} was read from a document and is read-only: take a writable copy with Clone(), change it, and record "
        + "the object it belongs to with PdfDocument.SetObject.";

    /// <summary>
    /// The refusal a change to a document's trailer meets: no object holds it, and of its entries only <c>/Info</c> is the
    /// caller's to change, through <see cref="Documents.IPdfDocument.SetInfo"/> and
    /// <see cref="Documents.IPdfDocument.RemoveInfo"/>; a save writes the others (#667).
    /// </summary>
    public const string TrailerReadOnlyMessage =
        "This trailer was read from a document and is read-only, and no object holds it: change its /Info with "
        + "PdfDocument.SetInfo or RemoveInfo; a save writes its other entries.";

    /// <summary>Copies <paramref name="root"/>, a dictionary or an array, and every container it holds directly.</summary>
    /// <param name="root">The container.</param>
    /// <param name="without">The key of the root's entry that is left out, and not gone through; null for none.</param>
    public static PdfObject Copy(PdfObject root, PdfName? without = null)
    {
        var copies = new Dictionary<PdfObject, PdfObject>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(PdfObject Source, PdfObject Copy)>();
        var copy = Start(root, copies, pending);

        while (pending.TryPop(out var item))
        {
            if (item.Source is PdfDictionary dictionary)
            {
                var target = (PdfDictionary)item.Copy;

                foreach (var (key, value) in dictionary)
                {
                    if (key == without && ReferenceEquals(dictionary, root))
                    {
                        continue;
                    }

                    target.Set(key, CopyOf(value, copies, pending));
                }
            }
            else
            {
                var target = (PdfArray)item.Copy;

                foreach (var value in (PdfArray)item.Source)
                {
                    target.Add(CopyOf(value, copies, pending));
                }
            }
        }

        return copy;
    }

    /// <summary>
    /// Gives what the copy holds in place of <paramref name="value"/>: the container's copy, made empty and filled later
    /// when it was not made before, or the value itself when it is no container.
    /// </summary>
    private static PdfObject CopyOf(PdfObject value, Dictionary<PdfObject, PdfObject> copies, Stack<(PdfObject, PdfObject)> pending) =>
        value is PdfDictionary or PdfArray
            ? copies.TryGetValue(value, out var made) ? made : Start(value, copies, pending)
            : value;

    /// <summary>Makes an empty writable copy of a container, remembers it, and leaves it to be filled.</summary>
    private static PdfObject Start(PdfObject source, Dictionary<PdfObject, PdfObject> copies, Stack<(PdfObject, PdfObject)> pending)
    {
        PdfObject copy = source is PdfDictionary dictionary
            ? new PdfDictionary(dictionary.Count) { IsCut = dictionary.IsCut }
            : new PdfArray(((PdfArray)source).Count) { IsCut = ((PdfArray)source).IsCut };
        copies.Add(source, copy);
        pending.Push((source, copy));
        return copy;
    }
}
