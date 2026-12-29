using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Adds to the pages a save writes what the change set says of them (<see cref="PdfChangeSet.PageEdits"/>): each page's content put
/// between a prefix and a suffix of ours, whatever the number of marks, and given resources of its own.
/// </summary>
/// <remarks>
/// <para>
/// One serves one save, full or incremental: it is given each page as the save comes to it, and keeps nothing of it but its
/// report. The streams the page had are named as they were, never read into the file written, so that a stream pages share
/// stays shared; the prefix and the suffix go with the page's dictionary, and are written after it.
/// </para>
/// <para>
/// The prefix saves the graphics state, draws the marks under the page, moves what follows as the page's geometry changed
/// (<see cref="PageTransform"/>), then saves the state once more for each the content restores without having saved it. The suffix ends what the content leaves open, restores as many states as the content leaves saved
/// and one more, and draws the marks over the page: in the state the page starts with, whatever the content set. Where the content is damaged, viewers
/// stop before the suffix: the marks over the page go in the prefix, after those under it.
/// </para>
/// </remarks>
internal sealed class PageEditWriter : IDisposable
{
    private static readonly PdfName FlateDecode = PdfName.Get("FlateDecode");

    private readonly PdfDocument _document;
    private readonly PdfWriter _writer;
    private readonly bool _grouped;

    /// <summary>Whether the document has a logical structure, which knows nothing of what is drawn.</summary>
    private readonly bool _tagged;
    private readonly PdfDiagnostics _diagnostics;
    private readonly IReadOnlyDictionary<int, PageEdit> _edits;

    /// <summary>The index in the document of each page added to, by the number of its object.</summary>
    private readonly Dictionary<int, int> _indexes;
    private readonly PageContentScan _contents;
    private readonly PageResources _resources;
    private readonly PageContentBuffer _buffer = new(compress: true);
    private readonly List<MarkFonts> _fonts = [];
    private readonly List<PdfOperationEntry> _entries = [];
    private readonly MarkForms _forms;
    private readonly MarkFields _fields;

    /// <summary>What judges what the callers draw by what the document claims, for each policy; null where it claims nothing.</summary>
    private readonly ClaimJudge? _refusing;
    private readonly ClaimJudge? _removing;

    /// <summary>What judges under a policy that takes claims out where the save cannot: it refuses.</summary>
    private readonly ClaimJudge? _held;

    /// <summary>How the fonts of the marks are embedded, for what the document claims.</summary>
    private readonly PdfGenerationOptions _embedding;

    private PageEditWriter(
        PdfDocument document, PdfWriter writer, IPdfReferenceMap map, bool grouped, int version, PdfDiagnostics diagnostics, Dictionary<int, int> indexes, PdfObjectId[] pages)
    {
        _document = document;
        _writer = writer;
        _grouped = grouped;
        _tagged = document.Catalog is { } catalog
            && (catalog.GetDictionary(PdfName.StructTreeRoot) is not null || catalog.GetDictionary(PdfName.MarkInfo).GetBoolean(PdfName.Get("Marked"), false));
        _diagnostics = diagnostics;
        _edits = document.Changes!.PageEdits;
        _indexes = indexes;
        Pages = pages;
        _contents = new PageContentScan(document.Reader, diagnostics);
        _resources = new PageResources(writer, document.Reader, map, grouped);
        _forms = new MarkForms(writer, map, grouped, version);
        _fields = new MarkFields(document, _entries, _resources);

        // A page whose geometry alone changed has nothing to judge.
        var found = Array.Exists(pages, page => _edits[page.Number].Marks is not PageEdit.NoMark) ? document.Claims.Read() : DocumentClaims.Found.None;
        _embedding = PdfGenerationOptions.Default with { Target = TargetOf(found.Claims) };

        if (found.Any)
        {
            _refusing = new ClaimJudge(found, PdfConformancePolicy.RefuseConformanceLoss);

            if (Draws(PdfConformancePolicy.RemoveBrokenClaims) && document.Claims.Late() is { } late)
            {
                (_removing, Late) = (new ClaimJudge(found, PdfConformancePolicy.RemoveBrokenClaims), late);
            }

            _held = new ClaimJudge(found, PdfConformancePolicy.RemoveBrokenClaims, isHeld: true);
        }
    }

    /// <summary>Gets the pages added to, ordered by number.</summary>
    public PdfObjectId[] Pages { get; }

    /// <summary>
    /// Gets the document's metadata where what a caller draws may break its claim: the save writes it once the pages are written, by what
    /// <see cref="Written"/> makes of it. Null where nothing may.
    /// </summary>
    public PdfObjectId? Late { get; }

    /// <summary>Gets whether what the pages drew has the metadata written without a claim.</summary>
    public bool ChangesLate => _removing?.HasBroken == true;

    /// <summary>Whether object <paramref name="number"/> is written once the pages are (<see cref="Late"/>).</summary>
    public bool IsLate(int number) => Late is { } late && late.Number == number;

    /// <summary>Gives what adds to the pages of <paramref name="document"/> in a save, or null where nothing does.</summary>
    /// <param name="document">The document saved, its index settled.</param>
    /// <param name="writer">What writes it.</param>
    /// <param name="map">What maps the references of the document's own objects.</param>
    /// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
    /// <param name="version">The version written, ten times its value.</param>
    /// <param name="diagnostics">The save's own.</param>
    public static PageEditWriter? For(PdfDocument document, PdfWriter writer, IPdfReferenceMap map, bool grouped, int version, PdfDiagnostics diagnostics)
    {
        if (document.Changes is not { PageEdits: { Count: > 0 } edits })
        {
            return null;
        }

        var list = document.Pages.Listed();
        var indexes = new Dictionary<int, int>(edits.Count, SeededComparer.Instance);
        var pages = new List<PdfObjectId>(edits.Count);

        for (var i = 0; i < list.Count; i++)
        {
            var id = list[i].Id;

            // The first place of a page the tree lists twice; none of one removed since.
            if (edits.ContainsKey(id.Number) && indexes.TryAdd(id.Number, i))
            {
                pages.Add(id);
            }
        }

        pages.Sort(static (left, right) => left.Number.CompareTo(right.Number));
        return new PageEditWriter(document, writer, map, grouped, version, diagnostics, indexes, [.. pages]);
    }

    /// <summary>Whether the page whose object <paramref name="number"/> numbers is added to.</summary>
    public bool Holds(int number) => _indexes.ContainsKey(number);

    /// <summary>
    /// Gives object <paramref name="number"/> as the save writes it: a page with what is added to it, any other object as it is.
    /// </summary>
    /// <param name="number">The object's number in the document.</param>
    /// <param name="value">The object, as the save would write it without what is added.</param>
    /// <exception cref="PdfLimitExceededException">
    /// The save copied more of the resources the pages share than its limit; or a limit was reached, and the document asked to throw there.
    /// </exception>
    public PdfObject Written(int number, PdfObject value)
    {
        if (IsLate(number) && ChangesLate)
        {
            // The save asked for it to be parsed as it began, and wrote the pages since. The metadata it plans is the library's own.
            var kept = _document.Claims.Without((PdfStream)value, _removing!) ?? throw new InvalidOperationException("The metadata no longer reads as it did when the save began.");
            _entries.AddRange(_removing!.Entries(left: false));
            return kept;
        }

        if (!_indexes.TryGetValue(number, out var index) || value is not PdfDictionary dictionary)
        {
            return value;
        }

        if (!_document.Reader.CountsReloads)
        {
            // Until the save ends: pages name again what others did, past what the reader keeps.
            _document.Reader.CountReloads();
        }

        var before = _document.Reader.ReloadingCost;
        var page = _document.Pages[(PdfPageIndex)index];
        var resources = page.Values.Resources;
        var marks = InOrder(_edits[number].Marks);
        var contents = dictionary.GetRaw(PdfName.Contents);
        var pieces = _contents.PiecesOf(contents);

        // Weighed with the resources, past whose limit the save stops: pages are gone through though their content is no longer read.
        var loaded = _document.Reader.ReloadingCost - before;

        if (marks.Length == 0 && pieces.Count == 0)
        {
            // A page that draws nothing, whose geometry changed: its boxes are written, and there is no content to move.
            return value;
        }

        if (contents is PdfReference && !(pieces.Count == 1 && ReferenceEquals(pieces[0], contents)))
        {
            // Pages may share the list, which each is given its own of.
            _resources.WeighList(pieces);
        }

        var found = pieces.Count > 0 ? _contents.Of(contents!) : new PageContentScan.Found(default, IsWhole: true, IsDamaged: false, []);
        var scope = _resources.Begin(resources, found.Taken, loaded);
        var written = new PdfArray(pieces.Count + 2);

        // The state the page starts with, kept for the marks over it.
        Repeat("q\n"u8, pieces.Count > 0 ? 1 : 0);
        Draw(marks, PdfMarkDepth.Under, page, scope);

        // Viewers stop at the damage, and show nothing drawn after it.
        var isPlacedUnder = found.IsDamaged && Array.Exists(marks, static put => put is PageEdit.PlacedMark { Mark.Depth: PdfMarkDepth.Over } or PageEdit.PlacedDrawing { Depth: PdfMarkDepth.Over });

        if (isPlacedUnder)
        {
            Draw(marks, PdfMarkDepth.Over, page, scope);
        }

        if (pieces.Count > 0)
        {
            // Before the states the content's unanswered Q restore, each of which then holds it, and after the marks under it.
            Move(_edits[number].Transform);
            found.Balance.WriteOpening(_buffer);
            written.Add(Stream());

            foreach (var piece in pieces)
            {
                written.Add(piece);
            }

            Close(found.Balance);
            Report((PdfPageIndex)index, found, isPlacedUnder);
        }

        if (!isPlacedUnder)
        {
            Draw(marks, PdfMarkDepth.Over, page, scope);
        }

        if (_tagged && Array.Exists(marks, static mark => mark is PageEdit.PlacedDrawing))
        {
            Add(PdfOperationCode.StampDrawingNotTagged, (PdfPageIndex)index, $"What was drawn on page {index} of this tagged document is an artifact: assistive technology passes over it.");
        }

        written.Add(Stream());

        var edited = new PdfDictionary(dictionary.Count + 2) { IsCut = dictionary.IsCut };

        foreach (var (key, entry) in dictionary)
        {
            edited.Set(key, entry);
        }

        edited.Set(PdfName.Contents, written);
        edited.Set(PdfName.Resources, _resources.Finish(resources, scope));
        return edited;
    }

    /// <summary>Writes what the pages share, once the last is written.</summary>
    public void Finish()
    {
        foreach (var fonts in _fonts)
        {
            fonts.Write(_grouped, _diagnostics);
        }
    }

    /// <summary>Gives <paramref name="edits"/>, the report of the document's edits, with what adding to the pages met, in their order.</summary>
    public PdfOperationReport Report(PdfOperationReport edits)
    {
        if (_entries.Count == 0)
        {
            return edits;
        }

        // A save writes the pages in an order of its own. What is said of the document comes first.
        return new PdfOperationReport(edits.Entries.Concat(_entries.OrderBy(static entry => entry.PageIndex?.Value ?? -1)));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _document.Reader.CountReloads(counting: false);
        _buffer.Dispose();

        foreach (var fonts in _fonts)
        {
            fonts.Dispose();
        }
    }

    /// <summary>Gives the marks in the order they were put on the page.</summary>
    private static PageEdit.PlacedMarks[] InOrder(PageEdit.PlacedMarks last)
    {
        var marks = new List<PageEdit.PlacedMarks>();

        while (true)
        {
            switch (last)
            {
                case PageEdit.PlacedMark mark:
                    marks.Add(mark);
                    last = mark.Before;
                    break;
                case PageEdit.PlacedDrawing drawing:
                    marks.Add(drawing);
                    last = drawing.Before;
                    break;
                case PageEdit.NoMark:
                    marks.Reverse();
                    return [.. marks];
            }
        }
    }

    private void Draw(PageEdit.PlacedMarks[] marks, PdfMarkDepth depth, PdfPage page, PdfResourceScope scope)
    {
        foreach (var put in marks)
        {
            switch (put)
            {
                case PageEdit.PlacedMark { Mark: var drawn } mark when drawn.Depth == depth:
                    _forms.LayoutOf(drawn, mark.Forms, FontsOf(mark.Fonts), JudgeOf(mark.Conformance)).Draw(page, _fields, new PdfContentWriter(_buffer, scope));
                    break;
                case PageEdit.PlacedDrawing drawing when drawing.Depth == depth:
                    MarkCanvas.Draw(drawing, page, FontsOf(drawing.Fonts), _buffer, scope, JudgeOf(drawing.Conformance));
                    break;
            }
        }
    }

    /// <summary>
    /// Gives what judges what is drawn under <paramref name="policy"/>. One that would remove a claim refuses where the save could not, the
    /// metadata having changed since the drawing was put on the page.
    /// </summary>
    private ClaimJudge? JudgeOf(PdfConformancePolicy policy) => policy == PdfConformancePolicy.RemoveBrokenClaims ? _removing ?? _held : _refusing;

    /// <summary>Gives whether a caller draws on a page under <paramref name="policy"/>.</summary>
    private bool Draws(PdfConformancePolicy policy)
    {
        PageEdit? last = null;

        foreach (var number in _indexes.Keys)
        {
            // Pages marked alike share one.
            if (ReferenceEquals(_edits[number], last))
            {
                continue;
            }

            last = _edits[number];

            foreach (var mark in InOrder(last.Marks))
            {
                if (mark is PageEdit.PlacedDrawing drawing ? drawing.Conformance == policy
                    : mark is PageEdit.PlacedMark placed && placed.Conformance == policy && PageEdit.Draws(placed.Mark))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Gives how fonts are embedded for <paramref name="claims"/>: with the glyphs each holds listed, as PDF/A-1 asks (ISO 19005-1, 6.3.5), and
    /// a box in place of a glyph a font lacks, as every later part and PDF/UA ask (ISO 19005-2, 6.2.11.8).
    /// </summary>
    private static ConformanceTarget TargetOf(ConformanceClaims claims) =>
        claims.PdfAPart == 1 ? ConformanceTarget.PdfA1b
        : claims.PdfAPart > 1 ? ConformanceTarget.PdfA2u
        : claims.PdfUAPart > 0 ? ConformanceTarget.PdfUA1
        : ConformanceTarget.None;

    private MarkFonts FontsOf(PdfFontRegistry registry)
    {
        foreach (var known in _fonts)
        {
            if (ReferenceEquals(known.Registry, registry))
            {
                return known;
            }
        }

        var fonts = new MarkFonts(registry, _writer, _embedding);
        _fonts.Add(fonts);
        return fonts;
    }

    /// <summary>
    /// Ends what the content leaves open, the last begun first: the marked content its text object began, the text object, which
    /// restores no state, the marked content around it, then the states.
    /// </summary>
    private void Close(PdfContentBalance balance)
    {
        // Content that ends in a token goes on in what follows it, where a viewer joins the streams with nothing between.
        Repeat("\n"u8, 1);
        balance.WriteClosing(_buffer);
        Repeat("Q\n"u8, 1);
    }

    /// <summary>Writes where the page's content goes, then the part of it that is drawn, in its own coordinates.</summary>
    private void Move(PageTransform transform)
    {
        if (transform.Matrix is var matrix && matrix != PageMatrix.Identity)
        {
            foreach (var scale in (ReadOnlySpan<double>)[matrix.A, matrix.B, matrix.C, matrix.D])
            {
                Number(ContentNumber.FormatScale(scale, _buffer.GetSpan(ContentNumber.MaxLength + 1)));
            }

            Coordinates(matrix.E, matrix.F);
            Repeat("cm\n"u8, 1);
        }

        if (transform.Clip is { } clip)
        {
            Coordinates(clip.Left, clip.Bottom, clip.Width, clip.Height);
            Repeat("re W n\n"u8, 1);
        }

        void Coordinates(params ReadOnlySpan<double> values)
        {
            foreach (var value in values)
            {
                Number(ContentNumber.Format(value, _buffer.GetSpan(ContentNumber.MaxLength + 1)));
            }
        }

        void Number(int length)
        {
            _buffer.GetSpan(ContentNumber.MaxLength + 1)[length] = (byte)' ';
            _buffer.Advance(length + 1);
        }
    }

    private void Repeat(ReadOnlySpan<byte> text, int count)
    {
        for (var i = 0; i < count; i++)
        {
            _buffer.Write(text);
        }
    }

    /// <summary>Gives what was written to the buffer since the last, as a stream the save writes with the page and lets go of.</summary>
    private PdfStream Stream()
    {
        // Read-only, as the reader's are: neither way of saving keeps such a stream past its turn.
        var dictionary = PdfDictionary.CreateReadOnly(1);
        dictionary.SetEntry(PdfName.Filter, FlateDecode);
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(_buffer.Finish().ToArray()));
        _buffer.Clear();
        return stream;
    }

    private void Report(PdfPageIndex index, PageContentScan.Found found, bool isPlacedUnder)
    {
        var balance = found.Balance;

        if (isPlacedUnder)
        {
            Add(PdfOperationCode.MarkPlacedUnder, index, $"The content of page {index} is damaged, and viewers show nothing drawn after the damage: the marks asked over it were drawn under it. Look at the page: what it covers whole, an image most often, hides them.");
        }
        else if (!found.IsWhole)
        {
            Add(PdfOperationCode.ContentUnverified, index, $"The content of page {index} could not be read whole, ends inside a value, or leaves more open than content does: a viewer may draw the marks over it otherwise, or stop before them.");
        }

        if (balance.UnansweredRestores > 0 || balance.OpenSaves > 0)
        {
            Add(PdfOperationCode.ContentBalanced, index, $"The content of page {index} restores {balance.UnansweredRestores} graphics states it did not save and leaves {balance.OpenSaves} saved: as many were saved before it and restored after it.");
        }

        if (balance.EndsInText || balance.OpenMarkedContent > 0)
        {
            Add(PdfOperationCode.ContentClosed, index, $"The content of page {index} ends {(balance.EndsInText ? "in a text object" : "out of a text object")}, with {balance.OpenMarkedContent} sequences of marked content open: they were ended after it.");
        }
    }

    private void Add(PdfOperationCode code, PdfPageIndex index, FormattableString message) =>
        _entries.Add(new PdfOperationEntry(code, message.ToString(CultureInfo.InvariantCulture), index, null));
}
