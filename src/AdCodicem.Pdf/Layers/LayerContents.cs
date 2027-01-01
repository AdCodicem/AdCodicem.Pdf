using System.Globalization;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Goes through all a document draws, and leaves of it what some layers, shown or hidden for good, let show: the content of its pages, of the forms, the patterns and the glyphs
/// they draw with, and its annotations.
/// </summary>
/// <remarks>
/// <para>
/// Only a content whose resources name something that waits on those layers is read: every other is left as the file has it. Each stream is gone through once however many
/// pages draw it, and what is made of it is kept as a <see cref="PdfContentPatch"/>, not as content.
/// </para>
/// <para>
/// A content that cannot be read whole, or for certain, is left as it is with all its resources, and so are the layers it waits on (<see cref="Unread"/>): what they hid stays
/// hidden.
/// </para>
/// </remarks>
internal sealed class LayerContents
{
    private const int EntryCost = 16;

    /// <summary>What a name a content uses weighs, which is kept for each stream.</summary>
    private const int NameCost = 64;

    /// <summary>An annotation that is hidden, whatever else its flags say (ISO 32000-1, table 165).</summary>
    private const long HiddenFlag = 2;

    private static readonly PdfName Properties = PdfName.Get("Properties");
    private static readonly PdfName Pattern = PdfName.Get("Pattern");
    private static readonly PdfName ExtGState = PdfName.Get("ExtGState");
    private static readonly PdfName CharProcs = PdfName.Get("CharProcs");
    private static readonly PdfName SMask = PdfName.Get("SMask");
    private static readonly PdfName G = PdfName.Get("G");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Alternates = PdfName.Get("Alternates");
    private static readonly PdfName Mcid = PdfName.Get("MCID");
    private static readonly PdfName AP = PdfName.Get("AP");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Widget = PdfName.Get("Widget");
    private static readonly PdfName InReplyTo = PdfName.Get("IRT");
    private static readonly PdfName Thumb = PdfName.Get("Thumb");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName[] Categories = [PdfName.XObject, Pattern, ExtGState, Properties, PdfName.Font];
    private static readonly PdfName[] Appearances = [PdfName.Get("N"), PdfName.Get("R"), PdfName.Get("D")];

    private readonly PdfDocument _document;
    private readonly LayerReduction _reduction;
    private readonly MarksInFile _marks;
    private readonly PageMarkReader _markReader;
    private readonly bool _isTagged;
    private readonly HashSet<PdfContentSequence.StreamPlace> _read = [];
    private readonly ShownFonts _fonts;

    /// <summary>What dictionaries of names name, by where they are: an object, and the keys in it.</summary>
    private readonly Dictionary<(PdfObjectId Holder, string Path), Names> _names = [];

    /// <summary>The names of the resources several contents may use, by where they are: an object, and the keys in it.</summary>
    private readonly Dictionary<(PdfObjectId Holder, string Path), Scope> _scopes = [];

    /// <summary>The names something was found to wait on the layers under.</summary>
    private readonly List<Names> _affected = [];

    /// <summary>What becomes of each stream something draws, by number.</summary>
    private readonly Dictionary<int, (PdfObjectId Id, LayerVerdict Verdict)> _drawn = new(SeededComparer.Instance);

    /// <summary>The streams that have no resources, and draw with those of what draws them, by number.</summary>
    private readonly Dictionary<int, Heir> _inheriting = new(SeededComparer.Instance);

    /// <summary>The graphics states and the fonts gone through, by number, each with the resources that name it; null for one that draws nothing.</summary>
    private readonly Dictionary<int, Givers?> _drawing = new(SeededComparer.Instance);

    /// <summary>The annotations and arrays of annotations gone through, by number.</summary>
    private readonly HashSet<int> _met = new(SeededComparer.Instance);

    /// <summary>What was made of the content of pages, by the object that holds it and where the resources are.</summary>
    private readonly Dictionary<(PdfObjectId Contents, PdfObjectId Resources, string Path), Edited?> _pages = [];

    /// <summary>What the streams that are drawn become, by number: written once every page is gone through, for a page may have one as its content.</summary>
    private readonly Dictionary<int, (PdfObjectId Id, PdfStream Stream)> _written = [with(SeededComparer.Instance)];

    /// <summary>The last streams of the library's of the pages given a copy of their content: the one there was, the page's own, and the content to say in it.</summary>
    private readonly List<(PdfObjectId Suffix, PdfObjectId Copy, PdfObject Contents)> _suffixes = [];

    /// <summary>What was made of the contents the library drew around, by their streams and where the resources are.</summary>
    private readonly Dictionary<(string Streams, PdfObjectId Resources, string Path, string Gone), Edited?> _marked = [];

    /// <summary>What is left to go through of what the page draws, rather than gone through at once: how deep a file nests it is the file's to say.</summary>
    private readonly Stack<Action> _pending = new();
    private readonly HashSet<(PdfPageIndex Page, PdfOperationCode Code)> _reported = [];
    private readonly List<PdfObjectId> _removed = [];

    /// <summary>What each stream drawn draws with, by number.</summary>
    private readonly Dictionary<int, Use> _uses = new(SeededComparer.Instance);

    /// <summary>The streams drawn whatever else is, by number: those the contents of pages name, the appearances of annotations, and the forms of the marks to draw.</summary>
    private readonly HashSet<int> _roots = new(SeededComparer.Instance);

    /// <summary>The resources any of which something drawn may use, each looked at once.</summary>
    private readonly HashSet<(PdfObjectId Holder, string Path)> _whole = [];

    /// <summary>The resources of what draws with none but its own, or none.</summary>
    private readonly Source _none = new(new ObjectPlace(default, []), new Scope(Nowhere(), Nowhere(), Nowhere(), Nowhere()));

    /// <summary>What an appearance that has no resources draws with.</summary>
    private readonly Givers _giveNone = new();

    /// <summary>The names of the resources last looked for in a content.</summary>
    private (ObjectPlace Place, Dictionary<string, PdfName> Names) _given = (default, []);
    private PdfPageIndex _page;

    /// <summary>Initializes the walk.</summary>
    public LayerContents(PdfDocument document, LayerReduction reduction, MarksInFile marks)
    {
        (_document, _reduction, _marks, _fonts) = (document, reduction, marks, new ShownFonts(marks.Weigh));
        _markReader = new PageMarkReader(document.Reader, marks.Weigh);
        _ = _giveNone.Add(_none, default);
        _isTagged = document.Catalog.GetDictionary(PdfName.StructTreeRoot) is not null;
    }

    /// <summary>Gets the layers a content left as it is waits on.</summary>
    public HashSet<PdfObjectId> Unread => _reduction.Kept;

    /// <summary>Gets the marked content nothing is left of, in a tagged document: the number of the page's object, or of the form's, and that of the content.</summary>
    public HashSet<(long Holder, int Mark)> Emptied { get; } = new(SeededComparer.Instance);

    /// <summary>Gets the annotations removed, by number.</summary>
    public HashSet<int> Annotations { get; } = new(SeededComparer.Instance);

    /// <summary>Gets the XObjects some resources no longer name.</summary>
    public HashSet<PdfObjectId> XObjects { get; } = [];

    /// <summary>Gets the keys in the parent tree of the annotations removed.</summary>
    public HashSet<long> Keys { get; } = new(SeededComparer.Instance);

    /// <summary>Gets the annotations drawn into pages, and not saved yet, that the pages draw no more.</summary>
    public List<PageEdit.PlacedAppearance> Undrawn { get; } = [];

    /// <summary>What a dictionary names that contents draw with.</summary>
    /// <param name="place">Where it is.</param>
    private sealed class Names(ObjectPlace place)
    {
        public ObjectPlace Place => place;

        /// <summary>Gets the resources it is a part of, which what it names draws with where it has none.</summary>
        public Givers Givers { get; } = new();

        /// <summary>Gets what becomes of what waits on the layers, by its name.</summary>
        public Dictionary<PdfName, LayerVerdict> Verdicts { get; } = [];

        /// <summary>Gets the names a content that is still drawn writes, whatever it means by them.</summary>
        public HashSet<PdfName> Used { get; } = [];

        /// <summary>Gets the names a content wrote and writes no more, or that is no longer drawn.</summary>
        public HashSet<PdfName> Dropped { get; } = [];

        /// <summary>Gets or sets a value indicating whether a content that is still drawn uses it, and was not read: nothing it names waits on the layers.</summary>
        public bool IsUsedElsewhere { get; set; }

        /// <summary>Gets or sets a value indicating whether a content uses it that is left as it is.</summary>
        public bool IsUnread { get; set; }

        /// <summary>Gets or sets a value indicating whether it is among those to change.</summary>
        public bool IsListed { get; set; }
    }

    /// <summary>The names of some resources a layer may hide something under.</summary>
    private sealed record Scope(Names Properties, Names XObjects, Names Patterns, Names States)
    {
        public Names[] All { get; } = [Properties, XObjects, Patterns, States];

        public bool IsAffected => Properties.Verdicts.Count > 0 || XObjects.Verdicts.Count > 0;
    }

    /// <summary>Resources a content draws with.</summary>
    private sealed record Source(ObjectPlace Place, Scope Scope);

    /// <summary>Resources that name the same streams, which those that have none draw with, each from the first page that has them.</summary>
    private sealed class Givers
    {
        private readonly HashSet<(PdfObjectId Holder, string Path)> _met = [];
        private Dictionary<(PdfName Name, bool IsXObject), (int Hidden, int Shown)>? _fates;

        public List<(Source Source, PdfPageIndex Page)> All { get; } = [];

        /// <summary>Gets or sets a value indicating whether what they name was found to be used.</summary>
        public bool IsFollowed { get; set; }

        /// <summary>Gets or sets a value indicating whether what they name stays.</summary>
        public bool IsKept { get; set; }

        public Givers Add(Source source, PdfPageIndex page)
        {
            if (_met.Add((source.Place.Holder, PathOf(source.Place))))
            {
                All.Add((source, page));
            }

            return this;
        }

        /// <summary>Gives how many of them have what waits on each name hidden, and how many have it shown, once all are known.</summary>
        public Dictionary<(PdfName Name, bool IsXObject), (int Hidden, int Shown)> Fates(Action<long> weigh)
        {
            if (_fates is null)
            {
                _fates = [];

                foreach (var (source, _) in All)
                {
                    Count(source.Scope.Properties, isXObject: false);
                    Count(source.Scope.XObjects, isXObject: true);
                }
            }

            weigh((_fates.Count + 1) * (long)EntryCost);
            return _fates;

            void Count(Names names, bool isXObject)
            {
                weigh((names.Verdicts.Count + 1) * (long)EntryCost);

                foreach (var (name, verdict) in names.Verdicts)
                {
                    ref var fate = ref CollectionsMarshal.GetValueRefOrAddDefault(_fates, (name, isXObject), out _);
                    fate = (fate.Hidden + (verdict is LayerVerdict.Hidden ? 1 : 0), fate.Shown + (verdict is LayerVerdict.Shown ? 1 : 0));
                }
            }
        }
    }

    /// <summary>A stream that has no resources.</summary>
    private sealed class Heir(Givers first)
    {
        /// <summary>Gets the resources it draws with.</summary>
        public List<Givers> Givers { get; } = [first];

        /// <summary>Gets or sets it as it was before an edit; null where it is not gone through.</summary>
        public PdfStream? Original { get; set; }

        /// <summary>Gets or sets the marked content its edit left nothing of; null where it was not edited.</summary>
        public IReadOnlyList<int>? Emptied { get; set; }

        /// <summary>Gets or sets a value indicating whether it was left as it is, for what the first resources name.</summary>
        public bool IsLeft { get; set; }

        public bool IsShared => Givers.Count > 1 || Givers[0].All.Count > 1;

        public void Add(Givers givers)
        {
            if (!ReferenceEquals(Givers[^1], givers))
            {
                Givers.Add(givers);
            }
        }
    }

    /// <summary>What a content draws with, once edited.</summary>
    private closed record Use
    {
        /// <summary>Any of its resources: it was not read, or is left as it is.</summary>
        public sealed record Whole(Source Source) : Use;

        /// <summary>The names it writes, of those its resources have.</summary>
        /// <param name="Sources">Its resources, and those that name the same things.</param>
        /// <param name="Kept">The names it writes still.</param>
        /// <param name="Gone">Those it wrote before, and no more.</param>
        public sealed record Named(List<Source> Sources, HashSet<PdfName> Kept, HashSet<PdfName> Gone) : Use;
    }

    /// <summary>What was made of a content.</summary>
    private sealed record Edited(PdfObject Contents, IReadOnlyList<int> Emptied);

    /// <summary>Goes through the document.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public void Run()
    {
        var pages = new HashSet<int>(SeededComparer.Instance);
        var list = _document.Pages.Listed();

        // As they were listed: each edit has the document walk its page tree again for whoever asks for a page.
        for (var index = 0; index < list.Count; index++)
        {
            var id = list[index].Id;

            if (id.Number <= 0 || !pages.Add(id.Number) || _document.GetObject(id) is not PdfDictionary page)
            {
                continue;
            }

            _page = (PdfPageIndex)index;
            var isEdited = GoThroughPage(page, id, _document.Pages.InheritedResources(list, index) is { } given ? (list.NodeAt(given.Node).Id, given.Value) : null);
            isEdited |= GoThroughAnnotations(page, id);

            if (isEdited && page.ContainsKey(Thumb))
            {
                // It pictures the page as it was.
                new ObjectPlace(id, []).Edit(_document, static held => held.Remove(Thumb), keepsCopy: true);
            }

            // The marks a save has still to draw bring forms no page names yet.
            ShowForms((_document.Changes?.PageEdits.GetValueOrDefault(id.Number)?.InOrder() ?? []).OfType<PageEdit.PlacedMark>());
            GoThroughDrawn(id);
            Drain();
        }

        // Those annotations are, whatever page has them.
        ShowForms(_document.Changes?.MarksOfAnnotations ?? []);
        Drain();
        LeaveUndecided();
        WriteStreams(list);
        FindUsed();

        // Those written in one object are taken out of it at once.
        foreach (var held in _affected.Where(static names => !names.IsUnread).GroupBy(static names => names.Place.Holder.Number, SeededComparer.Instance).ToList())
        {
            var gone = held.Select(names => (Names: names, Gone: GoneOf(names))).Where(static of => of.Gone.Count > 0 || of.Names.Verdicts.Values.Any(static verdict => verdict is LayerVerdict.Reduced)).ToList();

            if (gone.Count > 0)
            {
                new ObjectPlace(held.First().Place.Holder, []).Edit(_document, holder => gone.ForEach(of => Finish(of.Names, holder, of.Gone)), keepsCopy: true);
            }
        }

        // The library drew around these contents, and finds its marks where the last stream says what the content is, and the resources, which hold what is left of them now.
        foreach (var (suffix, copy, contents) in _suffixes)
        {
            var record = (_document.GetObject(suffix) as PdfStream)?.Dictionary.GetDictionary(PageMarks.Key);
            new ObjectPlace(copy, []).Edit(_document, held =>
            {
                // Resources that are the stream itself had it as one of their names, which went with the layer.
                if (record is null)
                {
                    _ = held.Remove(PageMarks.Key);
                    return;
                }

                // Many streams may name one record, or have one put in its place, which each copy has of its own.
                _marks.Weigh(PageResources.WeightOf(record));
                var said = record.Clone();
                said.Set(PdfName.Contents, contents);
                held.Set(PageMarks.Key, said);
            });
        }

        // What else names them, an annotation that stays its window for one, names nothing now: what they say goes with them.
        foreach (var annotation in _removed)
        {
            _document.SetObject(annotation, PdfNull.Instance);
        }
    }

    private void Drain()
    {
        while (_pending.TryPop(out var goThrough))
        {
            goThrough();
        }
    }

    private void ShowForms(IEnumerable<PageEdit.PlacedMark> marks)
    {
        foreach (var form in marks.SelectMany(static mark => mark.Forms.Forms))
        {
            if (form.Target is { Reference: var reference })
            {
                Shown(reference);
            }
        }
    }

    /// <summary>Goes through the annotations drawn into a page, and not saved yet, each in the layer it was in.</summary>
    private void GoThroughDrawn(PdfObjectId page)
    {
        if (_document.Changes?.PageEdits.GetValueOrDefault(page.Number) is not { } edit || !edit.Drawn.Any())
        {
            return;
        }

        _document.Changes.Replace(page.Number, edit.WithAppearances(drawn =>
        {
            // The form may be in a layer of its own.
            var verdict = _reduction.Of((drawn.Form.Resolve() as PdfStream)?.Dictionary.GetRaw(PdfName.Get("OC"))) is LayerVerdict.Hidden hidden ? hidden : _reduction.Of(drawn.Layer);

            if (verdict is LayerVerdict.Hidden)
            {
                Undrawn.Add(drawn);
                _ = XObjects.Add(drawn.Form.Target());
                Empty(page.Number, drawn.Mark is { } mark ? [mark] : []);
            }
            else
            {
                Shown(drawn.Form);
            }

            return verdict switch
            {
                LayerVerdict.Kept => drawn,
                LayerVerdict.Shown => drawn with { Layer = null },
                LayerVerdict.Reduced { Condition: var condition } => drawn with { Layer = condition },
                LayerVerdict.Hidden => (PageEdit.PlacedAppearance?)null,
            };
        }));
    }

    // ---- Contents ----

    private bool GoThroughPage(PdfDictionary page, PdfObjectId id, (PdfObjectId Holder, PdfObject Value)? inherited)
    {
        var place = new ObjectPlace(id, []);
        var own = PdfPage.Present(page.GetRaw(PdfName.Resources));
        var source = own is not null ? SourceOf(place.EndBelow(PdfName.Resources, own), isShared: own is PdfReference)
            : inherited is { } given ? SourceOf(new ObjectPlace(given.Holder, []).EndBelow(PdfName.Resources, given.Value), isShared: true)
            : null;

        if (source is null || PdfPage.Present(page.GetRaw(PdfName.Contents)) is not { } contents)
        {
            return false;
        }

        if (!source.Scope.IsAffected)
        {
            Follow(new Use.Whole(source), number => _roots.Add(number));
            return false;
        }

        if (Contents(id, contents, source) is not { } edited)
        {
            return false;
        }

        place.Edit(_document, held => held.Set(PdfName.Contents, edited.Contents), keepsCopy: true);

        Empty(id.Number, edited.Emptied);
        return true;
    }

    private void Empty(int holder, IReadOnlyList<int> marks)
    {
        if (_isTagged)
        {
            Emptied.UnionWith(marks.Select(mark => ((long)holder, mark)));
        }
    }

    /// <summary>Gives what a page's content becomes; null where it stays as it is.</summary>
    private Edited? Contents(PdfObjectId page, PdfObject contents, Source source)
    {
        var pieces = contents.Resolve() as PdfArray;

        _marks.Weigh((pieces?.Count ?? 0) * (long)EntryCost);
        var streams = StreamsOf(pieces ?? new PdfArray([contents]));
        var gone = GoneFrom(page);
        var named = (streams, source.Place.Holder, PathOf(source.Place), string.Join('\0', gone));

        if (_marked.TryGetValue(named, out var known))
        {
            return known;
        }

        if (_markReader.Of(contents) is PageMarkReader.Ours ours)
        {
            var made = Marked(ours, pieces, contents, source, gone);

            if (streams.Length > 0)
            {
                _marked.Add(named, made);
            }

            return made;
        }

        var key = (Contents: (contents as PdfReference)?.Id ?? page, Resources: source.Place.Holder, Path: PathOf(source.Place));

        if (!_pages.TryGetValue(key, out var edited))
        {
            edited = Edit(contents, [source], PdfContentTextState.Initial, out var use) is { } made ? new Edited(Written(contents, made.Patch), made.EmptiedMarks) : null;
            _pages.Add(key, edited);
            Follow(use, number => _roots.Add(number));
        }

        return edited;
    }

    /// <summary>Gives what the marks the file has on <paramref name="page"/>, and the next save takes out or puts others in the place of, are known by.</summary>
    private HashSet<PdfMarkId> GoneFrom(PdfObjectId page) =>
    [
        .. (_document.Changes?.PageEdits.GetValueOrDefault(page.Number)?.InOrder() ?? []).Select(static PdfMarkId? (done) => done switch
        {
            PageEdit.RemovedMark removed => removed.Id,
            PageEdit.PlacedMark placed => placed.Mark.Id,
            PageEdit.PlacedDrawing or PageEdit.PlacedAppearances or PageEdit.NoMark => null,
        }).OfType<PdfMarkId>(),
    ];

    /// <summary>Gives the numbers of the streams of a content as one text; none where one is written in the array, which no other content names.</summary>
    private static string StreamsOf(PdfArray pieces) =>
        pieces.All(static piece => piece is PdfReference) ? string.Join(' ', pieces.Select(static piece => ((PdfReference)piece).Id.Number)) : string.Empty;

    private PdfReference Written(PdfObject contents, PdfContentPatch patch) =>
        _document.AddObject(PatchedContent.Stream(new PdfDictionary(1), contents, patch, _document.Reader.Guard));

    /// <summary>
    /// Gives what a page's content becomes where the library drew around it: the marks stay the library's to remove, unless what they draw changes with it.
    /// </summary>
    /// <param name="ours">What it has of the library.</param>
    /// <param name="pieces">Its streams; null for one alone.</param>
    /// <param name="contents">The content.</param>
    /// <param name="source">What it draws with.</param>
    /// <param name="gone">What the marks the next save takes out, or puts others in the place of, are known by.</param>
    private Edited? Marked(PageMarkReader.Ours ours, PdfArray? pieces, PdfObject contents, Source source, HashSet<PdfMarkId> gone)
    {
        var whole = ours;
        var last = pieces is null ? contents : pieces[^1];
        var edited = Edit(contents, [source], PdfContentTextState.Initial, out var use);

        if (edited is { } around && Between(ours, around.Patch) is null && ours.Without(pieces ?? new PdfArray([contents]), gone) is var (left, without))
        {
            // The marks that stay become content, which no save takes one out of: those that go are left out of it. Where they alone are changed, the save takes them out.
            _marks.Weigh(left.Prefix.Length + (long)left.Suffix.Length);
            edited = Edit(without, [source], PdfContentTextState.Initial, out var used);

            (ours, contents) = (left, without);

            if (edited is { } alone && Between(left, alone.Patch) is null)
            {
                use = used;
            }
        }

        if (edited is { } made && pieces is { Count: > 2 } && pieces[^1].Resolve() is PdfStream suffix && Between(ours, made.Patch) is { } between)
        {
            // The last stream says what the page has: another page that names it, and is not edited, has what it had.
            var written = Written(contents, between);
            var dictionary = suffix.Dictionary.Clone();
            dictionary.Set(PageMarks.Key, (whole.Marks with { Contents = written }).ToRecord());
            last = _document.AddObject(new PdfStream(dictionary, suffix.Data));
            FollowWithout(whole, last, use);
            return new Edited(new PdfArray([pieces[0], written, last]), made.EmptiedMarks);
        }

        if (edited is not { } joined)
        {
            FollowWithout(whole, last, use);
            return null;
        }

        Follow(use, number => _roots.Add(number));
        Report(PdfOperationCode.LayerMarksJoined, "holds marks of the library that a layer taken out held a part of: they are its content now, and can no longer be removed or replaced.");
        return new Edited(Written(contents, joined.Patch), joined.EmptiedMarks);
    }

    /// <summary>Gives what of <paramref name="patch"/>, of a page's whole content, changes the page's own; null where it changes what the library drew too.</summary>
    /// <remarks>Each stream is followed by a line of its own; the white space before an operation taken out goes with it, and is the page's where the first stream ends.</remarks>
    private static PdfContentPatch? Between(PageMarkReader.Ours ours, PdfContentPatch patch) =>
        ours.Prefix.IsEmpty ? null : patch.Without(ours.Prefix.Span.TrimEnd("\0\t\n\f\r "u8).Length, ours.Suffix.Length + 1);

    /// <summary>Follows what a content uses, by the resources its page has, and by those it has once its marks are removed, which <paramref name="last"/> says.</summary>
    private void FollowWithout(PageMarkReader.Ours ours, PdfObject last, Use use)
    {
        if (last is PdfReference suffix && ours.Marks.Resources is { } recorded && use is Use.Named { Sources: var sources }
            && SourceOf(new ObjectPlace(suffix.Target(), [PageMarks.Key]).EndBelow(PdfName.Resources, recorded), isShared: true) is { } without)
        {
            sources.Add(without);
            List(without);
        }

        Follow(use, number => _roots.Add(number));
    }

    /// <summary>Goes through a form, a pattern or a glyph, which draws with its own resources, or with those of what draws it where it has none.</summary>
    private void GoThroughStream(PdfObjectId id, Source inherited, PdfContentTextState start)
    {
        if (_document.GetObject(id) is not PdfStream stream)
        {
            return;
        }

        var raw = PdfPage.Present(stream.Dictionary.GetRaw(PdfName.Resources));

        if ((raw is null ? inherited : SourceOf(new ObjectPlace(id, []).EndBelow(PdfName.Resources, raw), isShared: raw is PdfReference)) is not { } source)
        {
            return;
        }

        var heir = raw is null ? _inheriting[id.Number] : null;
        heir?.Original = stream;
        var edited = Edit(stream, [source], start, out var use);
        heir?.IsLeft = source.Scope.IsAffected && use is Use.Whole;
        heir?.Emptied = edited?.EmptiedMarks;
        _uses.Add(id.Number, use);

        if (edited is { } made)
        {
            _written.Add(id.Number, (id, PatchedContent.Stream(stream.Dictionary, stream, made.Patch, _document.Reader.Guard)));

            if (heir is null)
            {
                Empty(id.Number, made.EmptiedMarks);
            }
        }
    }

    /// <summary>Writes what the streams drawn become. A page that has one as its content, and draws it with resources of its own, has a copy of what it was.</summary>
    private void WriteStreams(PageList pages)
    {
        if (_written.Count == 0)
        {
            return;
        }

        // By what names them: a stream, or an array of streams that pages may share.
        var copies = new Dictionary<int, PdfReference>(SeededComparer.Instance);
        var suffixes = new Dictionary<int, PdfReference>(SeededComparer.Instance);
        _marks.Weigh(pages.Count * (long)EntryCost);

        for (var index = 0; index < pages.Count; index++)
        {
            var id = pages[index].Id;

            if ((_document.GetObject(id) as PdfDictionary)?.GetRaw(PdfName.Contents) is { } contents && CopyOf(contents) is var own && !ReferenceEquals(own, contents))
            {
                new ObjectPlace(id, []).Edit(_document, held => held.Set(PdfName.Contents, own), keepsCopy: true);
            }
        }

        foreach (var (id, stream) in _written.Values)
        {
            _document.SetObject(id, stream);
        }

        PdfObject CopyOf(PdfObject contents)
        {
            if (contents is not PdfReference reference)
            {
                return contents is PdfArray written ? CopyOfPieces(written) : contents;
            }

            var number = reference.Target().Number;

            if (!copies.TryGetValue(number, out var copy))
            {
                copy = reference.Resolve() switch
                {
                    PdfStream stream when _written.ContainsKey(number) => _document.AddObject(PatchedContent.Copy(stream)),
                    PdfArray list when CopyOfPieces(list) is var own && !ReferenceEquals(own, list) => _document.AddObject(own),
                    _ => reference,
                };
                copies.Add(number, copy);
            }

            return copy.Target().Number == number ? contents : copy;
        }

        PdfArray CopyOfPieces(PdfArray pieces)
        {
            var own = CopyOfAll(pieces);

            if (!ReferenceEquals(own, pieces) && pieces[^1] is PdfReference last && last.Resolve() is PdfStream { Dictionary: var dictionary } suffix
                && dictionary.GetDictionary(PageMarks.Key) is { } record && record.GetRaw(PdfName.Contents) is { } contents)
            {
                if (!suffixes.TryGetValue(last.Target().Number, out var marked))
                {
                    marked = _document.AddObject(PatchedContent.Copy(suffix));
                    suffixes.Add(last.Target().Number, marked);
                    _suffixes.Add((last.Target(), marked.Id, contents.Resolve() is PdfArray recorded ? CopyOfAll(recorded) : IsWritten(contents) ? CopyOf(contents) : contents));
                }

                own.Set(own.Count - 1, marked);
            }

            return own;
        }

        PdfArray CopyOfAll(PdfArray pieces)
        {
            _marks.Weigh(pieces.Count * (long)EntryCost);
            return pieces.Any(IsWritten) ? new PdfArray(pieces.Select(piece => IsWritten(piece) ? CopyOf(piece) : piece)) : pieces;
        }

        // An array in the array, which may be the same one, is no content, and is not followed.
        bool IsWritten(PdfObject piece) => piece is PdfReference reference && _written.ContainsKey(reference.Target().Number);
    }

    /// <summary>
    /// Leaves as they were the streams that have no resources and that those they draw with have wait on layers of different fates: one edit cannot hold for all. Where one was left
    /// already, so is what all of those name.
    /// </summary>
    private void LeaveUndecided()
    {
        foreach (var (number, heir) in _inheriting)
        {
            var isUndecided = !heir.IsLeft && heir is { IsShared: true, Original: { } stream } && Undecided(heir) is { Count: > 0 } names && Writes(stream, names);

            if (!isUndecided && !(heir.IsLeft && heir.IsShared))
            {
                Empty(number, heir.Emptied ?? []);
                continue;
            }

            if (isUndecided)
            {
                _ = _written.Remove(number);
                _page = heir.Givers[0].All[0].Page;
                Report(
                    PdfOperationCode.LayerContentUnreadable,
                    "draws a form, a pattern or a glyph that has no resources, where others draw it with a layer of another fate under the same name: it was left as it is, and the layers stay.");
                _uses[number] = new Use.Whole(heir.Givers[0].All[0].Source);
            }

            foreach (var givers in heir.Givers.Where(static givers => !givers.IsKept))
            {
                givers.IsKept = true;
                givers.All.ForEach(of => Keep([of.Source]));
            }
        }
    }

    /// <summary>Gives the names what draws <paramref name="heir"/> does not have hidden, or shown, alike.</summary>
    private HashSet<string> Undecided(Heir heir)
    {
        var count = heir.Givers.Sum(static givers => givers.All.Count);
        var fates = heir.Givers[0].Fates(_marks.Weigh);

        if (heir.Givers.Count > 1)
        {
            fates = new(fates);

            foreach (var (name, fate) in heir.Givers.Skip(1).SelectMany(givers => givers.Fates(_marks.Weigh)))
            {
                ref var sum = ref CollectionsMarshal.GetValueRefOrAddDefault(fates, name, out _);
                sum = (sum.Hidden + fate.Hidden, sum.Shown + fate.Shown);
            }
        }

        return fates.Where(of => (of.Value.Hidden > 0 || of.Value.Shown > 0) && of.Value.Hidden != count && of.Value.Shown != count)
            .Select(static of => of.Key.Name.Value).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Whether a content writes one of <paramref name="names"/>, or cannot be read whole.</summary>
    private bool Writes(PdfStream content, HashSet<string> names)
    {
        var data = PdfContentSequence.JoinAndMeasure(content, _document.Reader.Guard, reader: null, new PdfDiagnostics(), _read, out var extent, out var weight);
        _marks.Weigh(Math.Max(0, weight));
        var looked = names.GetAlternateLookup<ReadOnlySpan<char>>();
        var written = new PdfContentNames(data.Span, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);

        while (written.MoveNext())
        {
            if (looked.Contains(written.Current))
            {
                return true;
            }
        }

        return extent is PdfContentExtent.Damaged or PdfContentExtent.Cut;
    }

    /// <summary>
    /// Edits a content that draws with the first of <paramref name="sources"/>, the others naming the same things; null where it stays as it is. Gives what it draws with then.
    /// </summary>
    private PdfContentEdited.Rewritten? Edit(PdfObject contents, List<Source> sources, PdfContentTextState start, out Use use)
    {
        use = new Use.Whole(sources[0]);

        if (!sources[0].Scope.IsAffected)
        {
            return null;
        }

        sources.ForEach(List);

        var data = PdfContentSequence.JoinAndMeasure(contents, _document.Reader.Guard, reader: null, new PdfDiagnostics(), _read, out var extent, out var weight);
        _marks.Weigh(Math.Max(0, weight));

        if (extent is PdfContentExtent.Damaged or PdfContentExtent.Cut)
        {
            Leave(sources, PdfOperationCode.LayerContentUnreadable, "has content that cannot be read whole, and that may be in a layer taken out: it was left as it is, and the layer stays.");
            return null;
        }

        var edited = PdfContentEditor.Edit(data, new Decisions(sources[0].Scope, ValueAt(sources[0].Place), _fonts), start, new PdfDiagnostics());

        if (edited is PdfContentEdited.Uncertain)
        {
            Leave(sources, PdfOperationCode.LayerInlineImageGuessed, "has an image in its content whose end had to be guessed, where a layer taken out may start or end: it was left as it is, and the layer stays.");
        }

        if (edited is PdfContentEdited.Unchanged)
        {
            use = new Use.Named(sources, NamesIn(data.Span, sources[0]), []);
        }

        if (edited is not PdfContentEdited.Rewritten rewritten)
        {
            return null;
        }

        var (kept, gone) = (NamesIn(rewritten.Patch.Apply(data.Span).Span, sources[0]), NamesIn(data.Span, sources[0]));
        gone.ExceptWith(kept);
        use = new Use.Named(sources, kept, gone);

        if (rewritten.IsTextGuessed)
        {
            Report(PdfOperationCode.LayerTextPlaceGuessed, "has text that follows text taken out, of a width that its font, or the form it is in, does not say: it may have moved along its line.");
        }

        if (rewritten.IsClipWidened)
        {
            Report(PdfOperationCode.LayerClipWidened, "has something that was clipped to the shape of text taken out, and is not any more.");
        }

        return rewritten;
    }

    private void List(Source source)
    {
        foreach (var names in source.Scope.All)
        {
            List(names);
        }
    }

    private void List(Names names)
    {
        if (!names.IsListed)
        {
            names.IsListed = true;
            _affected.Add(names);
        }
    }

    /// <summary>Gives the names in <paramref name="content"/> that its resources have, wherever a reader may find one.</summary>
    private HashSet<PdfName> NamesIn(ReadOnlySpan<byte> content, Source source)
    {
        if (_given.Place != source.Place)
        {
            var resources = ValueAt(source.Place);
            var listed = Categories.SelectMany(category => Entries(resources.GetRaw(category))).Select(static entry => entry.Key.Value);
            _given = (source.Place, new Dictionary<string, PdfName>(StringComparer.Ordinal));

            foreach (var name in listed)
            {
                _ = _given.Names.TryAdd(name, PdfName.Get(name));
            }
        }

        // A name that is none of theirs is never made one, which would outlive the document.
        var given = _given.Names.GetAlternateLookup<ReadOnlySpan<char>>();
        var found = new HashSet<PdfName>();
        var names = new PdfContentNames(content, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);

        while (names.MoveNext())
        {
            if (given.TryGetValue(names.Current, out var name))
            {
                _ = found.Add(name);
            }
        }

        _marks.Weigh(found.Count * (long)NameCost);
        return found;
    }

    private void Leave(List<Source> sources, PdfOperationCode code, string what)
    {
        Report(code, what);
        Keep(sources);
    }

    /// <summary>Has all that <paramref name="sources"/> name stay, and the layers that waits on.</summary>
    private void Keep(List<Source> sources)
    {
        foreach (var source in sources)
        {
            // Once for each dictionary of names, however many pages have it among resources of their own.
            var (named, drawn) = (source.Scope.Properties, source.Scope.XObjects);
            var (isNamedKnown, isDrawnKnown) = (named.IsUnread, drawn.IsUnread);

            foreach (var names in source.Scope.All)
            {
                names.IsUnread = true;
            }

            if (!isNamedKnown)
            {
                KeepNamed(named);
            }

            if (!isDrawnKnown)
            {
                KeepDrawn(drawn);
            }
        }
    }

    private void KeepNamed(Names named)
    {
        foreach (var (name, verdict) in named.Verdicts)
        {
            // What a layer shows is shown without it as well; viewers do not agree on a rule that names one the document has not.
            if (ValueAt(named.Place).GetRaw(name) is { } property && !(verdict is LayerVerdict.Shown && property.AsDictionary().GetName(PdfName.Type) == LayerKeys.OCG))
            {
                _reduction.Keep(property, _marks.Weigh);
            }
        }
    }

    private void KeepDrawn(Names drawn)
    {
        foreach (var name in drawn.Verdicts.Keys)
        {
            if ((ValueAt(drawn.Place).Get(name) as PdfStream)?.Dictionary.GetRaw(LayerKeys.OC) is { } condition)
            {
                _reduction.Keep(condition, _marks.Weigh);
            }
        }
    }

    /// <summary>Says something of the page gone through, once.</summary>
    private void Report(PdfOperationCode code, string what)
    {
        if (_reported.Add((_page, code)))
        {
            _document.Report(new PdfOperationEntry(code, string.Create(CultureInfo.InvariantCulture, $"The page at index {_page.Value} {what}"), _page));
        }
    }

    // ---- Resources ----

    private PdfDictionary? ValueAt(ObjectPlace place)
    {
        var value = _document.GetObject(place.Holder);
        return place.In((value as PdfStream)?.Dictionary ?? value as PdfDictionary);
    }

    /// <summary>Gives the resources at <paramref name="place"/>, once what they name is gone through; null where there are none.</summary>
    private Source? SourceOf(ObjectPlace place, bool isShared)
    {
        var key = (place.Holder, PathOf(place));

        if (isShared && _scopes.TryGetValue(key, out var scope))
        {
            return new Source(place, scope);
        }

        if (ValueAt(place) is not { } resources)
        {
            return null;
        }

        var xObjects = NamesAt(place, resources, PdfName.XObject, out var areNew);
        var patterns = NamesAt(place, resources, Pattern, out var arePatternsNew);
        var source = new Source(place, new Scope(NamesAt(place, resources, Properties, out var isNew), xObjects, patterns, NamesAt(place, resources, ExtGState, out _)));
        _ = xObjects.Givers.Add(source, _page);
        _ = patterns.Givers.Add(source, _page);

        if (isShared)
        {
            _scopes.Add(key, source.Scope);
        }

        foreach (var (name, value) in isNew ? Entries(resources.GetRaw(Properties)) : [])
        {
            if (_reduction.Of(value) is var verdict and not LayerVerdict.Kept)
            {
                source.Scope.Properties.Verdicts.Add(name, verdict);
            }
        }

        foreach (var (name, value) in areNew ? Entries(resources.GetRaw(PdfName.XObject)) : [])
        {
            if (value is PdfReference reference && Drawn(reference, source, xObjects.Givers) is var verdict and LayerVerdict.Hidden)
            {
                xObjects.Verdicts.Add(name, verdict);
            }
        }

        foreach (var (_, pattern) in arePatternsNew ? Entries(resources.GetRaw(Pattern)) : [])
        {
            Alone(pattern, source, patterns.Givers);
        }

        foreach (var (_, state) in Entries(resources.GetRaw(ExtGState)))
        {
            if (DrawnWith(state, source, static held => held.GetDictionary(SMask).GetRaw(G)) is var (group, givers))
            {
                Alone(group, source, givers);
            }
        }

        var fonts = resources.GetRaw(PdfName.Font);

        foreach (var (name, font) in Entries(fonts))
        {
            if (DrawnWith(font, source, static held => held.GetDictionary(CharProcs)) is var (glyphs, givers))
            {
                var at = place.EndBelow(PdfName.Font, fonts).EndBelow(name, font);
                var page = _page;
                _pending.Push(() =>
                {
                    if (PdfPage.Present(font.AsDictionary().GetRaw(PdfName.Resources)) is { } own)
                    {
                        var given = SourceOf(at.EndBelow(PdfName.Resources, own), isShared: true) ?? _none;
                        GoThroughGlyphs(glyphs, given, new Givers().Add(given, page));
                    }
                    else
                    {
                        GoThroughGlyphs(glyphs, source, givers);
                    }
                });
            }
        }

        return source;
    }

    /// <summary>
    /// Gives what <paramref name="value"/>, a graphics state or a font, draws, and the resources that name it, where it is met for the first time; null where it draws nothing, or
    /// was gone through, and draws with <paramref name="source"/> as well.
    /// </summary>
    private (PdfObject Drawn, Givers Givers)? DrawnWith(PdfObject value, Source source, Func<PdfDictionary?, PdfObject?> drawnBy)
    {
        var number = (value as PdfReference)?.Target().Number;

        if (number is { } known && _drawing.TryGetValue(known, out var met))
        {
            _ = met?.Add(source, _page);
            return null;
        }

        var drawn = drawnBy(value.AsDictionary());
        var givers = drawn is null ? null : new Givers().Add(source, _page);

        if (number is { } own)
        {
            _drawing.Add(own, givers);
        }

        return drawn is null ? null : (drawn, givers!);
    }

    private void GoThroughGlyphs(PdfObject glyphs, Source source, Givers givers)
    {
        foreach (var (_, glyph) in Entries(glyphs))
        {
            Alone(glyph, source, givers, isGlyph: true);
        }
    }

    /// <summary>Gives the keys of a place as one text, which no other keys give: a name may hold any character.</summary>
    private static string PathOf(ObjectPlace place) => string.Concat(place.Path.Select(static name => string.Create(CultureInfo.InvariantCulture, $"{name.Value.Length}/{name.Value}")));

    private static Names Nowhere() => new(new ObjectPlace(default, []));

    /// <summary>Gives the names some resources have in <paramref name="category"/>: those found before, where they are an object of their own that others name too.</summary>
    private Names NamesAt(ObjectPlace place, PdfDictionary resources, PdfName category, out bool isNew)
    {
        var at = place.EndBelow(category, resources.GetRaw(category));
        var key = (at.Holder, PathOf(at));
        isNew = !_names.TryGetValue(key, out var names);

        if (names is null)
        {
            names = new Names(at);
            _names.Add(key, names);
        }

        return names;
    }

    private PdfDictionary Entries(PdfObject? raw)
    {
        var entries = raw.AsDictionary() ?? [];
        _marks.Weigh(entries.Count * (long)EntryCost);
        return entries;
    }

    /// <summary>Goes through what a stream draws that no content names.</summary>
    private void Shown(PdfReference value)
    {
        Alone(value, _none, _giveNone);
        _ = _roots.Add(value.Target().Number);
    }

    /// <summary>Goes through what a stream drawn otherwise than by its name in a content, which cannot be left out where it is drawn: one that is hidden draws nothing.</summary>
    private void Alone(PdfObject value, Source inherited, Givers givers, bool isGlyph = false)
    {
        // One is hidden, and emptied, once: many names may lead to it.
        if (value is PdfReference reference && Drawn(reference, inherited, givers, isGlyph) is LayerVerdict.Hidden && !_written.ContainsKey(reference.Target().Number)
            && _document.GetObject(reference.Target()) is PdfStream { Data.Length: > 0 } hidden)
        {
            var dictionary = hidden.Dictionary.Clone();
            _ = dictionary.Remove(LayerKeys.OC);
            _ = dictionary.Remove(PdfName.Filter);
            _ = dictionary.Remove(PdfName.Get("DecodeParms"));
            _written.Add(reference.Target().Number, (reference.Target(), new PdfStream(dictionary, PdfStreamData.FromMemory(default))));
        }
    }

    /// <summary>Says what becomes of a stream, once, and has what it draws gone through; one that is shown waits on nothing any more.</summary>
    private LayerVerdict Drawn(PdfReference reference, Source inherited, Givers givers, bool isGlyph = false)
    {
        var id = reference.Target();

        if (_drawn.TryGetValue(id.Number, out var known))
        {
            // It draws with these as well, and was gone through with others.
            _inheriting.GetValueOrDefault(id.Number)?.Add(givers);
            return known.Verdict;
        }

        var stream = _document.GetObject(id) as PdfStream;
        var verdict = _reduction.Of(stream?.Dictionary.GetRaw(LayerKeys.OC));
        _drawn.Add(id.Number, (id, verdict));

        if (stream is null || verdict is LayerVerdict.Hidden)
        {
            return verdict;
        }

        if (verdict is not LayerVerdict.Kept)
        {
            new ObjectPlace(id, []).Edit(_document, held => Settle(held, verdict), keepsCopy: true);
        }

        if (stream.Dictionary.GetArray(Alternates) is { } alternates)
        {
            GoThroughAlternates(id, alternates);
        }

        if (stream.Dictionary.GetName(PdfName.Subtype) is not { } subtype || subtype == Form)
        {
            if (PdfPage.Present(stream.Dictionary.GetRaw(PdfName.Resources)) is null)
            {
                _inheriting.Add(id.Number, new Heir(givers));
            }

            // A pattern starts afresh, and so does an appearance.
            var start = (isGlyph || stream.Dictionary.GetName(PdfName.Subtype) == Form) && !ReferenceEquals(givers, _giveNone) ? PdfContentTextState.OfForm : PdfContentTextState.Initial;
            _pending.Push(() => GoThroughStream(id, inherited, start));
        }

        return verdict;
    }

    /// <summary>Writes what <paramref name="held"/> waits on now.</summary>
    private static void Settle(PdfDictionary held, LayerVerdict verdict)
    {
        if (verdict is LayerVerdict.Reduced { Condition: var condition })
        {
            held.Set(LayerKeys.OC, condition);
        }
        else
        {
            _ = held.Remove(LayerKeys.OC);
        }
    }

    /// <summary>Goes through the images a viewer may show in place of one.</summary>
    private void GoThroughAlternates(PdfObjectId image, PdfArray alternates)
    {
        _marks.Weigh(alternates.Count * (long)EntryCost);
        var left = new PdfArray(alternates.Count);
        var isSame = true;

        foreach (var item in alternates)
        {
            var alternate = item.AsDictionary();
            var verdict = _reduction.Of(alternate.GetRaw(LayerKeys.OC));
            isSame &= verdict is LayerVerdict.Kept;

            if (verdict is LayerVerdict.Kept)
            {
                left.Add(item);
            }
            else if (verdict is not LayerVerdict.Hidden)
            {
                var written = alternate!.Clone();
                Settle(written, verdict);
                left.Add(written);
            }
        }

        if (!isSame)
        {
            new ObjectPlace(image, []).Edit(_document, held => held.Set(Alternates, left), keepsCopy: true);
        }
    }

    /// <summary>Goes through what draws and stays, from the pages down, to say which names are still used.</summary>
    private void FindUsed()
    {
        var reached = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<int>(_roots);

        while (pending.TryPop(out var number))
        {
            if (_drawn.GetValueOrDefault(number).Verdict is not (null or LayerVerdict.Hidden) && reached.Add(number) && _uses.TryGetValue(number, out var use))
            {
                Follow(use, pending.Push);

                foreach (var givers in _inheriting.GetValueOrDefault(number) is { IsShared: true } heir ? heir.Givers.Where(static givers => !givers.IsFollowed) : [])
                {
                    givers.IsFollowed = true;
                    givers.All.ForEach(of => Follow(new Use.Whole(of.Source), pending.Push));
                }
            }
        }

        Forget(reached);
    }

    /// <summary>Notes the names something drawn uses, and gives the streams they lead to, by number, to <paramref name="reach"/>.</summary>
    private void Follow(Use use, Action<int> reach)
    {
        switch (use)
        {
            case Use.Whole(var source) when !_whole.Add((source.Place.Holder, PathOf(source.Place))):
                break;
            case Use.Whole(var source):
                foreach (var names in source.Scope.All)
                {
                    names.IsUsedElsewhere = true;
                }

                foreach (var category in Categories)
                {
                    foreach (var (_, value) in Entries(ValueAt(source.Place).GetRaw(category)))
                    {
                        Reach(category, value);
                    }
                }

                break;
            case Use.Named(var sources, var kept, var gone):
                foreach (var names in sources.SelectMany(static source => source.Scope.All))
                {
                    names.Used.UnionWith(kept);
                    names.Dropped.UnionWith(gone);
                }

                foreach (var category in Categories)
                {
                    var entries = ValueAt(sources[0].Place).GetDictionary(category);

                    foreach (var value in kept.Select(entries.GetRaw).OfType<PdfObject>())
                    {
                        Reach(category, value);
                    }
                }

                break;
        }

        void Reach(PdfName category, PdfObject value)
        {
            if (category == PdfName.Font)
            {
                foreach (var (_, glyph) in Entries(value.AsDictionary().GetRaw(CharProcs)))
                {
                    Reach(Pattern, glyph);
                }
            }
            else if ((category == ExtGState ? value.AsDictionary().GetDictionary(SMask).GetRaw(G) : value) is PdfReference drawn)
            {
                reach(drawn.Target().Number);
            }
        }
    }

    /// <summary>Has the names of the resources of what is no longer drawn dropped, which what is drawn may share: only that one used them, it may be.</summary>
    /// <param name="reached">What is drawn, by number.</param>
    private void Forget(HashSet<int> reached)
    {
        var pending = new Stack<PdfObjectId>(_drawn.Where(drawn => !reached.Contains(drawn.Key)).Select(static drawn => drawn.Value.Id));

        while (pending.TryPop(out var id))
        {
            if (_document.GetObject(id) is not PdfStream { Dictionary: var dictionary } || dictionary.GetRaw(PdfName.Resources) is not { } raw || raw.AsDictionary() is not { } resources)
            {
                continue;
            }

            foreach (var category in (PdfName[])[Properties, PdfName.XObject, Pattern, ExtGState])
            {
                var entries = Entries(resources.GetRaw(category));
                var place = new ObjectPlace(id, []).EndBelow(PdfName.Resources, raw).EndBelow(category, resources.GetRaw(category));

                if (_names.GetValueOrDefault((place.Holder, PathOf(place))) is { } names)
                {
                    List(names);
                    names.Dropped.UnionWith(entries.Select(static entry => entry.Key));
                }

                foreach (var (_, value) in category == PdfName.XObject ? entries : [])
                {
                    if (value is PdfReference drawn && _drawn.TryAdd(drawn.Target().Number, (drawn.Target(), LayerVerdict.Hidden.Instance)))
                    {
                        pending.Push(drawn.Target());
                    }
                }
            }
        }
    }

    /// <summary>Gives the names no content uses any more.</summary>
    private HashSet<PdfName> GoneOf(Names names)
    {
        // An XObject hidden is drawn nowhere, whatever else a content writes by that name.
        var gone = new HashSet<PdfName>(names.Verdicts
            .Where(named => named.Value is not LayerVerdict.Reduced && (named.Value is LayerVerdict.Hidden && ValueAt(names.Place).Get(named.Key) is PdfStream || !names.Used.Contains(named.Key)))
            .Select(static named => named.Key));

        if (!names.IsUsedElsewhere)
        {
            var held = ValueAt(names.Place);
            gone.UnionWith(names.Dropped.Where(name => !names.Used.Contains(name) && held.GetRaw(name) is not null));
        }

        return gone;
    }

    /// <summary>Takes <paramref name="gone"/> out of a dictionary contents draw with, written in <paramref name="holder"/>, and writes what the others wait on now.</summary>
    private void Finish(Names names, PdfDictionary holder, HashSet<PdfName> gone)
    {
        // One written in another of the same object went with it.
        if (names.Place.In(holder) is not { } held)
        {
            return;
        }

        foreach (var name in gone)
        {
            if (held.GetRaw(name) is PdfReference reference && _drawn.ContainsKey(reference.Target().Number))
            {
                _ = XObjects.Add(reference.Target());
            }

            _ = held.Remove(name);
        }

        foreach (var (name, verdict) in names.Verdicts)
        {
            if (verdict is LayerVerdict.Reduced { Condition: var condition })
            {
                held.Set(name, condition);
            }
        }
    }

    // ---- Annotations ----

    private bool GoThroughAnnotations(PdfDictionary page, PdfObjectId id)
    {
        var raw = page.GetRaw(PdfName.Annots);

        if (raw.AsArray() is not { } annotations || (raw is PdfReference shared && !_met.Add(shared.Target().Number)))
        {
            return false;
        }

        _marks.Weigh(annotations.Count * (long)EntryCost);
        var written = new PdfObject?[annotations.Count];
        var removed = new Stack<int>();

        for (var at = 0; at < written.Length; at++)
        {
            written[at] = annotations[at];

            if (annotations[at].AsDictionary() is { } annotation && !IsAnnotationKept(annotation, annotations[at], out var left))
            {
                written[at] = left;

                if (left is null)
                {
                    removed.Push(at);
                }
            }
        }

        RemoveAnswers(annotations, written, removed);

        if (written.Zip(annotations).All(static pair => ReferenceEquals(pair.First, pair.Second)))
        {
            return false;
        }

        var list = new PdfArray(written.OfType<PdfObject>());

        if (raw is PdfReference reference)
        {
            _document.SetObject(reference.Target(), list);
        }
        else
        {
            new ObjectPlace(id, []).Edit(_document, held => held.Set(PdfName.Annots, list), keepsCopy: true);
        }

        return true;
    }

    /// <summary>Goes through an annotation; false where its page lists something else in its place, or nothing.</summary>
    private bool IsAnnotationKept(PdfDictionary annotation, PdfObject raw, out PdfObject? left)
    {
        left = raw;

        // One that another page lists as well was gone through there.
        if (raw is PdfReference reference && !_met.Add(reference.Target().Number))
        {
            left = Annotations.Contains(reference.Target().Number) ? null : raw;
            return left is not null;
        }

        var verdict = _reduction.Of(annotation.GetRaw(LayerKeys.OC));
        var isField = annotation.GetName(PdfName.Subtype) == Widget;

        if (verdict is LayerVerdict.Hidden && !isField)
        {
            left = null;
            return false;
        }

        foreach (var state in Appearances)
        {
            switch (annotation.GetDictionary(AP).GetRaw(state))
            {
                case PdfReference appearance when appearance.Resolve() is PdfStream:
                    Shown(appearance);
                    break;
                case var states:
                    foreach (var appearance in Entries(states).Select(static state => state.Value).OfType<PdfReference>())
                    {
                        Shown(appearance);
                    }

                    break;
            }
        }

        if (verdict is LayerVerdict.Kept)
        {
            return true;
        }

        var written = annotation.Clone();
        Settle(written, verdict);

        if (verdict is LayerVerdict.Hidden)
        {
            Hide(written);
            _document.Report(new PdfOperationEntry(
                PdfOperationCode.LayerFieldHidden,
                string.Create(CultureInfo.InvariantCulture, $"The page at index {_page.Value} has a form field in a layer taken out: the field stays in the form, and is hidden."),
                _page,
                (raw as PdfReference)?.Target()));
        }

        if (raw is PdfReference own)
        {
            _document.SetObject(own.Target(), written);
            return true;
        }

        left = written;
        return false;
    }

    /// <summary>Hides a form field: by its flag, or, where the document claims PDF/A, which does not allow that one, by giving it no size.</summary>
    private void Hide(PdfDictionary field)
    {
        if (_document.Claims.Read().Claims.PdfAPart > 0)
        {
            field.Set(Rect, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(0)]));
        }
        else
        {
            field.Set(F, PdfInteger.Create(field.GetInteger(F, 0) | HiddenFlag));
        }
    }

    /// <summary>Removes the windows and the replies of the annotations removed, and theirs, and keeps what names them all.</summary>
    private void RemoveAnswers(PdfArray annotations, PdfObject?[] written, Stack<int> removed)
    {
        if (removed.Count == 0)
        {
            return;
        }

        var answers = new Dictionary<int, List<int>>(SeededComparer.Instance);
        var windows = new Dictionary<int, int>(SeededComparer.Instance);

        for (var at = 0; at < written.Length; at++)
        {
            var annotation = annotations[at].AsDictionary();

            if (annotation.GetName(PdfName.Subtype) == Popup && annotations[at] is PdfReference window)
            {
                _ = windows.TryAdd(window.Target().Number, at);
            }

            // A form field answers nothing.
            foreach (var key in annotation.GetName(PdfName.Subtype) is var subtype && subtype == Popup ? [PdfName.Parent] : subtype == Widget ? [] : new[] { InReplyTo })
            {
                if (annotation.GetRaw(key) is PdfReference answered)
                {
                    (CollectionsMarshal.GetValueRefOrAddDefault(answers, answered.Target().Number, out _) ??= []).Add(at);
                }
            }
        }

        while (removed.TryPop(out var at))
        {
            var annotation = annotations[at].AsDictionary();

            if (annotation.GetInteger(StructParent) is { } key)
            {
                _ = Keys.Add(key);
            }

            if (annotation.GetRaw(Popup) is PdfReference opened && windows.TryGetValue(opened.Target().Number, out var own))
            {
                Remove(own);
            }

            if (annotations[at] is PdfReference reference && Annotations.Add(reference.Target().Number))
            {
                _removed.Add(reference.Target());

                foreach (var answer in answers.GetValueOrDefault(reference.Target().Number) ?? [])
                {
                    Remove(answer);
                }
            }
        }

        void Remove(int at)
        {
            if (written[at] is not null)
            {
                written[at] = null;
                removed.Push(at);
            }
        }
    }

    /// <summary>What the layers decide of a content.</summary>
    /// <param name="scope">What they decide of the names of its resources.</param>
    /// <param name="resources">The resources it draws with.</param>
    /// <param name="fonts">The fonts read before.</param>
    private sealed class Decisions(Scope scope, PdfDictionary? resources, ShownFonts fonts) : IPdfContentEdit
    {
        private readonly PdfResourceFonts _fonts = new(resources, fonts);
        private readonly PdfDictionary? _properties = resources.GetDictionary(Properties);

        /// <inheritdoc/>
        public PdfContentSection SectionOf(PdfName tag, PdfName properties)
        {
            var named = scope.Properties.Verdicts.GetValueOrDefault(properties, LayerVerdict.Kept.Instance);
            return tag != LayerKeys.OC ? PdfContentSection.Kept : named switch
            {
                LayerVerdict.Shown => PdfContentSection.Unwrapped,
                LayerVerdict.Hidden => PdfContentSection.Removed,
                LayerVerdict.Kept or LayerVerdict.Reduced => PdfContentSection.Kept,
            };
        }

        /// <inheritdoc/>
        public int? MarkOf(PdfName properties) => _properties.GetDictionary(properties).GetInteger(Mcid) is { } mark and >= 0 and <= int.MaxValue ? (int)mark : null;

        /// <inheritdoc/>
        public bool Draws(PdfName name) => !scope.XObjects.Verdicts.ContainsKey(name);

        /// <inheritdoc/>
        public ShownFont? Font(PdfName name) => _fonts.Font(name);

        /// <inheritdoc/>
        public (ShownFont? Font, double Size)? StateFont(PdfName name) => _fonts.StateFont(name);
    }
}
