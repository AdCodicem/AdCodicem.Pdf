using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages a repair attaches again at the page tree root's end (ADR 62), held in a change set as their object numbers
/// rather than as a copy of each (#849): the save writes each page as it comes to it, its <c>/Parent</c> the root, the
/// attributes it inherited written into it, the references to nothing its array of content streams held left out (#851), and
/// the root's <c>/Kids</c> followed by a reference to each.
/// </summary>
/// <remarks>
/// <para>
/// Its memory is two arrays of identifiers, eight bytes each a page, the numbers of the pages whose array of content streams
/// held a reference to nothing, four bytes each, and what <see cref="IPageAttachment"/> keeps — never a
/// page: a page is read from the file when it is written, put together in a dictionary the writers take empty for each,
/// and let go for a new one when its room far exceeds the page (<see cref="Written"/>, <see cref="PageScratch"/>), so that
/// what a save holds of the pages follows the heaviest of them, not their number, and each page costs what it holds.
/// </para>
/// <para>
/// The pages are those of the file that nothing else in the change set records: an edit recorded under a page's number, by
/// <see cref="PdfDocument.SetObject"/> or another remedy, is what is written under it, as for any number the change set
/// holds. The root is the dictionary the change set records under <see cref="Parent"/>'s number, its <c>/Kids</c> the
/// array <see cref="Kids"/>, which a writer continues with <see cref="Attached"/> (<see cref="IO.PdfWriter.ContinueArray"/>).
/// <see cref="PdfDocument.GetObject(PdfObjectId)"/> reads both as written, each read a new copy that the change set does not
/// hold: a change made to one is kept only by recording it with <see cref="PdfDocument.SetObject"/>, which then writes it in
/// place of the page.
/// </para>
/// </remarks>
internal sealed class PageReattachment
{
    /// <summary>Every page attached, in the order of the file: the references the root's <c>/Kids</c> ends with.</summary>
    private readonly PdfObjectId[] _attached;

    /// <summary>The pages written from the file as they are attached, by object number: those no other edit records.</summary>
    private readonly PdfObjectId[] _rewritten;

    /// <summary>The pages of <see cref="_rewritten"/> whose <c>/Contents</c> array holds a reference to nothing, by number.</summary>
    private readonly int[] _leftOut;

    private readonly IPageAttachment _attachment;

    /// <summary>The dictionary each page is written through, taken empty for each (<see cref="Written"/>).</summary>
    private readonly PageScratch _scratch = new();

    /// <summary>Initializes the pages attached under <paramref name="parent"/>.</summary>
    /// <param name="parent">The reference to the page tree root, as the document resolves it: each page's new <c>/Parent</c>.</param>
    /// <param name="root">The root's dictionary as the change set records it.</param>
    /// <param name="kids">The root's <c>/Kids</c>, which the pages attached continue.</param>
    /// <param name="attached">Every page attached, in the order of the file.</param>
    /// <param name="rewritten">The pages written from the file, ordered by number, each of <paramref name="attached"/>.</param>
    /// <param name="leftOut">
    /// The numbers, ascending, of the pages of <paramref name="rewritten"/> whose <c>/Contents</c> is an array holding a reference
    /// to nothing, which each is written without.
    /// </param>
    /// <param name="attachment">What gives each page the attributes its own parents gave it, and leaves its references to nothing out.</param>
    /// <param name="firstUtf8">
    /// The first page of <paramref name="rewritten"/>, by number, that written holds a UTF-8 text string, which a save's
    /// version follows; null for none.
    /// </param>
    public PageReattachment(
        PdfReference parent, PdfDictionary root, PdfArray kids, PdfObjectId[] attached, PdfObjectId[] rewritten, int[] leftOut, IPageAttachment attachment,
        PdfObjectId? firstUtf8)
    {
        Parent = parent;
        Root = root;
        Kids = kids;
        _attached = attached;
        _rewritten = rewritten;
        _leftOut = leftOut;
        _attachment = attachment;
        FirstUtf8 = firstUtf8;
    }

    /// <summary>Gets the reference to the page tree root, which each page is written naming as its <c>/Parent</c>.</summary>
    public PdfReference Parent { get; }

    /// <summary>Gets the root's dictionary as the change set records it.</summary>
    public PdfDictionary Root { get; }

    /// <summary>Gets the root's <c>/Kids</c> as recorded, which the writers continue with <see cref="Attached"/>.</summary>
    public PdfArray Kids { get; }

    /// <summary>Gets every page attached, in the order of the file.</summary>
    public ReadOnlyMemory<PdfObjectId> Attached => _attached;

    /// <summary>Gets the pages written from the file, ordered by number.</summary>
    public ReadOnlySpan<PdfObjectId> Rewritten => _rewritten;

    /// <summary>Gets the highest number of <see cref="Rewritten"/>; 0 for none.</summary>
    public int HighestNumber => _rewritten.Length == 0 ? 0 : _rewritten[^1].Number;

    /// <summary>
    /// Gets the first page written from the file, by number, whose dictionary as written holds a UTF-8 text string; null for
    /// none. A save's version is worked out from it as from the change set's other objects (<see cref="PdfVersionRequirements"/>).
    /// </summary>
    public PdfObjectId? FirstUtf8 { get; }

    /// <summary>Whether the page of number <paramref name="number"/> is written from the file as it is attached.</summary>
    public bool Rewrites(int number)
    {
        var low = 0;
        var high = _rewritten.Length - 1;

        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var found = _rewritten[middle].Number;

            if (found == number)
            {
                return true;
            }

            if (found < number)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives <paramref name="page"/>, object <paramref name="number"/> as the file holds it, as the save writes it: its entries
    /// in their order, its <c>/Contents</c> array without the references to nothing it held, the attributes it inherited that
    /// it lacks after them, and <see cref="Parent"/> as its <c>/Parent</c>. The dictionary is the one each call fills again,
    /// valid until the next.
    /// </summary>
    public PdfDictionary Written(int number, PdfDictionary page)
    {
        var written = _scratch.Take(Room(page));
        Fill(number, page, written);
        return written;
    }

    /// <summary>Gives <paramref name="page"/> as <see cref="Written"/> does, into a new dictionary of its own.</summary>
    public PdfDictionary Copy(int number, PdfDictionary page)
    {
        var copy = new PdfDictionary(Room(page));
        Fill(number, page, copy);
        return copy;
    }

    /// <summary>The entries <paramref name="page"/> takes as written: its own, an inherited attribute of each kind, and a parent.</summary>
    public static int Room(PdfDictionary page) => page.Count + 5;

    /// <summary>
    /// Gives the value object <paramref name="number"/> is written with, where it is one the repair reserved for a value a
    /// node gives that weighs — read from that node, never held —; null for any other number, which is written as recorded.
    /// </summary>
    public PdfObject? Shared(int number) => _attachment.Shared(number);

    /// <summary>Gives the root as the save writes it, a new dictionary whose <c>/Kids</c> holds a reference to each page attached.</summary>
    public PdfDictionary ExpandedRoot()
    {
        var root = new PdfDictionary(Root.Count);
        var kids = new PdfArray(Kids.Count + _attached.Length);

        foreach (var kid in Kids)
        {
            kids.Add(kid);
        }

        foreach (var id in _attached)
        {
            kids.Add(new PdfReference(id, Parent.Source));
        }

        foreach (var (key, value) in Root)
        {
            root.Set(key, ReferenceEquals(value, Kids) ? kids : value);
        }

        return root;
    }

    private void Fill(int number, PdfDictionary page, PdfDictionary written)
    {
        foreach (var (key, value) in page)
        {
            written.Set(key, value);
        }

        if (Array.BinarySearch(_leftOut, number) >= 0 && page.GetRaw(PdfName.Contents) is PdfArray contents)
        {
            written.Set(PdfName.Contents, _attachment.LeaveOut(contents));
        }

        _attachment.Give(page, written);
        written.Set(PdfName.Parent, Parent);
    }
}
