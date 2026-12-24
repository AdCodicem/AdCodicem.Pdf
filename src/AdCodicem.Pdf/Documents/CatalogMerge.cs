using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The merge of one family of catalog keys into the catalog of a document made of parts (M06, *Catalog structures*): one
/// row, or a few, of the milestone's table, each under its written policy.
/// </summary>
/// <remarks>
/// <para>
/// A merge is built for one write, so it may hold the options it was given and what it collects from each part. The
/// assembly (<see cref="CatalogAssembly"/>) calls it in six phases: <see cref="Analyze"/> for every part before a page is
/// copied; then, part by part, <see cref="Prepare"/> once the part's copier is built and before its pages are copied,
/// <see cref="Collect"/> once they are, its copier still open, and <see cref="Complete"/> once every merge collected the
/// part; <see cref="Write"/> once, after the last part, when it sets its keys on the output's catalog; and
/// <see cref="Finish"/> once every merge has written, for a merge whose keys depend on what the others wrote.
/// </para>
/// <para>
/// Every key of a part's catalog — and of its <c>/Names</c> — that no merge owns is left out and reported by the assembly:
/// a merge owns a key only when it carries it, merges it or reports what it drops of it.
/// </para>
/// </remarks>
internal abstract class CatalogMerge
{
    /// <summary>Gets a value indicating whether the merge carries the catalog's <paramref name="key"/>.</summary>
    public abstract bool Owns(PdfName key);

    /// <summary>Gets a value indicating whether the merge carries <paramref name="key"/> of the catalog's <c>/Names</c>.</summary>
    public virtual bool OwnsName(PdfName key) => false;

    /// <summary>
    /// Whether an unpacking has nothing left to carry of <paramref name="part"/>, a file an earlier part gave: a list of the
    /// catalog is carried once, where each member that names the file would add it again whole.
    /// </summary>
    public virtual bool Repeats(in CatalogSource part) => false;

    /// <summary>Reads what the merge needs of <paramref name="part"/> before any page is copied: every part is open.</summary>
    public virtual void Analyze(in CatalogSource part, CatalogOutput output)
    {
    }

    /// <summary>
    /// Readies the copy of <paramref name="part"/>'s pages, its copier built and no page of it copied yet: every part was
    /// analyzed.
    /// </summary>
    public virtual void Prepare(in CatalogPart part, CatalogOutput output)
    {
    }

    /// <summary>Carries what the merge keeps of <paramref name="part"/>, its pages copied and its copier open.</summary>
    public virtual void Collect(in CatalogPart part, CatalogOutput output)
    {
    }

    /// <summary>
    /// Carries what the merge keeps of <paramref name="part"/> as <see cref="Collect"/> does, in steps: a merge that writes a
    /// large tree of the part — its outline — writes it a piece a step. By default, <see cref="Collect"/> in one.
    /// </summary>
    /// <returns>A step after each piece written, where the caller settles the copier's streams and flushes the writer.</returns>
    public virtual IEnumerable<bool> Collecting(CatalogPart part, CatalogOutput output)
    {
        Collect(part, output);
        return [];
    }

    /// <summary>
    /// Completes <paramref name="part"/> once every merge collected it, its copier still open: for what must follow every copy
    /// the part's merges make — the logical structure, whose parent tree holds a key for each object copied that has one.
    /// </summary>
    /// <returns>
    /// A step each time the merge has written an object of some size: the caller settles the copier's streams and, writing
    /// asynchronously, gives the stream what the writer holds, so that the buffer does not grow with the part's structure.
    /// </returns>
    public virtual IEnumerable<bool> Complete(CatalogPart part, CatalogOutput output) => [];

    /// <summary>
    /// Lets go of what the merge held of <paramref name="part"/> to copy it, once its copier wrote its last object: what the
    /// merge keeps past the part is only what the parts after it and the output's catalog need.
    /// </summary>
    public virtual void Release(in CatalogPart part)
    {
    }

    /// <summary>Sets the merge's keys on <see cref="CatalogOutput.Catalog"/> or <see cref="CatalogOutput.Names"/>, after every part.</summary>
    public virtual void Write(CatalogOutput output)
    {
    }

    /// <summary>
    /// Sets the merge's keys as <see cref="Write"/> does, in steps: a merge that writes a large tree of the output — the parent
    /// tree, the identifier tree — writes it a node a step. By default, <see cref="Write"/> in one.
    /// </summary>
    /// <returns>A step after each node written, where the caller writing asynchronously flushes the writer.</returns>
    public virtual IEnumerable<bool> Writing(CatalogOutput output)
    {
        Write(output);
        return [];
    }

    /// <summary>
    /// Sets the merge's keys that depend on the rest of the output's catalog, once every merge has written: the
    /// conformance claims, which hold only while the structure and the output intents the others wrote allow them.
    /// </summary>
    public virtual void Finish(CatalogOutput output)
    {
    }
}
