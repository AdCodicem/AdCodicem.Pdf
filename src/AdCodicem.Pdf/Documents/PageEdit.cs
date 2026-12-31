using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a save adds to a page it writes, whose object no edit recorded: the marks put on it, the first put first, and where its content
/// goes. Pages marked alike share one, so that what a document of thousands of pages keeps is a number a page; a page whose content moves has
/// its own.
/// </summary>
/// <remarks>The save moves the content before it draws the marks, whatever the order of the calls (ADR 74).</remarks>
/// <param name="Marks">The marks.</param>
/// <param name="Transform">Where the page's own content goes.</param>
internal sealed record PageEdit(PageEdit.PlacedMarks Marks, PageTransform Transform)
{
    /// <summary>Gets the edit that adds nothing.</summary>
    public static PageEdit None { get; } = new(new NoMark(), PageTransform.None);

    /// <summary>
    /// Gets the part of the page that every change of its geometry that shows more found shown, in the coordinates of its content: what lies wholly
    /// outside it was hidden by one crop box at least. Null where none shows more.
    /// </summary>
    public PdfRectangle? Seen { get; init; }

    /// <summary>Gives whether <paramref name="mark"/> holds a drawing of the caller's, which the save alone knows.</summary>
    public static bool Draws(PdfMark mark) => mark switch
    {
        PdfStamp stamp => stamp.Elements.Any(static element => element is PdfStampDrawing or PdfStampPerPageDrawing),
        PdfExhibitStamp exhibit => exhibit.Drawing is not null,
        PdfBatesNumbering numbering => numbering.Drawing is not null,
        PdfHeaderFooter => false,
    };

    /// <summary>Gets whether a mark was put in the page's content, or removed from it: one that is an annotation leaves it as it is.</summary>
    public bool ChangesContent => InOrder().Any(static done => done is not PlacedMark placed || placed.Annotations == MarkAnnotations.None);

    /// <summary>What was done to a page's marks, the last first.</summary>
    internal closed record PlacedMarks;

    /// <summary>No mark.</summary>
    internal sealed record NoMark : PlacedMarks;

    /// <summary>A mark put on a page, after those put on it before.</summary>
    /// <param name="Before">What was put on it before.</param>
    /// <param name="Mark">The mark.</param>
    /// <param name="Forms">What the pages of other documents and the images it draws became in the document, in their order.</param>
    /// <param name="Fonts">The fonts it is drawn with.</param>
    /// <param name="Conformance">What is done where what a drawing in it draws breaks a claim of the document's.</param>
    /// <param name="Numbers">The numbers its call gave the pages; <see cref="PageNumbers.None"/> for a mark that numbers none.</param>
    /// <param name="Pieces">The place its call gave the pages in the pieces of a case file; <see cref="PiecePages.None"/> for a mark that names no piece.</param>
    /// <param name="Annotations">The annotations its call put it on the pages as; <see cref="MarkAnnotations.None"/> for a mark drawn in their content.</param>
    internal sealed record PlacedMark(
        PlacedMarks Before,
        PdfMark Mark,
        BroughtForms Forms,
        PdfFontRegistry Fonts,
        PdfConformancePolicy Conformance,
        PageNumbers Numbers,
        PiecePages Pieces,
        MarkAnnotations Annotations) : PlacedMarks;

    /// <summary>What one stamping brought of other files: by itself, not by what it holds, it names that stamping.</summary>
    /// <param name="forms">The form each of the stamp's pages and images became, in their order.</param>
    /// <param name="carried">What came with them.</param>
    /// <param name="groups">The layers the mark is written in, the outermost first.</param>
    internal sealed class BroughtForms(PageForm[] forms, Carried[] carried, PdfObjectId[] groups)
    {
        /// <summary>Gets what a stamp that draws no other file brings.</summary>
        public static BroughtForms None { get; } = new([], [], []);

        /// <summary>Gets the form each of the stamp's pages and images became, in their order.</summary>
        public PageForm[] Forms { get; } = forms;

        /// <summary>Gets what came with them: the save drops it with the last mark that has it.</summary>
        public Carried[] Carried { get; } = carried;

        /// <summary>Gets the layers the mark is written in, the outermost first: brought with it, or the document's.</summary>
        public PdfObjectId[] Groups { get; } = groups;
    }

    /// <summary>What came with a page of another document, or an image, beside its form: by itself, not by what it holds, it names what was brought.</summary>
    /// <param name="entries">What was reported of it.</param>
    /// <param name="need">The version it needs, and what needs it; null for none.</param>
    /// <param name="sources">The documents its streams' data is read from when the document is saved.</param>
    /// <param name="layers">The layers its document has, or that a mark was put in, as they are listed in the document's catalog.</param>
    internal sealed class Carried(PdfOperationEntry[] entries, (int Version, string Cause)? need, PdfDocument[] sources, PdfObjectId[] layers)
    {
        /// <summary>Gets what was reported of it.</summary>
        public PdfOperationEntry[] Entries { get; } = entries;

        /// <summary>Gets the version it needs, and what needs it; null for none.</summary>
        public (int Version, string Cause)? Need { get; } = need;

        /// <summary>Gets the documents its streams' data is read from when the document is saved.</summary>
        public PdfDocument[] Sources { get; } = sources;

        /// <summary>Gets the layers its document has, as they are listed in the document's catalog.</summary>
        public PdfObjectId[] Layers { get; } = layers;
    }

    /// <summary>What the caller draws on a page, run by each save, after what was put on it before.</summary>
    /// <param name="Before">What was put on it before.</param>
    /// <param name="Draw">What draws.</param>
    /// <param name="Depth">Whether it draws over the page's content or under it.</param>
    /// <param name="Fonts">The fonts it may draw with.</param>
    /// <param name="Conformance">What is done where what it draws breaks a claim of the document's.</param>
    internal sealed record PlacedDrawing(PlacedMarks Before, Action<IPdfCanvas> Draw, PdfMarkDepth Depth, PdfFontRegistry Fonts, PdfConformancePolicy Conformance) : PlacedMarks;

    /// <summary>Annotations drawn into the page, over what was put on it before.</summary>
    /// <param name="Before">What was put on it before.</param>
    /// <param name="Appearances">What each looks like, the lowest first.</param>
    /// <param name="Since">Where the page's content went when they were: what moves it since moves them.</param>
    internal sealed record PlacedAppearances(PlacedMarks Before, PlacedAppearance[] Appearances, PageTransform Since) : PlacedMarks;

    /// <summary>What an annotation drawn into a page looks like.</summary>
    /// <param name="Form">The form that draws it.</param>
    /// <param name="Placement">Where the form goes on the page.</param>
    /// <param name="Layer">The layer, or the membership of layers, that shows or hides it, as the annotation named it; null for none.</param>
    /// <param name="Mark">The number of the marked content it is in the page, for the element of the document's structure that holds it; null for an artifact.</param>
    /// <param name="IsOwn">Whether an edit made the form for this drawing, and nothing else names it: it goes with it.</param>
    internal readonly record struct PlacedAppearance(PdfReference Form, PageMatrix Placement, PdfReference? Layer, int? Mark, bool IsOwn);

    /// <summary>The mark the page has in the file under an identifier removed, after what was done before.</summary>
    /// <param name="Before">What was done before.</param>
    /// <param name="Id">The identifier.</param>
    internal sealed record RemovedMark(PlacedMarks Before, PdfMarkId Id) : PlacedMarks;

    /// <summary>Gives the annotations drawn into the page, the lowest first.</summary>
    public IEnumerable<PlacedAppearance> Drawn => InOrder().OfType<PlacedAppearances>().SelectMany(static drawn => drawn.Appearances);

    /// <summary>Gives what was done, the first first.</summary>
    public PlacedMarks[] InOrder()
    {
        var done = new List<PlacedMarks>();

        for (var last = Marks; last is not NoMark; last = Before(last))
        {
            done.Add(last);
        }

        done.Reverse();
        return [.. done];
    }

    /// <summary>Gives this edit without the mark put on the page under <paramref name="id"/>, nothing where it adds nothing else.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="isInFile">Whether the page has one in the file, which the edit then removes.</param>
    public PageEdit? Without(PdfMarkId id, bool isInFile)
    {
        var marks = Each(done => done is PlacedMark placed && placed.Mark.Id == id ? null : done);
        return LeftWith(isInFile ? new RemovedMark(marks, id) : marks);
    }

    /// <summary>Gives this edit with what each mark brought as <paramref name="become"/> makes of it.</summary>
    public PageEdit WithForms(Func<BroughtForms, BroughtForms> become) =>
        this with { Marks = Each(done => done is PlacedMark placed ? placed with { Forms = become(placed.Forms) } : done) };

    /// <summary>
    /// Gives this edit with each annotation drawn into the page as <paramref name="become"/> makes of it, or without it where that gives null; nothing where the edit adds
    /// nothing else.
    /// </summary>
    public PageEdit? WithAppearances(Func<PlacedAppearance, PlacedAppearance?> become) => LeftWith(Each(done =>
        done is not PlacedAppearances drawn ? done
        : Array.ConvertAll(drawn.Appearances, one => become(one)).OfType<PlacedAppearance>().ToArray() is { Length: > 0 } left ? drawn with { Appearances = left }
        : null));

    private PageEdit? LeftWith(PlacedMarks marks) => marks is NoMark && Transform == PageTransform.None ? null : this with { Marks = marks };

    /// <summary>Gives what was done as <paramref name="become"/> makes of it, without what it gives null for.</summary>
    private PlacedMarks Each(Func<PlacedMarks, PlacedMarks?> become)
    {
        PlacedMarks marks = new NoMark();

        foreach (var done in InOrder())
        {
            marks = become(done) switch
            {
                PlacedMark placed => placed with { Before = marks },
                RemovedMark removed => removed with { Before = marks },
                PlacedDrawing drawing => drawing with { Before = marks },
                PlacedAppearances appearances => appearances with { Before = marks },
                NoMark or null => marks,
            };
        }

        return marks;
    }

    private static PlacedMarks Before(PlacedMarks marks) => marks switch
    {
        PlacedMark placed => placed.Before,
        PlacedDrawing drawing => drawing.Before,
        PlacedAppearances appearances => appearances.Before,
        RemovedMark removed => removed.Before,
        NoMark none => none,
    };
}
