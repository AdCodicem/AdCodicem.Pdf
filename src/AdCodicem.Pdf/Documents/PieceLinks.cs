using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The links of a volume's parts to one another's files (M07, <i>Links between pieces</i>): which part the file a link opens
/// is, and where in the document written the link leads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which actions.</b> A go-to of another file (<c>GoToR</c>), one of an embedded file (<c>GoToE</c>,
/// <see cref="EmbeddedTarget"/>), a <c>Launch</c> and a <c>URI</c>, each of a PDF file (<see cref="LinkedFile"/>). One that opens a part becomes a go-to, wherever the part holds it; what runs after it stays.
/// </para>
/// <para>
/// <b>Which place.</b> The destination the action gives, else the one its address does: a page by its number in the part's
/// document, a name through the names the merge gave that document's destinations. A part given several times is one
/// document, and a page lands on its first copy. A link that names nothing leads to the part's first page, and so does one
/// whose page the volume does not hold or whose name the part does not, which is told apart (<see cref="PieceInside.Lost"/>).
/// </para>
/// <para>
/// <b>What a file cannot make grow.</b> A file, a path, an address and a destination the source holds as objects of their own
/// are read once however many actions name them (<see cref="ReferenceChain"/>), and what is kept of a file is its name, the
/// part it is and where it opens in it. A long name of a destination is written as an object of its own, one for the links that share what gives it. A destination is written with its page and the numbers its fit takes, nothing else it held.
/// </para>
/// </remarks>
internal sealed class PieceLinks
{
    private readonly PdfInternalPieceLinks _options;
    private readonly PieceNames _names;
    private readonly IReadOnlyList<DestinationMap> _maps;
    private readonly IReadOnlyDictionary<int, List<int>> _documents;
    private readonly CatalogOutput _output;

    /// <summary>The page written for each page of a document that a link named one of, by the document's first part.</summary>
    private readonly Dictionary<int, Dictionary<int, int>> _pages = new(SeededComparer.Instance);

    /// <summary>The destinations links named, by the text of their key: as many as the parts have at most.</summary>
    private readonly Dictionary<string, Name> _named = new(StringComparer.Ordinal);

    /// <summary>The same, by the key a part's map holds, looked at once: a long key may read as a short name.</summary>
    private readonly Dictionary<PdfString, Name> _byKey = new(ReferenceEqualityComparer.Instance);

    /// <summary>Builds the links of a volume's parts.</summary>
    /// <param name="options">What the caller chose.</param>
    /// <param name="names">The names each part answers to, by part.</param>
    /// <param name="maps">Where each part's destinations land, by part, complete when the first part is copied.</param>
    /// <param name="documents">The parts of each document, by the document's first part.</param>
    /// <param name="output">The document written.</param>
    public PieceLinks(PdfInternalPieceLinks options, IReadOnlyList<IReadOnlyList<string>> names, IReadOnlyList<DestinationMap> maps, IReadOnlyDictionary<int, List<int>> documents, CatalogOutput output)
    {
        (_options, _maps, _documents, _output) = (options, maps, documents, output);
        _names = new PieceNames(options.Matching == PdfPieceLinkMatching.RelativePath);

        for (var part = 0; part < names.Count; part++)
        {
            foreach (var name in names[part])
            {
                _names.Add(name, output.Layout[part].Origin);
            }
        }

        // A member of a portfolio that stays attached: a link to it leads to no other of its name.
        foreach (var (group, member) in output.Settings.Unpacking?.Left ?? [])
        {
            _names.AddOutside(member.Name, group);
        }
    }

    /// <summary>Gets a value indicating whether a link made internal, written, leads to a page, and so names no structure element.</summary>
    public bool LeadsToPage { get; private set; }

    /// <summary>Gets the part the first of those links is of, as a report names it.</summary>
    public int? LeadingPart { get; private set; }

    /// <summary>
    /// Tells whether a link made internal, written, leads to the destination of the document written whose key is
    /// <paramref name="key"/>, and gives the part the first is of, as a report names it.
    /// </summary>
    public bool LeadsTo(PdfString key, out int? part)
    {
        var name = _named.Count > 0 ? _named.GetValueOrDefault(NameKeys.TextOf(DestinationMap.Key(key))) : null;
        part = name?.LeadingPart;
        return name is { IsLed: true };
    }

    /// <summary>Gives the destination whose key is <paramref name="key"/>, <paramref name="shared"/> where a part's map holds it for every link.</summary>
    private Name NameOf(PdfString key, bool shared)
    {
        if (shared && _byKey.TryGetValue(key, out var known))
        {
            return known;
        }

        var text = NameKeys.TextOf(DestinationMap.Key(key));

        if (!_named.TryGetValue(text, out var name))
        {
            _named.Add(text, name = new Name());
        }

        if (shared)
        {
            _byKey.Add(key, name);
        }

        return name;
    }

    /// <summary>A named destination a link of another part named.</summary>
    internal sealed class Name
    {
        /// <summary>Gets a value indicating whether a link that leads to it was written.</summary>
        public bool IsLed { get; private set; }

        /// <summary>Gets the part the first of those links is of, as a report names it.</summary>
        public int? LeadingPart { get; private set; }

        /// <summary>Records a link of <paramref name="part"/> that leads to it, written.</summary>
        public void Lead(int? part)
        {
            LeadingPart = IsLed ? LeadingPart : part;
            IsLed = true;
        }
    }

    /// <summary>Gives what an action that opens <paramref name="landing"/>'s file did, after what holds it, for a report, and its code.</summary>
    /// <param name="holder">What holds the action: <c>A link on page 3</c>.</param>
    /// <param name="landing">Where it leads.</param>
    public static (PdfOperationCode Code, string Message) Told(string holder, PieceLanding landing)
    {
        var file = FileOf(landing);

        return landing switch
        {
            PieceInside { Lost: null, Read: var read, Part: var part } => (
                PdfOperationCode.LinkMadeInternal,
                string.Create(CultureInfo.InvariantCulture, $"{holder} opened the file '{file}', part {part}{(read is null ? null : ", at ")}{read}: it leads to it in the document written.")),
            PieceInside { Lost: { } lost, Part: var part } => (
                PdfOperationCode.LinkDestinationMissing,
                string.Create(CultureInfo.InvariantCulture, $"{holder} opened the file '{file}', part {part}, at {lost}: it leads to that part's first page.")),
            PieceAmbiguous => (PdfOperationCode.LinkAmbiguous, $"{holder} opens the file '{file}', a name that several files have, parts or members of a portfolio left attached: it was left as it is."),
            PieceElsewhere => (PdfOperationCode.LinkUnresolved, $"{holder} opens {Named(landing)}, none of the parts: it was left as it is."),
        };
    }

    /// <summary>Gives the file <paramref name="landing"/>, one that is none of the parts, opens, for a message.</summary>
    public static string Named(PieceLanding landing) => landing.File is null ? "an embedded file its action does not name" : $"the file '{FileOf(landing)}'";

    /// <summary>Gives the name of the file <paramref name="landing"/> opens, cut for a message as a name's quote is.</summary>
    public static string FileOf(PieceLanding landing) =>
        landing.File is { } name ? FileQuote.Keyword(Encoding.UTF8.GetBytes(name)) : string.Empty;

    /// <summary>
    /// Gives the page written for page <paramref name="page"/> of the document whose first part is <paramref name="origin"/>,
    /// its first copy; null where no part copies it.
    /// </summary>
    private PdfObjectId? PageOf(int origin, long page)
    {
        if (!_pages.TryGetValue(origin, out var pages))
        {
            _pages.Add(origin, pages = new Dictionary<int, int>(SeededComparer.Instance));

            foreach (var part in _documents[origin])
            {
                var (_, given, first) = _output.Layout[part];

                for (var i = 0; i < given.Length; i++)
                {
                    _ = pages.TryAdd(given[i], first + i);
                }
            }
        }

        return page is >= 0 and <= int.MaxValue && pages.TryGetValue((int)page, out var written) ? _output.Tree.Page(written) : null;
    }

    /// <summary>Gives the first page written of the document whose first part is <paramref name="origin"/>; null where its parts give none.</summary>
    private PdfObjectId? FirstOf(int origin)
    {
        foreach (var part in _documents[origin])
        {
            if (_output.Layout[part] is { Pages.Length: > 0 } given)
            {
                return _output.Tree.Page(given.FirstPage);
            }
        }

        return null;
    }

    /// <summary>
    /// Where in a part a link leads, what it named that the document written lacks (<see cref="PieceInside.Lost"/>), and how its
    /// page was read where it does not say it plainly (<see cref="PieceInside.Read"/>).
    /// </summary>
    private sealed record Place(PdfObject Destination, string? Lost = null, string? Read = null, Name? Name = null);

    /// <summary>What is kept of a PDF file a string of the source names.</summary>
    /// <param name="Name">The file's name; null where none is known.</param>
    /// <param name="Origin">The first part of the document it is, <see cref="PieceNames.Ambiguous"/> for several; null for none.</param>
    /// <param name="Place">Where in its part the string says it opens; null where it is not one part.</param>
    private sealed record Opened(string? Name, int? Origin, Place? Place);

    /// <summary>The links of one part, read as it is copied.</summary>
    /// <param name="links">The links of the volume.</param>
    /// <param name="map">Where the part's own destinations land, whose chains of references the links are read through.</param>
    /// <param name="names">The names the part answers to.</param>
    /// <param name="onServer">Whether the part's relative addresses are of a server's.</param>
    /// <param name="part">The part, as a report names it.</param>
    internal sealed class View(PieceLinks links, DestinationMap map, IReadOnlyList<string> names, bool onServer, int? part)
    {
        private static readonly PdfName D = PdfName.Get("D");
        private static readonly PdfName F = PdfName.Get("F");
        private static readonly PdfName GoTo = PdfName.Get("GoTo");
        private static readonly PdfName GoToE = PdfName.Get("GoToE");
        private static readonly PdfName GoToR = PdfName.Get("GoToR");
        private static readonly PdfName Launch = PdfName.Get("Launch");
        private static readonly PdfName S = PdfName.Get("S");
        private static readonly PdfName T = PdfName.Get("T");
        private static readonly PdfName UriKey = PdfName.Get("URI");
        private static readonly PdfName Win = PdfName.Get("Win");
        private static readonly PdfName Xyz = PdfName.Get("XYZ");

        /// <summary>The keys of an action that opens a file, none of which a go-to has.</summary>
        private static readonly PdfName[] Opening = [F, T, Win, UriKey, PdfName.Get("NewWindow"), PdfName.Get("IsMap"), PdfName.Get("SD"), PdfName.Get("Mac"), PdfName.Get("Unix")];

        private const string HexDigits = "0123456789ABCDEF";

        /// <summary>The longest name read as telling a page, in bytes: <c>page3D</c> and a number, in two bytes a character.</summary>
        private const int MaxPageName = 64;

        /// <summary>The folders the part's relative links are followed from.</summary>
        private readonly PieceNames.Folder[] _folders = links._names.FoldersOf(names);

        private readonly Dictionary<PdfObjectId, PieceLanding?> _actions = [];
        private readonly Dictionary<PdfObjectId, Opened?> _files = [];

        /// <summary>The file each string the source holds as an object of its own names, by what the string is.</summary>
        private readonly Dictionary<PdfObjectId, Opened?>[] _texts = [[], [], []];

        /// <summary>The file each link, embedded file or annotation that chains of links share gives.</summary>
        private readonly Dictionary<PdfObject, Opened?> _shared = new(ReferenceEqualityComparer.Instance);

        /// <summary>Where each destination the source holds as an object of its own leads, by the part it is looked up in.</summary>
        private readonly Dictionary<int, Dictionary<PdfObjectId, Place>> _places = new(SeededComparer.Instance);

        /// <summary>What the pages, the fits and the operands of those destinations that are objects of their own are.</summary>
        private readonly DestinationOperands _operands = new();

        /// <summary>The files embedded in the part, which its go-to actions of an embedded file name; null until it is copied.</summary>
        private EmbeddedTarget? _embedded;

        /// <summary>What a string that names a file is.</summary>
        private enum Writing
        {
            /// <summary>A path of a file specification.</summary>
            Path,

            /// <summary>An address.</summary>
            Address,

            /// <summary>The name of an embedded file.</summary>
            Embedded,
        }

        /// <summary>Gets a value indicating whether a link to a file that is none of the parts is removed.</summary>
        public bool RemovesUnresolved => links._options.Unresolved == PdfUnresolvedPieceLinks.Remove;

        /// <summary>Reads the part, from now on, through <paramref name="document"/>, the instance of its document it is copied from.</summary>
        public void Bind(PdfDocument document) => _embedded = new EmbeddedTarget(map, document);

        /// <summary>Lets go of what was read of the part.</summary>
        public void Clear()
        {
            _actions.Clear();
            _files.Clear();
            Array.ForEach(_texts, texts => texts.Clear());
            _shared.Clear();
            _places.Clear();
            _operands.Clear();
            _embedded = null;
        }

        /// <summary>Gives where <paramref name="action"/>, as what runs it holds it, leads; null where it opens no PDF file.</summary>
        public PieceLanding? Of(PdfObject action)
        {
            if (action is not PdfReference reference)
            {
                return action.AsDictionary() is { } held ? Read(held) : null;
            }

            if (!map.TryRecall(reference, _actions, out var key, out var landing))
            {
                landing = map.Chain.Value(reference, key).AsDictionary() is { } read ? Read(read) : null;
                ReferenceChain.Remember(reference, _actions, key, landing);
            }

            return landing;
        }

        /// <summary>Makes <paramref name="action"/>, one that leads to <paramref name="landing"/>, a go-to that does, in place; what runs after it stays.</summary>
        public void Lead(PdfDictionary action, PieceInside landing)
        {
            // Its /SD, an element of the other file, goes with the keys that open it: PDF/UA-2 asks for one.
            if (landing.Name is { } name)
            {
                name.Lead(part);
            }
            else
            {
                links.LeadingPart = links.LeadsToPage ? links.LeadingPart : part;
                links.LeadsToPage = true;
            }

            foreach (var key in Opening)
            {
                _ = action.Remove(key);
            }

            action.Set(S, GoTo);
            action.Set(D, landing.Destination);
        }

        /// <summary>Gives where the action <paramref name="action"/> leads; null where it opens no PDF file.</summary>
        public PieceLanding? Read(PdfDictionary action)
        {
            if (action.GetRaw(S) is not PdfName type)
            {
                return null;
            }

            var opened = type == UriKey ? Text(action.GetRaw(UriKey), Writing.Address)
                : type == GoToR ? FileOf(action.GetRaw(F))
                : type == GoToE ? Embedded(action)
                : type == Launch ? FileOf(action.GetRaw(F) ?? action.GetRaw(Win))
                : null;

            if (opened is null)
            {
                return null;
            }

            if (opened.Origin == PieceNames.Ambiguous)
            {
                return new PieceAmbiguous(opened.Name);
            }

            if (opened is not { Origin: { } origin, Place: { } place } || links.FirstOf(origin) is not { } first)
            {
                return new PieceElsewhere(opened.Name, type == GoToE);
            }

            if ((type == GoToR || type == GoToE) && action.GetRaw(D) is { } destination)
            {
                place = PlaceOf(destination, origin, first);
            }

            return new PieceInside(opened.Name, origin, place.Destination, place.Lost, place.Read) { Name = place.Name };
        }

        /// <summary>Gives the file that <paramref name="action"/>, a go-to of an embedded file, opens; one with no name is told as unnamed.</summary>
        private Opened? Embedded(PdfDictionary action)
        {
            Debug.Assert(_embedded is not null, "A part's links are read as it is copied, once its document is bound.");
            var (target, root) = (action.GetRaw(T), action.GetRaw(F));

            if (root is not null && EmbeddedTarget.IsNone(target))
            {
                return FileOf(root);
            }

            if (_embedded.Read(target, elsewhere: root is not null) is not { } read)
            {
                return Looked(LinkedFile.Unnamed);
            }

            if (read.Shared is null)
            {
                return Text(read.Name, Writing.Embedded) ?? Looked(LinkedFile.Unnamed);
            }

            if (!_shared.TryGetValue(read.Shared, out var opened))
            {
                _shared.Add(read.Shared, opened = Text(read.Name, Writing.Embedded) ?? Looked(LinkedFile.Unnamed));
            }

            return opened;
        }

        /// <summary>Gives the file <paramref name="specification"/>, as an action holds it, names.</summary>
        private Opened? FileOf(PdfObject? specification)
        {
            if (specification is not PdfReference reference)
            {
                return Specified(specification);
            }

            if (!map.TryRecall(reference, _files, out var key, out var opened))
            {
                opened = Specified(map.Chain.Value(reference, key));
                ReferenceChain.Remember(reference, _files, key, opened);
            }

            return opened;
        }

        private Opened? Specified(PdfObject? specification) =>
            LinkedFile.Named(specification) is { } named ? Text(named.Text, named.IsAddress ? Writing.Address : Writing.Path) : null;

        /// <summary>Gives the PDF file the string <paramref name="text"/> names; null where it names none.</summary>
        private Opened? Text(PdfObject? text, Writing writing)
        {
            if (text is not PdfReference reference)
            {
                return Read(text);
            }

            var memo = _texts[(int)writing];

            if (!map.TryRecall(reference, memo, out var key, out var opened))
            {
                opened = Read(map.Chain.Value(reference, key));
                ReferenceChain.Remember(reference, memo, key, opened);
            }

            return opened;

            Opened? Read(PdfObject? value) => value is not PdfString read ? null : Looked(writing switch
            {
                Writing.Path => LinkedFile.OfPath(read),
                Writing.Address => LinkedFile.OfUri(read, onServer),
                Writing.Embedded => LinkedFile.OfEmbedded(read),
                _ => throw new UnreachableException(),
            });
        }

        /// <summary>
        /// Gives what is kept of <paramref name="file"/>, looked up at once: what an address says after its file may be long, and
        /// is not held for each address of the source.
        /// </summary>
        [return: NotNullIfNotNull(nameof(file))]
        private Opened? Looked(LinkedFile? file)
        {
            if (file is null)
            {
                return null;
            }

            var origin = links._names.Find(file, _folders);
            var place = origin is { } part and not PieceNames.Ambiguous && links.FirstOf(part) is { } first ? ByParameters(file, part, first) : null;
            return new Opened(file.Name, origin, place);
        }

        /// <summary>Gives where the destination <paramref name="destination"/> of another file leads in part <paramref name="origin"/>.</summary>
        private Place PlaceOf(PdfObject destination, int origin, PdfObjectId first)
        {
            if (destination is not PdfReference reference)
            {
                return Placed(destination, origin, first);
            }

            if (!_places.TryGetValue(origin, out var places))
            {
                _places.Add(origin, places = []);
            }

            if (!map.TryRecall(reference, places, out var key, out var place))
            {
                place = Placed(map.Chain.Value(reference, key), origin, first);
                ReferenceChain.Remember(reference, places, key, place);
            }

            return place;
        }

        private Place Placed(PdfObject destination, int origin, PdfObjectId first)
        {
            switch (destination)
            {
                case PdfNull:
                    return new Place(Top(first));

                case PdfName or PdfString:
                    return Named(destination, origin, first);

                case PdfArray { Count: > 0 } array when _operands.Read(array[0]) is PdfInteger number:
                    return links.PageOf(origin, number.Value) is not { } page ? NoPage(number.Value, first)
                        : new Place(DestinationReader.Remote(array, _operands) is { } read ? OpenActionReader.Written(read, PdfObjectCopier.Own(page)) : Top(page));

                default:
                    return new Place(Top(first), "a destination that names no page of another file");
            }
        }

        /// <summary>Gives where the open parameters of <paramref name="file"/> lead, a name before a page, which it says more than.</summary>
        private Place ByParameters(LinkedFile file, int origin, PdfObjectId first) =>
            file.Opens.NamedDestination is { } name ? Named(PdfString.FromText(name), origin, first, file.WrittenName)
            : file.Opens.Page is not { } page ? new Place(Shown(first, file.Opens.View))
            : links.PageOf(origin, page.Value) is { } written ? new Place(Shown(written, file.Opens.View))
            : NoPage(page.Value, first);

        /// <summary>
        /// Gives the destination of page <paramref name="page"/> shown as <paramref name="view"/> says. Its distances are from
        /// the page's upper left corner, where a destination's are in its user space: the page's box, in a document closed by
        /// now, is not read again for them, and the top of the page is shown.
        /// </summary>
        private static PdfArray Shown(PdfObjectId page, PdfOpenView? view) => view switch
        {
            PdfZoomView zoom => OpenActionReader.Written(new PdfDestination(default) { Fit = PdfDestinationFit.XYZ, Zoom = zoom.Zoom }, PdfObjectCopier.Own(page)),
            PdfFitView fit => OpenActionReader.Written(new PdfDestination(default) { Fit = fit.Fit }, PdfObjectCopier.Own(page)),
            PdfRectangleView or null => Top(page),
        };

        private Place Named(PdfObject name, int origin, PdfObjectId first, string? written = null)
        {
            var landing = links._maps[origin].Resolve(name);

            if (landing.Fate == DestinationFate.Missing && written is not null)
            {
                landing = Encoded(written, origin) ?? landing;
            }

            if (landing.Fate == DestinationFate.Missing && PageNamed(name) is { } number && links.PageOf(origin, number - 1L) is { } read)
            {
                return new Place(Top(read), Read: string.Create(CultureInfo.InvariantCulture, $"page {number - 1}, read from the name {DestinationMap.Quote(name)}, which it does not hold"));
            }

            if (landing.Fate != DestinationFate.Kept)
            {
                return new Place(
                    Top(first),
                    landing.Page is { } page
                        ? string.Create(CultureInfo.InvariantCulture, $"the named destination {DestinationMap.Quote(name)}, whose page {page} was not copied")
                        : $"the named destination {DestinationMap.Quote(name)}, which it does not hold");
            }

            // The part's own key is one object of its map; a name written as the link has it is the link's, or one several share.
            var lands = landing.Written is { } key ? map.Repeated(key) : landing.Name ?? name;
            return new Place(
                lands is PdfString { Bytes.Length: > DestinationMap.MaxRepeated } ? map.WriteOnce(lands) : lands,
                Name: links.NameOf((PdfString)(landing.Written ?? landing.Name ?? name), shared: landing.Written is not null));
        }

        /// <summary>
        /// Gives where the name an address writes as <paramref name="written"/> lands, as a browser names the destinations of
        /// its documents: by the fragment as its page wrote it, encoded where an address needs it; by the same of its text, which
        /// a page can have escaped more; then by its text in UTF-8. Null where the part has none of these.
        /// </summary>
        private Landing? Encoded(string written, int origin)
        {
            var text = Encoding.UTF8.GetBytes(Uri.UnescapeDataString(written));

            foreach (var bytes in (ReadOnlySpan<byte[]>)[Fragment(Encoding.UTF8.GetBytes(written)), Fragment(text), text])
            {
                var key = new PdfString(bytes);

                if (links._maps[origin].Resolve(key) is { Fate: not DestinationFate.Missing } landing)
                {
                    return landing with { Name = key };
                }
            }

            return null;
        }

        /// <summary>Gives <paramref name="text"/> percent-encoded as browsers do a fragment (WHATWG URL, <i>fragment percent-encode set</i>), which leaves more as it is than RFC 3986 has it.</summary>
        private static byte[] Fragment(byte[] text)
        {
            var written = new List<byte>(text.Length);

            foreach (var letter in text)
            {
                if (letter is > 0x20 and < 0x7F and not ((byte)'"' or (byte)'<' or (byte)'>' or (byte)'`'))
                {
                    written.Add(letter);
                }
                else
                {
                    written.AddRange([(byte)'%', (byte)HexDigits[letter >> 4], (byte)HexDigits[letter & 0xF]]);
                }
            }

            return [.. written];
        }

        /// <summary>
        /// Gives the page, counted from 1, that <paramref name="name"/> tells where no destination has it: <c>page2</c>, or
        /// <c>page3D2</c>, which is what LibreOffice makes of a link to <c>piece.pdf#page=2</c>, the equal sign percent-encoded and its
        /// percent sign dropped; null where it tells none.
        /// </summary>
        /// <remarks><c>page3D2</c> is never page 3 of anything: what follows the number has to be nothing.</remarks>
        private static int? PageNamed(PdfObject name)
        {
            var text = name is PdfName { Value: var value } ? value : name is PdfString { Bytes.Length: <= MaxPageName } held ? held.ToText() : string.Empty;

            if (!text.StartsWith("page", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var digits = text.AsSpan("page".Length);
            digits = digits.StartsWith("3D", StringComparison.OrdinalIgnoreCase) ? digits["3D".Length..] : digits;
            return !digits.ContainsAnyExceptInRange('0', '9') && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var page) ? page : null;
        }

        private static Place NoPage(long page, PdfObjectId first) =>
            new(Top(first), string.Create(CultureInfo.InvariantCulture, $"page {page}, which was not copied"));

        /// <summary>Gives the destination of the top of page <paramref name="page"/>, the zoom left as it is.</summary>
        private static PdfArray Top(PdfObjectId page) => [PdfObjectCopier.Own(page), Xyz, PdfNull.Instance, PdfNull.Instance, PdfNull.Instance];
    }
}
