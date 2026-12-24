using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' document-level files (M06, *Catalog structures*): the <c>/EmbeddedFiles</c> name trees into one, a key
/// held already renamed and the file's names untouched, and the catalogs' <c>/AF</c> arrays unioned.
/// </summary>
/// <remarks>
/// <para>
/// Every part's tree is read before a page is copied, so that a key renamed lands on no key any part holds; the keys are given
/// in part order, so that the first part's keep themselves, whatever the base. Keys are compared as the text they read as, as the
/// attachments and readers such as qpdf compare them: <c>MathML.xml</c> in UTF-16BE, as Acrobat writes it, and in
/// PDFDocEncoding are one key. One held already takes the first free suffix, <c>~2</c>, <c>~3</c>, that no part holds, written
/// in the key's own encoding (<see cref="NameKeys"/>), as every merged name tree's. A key that had to be renamed is reported
/// (<see cref="PdfOperationCode.AttachmentKeyRenamed"/>); the file specification, carried as it is, keeps its <c>/UF</c> and
/// <c>/F</c>. The tree is written anew, balanced, its keys sorted (<see cref="NameTreeWriter"/>).
/// </para>
/// <para>
/// The files are carried in the shared context: one file specification a part's tree and its <c>/AF</c> both name is one
/// object of the output, and two parts' identical files are written once. More than one part with document-level
/// associated files is reported (<see cref="PdfOperationCode.AssociatedFilesCombined"/>): a consumer such as Factur-X
/// expects one.
/// </para>
/// <para>
/// A part's tree is read as its attachments list it (<see cref="PdfAttachmentCollection.Tree"/>): a key met again keeps the
/// value first met, the others reported among the part's diagnostics.
/// </para>
/// <para>
/// A part whose catalog has a <c>/Collection</c> is a portfolio, whose files are its members: they are the portfolio's
/// merge's to report, and its tree is not carried here — but for the document pages are inserted into (#1038), which keeps
/// its portfolio, members included.
/// </para>
/// </remarks>
/// <param name="documentFiles">
/// Whether the files attached to the parts as a whole are carried; false leaves them out, but for one a page copied holds too,
/// which stays associated, and those <see cref="Add"/> gives.
/// </param>
internal sealed class AttachmentsMerge(bool documentFiles) : CatalogMerge
{
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName Collection = PdfName.Get("Collection");
    private static readonly PdfName EmbeddedFiles = PdfName.Get("EmbeddedFiles");

    /// <summary>Each part's tree, as read before any page is copied, by part index.</summary>
    private readonly Dictionary<int, List<(PdfString Key, PdfObject Value)>?> _trees = new(SeededComparer.Instance);

    /// <summary>
    /// The entries carried, each with its part, in the order they came: a part's tree in its order, the entries added in theirs.
    /// </summary>
    private readonly List<(int Part, int? Reported, bool Added, PdfString Key, PdfObject Value)> _entries = [];

    /// <summary>Every key a part's tree holds, or an entry added names, as text.</summary>
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);

    private readonly PdfArray _associated = new();
    private readonly HashSet<PdfObjectId> _associatedIds = [];
    private int _associatedParts;

    /// <summary>The first original of a signed part attached: its key, and the part a report names.</summary>
    private (PdfString Key, int? Reported)? _original;

    /// <summary>Gets a value indicating whether the output's tree of embedded files has an entry, once every part is collected.</summary>
    public bool HoldsFiles => _entries.Count > 0;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == AF;

    /// <inheritdoc/>
    public override bool Repeats(in CatalogSource part) => !part.IsOrigin;

    /// <inheritdoc/>
    public override bool OwnsName(PdfName key) => key == EmbeddedFiles;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (!documentFiles)
        {
            return;
        }

        if (part.Catalog.GetArray(AF) is { Count: > 0 } && !IsCover(part, output))
        {
            _associatedParts++;
        }

        // A portfolio's members stay where they are in the document pages are inserted into, which keeps its /Collection.
        if (part.Catalog.ContainsKey(Collection) && !part.InPlace)
        {
            return;
        }

        // Read as the document's attachments read it: a key met again keeps its first value, what is left out reported.
        var tree = part.Document.Attachments.Tree(part.Catalog);

        foreach (var (key, _) in tree)
        {
            _ = _held.Add(key.ToText());
        }

        // A part opened again for its copy reads its tree again then: the values read here lead into a document closed.
        _trees.Add(part.Index, part.Reopened ? null : tree);
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;

        if (_trees.Remove(source.Index, out var analyzed))
        {
            var tree = analyzed ?? source.Document.Attachments.Tree(source.Catalog);

            foreach (var (key, value) in tree)
            {
                if (part.Copier.Carry(value, part.Buffer, shared: true) is not PdfNull and var carried)
                {
                    _entries.Add((source.Index, source.Reported, false, key, carried));
                }
            }
        }

        if (source.Catalog.GetArray(AF) is not { } associated || IsCover(source, output))
        {
            return;
        }

        for (var i = 0; i < associated.Count; i++)
        {
            part.Copier.Check();

            if (associated.Resolved(i) is not PdfDictionary)
            {
                continue;
            }

            // A file a page holds, as a FileAttachment annotation does, is copied with its page: PDF/A asks that it stay associated.
            if (!documentFiles && !(associated[i] is PdfReference held && part.Copier.Copied(held.Id)))
            {
                continue;
            }

            var carried = part.Copier.Carry(associated[i], part.Buffer, shared: true);

            if (carried is PdfReference reference ? _associatedIds.Add(reference.Id) : carried is PdfDictionary)
            {
                _associated.Add(carried);
            }
        }
    }

    /// <summary>
    /// Adds a file specification the output holds already to the tree, under <paramref name="key"/>, ranked after the keys of
    /// part <paramref name="part"/>'s tree: renamed and reported as theirs are when it collides. Called before this merge
    /// writes, as the parts are copied: the signed-part policy lists so each original it attaches.
    /// </summary>
    /// <param name="part">The part the file belongs to, counted from 0.</param>
    /// <param name="key">The key the file is to be held under.</param>
    /// <param name="fileSpecification">The file specification, an object of the output.</param>
    /// <param name="reported">The part a report entry names: none where the document has one.</param>
    public void Add(int part, PdfString key, PdfObjectId fileSpecification, int? reported = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        _ = _held.Add(key.ToText());
        _entries.Add((part, reported, true, key, PdfObjectCopier.Own(fileSpecification)));
    }

    /// <summary>
    /// Adds the original file of a signed part to the tree, as <see cref="Add"/> does, and keeps the first, which a claim of
    /// PDF/A is judged on (<see cref="OriginalsBreak"/>).
    /// </summary>
    /// <param name="part">The part the file is the original of, counted from 0.</param>
    /// <param name="key">The key the file is to be held under.</param>
    /// <param name="fileSpecification">The file specification, an object of the output.</param>
    /// <param name="reported">The part a report entry names: none where the document has one.</param>
    public void AddOriginal(int part, PdfString key, PdfObjectId fileSpecification, int? reported)
    {
        Add(part, key, fileSpecification, reported);
        _original ??= (key, reported);
    }

    /// <summary>
    /// Gives why the originals attached break a claim of PDF/A part <paramref name="part"/>, level <paramref name="level"/>,
    /// and the part whose original does; null where they do not.
    /// </summary>
    /// <remarks>
    /// That the part claims PDF/A too does not make its file PDF/A: a byte after its end breaks the claim, and the copy of its
    /// pages mends it, where the original attached keeps it. What the parts and levels that admit any file ask of it,
    /// <see cref="PartSignaturePolicy"/> writes: its media type, its names, its relationship, and the page that names it.
    /// </remarks>
    public (string Reason, int? Part)? OriginalsBreak(int part, string? level) =>
        _original is { } original && NotAdmitted(part, level) is { } reason
            ? ($"{original.Key.ToText()}, the original file of a signed part, is attached to the output, and {reason}", original.Reported)
            : null;

    /// <summary>
    /// Gives why PDF/A part <paramref name="part"/>, level <paramref name="level"/>, does not admit an embedded file of which
    /// nothing is known; null where it admits any.
    /// </summary>
    public static string? NotAdmitted(int part, string? level) => part switch
    {
        1 => "PDF/A-1 forbids embedded files",
        2 => "PDF/A-2 admits an embedded file only where it is itself PDF/A, which is not known of it",
        4 when level is not ("E" or "F") => "PDF/A-4 admits an embedded file only where it is itself PDF/A, which is not known of it",
        _ => null,
    };

    /// <summary>
    /// Adds a file specification the output holds already, a file of the document itself, to the tree under
    /// <paramref name="key"/>, ranked after every part's, and to the catalog's <c>/AF</c>.
    /// </summary>
    public void Associate(PdfString key, PdfObjectId fileSpecification)
    {
        Add(int.MaxValue, key, fileSpecification);
        _associated.Add(PdfObjectCopier.Own(fileSpecification));
    }

    /// <summary>Whether <paramref name="part"/> is the pages of a portfolio unpacked, whose files are attached one by one.</summary>
    private static bool IsCover(in CatalogSource part, CatalogOutput output) => output.Settings.Unpacking?.Covers.Contains(part.Index) == true;

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_associated.Count > 0)
        {
            output.Catalog.Set(AF, _associated);
        }

        if (_associatedParts > 1)
        {
            output.ReportWhole(
                PdfOperationCode.AssociatedFilesCombined,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_associatedParts} parts have document-level associated files: the catalog's /AF lists them all, where a consumer such as Factur-X expects one."));
        }

        if (_entries.Count == 0)
        {
            return;
        }

        // The keys are given in part order, whatever the base; within a part, its tree's in their order, then those added.
        var ordered = _entries.ToArray();
        var positions = new int[ordered.Length];

        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = i;
        }

        Array.Sort(positions, (left, right) =>
        {
            var byPart = ordered[left].Part.CompareTo(ordered[right].Part);
            var byOrigin = ordered[left].Added.CompareTo(ordered[right].Added);
            return byPart != 0 ? byPart : byOrigin != 0 ? byOrigin : left.CompareTo(right);
        });

        var keys = new NameKeys(_held);
        var pairs = new List<(PdfString Key, PdfObject Value)>(ordered.Length);

        foreach (var position in positions)
        {
            var (_, reported, _, key, value) = ordered[position];
            var text = key.ToText();
            var given = keys.Give(key, text);
            pairs.Add((given, value));

            if (!ReferenceEquals(given, key))
            {
                output.Report(
                    PdfOperationCode.AttachmentKeyRenamed,
                    $"The embedded file key {text} is held already: the file is held under {given.ToText()}, its names untouched.",
                    reported);
            }
        }

        NameTreeWriter.Sort(pairs);
        var root = NameTreeWriter.Write(output.Writer, pairs, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        output.Names.Set(EmbeddedFiles, PdfObjectCopier.Own(root));
    }
}
