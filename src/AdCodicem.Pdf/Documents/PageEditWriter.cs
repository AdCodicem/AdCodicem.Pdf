using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;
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
    private static readonly PdfName Matrix = PdfName.Get("Matrix");
    private static readonly PdfName FlateDecode = PdfName.Get("FlateDecode");
    private static readonly PdfName Mcid = PdfName.Get("MCID");
    private static readonly PdfName OC = PdfName.Get("OC");
    private static readonly PdfName Span = PdfName.Get("Span");

    private readonly PdfDocument _document;
    private readonly PdfWriter _writer;

    /// <summary>The layers each stamping brought, as the records name them.</summary>
    private readonly Dictionary<PageEdit.BroughtForms, PdfObject> _layers = [];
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
    private readonly PageMarkReader _marks;
    private readonly MarkedResources _unmarked;

    /// <summary>The resources last compared (<see cref="Inherits"/>): a node's, those a page's record says it took from it, and whether they are the same.</summary>
    private PdfObject? _above;
    private PdfObject? _recorded;
    private bool _areSame;

    /// <summary>
    /// What judges what the callers draw by what the document claims, for each policy. The one that takes a claim out refuses where the save
    /// could not, the metadata having changed since the drawing was put on the page.
    /// </summary>
    private readonly ClaimJudge _refusing = ClaimJudge.None;
    private readonly ClaimJudge _removing = ClaimJudge.None;
    private readonly ClaimJudge _annotatingAnyway = ClaimJudge.None;

    /// <summary>What judges the appearances of annotations, whose claims were settled as each was put.</summary>
    private readonly ClaimJudge _annotating = ClaimJudge.None;

    /// <summary>What reports the annotations that show again.</summary>
    private readonly RevealedAnnotations _revealed;

    /// <summary>What reports the marks whose drawing was scaled down.</summary>
    private readonly ScaledMarks _scaled;

    /// <summary>The marks that are annotations, by the number of the object each is and by that of its appearance.</summary>
    private readonly Dictionary<int, AnnotatedMark> _annotated = new(SeededComparer.Instance);

    /// <summary>The pages that list them and are to say so, by number.</summary>
    private readonly HashSet<int> _listing = new(SeededComparer.Instance);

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
        _fields = new MarkFields(document, _entries, _resources.WeighText);
        _revealed = new RevealedAnnotations(_entries, _annotated.ContainsKey);
        _scaled = new ScaledMarks(_entries);

        // A page whose geometry alone changed has nothing to judge.
        var found = document.Changes.HasAppearances || Array.Exists(pages, page => _edits[page.Number].Marks is not PageEdit.NoMark) ? document.Claims.Read() : DocumentClaims.Found.None;
        _embedding = PdfGenerationOptions.Default with { Target = TargetOf(found.Claims) };

        if (found.Any)
        {
            _refusing = new ClaimJudge(found, PdfConformancePolicy.RefuseConformanceLoss);
            _annotating = new ClaimJudge(found, PdfConformancePolicy.RefuseConformanceLoss, subject: ClaimSubject.Annotation);

            Late = Draws(PdfConformancePolicy.RemoveBrokenClaims) ? document.Claims.Late() : null;
            _removing = new ClaimJudge(found, PdfConformancePolicy.RemoveBrokenClaims, isHeld: Late is null);
            _annotatingAnyway = new ClaimJudge(found, PdfConformancePolicy.RemoveBrokenClaims, isHeld: Late is null, ClaimSubject.Annotation);
        }

        _marks = new PageMarkReader(document.Reader, _resources.Weigh);
        _unmarked = new MarkedResources(_resources.Weigh);
        var isSigned = PageMarks.IsSigned(document);

        foreach (var page in pages)
        {
            foreach (var placed in _edits[page.Number].InOrder().OfType<PageEdit.PlacedMark>())
            {
                if (placed.Annotations.TryGet(page.Number, out var pair))
                {
                    var annotated = new AnnotatedMark(placed, page.Number, pair);
                    _annotated.Add(pair.Annotation.Number, annotated);
                    _annotated.Add(pair.Appearance.Number, annotated);

                    if (!isSigned)
                    {
                        _ = _listing.Add(page.Number);
                    }
                }
            }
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
    public bool ChangesLate => _removing.HasBroken || _annotatingAnyway.HasBroken;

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
        if (document.Changes is not { } changes || (changes.PageEdits.Count == 0 && !changes.HasAppearances))
        {
            return null;
        }

        var edits = changes.PageEdits;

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
    /// Gives object <paramref name="number"/> as the save writes it: a page with what is added to it, an annotation's appearance drawn, any other object as it is.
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
            var kept = (PdfStream)value;

            foreach (var judge in (ReadOnlySpan<ClaimJudge>)[_removing, _annotatingAnyway])
            {
                if (judge.HasBroken)
                {
                    kept = _document.Claims.Without(kept, judge) ?? throw new InvalidOperationException("The metadata no longer reads as it did when the save began.");
                    _entries.AddRange(judge.Entries(left: false));
                }
            }

            return kept;
        }

        if (_annotated.TryGetValue(number, out var annotated))
        {
            return Draw(annotated, number, value);
        }

        if (_document.Changes!.TryGetAppearance(number, out var appearance))
        {
            var form = appearance switch
            {
                PendingAppearance.Drawing drawn => drawn.Draw(FontsOf(drawn.Fonts), _annotating),
                PendingAppearance.OfMark { Placed: var placed } mark => mark.Draw(_forms.LayoutOf(placed, FontsOf(placed.Fonts), AnnotationJudgeOf(placed.Conformance)), mark.Fields ?? _fields, AnnotationJudgeOf(placed.Conformance)).Form,
                PendingAppearance.OfPageMark mark => Draw(mark),
            };

            // What stood for it may have been turned with its page since.
            if (value.AsDictionary()?.GetRaw(Matrix) is { } matrix)
            {
                form.Dictionary.Set(Matrix, matrix);
            }

            return form;
        }

        return _indexes.TryGetValue(number, out var index) && value is PdfDictionary dictionary ? Listing(number, Drawn(number, index, dictionary)) : value;
    }

    /// <summary>Gives a page as it is written, what says that some of its annotations are marks added where some are.</summary>
    private PdfDictionary Listing(int number, PdfDictionary page)
    {
        if (!_listing.Contains(number))
        {
            return page;
        }

        var listing = Copied(page);
        listing.Set(PageMarks.Key, PdfBoolean.True);
        return listing;
    }

    /// <summary>Gives page <paramref name="number"/> with the marks its content has.</summary>
    private PdfDictionary Drawn(int number, int index, PdfDictionary dictionary)
    {
        if (!_document.Reader.CountsReloads)
        {
            // Until the save ends: pages name again what others did, past what the reader keeps.
            _document.Reader.CountReloads();
        }

        var before = _document.Reader.ReloadingCost;
        var page = _document.Pages[(PdfPageIndex)index];
        var edit = _edits[number];
        var found = _marks.Of(dictionary.GetRaw(PdfName.Contents));

        // The page as it was before the library first added to it, and where its content went since.
        var original = found is PageMarkReader.Ours ours
            ? _unmarked.Of(dictionary.GetRaw(PdfName.Resources), ours.Marks)
            : new PageMarks(
                dictionary.GetRaw(PdfName.Contents), page.Values.Resources, PdfPage.Present(dictionary.GetRaw(PdfName.Resources)) is null, PageTransform.None, []);
        var transform = original.Transform.Then(edit.Transform.Matrix, edit.Transform.Clip);
        var marks = MarksOf(edit, found);

        if (found is PageMarkReader.Foreign)
        {
            Add(PdfOperationCode.ForeignMark, (PdfPageIndex)index, $"The page at index {index} has a stream that says it draws marks of this library, but not as the library leaves them: it was left as it is, and what was asked was added around it.");
        }

        // What the marks and the page shared is written again for each page, where one stream may say it for many.
        if (marks.Count == 0 && transform == PageTransform.None)
        {
            return found is PageMarkReader.Ours ? Restored(dictionary, original, index) : dictionary;
        }

        var contents = original.Contents;
        var resources = original.Resources;
        var pieces = _contents.PiecesOf(contents);

        // Weighed with the resources, past whose limit the save stops: pages are gone through though their content is no longer read.
        var loaded = _document.Reader.ReloadingCost - before;

        if (edit.Seen is { } seen)
        {
            // By what the page shows as it is written: a crop after the page was fitted hides again what that showed.
            _revealed.Look(dictionary, (PdfPageIndex)index, new PageReveal(edit.Transform.Matrix.Apply(seen), page.CropBox, page.Rotate));
        }

        if (marks.Count == 0 && pieces.Count == 0)
        {
            // A page that draws nothing, whose geometry changed: its boxes are written, and there is no content to move.
            return found is PageMarkReader.Ours ? Restored(dictionary, original, index) : dictionary;
        }

        if (contents is PdfReference && !(pieces.Count == 1 && ReferenceEquals(pieces[0], contents)))
        {
            // Pages may share the list, which each is given its own of.
            _resources.WeighList(pieces);
        }

        var content = pieces.Count > 0 ? _contents.Of(contents!) : new PageContentScan.Found(default, IsWhole: true, IsDamaged: false, []);
        var scope = _resources.Begin(resources, content.Taken, loaded);
        var drawing = new MarkDrawing(page, marks, scope.Taken, edit.Transform);
        var written = new PdfArray(pieces.Count + 2);

        // The state the page starts with, kept for the marks over it.
        Repeat("q\n"u8, pieces.Count > 0 ? 1 : 0);
        Draw(drawing, PdfMarkDepth.Under, isInPrefix: pieces.Count > 0);

        // Viewers stop at the damage, and show nothing drawn after it.
        var isMarkedOver = marks.Exists(static mark => mark.Depth == PdfMarkDepth.Over);
        var isPlacedUnder = isMarkedOver && content.IsDamaged;

        if (isPlacedUnder)
        {
            Draw(drawing, PdfMarkDepth.Over, isInPrefix: true);
        }

        if (pieces.Count > 0)
        {
            // Before the states the content's unanswered Q restore, each of which then holds it, and after the marks under it.
            Move(transform);
            content.Balance.WriteOpening(_buffer);
            written.Add(Stream(PageMarks.OfPrefix()));

            foreach (var piece in pieces)
            {
                written.Add(piece);
            }

            Close(content.Balance);
            Report((PdfPageIndex)index, content, isMarkedOver);

            // Where this save moves it, away from where its boxes put it: what an earlier change left was said by the save that wrote it.
            if (content.Balance.HoldsBox && edit.Transform.Matrix != PageMatrix.Identity && transform.Matrix != PageMatrix.Identity)
            {
                Add(PdfOperationCode.AnnotationNotTransformed, (PdfPageIndex)index, $"The content of the page at index {index} gives the bounding box of an artifact, or of other marked content, which keeps the coordinates it had: a page's content is not written again.");
            }
        }

        if (!isPlacedUnder)
        {
            Draw(drawing, PdfMarkDepth.Over, isInPrefix: false);
        }

        if (_tagged && marks.Exists(static mark => mark is NewDrawing))
        {
            Add(PdfOperationCode.StampDrawingNotTagged, (PdfPageIndex)index, $"What was drawn on the page at index {index} of this tagged document is an artifact: assistive technology passes over it.");
        }

        // A stream written in the page itself, which only a caller builds, is written once, for the page and for its record.
        var record = new PageMarks(
            contents is not null ? _resources.Placed(contents) : null,
            Recorded(resources, original.IsInherited),
            original.IsInherited && resources is not null,
            transform,
            drawing.Written);
        written.Add(Stream(record.ToRecord()));

        var edited = Copied(dictionary);
        edited.Set(PdfName.Contents, written);
        edited.Set(PdfName.Resources, _resources.Finish(resources, drawing.Added));
        return edited;
    }

    /// <summary>Gives a mark that is an annotation, or its appearance, as the page is written: what an edit of the page made of either since is left aside.</summary>
    private PdfObject Draw(AnnotatedMark annotated, int number, PdfObject value)
    {
        var placed = annotated.Placed;
        var page = _document.Pages[(PdfPageIndex)_indexes[annotated.Page]];

        if (number == annotated.Pair.Appearance.Number)
        {
            var judge = JudgeOf(placed.Conformance);
            var (form, scale) = new PendingAppearance.OfMark(page.CropBox, placed, page, _fields).Draw(_forms.LayoutOf(placed, FontsOf(placed.Fonts), judge), _fields, judge);
            _scaled.Look(placed, page.Index, scale);
            return form;
        }

        if (value is not PdfDictionary annotation)
        {
            return value;
        }

        var record = PageMarks.OfAnnotation(placed.Mark.Id, placed.Pieces.IsSeparator(annotated.Page), LayersOf(placed.Forms));
        var written = MarkAnnotations.Written(annotation, _document.ReferenceTo(annotated.Pair.Appearance), page.CropBox, record);

        if (_tagged)
        {
            written.Set(AnnotationKeys.Contents, PdfString.FromText(MarkText.Of(placed, page, _fields)));
        }

        return written;
    }

    /// <summary>Draws a mark that was an annotation of a page, which the page's content draws now.</summary>
    private PdfStream Draw(PendingAppearance.OfPageMark drawn)
    {
        var mark = drawn.At(_indexes.GetValueOrDefault(drawn.Page.Id!.Value.Number, drawn.Page.Index));
        var judge = JudgeOf(mark.Placed.Conformance);
        var (form, scale) = mark.Draw(_forms.LayoutOf(mark.Placed, FontsOf(mark.Placed.Fonts), judge), _fields, judge);
        _scaled.Look(mark.Placed, mark.Page.Index, scale);
        return form;
    }

    /// <summary>Writes what the pages share, once the last is written.</summary>
    public void Finish()
    {
        _revealed.Finish();
        _scaled.Finish();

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

    /// <summary>
    /// Gives the resources a page had as its record says them: written there where they were in the page, so that the page is given back as it was,
    /// and once for all pages where they inherit them.
    /// </summary>
    private PdfObject? Recorded(PdfObject? resources, bool isInherited)
    {
        if (resources is null || isInherited || resources is PdfReference)
        {
            return resources is null ? null : _resources.Placed(resources);
        }

        _resources.Weigh(PageResources.WeightOf(resources));
        return resources;
    }

    /// <summary>Gives the page as it was before the library added to it.</summary>
    private PdfDictionary Restored(PdfDictionary page, PageMarks original, int index)
    {
        var restored = Copied(page);
        Restore(PdfName.Contents, original.Contents);

        // Its own node may have been left since, and what it inherited with it.
        Restore(PdfName.Resources, original.IsInherited && Inherits(page, original.Resources, index) ? null : original.Resources);
        return restored;

        void Restore(PdfName key, PdfObject? value)
        {
            if (value is null)
            {
                _ = restored.Remove(key);
            }
            else
            {
                restored.Set(key, value);
            }
        }
    }

    /// <summary>Whether <paramref name="page"/>, without resources of its own, would be given <paramref name="resources"/> by the nodes above it.</summary>
    private bool Inherits(PdfDictionary page, PdfObject? resources, int index)
    {
        // A page the save writes under a tree of its own is given nothing by it.
        if (page.GetRaw(PdfName.Parent) is not PdfReference parent || ReferenceEquals(parent.Source, PdfObjectCopier.Written.Instance) || _document.Pages.ResourcesAbove(index) is not { } above || resources is null)
        {
            return false;
        }

        if (above is PdfReference one && resources is PdfReference other && one.Id == other.Id)
        {
            return true;
        }

        var (left, right) = (above.Resolve(), resources.Resolve());

        if (!ReferenceEquals(left, _above) || !ReferenceEquals(right, _recorded))
        {
            _resources.Weigh(PageResources.WeightOf(left));
            (_above, _recorded, _areSame) = (left, right, PdfObjectComparer.Compare(left, right) == PdfObjectComparison.Identical);
        }

        return _areSame;
    }

    private static PdfDictionary Copied(PdfDictionary page)
    {
        var copy = new PdfDictionary(page.Count + 2) { IsCut = page.IsCut };

        foreach (var (key, entry) in page)
        {
            copy.Set(key, entry);
        }

        return copy;
    }

    /// <summary>
    /// Gives the marks the page is written with, in their order: those it has in the file, but for the ones removed, each one put under an
    /// identifier it has in the place of that, and the others after them.
    /// </summary>
    private static List<DrawnMark> MarksOf(PageEdit edit, PageMarkReader.Found found)
    {
        var marks = new List<DrawnMark>();

        if (found is PageMarkReader.Ours ours)
        {
            marks.AddRange(Array.ConvertAll(ours.Marks.Marks, mark => new KeptMark(mark.Id, mark.Depth, ours.ContentOf(mark), mark.Resources, mark.IsSeparator, mark.Layers)));
        }

        foreach (var done in edit.InOrder())
        {
            switch (done)
            {
                case PageEdit.PlacedMark placed when placed.Annotations != MarkAnnotations.None:
                    // Beside the page's content.
                    break;
                case PageEdit.PlacedMark placed:
                    var drawn = new NewMark(placed);

                    if (marks.FindIndex(mark => mark.Id == drawn.Id) is >= 0 and var at)
                    {
                        marks[at] = drawn;
                    }
                    else
                    {
                        marks.Add(drawn);
                    }

                    break;
                case PageEdit.PlacedDrawing put:
                    marks.Add(new NewDrawing(put));
                    break;
                case PageEdit.PlacedAppearances put:
                    marks.Add(new NewAppearances(put));
                    break;
                case PageEdit.RemovedMark removed:
                    _ = marks.RemoveAll(mark => mark.Id == removed.Id);
                    break;
            }
        }

        return marks;
    }

    /// <summary>Draws the marks of <paramref name="drawing"/> asked at <paramref name="depth"/>.</summary>
    private void Draw(MarkDrawing drawing, PdfMarkDepth depth, bool isInPrefix)
    {
        for (var i = 0; i < drawing.Marks.Count; i++)
        {
            var mark = drawing.Marks[i];

            if (mark.Depth != depth)
            {
                continue;
            }

            var start = _buffer.Length;
            var resources = mark switch
            {
                KeptMark kept => Keep(kept, drawing.Moved),
                NewMark { Placed: var placed } => Draw(drawing, scope =>
                    _scaled.Look(
                        placed,
                        drawing.Page.Index,
                        Draw(placed, drawing.Page, scope))),
                NewDrawing { Placed: var placed } => Draw(drawing, scope => MarkCanvas.Draw(placed, drawing.Page, FontsOf(placed.Fonts), _buffer, scope, JudgeOf(placed.Conformance))),
                NewAppearances { Placed: var placed } => Draw(drawing, scope => Draw(placed, drawing.Moved, scope)),
            };
            var (isSeparator, layers) = mark switch
            {
                KeptMark kept => (kept.IsSeparator, Listed(kept.Layers)),
                NewMark { Placed: var placed } => (placed.Pieces.IsSeparator(drawing.Page.Id!.Value.Number), LayersOf(placed.Forms)),
                NewDrawing or NewAppearances => (false, new PdfArray(0)),
            };
            drawing.Finish(i, new PageMarks.Mark(mark.Id, depth, new PageMarks.Section(isInPrefix, start, _buffer.Length - start), resources, isSeparator, layers));
        }
    }

    /// <summary>Draws a mark on <paramref name="page"/>, in the layers it is in.</summary>
    /// <returns>As <see cref="IMarkLayout.Draw"/>.</returns>
    private double Draw(PageEdit.PlacedMark placed, PdfPage page, PdfResourceScope scope)
    {
        // Of its own: what the mark's layout writes, it finishes.
        var around = new PdfContentWriter(_buffer, scope);
        var judge = JudgeOf(placed.Conformance);

        foreach (var layer in placed.Forms.Groups)
        {
            _ = around.BeginMarkedContent(LayerKeys.OC, _document.ReferenceTo(layer));
        }

        var scale = _forms.LayoutOf(placed, FontsOf(placed.Fonts), judge).Draw(page, _fields, MarkRole.Artifact, judge, new PdfContentWriter(_buffer, scope));

        foreach (var _ in placed.Forms.Groups)
        {
            around.EndMarkedContent();
        }

        return scale;
    }

    /// <summary>Gives the layers a stamping brought, in each record where they are few, and in an object the records name otherwise.</summary>
    private PdfObject LayersOf(PageEdit.BroughtForms forms)
    {
        if (!_layers.TryGetValue(forms, out var layers))
        {
            // One removed since the mark was put is not listed any more.
            layers = new PdfArray(new HashSet<PdfObjectId>(forms.Carried.SelectMany(static carried => carried.Layers)).Where(LayersListed.Contains).Select(PdfObject (layer) => _document.ReferenceTo(layer)));
        }

        return _layers[forms] = Listed(layers);
    }

    /// <summary>Gets the layers the document lists.</summary>
    private HashSet<PdfObjectId> LayersListed => field ??=
        [.. (_document.Catalog.GetDictionary(OptionalContentMerge.OCProperties).GetArray(OptionalContentMerge.OCGs) ?? []).OfType<PdfReference>().Select(static layer => layer.Id)];

    private PdfObject Listed(PdfObject layers) => layers is PdfArray { Count: 0 } ? layers : _resources.Placed(layers);

    private static PdfDictionary Draw(MarkDrawing drawing, Action<PdfResourceScope> draw)
    {
        // Names of its own, so that a mark is removed with all it names.
        var scope = new PdfResourceScope(PageResources.Prefix);
        scope.Skip(drawing.Taken);
        draw(scope);
        drawing.Take(scope.Taken);
        return scope.ToResources();
    }

    /// <summary>Writes a mark the page has as the file draws it, where the page's content goes.</summary>
    private PdfDictionary Keep(KeptMark mark, PageTransform moved)
    {
        var isMoved = moved != PageTransform.None;
        Repeat("q\n"u8, isMoved ? 1 : 0);
        Move(moved);
        _buffer.Write(mark.Content.Span);
        Repeat("Q\n"u8, isMoved ? 1 : 0);
        return mark.Resources;
    }

    /// <summary>Draws annotations where the page's content went since they were drawn into it: each in the layer it was in, an artifact unless an element of the structure holds it.</summary>
    private void Draw(PageEdit.PlacedAppearances placed, PageTransform moved, PdfResourceScope scope)
    {
        var content = new PdfContentWriter(_buffer, scope);
        _ = content.Save();
        Move(moved.Since(placed.Since));

        foreach (var (form, placement, layer, mark, _) in placed.Appearances)
        {
            if (layer is not null)
            {
                _ = content.BeginMarkedContent(OC, layer);
            }

            if (mark is { } number)
            {
                var properties = new PdfDictionary(1);
                properties.Set(Mcid, PdfInteger.Create(number));
                _ = content.BeginMarkedContent(Span, properties).Save();
            }
            else
            {
                _ = content.BeginMarkedContent(MarkArtifact.Tag).Save();
            }

            placement.ApplyTo(content);
            _ = content.DrawForm(new PdfFormReference(form)).Restore().EndMarkedContent();

            if (layer is not null)
            {
                _ = content.EndMarkedContent();
            }
        }

        _ = content.Restore().Finish();
    }

    /// <summary>Gives what judges what is drawn under <paramref name="policy"/>.</summary>
    private ClaimJudge JudgeOf(PdfConformancePolicy policy) => policy == PdfConformancePolicy.RemoveBrokenClaims ? _removing : _refusing;

    private ClaimJudge AnnotationJudgeOf(PdfConformancePolicy policy) => policy == PdfConformancePolicy.RemoveBrokenClaims ? _annotatingAnyway : _annotating;

    /// <summary>Gives whether a caller draws on a page, or in an annotation, under <paramref name="policy"/>.</summary>
    private bool Draws(PdfConformancePolicy policy)
    {
        if (_document.Changes!.MarksOfAnnotations.Any(placed => placed.Conformance == policy && PageEdit.Draws(placed.Mark)))
        {
            return true;
        }

        PageEdit? last = null;

        foreach (var number in _indexes.Keys)
        {
            // Pages marked alike share one.
            if (ReferenceEquals(_edits[number], last))
            {
                continue;
            }

            last = _edits[number];

            foreach (var mark in last.InOrder())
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

    /// <summary>Gives what was written to the buffer since the last, as a stream the save writes with the page and lets go of, which says it is ours.</summary>
    private PdfStream Stream(PdfDictionary marker)
    {
        // Read-only, as the reader's are: neither way of saving keeps such a stream past its turn.
        var dictionary = PdfDictionary.CreateReadOnly(2);
        dictionary.SetEntry(PdfName.Filter, FlateDecode);
        dictionary.SetEntry(PageMarks.Key, marker);
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(_buffer.Finish().ToArray()));
        _buffer.Clear();
        return stream;
    }

    private void Report(PdfPageIndex index, PageContentScan.Found found, bool isMarkedOver)
    {
        var balance = found.Balance;

        if (isMarkedOver && found.IsDamaged)
        {
            Add(PdfOperationCode.MarkPlacedUnder, index, $"The content of the page at index {index} is damaged, and viewers show nothing drawn after the damage: the marks asked over it were drawn under it. Look at the page: what it covers whole, an image most often, hides them.");
        }
        else if (!found.IsWhole)
        {
            Add(PdfOperationCode.ContentUnverified, index, $"The content of the page at index {index} could not be read whole, ends inside a value, or leaves more open than content does: {(isMarkedOver ? "a viewer may draw the marks over it otherwise, or stop before them" : "whether it leaves a graphics state or a text object open is not known, and nothing is drawn after it")}.");
        }

        if (balance.UnansweredRestores > 0 || balance.OpenSaves > 0)
        {
            Add(PdfOperationCode.ContentBalanced, index, $"The content of the page at index {index} restores {balance.UnansweredRestores} graphics states it did not save and leaves {balance.OpenSaves} saved: as many were saved before it and restored after it.");
        }

        if (balance.EndsInText || balance.OpenMarkedContent > 0)
        {
            Add(PdfOperationCode.ContentClosed, index, $"The content of the page at index {index} ends {(balance.EndsInText ? "in a text object" : "out of a text object")}, with {balance.OpenMarkedContent} sequences of marked content open: they were ended after it.");
        }
    }

    private void Add(PdfOperationCode code, PdfPageIndex index, FormattableString message) =>
        _entries.Add(new PdfOperationEntry(code, message.ToString(CultureInfo.InvariantCulture), index));

    /// <summary>A mark that is an annotation of a page.</summary>
    /// <param name="Placed">The mark.</param>
    /// <param name="Page">The number of the page's object.</param>
    /// <param name="Pair">The annotation, and its appearance.</param>
    private sealed record AnnotatedMark(PageEdit.PlacedMark Placed, int Page, MarkAnnotations.Pair Pair);

    /// <summary>A mark the page is written with.</summary>
    /// <param name="Id">What it is known by; null for what a caller drew, which nothing names.</param>
    /// <param name="Depth">Whether it was asked over the page's content or under it.</param>
    private closed record DrawnMark(PdfMarkId? Id, PdfMarkDepth Depth);

    /// <summary>One the page has in the file.</summary>
    /// <param name="Id">What it is known by; null for what a caller drew.</param>
    /// <param name="Depth">Whether it was asked over the page's content or under it.</param>
    /// <param name="Content">What draws it.</param>
    /// <param name="Resources">What that names.</param>
    /// <param name="IsSeparator">Whether the page is a separator page the mark's call inserted.</param>
    /// <param name="Layers">The layers it brought.</param>
    private sealed record KeptMark(PdfMarkId? Id, PdfMarkDepth Depth, ReadOnlyMemory<byte> Content, PdfDictionary Resources, bool IsSeparator, PdfObject Layers) : DrawnMark(Id, Depth);

    /// <summary>One put on the page since.</summary>
    /// <param name="Placed">The mark.</param>
    private sealed record NewMark(PageEdit.PlacedMark Placed) : DrawnMark(Placed.Mark.Id, Placed.Mark.Depth);

    /// <summary>What a caller draws on the page.</summary>
    /// <param name="Placed">The drawing.</param>
    private sealed record NewDrawing(PageEdit.PlacedDrawing Placed) : DrawnMark(null, Placed.Depth);

    /// <summary>Annotations drawn into the page since.</summary>
    /// <param name="Placed">What they look like.</param>
    private sealed record NewAppearances(PageEdit.PlacedAppearances Placed) : DrawnMark(null, PdfMarkDepth.Over);

    /// <summary>The marks of a page, as they are drawn.</summary>
    private sealed class MarkDrawing
    {
        private readonly PageMarks.Mark?[] _written;

        /// <summary>Starts to draw <paramref name="marks"/>.</summary>
        /// <param name="page">The page, as it is written.</param>
        /// <param name="marks">The marks, in their order.</param>
        /// <param name="taken">The names the page has.</param>
        /// <param name="moved">Where the marks the page has go, with its content.</param>
        public MarkDrawing(PdfPage page, List<DrawnMark> marks, long[] taken, PageTransform moved)
        {
            (Page, Marks, Moved) = (page, marks, moved);
            _written = new PageMarks.Mark?[marks.Count];
            var scope = new PdfResourceScope(PageResources.Prefix);
            scope.Skip(taken);

            foreach (var mark in marks)
            {
                foreach (var (_, category) in mark is KeptMark kept ? kept.Resources : new PdfDictionary(0))
                {
                    foreach (var (name, _) in (PdfDictionary)category)
                    {
                        scope.Skip(name.Value);
                    }
                }
            }

            Taken = scope.Taken;
        }

        public PdfPage Page { get; }

        public List<DrawnMark> Marks { get; }

        public PageTransform Moved { get; }

        /// <summary>Gets the names given so far.</summary>
        public long[] Taken { get; private set; }

        /// <summary>Gets what each mark was written as.</summary>
        public PageMarks.Mark[] Written => Array.ConvertAll(_written, static mark => mark!);

        /// <summary>Gets what the marks name, by category.</summary>
        public PdfDictionary Added => PageMarks.NamedBy(Written);

        public void Take(long[] taken) => Taken = taken;

        public void Finish(int index, PageMarks.Mark written) => _written[index] = written;
    }
}
