using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation.Arlington;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The objects reachable from the trailer, each given its type in the Arlington PDF Model and checked against it
/// once: the keys the model requires, the types of the values, the values of <c>/Type</c> and <c>/Subtype</c>, and
/// the keys the file's version deprecates.
/// </summary>
/// <remarks>
/// <para>
/// The walk goes from the trailer along the model's <c>Link</c> column, with explicit queues: nothing recurses. The
/// objects still to check wait by number, in the order of the level each is reached at — each object and each value
/// written inside another counting as a level, as a breadth-first walk of every value would reach them —; what is
/// written inside an object is checked with that object, before the next one, and an indirect node of a name or number
/// tree is expanded once what is written inside the object being checked is, the nodes of one tree in the order it
/// lists them, depth first, and those of a tree met later before those of one met earlier (#309). The trailer is never checked — its entries are the <c>file.*</c> rules' —, and only the entries that lead
/// into the document are followed: <c>/Encrypt</c>, <c>/Info</c> and <c>/Root</c>, not the arrays a trailer or a
/// cross-reference stream holds of its own, nor <c>/Prev</c> or <c>/XRefStm</c>. A dictionary's keys are taken in
/// ordinal order, an array's elements in order, so that two validations of a file give the same findings in the same
/// order.
/// </para>
/// <para>
/// A value the model links to several objects is typed by the candidates of its kind (the arrays for an array, the
/// others for a dictionary or a stream): the discriminator plan the generator worked out decides on an exact plain
/// value, and otherwise the candidates are scored, a tie leaving the value unchecked. An indirect object is typed by
/// the context that reaches it at the shallowest level — among those at one level, by one that gives it a type of the
/// model's own rather than the universal dictionary or array, and then by the first one met —, and checked once; one a
/// context leaves untyped may still be typed by a later one; a later context that disagrees is not heard. Nothing is typed through a key that points back up the graph
/// (a <c>/Parent</c>, whatever row allows it, the <c>/P</c> of a structure element or an annotation, an outline item's
/// <c>/Prev</c>): such a key is checked, and the object it names left to the context that reaches it top down.
/// </para>
/// <para>
/// A reference to an object the file lacks, or that the reader could not produce — an object stream an encryption
/// hides, an object cut at a limit —, counts as present and is not checked: those are
/// <see cref="PdfValidationRuleIds.ObjectReferenceMissing"/>'s and the cross-reference rules' faults. In a
/// dictionary, <c>null</c> is absence (ISO 32000-1, 7.3.7); in an array, only a <c>null</c> written there is checked.
/// Nothing is judged of an object a reader limit cut, nor of what is written inside it: what it lacks may lie past the
/// limit, and an ancestor so cut gives any key an object would inherit from it.
/// </para>
/// <para>
/// Memory follows what is walked: a byte per object number met, a queue of the objects still to check, by number —
/// of each, the claims that reached it at a better rank than every earlier one —, an indirect tree node waiting by its
/// reference, and a step per value written inside another object that is checked; what is written inside an object is
/// held no longer than that object's check, so that the values the walk holds follow the reader's cache rather than the
/// file (#309). What is wrong is tallied per rule, per row of the model — a
/// type and a key, or the wildcard that stands for every key the type does not name —: the first occurrence and how
/// many objects break the row, however many of their keys or elements do, and messages are written once the walk is
/// over.
/// </para>
/// <para>
/// Work is bounded by the file whatever it holds: an object is typed once, and weighed once per set of candidates it
/// ties on; an indirect node of a name or number tree, and an indirect array of its <c>/Kids</c>, <c>/Names</c> or
/// <c>/Nums</c>, is expanded once, and a node written inside another lies in one object walked once; the ancestors an
/// inherited key is looked for in are remembered per object and key, so that a long chain of <c>/Parent</c> is walked
/// once.
/// </para>
/// </remarks>
internal sealed class ArlingtonWalk
{
    /// <summary>The scores of the study's section 3.1, which the prototype measured on the corpus.</summary>
    private const int DiscriminatorMatch = 80;
    private const int DiscriminatorMismatch = -40;
    private const int FirstElementMatch = 60;
    private const int FirstElementMismatch = -20;
    private const int ValueMatch = 4;
    private const int ValueMismatch = -3;
    private const int RequiredMissing = -6;

    /// <summary>The flag of <see cref="_numbers"/> that marks an object already typed, and so checked or queued.</summary>
    private const byte Typed = 0x80;

    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName DefaultAppearance = PdfName.Get("DA");
    private static readonly PdfName Nums = PdfName.Get("Nums");
    private static readonly PdfName FileFilter = PdfName.Get("FFilter");
    private static readonly PdfName FileDecodeParms = PdfName.Get("FDecodeParms");

    /// <summary>The trailer's entries that lead into the document, in ordinal order: the rest are the trailer's own.</summary>
    private static readonly PdfName[] Followed = [PdfName.Encrypt, PdfName.Info, PdfName.Root];
    private static readonly Comparison<KeyValuePair<PdfName, PdfObject>> ByKey =
        static (left, right) => string.CompareOrdinal(left.Key.Value, right.Key.Value);

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PageTreeWalk _pages;
    private readonly byte _applicable;
    private readonly PriorityQueue<Work, long> _queue = new();
    private readonly Queue<Work> _inner = new();
    private readonly Dictionary<int, int> _pending = new(SeededComparer.Instance);
    private long _sequence;
    private int _level;
    private readonly Dictionary<int, byte> _numbers = new(SeededComparer.Instance);

    /// <summary>
    /// The object a chain of references leads to, by the number of the object it starts from, whose value is a reference:
    /// the one whose value a resolution gives, or one numbered 0 where the chain reaches no value (#173). No valid file
    /// holds one; null until a chain is met.
    /// </summary>
    private Dictionary<int, PdfObjectId>? _chainTargets;
    private readonly List<Step> _steps = [];
    private readonly Dictionary<int, int> _tallyIndex = new(SeededComparer.Instance);
    private readonly List<Tally> _tallies = [];
    private readonly Dictionary<long, bool> _inherits = new(SeededComparer.Instance);
    private readonly HashSet<int> _chain = new(SeededComparer.Instance);
    private readonly List<int> _chainNumbers = [];
    private readonly HashSet<int> _treeNodes = new(SeededComparer.Instance);
    private readonly HashSet<long> _ties = new(SeededComparer.Instance);
    private readonly Stack<TreeNode> _tree = new();
    private readonly Stack<TreeWork> _trees = new();
    private KeyValuePair<PdfName, PdfObject>[] _entries = [];
    private KeyValuePair<PdfName, PdfObject>[] _candidateEntries = [];
    private bool _acroFormDefaultAppearance;

    /// <summary>
    /// The <c>/Filter</c> — or <c>/FFilter</c> — of the stream whose parameters are being typed, as the file wrote it;
    /// null while no parameters are.
    /// </summary>
    private PdfObject? _decodeFilters;

    /// <summary>
    /// Where in <see cref="_decodeFilters"/> stands the filter of the parameters being typed: the place of an element of a
    /// <c>/DecodeParms</c> array, or -1 for a <c>/DecodeParms</c> dictionary.
    /// </summary>
    private int _decodeIndex = -1;

    /// <summary>
    /// Whether the document's strings may be ciphertext, which the reader returns as is before M16 decrypts them: its dates
    /// are not judged.
    /// </summary>
    private readonly bool _encrypted;

    private ArlingtonWalk(PdfDocument document, PageTreeWalk pages, byte version)
    {
        _document = document;
        _reader = document.Reader;
        _pages = pages;
        _encrypted = MayBeEncrypted(document);
        Version = version;
        _applicable = version == ArlingtonVersion.None ? (byte)20 : version;
    }

    /// <summary>Gets the keys the model requires that are absent, one finding per type and key.</summary>
    public List<ProbeFinding> KeysMissing { get; } = [];

    /// <summary>Gets the values of a type the model does not allow, one finding per type and key.</summary>
    public List<ProbeFinding> ValueTypesWrong { get; } = [];

    /// <summary>Gets the <c>/Type</c> and <c>/Subtype</c> values the model does not list, one finding per type and key.</summary>
    public List<ProbeFinding> TypeValuesWrong { get; } = [];

    /// <summary>Gets the keys the file's version deprecates, one finding per type and key.</summary>
    public List<ProbeFinding> KeysDeprecated { get; } = [];

    /// <summary>Gets the dates no reader reads as one, one finding per type and key (<see cref="DateSyntax"/>).</summary>
    public List<ProbeFinding> DatesMalformed { get; } = [];

    /// <summary>
    /// Gets the version the file declares, as <see cref="ArlingtonVersion"/> codes it, or
    /// <see cref="ArlingtonVersion.None"/> when it declares none the walk can use.
    /// </summary>
    public byte Version { get; }

    /// <summary>Gets how many objects, indirect or written inside another, were checked.</summary>
    public int Checked { get; private set; }

    /// <summary>Gets how many values the discriminator plan typed among several candidates.</summary>
    public int ChosenByPlan { get; private set; }

    /// <summary>Gets how many values scoring typed among several candidates.</summary>
    public int ChosenByScore { get; private set; }

    /// <summary>
    /// Gets how many values were left untyped because two candidates scored alike: an object once for the candidates
    /// it tied on, however many contexts link them.
    /// </summary>
    public int Ties { get; private set; }

    /// <summary>Gets how many filter parameters the filter at their place typed.</summary>
    public int ChosenByFilter { get; private set; }

    /// <summary>Walks the objects of <paramref name="document"/> reachable from its trailer, and checks them.</summary>
    public static ArlingtonWalk Run(PdfDocument document, PageTreeWalk pages)
    {
        var walk = new ArlingtonWalk(document, pages, DeclaredVersion(document));
        walk.Walk();
        walk.Describe();
        return walk;
    }

    /// <summary>
    /// Takes the version the file declares, <see cref="PdfDocument.Version"/> — its header's, or its catalog's
    /// <c>/Version</c> when that is later (ISO 32000-1, 7.5.2 and 7.7.2) —, as one of the nine versions of PDF the model
    /// describes, never rounded; none when the file declares none, or one the model does not describe, such as 1.8.
    /// </summary>
    /// <remarks>
    /// A catalog's <c>/Version</c> only says the file is later than its header (7.7.2): without a header's version to be
    /// later than, the file declares none these rules rely on, whatever its catalog says, and the document's version is
    /// null.
    /// </remarks>
    internal static byte DeclaredVersion(PdfDocument document) =>
        document.Version is { } declared && ArlingtonVersion.TryParse(declared.Value, out var version)
            ? version
            : ArlingtonVersion.None;

    private void Walk()
    {
        var catalog = _document.Catalog;

        if (catalog?.GetRaw(AcroForm)?.Resolve() is PdfDictionary form && form.GetRaw(DefaultAppearance) is { } appearance)
        {
            _acroFormDefaultAppearance = Classify(appearance, out _, out _) != ValueClass.Null;
        }

        FollowTrailer();

        // What is written inside the object being checked is checked before the next object (#309): the queue holds the
        // objects still to check by number, and what is written inside one is held no longer than that object's check.
        // An object is typed by the context that reaches it at the shallowest level, counting a value written inside
        // another as a level, as a breadth-first walk of every value would type it; among those at one level, by one that
        // gives it a type of the model's own rather than the universal dictionary or array, which says nothing of it, and
        // then by the first one met: a context reaches it as the queue gives it, the claims of deeper contexts passed over.
        while (true)
        {
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            _reader.Monitor.Check();

            // An indirect node of a name or number tree is expanded once what is written inside the object being checked is,
            // at the level of the value that holds the tree, so that neither that value nor the values written in a node
            // expanded before it are held while the walk reads the nodes below; the nodes are taken in the order the tree
            // lists them, depth first, as the stack that expanded them in one go took them.
            if (_inner.Count == 0 && _trees.TryPop(out var deferred))
            {
                _level = deferred.Level;
                _decodeFilters = null;
                _tree.Push(new TreeNode(deferred.Raw, deferred.Holder, deferred.Step, deferred.Key, deferred.Element));
                ExpandTree(deferred.Names, deferred.Link);
                continue;
            }

            if (!_inner.TryDequeue(out var work) && !_queue.TryDequeue(out work, out _))
            {
                break;
            }

            if (work.Claimed != 0)
            {
                var number = work.Claimed;

                // The queue gives an object's best claim first: the others come off it once the object is typed.
                if ((_numbers[number] & Typed) != 0)
                {
                    continue;
                }

                _numbers[number] |= Typed;
                _pending.Remove(number);
            }

            _level = work.Level;

            if (work.Type.Index is ArlingtonModel.XRefStream or ArlingtonModel.LinearizationParameterDict)
            {
                // The index's and the linearization's own: the file family's to judge.
                continue;
            }

            if (_reader.IsCutAtLimit(work.Holder.Number))
            {
                // Read only as far as one of the reader's limits let it be, or written inside an object that was: what
                // it lacks may lie past the limit.
                continue;
            }

            var value = work.Direct ?? _reader.GetObject(work.Holder);

            switch (value)
            {
                case PdfArray array:
                    Checked++;
                    CheckArray(work, array);
                    break;

                case PdfStream stream:
                    Checked++;
                    CheckDictionary(work, stream.Dictionary);
                    break;

                case PdfDictionary dictionary:
                    Checked++;
                    CheckDictionary(work, dictionary);
                    break;
            }
        }
    }

    /// <summary>
    /// Follows the trailer's links into the document, as <c>FileTrailer</c> or <c>XRefStream</c> gives them, without
    /// checking it: its <c>/ID</c>, a cross-reference stream's <c>/W</c>, <c>/Index</c> or <c>/DecodeParms</c>, are the
    /// file family's to judge.
    /// </summary>
    private void FollowTrailer()
    {
        var trailer = _document.Trailer;
        var type = ArlingtonModel.GetObject(
            trailer.GetRaw(PdfName.Type) is PdfName { Value: "XRef" } ? ArlingtonModel.XRefStream : ArlingtonModel.FileTrailer);

        foreach (var key in Followed)
        {
            if (trailer.GetRaw(key) is not { } raw || !type.TryFindRow(key.Value, out var row))
            {
                continue;
            }

            if (key == PdfName.Root && !LeadsToCatalog(raw))
            {
                // A /Root that leads to no catalog the reader could use is file.root-invalid's: nothing to type there.
                continue;
            }

            if (_reader.IsWrittenInCutTrailer(key))
            {
                // Written in a trailer one of the reader's limits cut: what it lacks may lie past the cut.
                continue;
            }

            var kind = Classify(raw, out var resolved, out var number);

            if (row.TryMatch(Accepting(kind), out var slot) && row.TryGetLink(slot, out var link) && IsContainer(kind))
            {
                Discover(raw, resolved, kind, number, link, holder: default, parentStep: -1, key, element: -1);
            }
        }
    }

    /// <summary>Whether the trailer's <c>/Root</c> leads to a dictionary the reader takes for a catalog: <c>/Type /Catalog</c>, or a <c>/Pages</c>.</summary>
    private bool LeadsToCatalog(PdfObject raw)
    {
        var root = raw is PdfReference reference ? _reader.GetObject(reference.Target()) : raw;
        return root is PdfDictionary dictionary &&
            (dictionary.GetRaw(PdfName.Type)?.Resolve() is PdfName { Value: "Catalog" } || dictionary.GetRaw(PdfName.Pages) is not null);
    }

    private void CheckDictionary(in Work work, PdfDictionary dictionary)
    {
        var type = work.Type;
        var rows = type.RowCount;
        var count = Fill(dictionary, ref _entries);
        var hasWildcard = type.TryGetWildcard(out var wildcard);
        var present = 0UL;
        var position = 0;

        for (var index = 0; index < count; index++)
        {
            var (key, raw) = _entries[index];

            while (position < rows && ArlingtonModel.Compare(type.GetRow(position).Key.Bytes, key.Value) < 0)
            {
                position++;
            }

            var exact = position < rows && ArlingtonModel.Compare(type.GetRow(position).Key.Bytes, key.Value) == 0;
            var kind = Classify(raw, out var resolved, out var number);

            if (kind == ValueClass.Null)
            {
                // null in a dictionary is absence (ISO 32000-1, 7.3.7).
                continue;
            }

            if (exact)
            {
                present |= 1UL << position;
            }

            if (kind == ValueClass.Unknown)
            {
                continue;
            }

            if (exact)
            {
                // A stream's filter parameters are typed by the filter they belong to, not by what they hold (#219).
                if (key == PdfName.DecodeParms || key == FileDecodeParms)
                {
                    _decodeFilters = dictionary.GetRaw(key == PdfName.DecodeParms ? PdfName.Filter : FileFilter) ?? PdfNull.Instance;
                    _decodeIndex = -1;
                }

                CheckValue(work, type.GetRow(position), raw, resolved, kind, number, key, element: -1);
                _decodeFilters = null;
            }
            else if (hasWildcard)
            {
                CheckValue(work, wildcard, raw, resolved, kind, number, key, element: -1);
            }
        }

        for (position = 0; position < rows; position++)
        {
            if ((present & (1UL << position)) != 0)
            {
                continue;
            }

            var row = type.GetRow(position);

            if (!IsRequired(row) ||
                Silenced(work, row, ArlingtonOverride.KeyMissingSilent) ||
                (row.IsInheritable && Inherits(dictionary, row.Key)) ||
                ((row.Overrides & ArlingtonOverride.InheritsAcroFormDefaultAppearance) != 0 && _acroFormDefaultAppearance))
            {
                continue;
            }

            Record(Rule.KeyMissing, row, work, key: null, element: -1, detail: null, length: -1);
        }

        Array.Clear(_entries, 0, count);
    }

    private void CheckArray(in Work work, PdfArray array)
    {
        var type = work.Type;
        var length = array.Count;
        var fixedCount = type.FixedElementCount;
        var repeating = type.RepeatingCount;
        var repeatFrom = repeating > 0 ? type.GetRow(fixedCount).ElementIndex : int.MaxValue;
        var hasWildcard = type.TryGetWildcard(out var wildcard);

        for (var position = length; position < fixedCount; position++)
        {
            var row = type.GetRow(position);

            if (IsRequired(row) && !Silenced(work, row, ArlingtonOverride.KeyMissingSilent))
            {
                Record(Rule.KeyMissing, row, work, key: null, element: position, detail: null, length: length);
            }
        }

        var member = 0;

        for (var index = 0; index < length; index++)
        {
            var raw = array[index];
            var kind = Classify(raw, out var resolved, out var number);

            if (index < fixedCount)
            {
                CheckElement(work, type.GetRow(index), raw, resolved, kind, number, index);
                continue;
            }

            if (repeating > 0 && index >= repeatFrom)
            {
                // A member of the repeating group that is optional and absent is skipped: the element is the next
                // member's (the study's section 1.3, where counting modulo the group's size misread Chromium's arrays).
                var matched = false;

                for (var tries = 0; tries < repeating; tries++)
                {
                    var candidate = type.GetRow(fixedCount + member);

                    if (kind == ValueClass.Unknown || (kind == ValueClass.Null && number != 0) || candidate.TryMatch(Accepting(kind), out _))
                    {
                        CheckElement(work, candidate, raw, resolved, kind, number, index);
                        member = (member + 1) % repeating;
                        matched = true;
                        break;
                    }

                    if (candidate.Requirement == ArlingtonRequirement.Yes)
                    {
                        break;
                    }

                    member = (member + 1) % repeating;
                }

                if (!matched)
                {
                    CheckElement(work, type.GetRow(fixedCount + member), raw, resolved, kind, number, index);
                    member = (member + 1) % repeating;
                }

                continue;
            }

            if (hasWildcard)
            {
                _decodeFilters = work.Filters;
                _decodeIndex = index;
                CheckElement(work, wildcard, raw, resolved, kind, number, index);
                _decodeFilters = null;
            }
        }
    }

    /// <summary>
    /// Checks an element of an array: one that names nothing the reader could produce is not checked, and neither is
    /// a reference to a <c>null</c> object, whose fault — if any — lies with the object (the prototype's policy 5).
    /// </summary>
    private void CheckElement(in Work work, ArlingtonRow row, PdfObject raw, PdfObject? resolved, ValueClass kind, int number, int index)
    {
        if (kind == ValueClass.Unknown || (kind == ValueClass.Null && number != 0))
        {
            return;
        }

        CheckValue(work, row, raw, resolved, kind, number, key: null, element: index);
    }

    /// <summary>
    /// Checks one present value against its row — deprecation, type, <c>/Type</c> or <c>/Subtype</c> value — then
    /// follows the row's link for the type the value was read as.
    /// </summary>
    private void CheckValue(
        in Work work, ArlingtonRow row, PdfObject raw, PdfObject? resolved, ValueClass kind, int number, PdfName? key, int element)
    {
        if (Version != ArlingtonVersion.None && row.IsDeprecatedIn(Version) && !Silenced(work, row, ArlingtonOverride.KeyDeprecatedSilent))
        {
            Record(Rule.KeyDeprecated, row, work, key, element, detail: null, length: -1);
        }

        if (!row.TryMatch(Accepting(kind), out var slot))
        {
            if (!Silenced(work, row, ArlingtonOverride.ValueTypeWrongSilent))
            {
                Record(Rule.ValueTypeWrong, row, work, key, element, detail: resolved ?? Resolve(raw), length: -1);
            }

            return;
        }

        if (key is not null &&
            kind == ValueClass.Name &&
            row.IsDiscriminator &&
            !Silenced(work, row, ArlingtonOverride.TypeValueWrongSilent) &&
            (row.Key.Is("Type") || row.Key.Is("Subtype")) &&
            row.HasValuesFor(slot) &&
            (resolved ?? Resolve(raw)) is PdfName name &&
            !row.HasValue(slot, name.Value))
        {
            Record(Rule.TypeValueWrong, row, work, key, element, detail: name, length: -1);
        }

        // A value the model types as a date alone — an annotation's /M, a date or a text string, may be either — is judged by
        // the forms readers accept, as the file wrote it; an encrypted document's strings are ciphertext.
        if (slot == ArlingtonType.Date && !_encrypted && (row.Types & OtherStrings) == 0 &&
            (resolved ?? Resolve(raw)) is PdfString date && !DateSyntax.IsDate(date.Bytes.Span) && !MayBeCiphertext(date))
        {
            Record(Rule.DateMalformed, row, work, key, element, detail: date, length: -1);
        }

        // A /Parent points back up the graph whatever row describes it: one a wildcard row allows is no less a back-link.
        if (!IsContainer(kind) || row.IsBackLink || key == PdfName.Parent || !row.TryGetLink(slot, out var link))
        {
            return;
        }

        if (slot is ArlingtonType.NameTree or ArlingtonType.NumberTree)
        {
            WalkTree(raw, work.Holder, work.Step, key, element, slot == ArlingtonType.NameTree, link);
            return;
        }

        Discover(raw, resolved, kind, number, link, work.Holder, work.Step, key, element);
    }

    /// <summary>
    /// Types a value by the link's candidates and queues it to be checked, unless it is an object already typed, or
    /// no candidate is of its kind, or two candidates score alike.
    /// </summary>
    private void Discover(
        PdfObject raw, PdfObject? resolved, ValueClass kind, int number, ArlingtonLink link, PdfObjectId holder, int parentStep, PdfName? key, int element)
    {
        if (number != 0 && (_numbers[number] & Typed) != 0)
        {
            return;
        }

        // No claim made here ranks better than a type of the model's own at the next level: an object a claim that good
        // already waits for is not weighed again, so that the references to an object waiting in the queue cost what they
        // cost once it is typed. A universal claim is no candidate set's — no set the model links holds the universal
        // dictionary or array —, so that weighing a reference against one waiting reads one candidate and copies nothing.
        var level = _level + 1;

        if (number != 0 && _pending.TryGetValue(number, out var already) && already <= 2 * level)
        {
            return;
        }

        var tie = number != 0 && link.IsCandidateSet ? ((long)number << 16) | (uint)link.CandidateSet : -1;

        // An object two candidates tied on ties again in every context that links the same candidates: remembering it
        // keeps an object many contexts name from being weighed as many times.
        if (tie >= 0 && _ties.Contains(tie))
        {
            return;
        }

        var value = resolved ?? Resolve(raw);
        var ties = Ties;
        ArlingtonObject type;

        if (_decodeFilters is { } filters && kind == ValueClass.Dictionary && link.IsCandidateSet)
        {
            // Parameters the filter at their place does not type stay untyped: their keys say nothing of which filter's
            // they are, and Flate's and LZW's share every key but one.
            if (!TryChooseByFilter(filters, link, out type))
            {
                return;
            }

            ChosenByFilter++;
        }
        else if (!TryChoose(value, kind, link, out type))
        {
            if (tie >= 0 && Ties != ties)
            {
                _ties.Add(tie);
            }

            return;
        }

        // An array of parameters takes the filters along, for each element to find its own.
        var carried = kind == ValueClass.Array ? _decodeFilters : null;

        if (number != 0)
        {
            // A claim that ranks no better than one waiting for the object is passed over now: the queue holds, of each
            // object, the claims that ranked better than every earlier one. The rank is the level, twice, a universal type
            // one more: a claim of the model's own type at a level comes before a universal one there. It goes into the
            // queue's priority above the order of arrival, which takes the low 32 bits: a rank past what an int holds takes
            // a level of a billion, each level an object or a value nested in one, and an arrival order that wraps four
            // billion claims, both files of gigabytes, and either only reorders the queue.
            var rank = (2 * level) + (IsUniversal(type) ? 1 : 0);

            if (_pending.TryGetValue(number, out var waiting) && waiting <= rank)
            {
                return;
            }

            _pending[number] = rank;
            _queue.Enqueue(new Work(type, IdOf((PdfReference)raw), Step: -1, Direct: null, level, carried, number, rank), ((long)rank << 32) | (uint)_sequence++);
            return;
        }

        _inner.Enqueue(new Work(type, holder, AddStep(parentStep, key, element), value, level, carried));
    }

    /// <summary>
    /// Chooses, among the link's candidates, the parameters of the filter at the place of the parameters being typed: the
    /// filter a <c>/DecodeParms</c> dictionary belongs to — the only one, a name or an array of one —, or the element of
    /// the filters at the place of an element of a <c>/DecodeParms</c> array, the first one standing for a single name.
    /// A filter named by its abbreviation is the one it abbreviates, as decoding reads it. False when no filter stands
    /// there, or it names no candidate: a filter that takes no parameters, one the model does not know, an element that
    /// names none, or a dictionary beside several filters.
    /// </summary>
    private bool TryChooseByFilter(PdfObject filters, ArlingtonLink link, out ArlingtonObject chosen)
    {
        const string Prefix = "Filter";
        chosen = default;
        var resolved = Resolve(filters);
        var at = (resolved, _decodeIndex) switch
        {
            (PdfName, -1 or 0) => resolved,
            (PdfArray { Count: 1 } array, -1) => array[0],
            (PdfArray array, >= 0) when _decodeIndex < array.Count => array[_decodeIndex],
            _ => null,
        };

        if (at is null || Resolve(at) is not PdfName written)
        {
            return false;
        }

        // A filter named by its abbreviation is the filter decoding reads it as (#250).
        var name = IO.Filters.FilterChain.FullName(written);

        for (var index = 0; index < link.CandidateCount; index++)
        {
            var candidate = link.GetCandidate(index);
            var candidateName = candidate.Name;

            if (!candidate.IsArray &&
                candidateName.Length == Prefix.Length + name.Value.Length &&
                ArlingtonModel.Compare(candidateName[..Prefix.Length], Prefix) == 0 &&
                ArlingtonModel.Compare(candidateName[Prefix.Length..], name.Value) == 0)
            {
                chosen = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Walks a name tree or a number tree from its root, through <c>/Kids</c>, discovering the values of its
    /// <c>/Names</c> or <c>/Nums</c> with the row's link. The nodes are not checked.
    /// </summary>
    /// <remarks>
    /// An indirect node, or an indirect array of <c>/Kids</c>, <c>/Names</c> or <c>/Nums</c>, is expanded the first time
    /// any tree meets it, and never again; a node written inside another lies inside one indirect object, expanded once.
    /// However its <c>/Kids</c> loop or share arrays, the work is bounded by the file's objects. A node or an array a
    /// reader limit cut is not expanded, as an object so cut is not checked.
    /// </remarks>
    private void WalkTree(PdfObject root, PdfObjectId holder, int step, PdfName? key, int element, bool names, ArlingtonLink link)
    {
        if (!Enters(root))
        {
            return;
        }

        _tree.Push(new TreeNode(root, holder, step, key, element));
        ExpandTree(names, link);
    }

    /// <summary>
    /// Expands the nodes on the stack and the nodes written inside them, discovering their values; an indirect kid waits,
    /// by its reference alone, to be expanded once the value being checked is (#309): what is written inside an object is
    /// held no longer than that object's expansion.
    /// </summary>
    private void ExpandTree(bool names, ArlingtonLink link)
    {
        while (_tree.TryPop(out var node))
        {
            var kind = Classify(node.Raw, out var resolved, out var number);

            if (kind is not (ValueClass.Dictionary or ValueClass.Stream) || IsCut(number))
            {
                continue;
            }

            if (DictionaryOf(resolved ?? Resolve(node.Raw)) is not { } dictionary)
            {
                continue;
            }

            var nodeHolder = node.Holder;
            int nodeStep;

            if (number != 0)
            {
                nodeHolder = IdOf((PdfReference)node.Raw);
                nodeStep = -1;
            }
            else
            {
                nodeStep = AddStep(node.ParentStep, node.Key, node.Element);
            }

            if (dictionary.GetRaw(PdfName.Kids) is { } kidsValue &&
                Enters(kidsValue) &&
                Classify(kidsValue, out var kidsResolved, out var kidsNumber) == ValueClass.Array &&
                !IsCut(kidsNumber) &&
                (kidsResolved ?? Resolve(kidsValue)) is PdfArray kids)
            {
                var (kidsHolder, kidsStep, kidsKey) = Within(kidsValue, nodeHolder, nodeStep, PdfName.Kids);

                for (var index = kids.Count - 1; index >= 0; index--)
                {
                    var kid = kids[index];

                    if (Enters(kid))
                    {
                        if (kid is PdfReference)
                        {
                            _trees.Push(new TreeWork(kid, kidsHolder, kidsStep, kidsKey, index, names, link, _level));
                        }
                        else
                        {
                            _tree.Push(new TreeNode(kid, kidsHolder, kidsStep, kidsKey, index));
                        }
                    }
                }
            }

            var leavesKey = names ? PdfName.Names : Nums;

            if (dictionary.GetRaw(leavesKey) is { } leavesValue &&
                Enters(leavesValue) &&
                Classify(leavesValue, out var leavesResolved, out var leavesNumber) == ValueClass.Array &&
                !IsCut(leavesNumber) &&
                (leavesResolved ?? Resolve(leavesValue)) is PdfArray leaves)
            {
                var (leavesHolder, leavesStep, leavesName) = Within(leavesValue, nodeHolder, nodeStep, leavesKey);

                for (var index = 1; index < leaves.Count; index += 2)
                {
                    var leaf = leaves[index];
                    var leafKind = Classify(leaf, out var leafResolved, out var leafNumber);

                    if (IsContainer(leafKind))
                    {
                        Discover(leaf, leafResolved, leafKind, leafNumber, link, leavesHolder, leavesStep, leavesName, index);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Whether a tree's node or array is to be expanded: one written inside another object always, for it lies in an
    /// object expanded once; an indirect one the first time any tree meets it, which is remembered — by the object
    /// <see cref="Classify"/> judges, the one a chain of references leads to, which many chains may lead to (#173).
    /// </summary>
    private bool Enters(PdfObject value) =>
        value is not PdfReference reference || (JudgedNumber(reference) is var number && number != 0 && _treeNodes.Add(number));

    /// <summary>
    /// Gives the number of the object <see cref="Classify"/> judges for <paramref name="reference"/>: the one a chain of
    /// references from it leads to; the one it names where its value is no reference, a limit cut it, or <see cref="Classify"/>
    /// found its chain reaches no value. A chain not classified yet is not read past its last link for it: one that reaches no
    /// value is unknown, and its node never expanded, by whatever number it is remembered (#173). 0 where the reference, or
    /// the chain from it, names a generation other than the one its object carries: no object, nothing to expand (#185).
    /// </summary>
    private int JudgedNumber(PdfReference reference)
    {
        var number = reference.Id.Number;

        if (_chainTargets?.TryGetValue(number, out var known) == true)
        {
            return _reader.NamesAnotherGeneration(reference.Id) ? 0
                : known.Number == 0 ? number
                : _reader.NamesAnotherGeneration(known) ? 0
                : known.Number;
        }

        if (_reader.GetObject(reference.Id) is not PdfReference || _reader.IsCutAtLimit(number))
        {
            return _reader.NamesAnotherGeneration(reference.Id) ? 0 : number;
        }

        var target = reference.Target();
        return _reader.NamesAnotherGeneration(target) ? 0 : target.Number;
    }

    /// <summary>Whether an object, which <see cref="Classify"/> has resolved, was cut by a reader limit; never for a direct value.</summary>
    private bool IsCut(int number) => number != 0 && _reader.IsCutAtLimit(number);

    /// <summary>
    /// Says where the elements of a tree node's array lie: in the array's own object when it is referred to, under the
    /// node's key otherwise.
    /// </summary>
    private (PdfObjectId Holder, int Step, PdfName? Key) Within(PdfObject array, PdfObjectId holder, int step, PdfName key) =>
        array is PdfReference reference ? (IdOf(reference), -1, null) : (holder, step, key);

    /// <summary>
    /// Chooses among the link's candidates of the value's kind: the only one; else the one the discriminator plan
    /// names by an exact plain value; else the one that scores best, none when two score alike.
    /// </summary>
    private bool TryChoose(PdfObject value, ValueClass kind, ArlingtonLink link, out ArlingtonObject chosen)
    {
        var isArray = kind == ValueClass.Array;
        var total = link.CandidateCount;
        var ofKind = 0;
        chosen = default;

        for (var index = 0; index < total; index++)
        {
            var candidate = link.GetCandidate(index);

            if (candidate.IsArray == isArray)
            {
                ofKind++;
                chosen = candidate;
            }
        }

        if (ofKind <= 1)
        {
            return ofKind == 1;
        }

        var array = value as PdfArray;
        var dictionary = array is null ? DictionaryOf(value) : null;

        if (array is null && dictionary is null)
        {
            chosen = default;
            return false;
        }

        var count = dictionary is null ? 0 : Fill(dictionary, ref _candidateEntries);

        try
        {
            if (link.TryGetPlan(isArray, out var planKey) && PlanValue(array, count, planKey) is { } plain)
            {
                var hits = 0;

                for (var index = 0; index < total; index++)
                {
                    var candidate = link.GetCandidate(index);

                    if (candidate.IsArray == isArray && TryFindRow(candidate, planKey, out var row) && row.HasValueOfAnyType(plain))
                    {
                        hits++;
                        chosen = candidate;
                    }
                }

                if (hits == 1)
                {
                    ChosenByPlan++;
                    return true;
                }
            }

            var best = int.MinValue;
            var tie = false;

            for (var index = 0; index < total; index++)
            {
                var candidate = link.GetCandidate(index);

                if (candidate.IsArray != isArray)
                {
                    continue;
                }

                var score = array is null ? Score(count, candidate) : Score(array, candidate);

                if (score > best)
                {
                    best = score;
                    chosen = candidate;
                    tie = false;
                }
                else if (score == best)
                {
                    tie = true;
                }
            }

            if (tie)
            {
                Ties++;
                chosen = default;
                return false;
            }

            ChosenByScore++;
            return true;
        }
        finally
        {
            Array.Clear(_candidateEntries, 0, count);
        }
    }

    /// <summary>The value a discriminator plan reads: element 0 or 1 of an array, or a key of a dictionary; null when it has none.</summary>
    private PdfObject? PlanValue(PdfArray? array, int count, ArlingtonName key)
    {
        PdfObject? raw = null;

        if (array is not null)
        {
            if (key.TryGetIndex(out var index) && index < array.Count)
            {
                raw = array[index];
            }
        }
        else
        {
            for (var entry = 0; entry < count; entry++)
            {
                if (ArlingtonModel.Compare(key.Bytes, _candidateEntries[entry].Key.Value) == 0)
                {
                    raw = _candidateEntries[entry].Value;
                    break;
                }
            }
        }

        if (raw is null)
        {
            return null;
        }

        var kind = Classify(raw, out var resolved, out _);
        return kind is ValueClass.Null or ValueClass.Unknown ? null : resolved ?? Resolve(raw);
    }

    /// <summary>Scores a dictionary, whose entries <see cref="_candidateEntries"/> holds sorted, as <paramref name="candidate"/>.</summary>
    private int Score(int count, ArlingtonObject candidate)
    {
        var score = 0;
        var rows = candidate.RowCount;
        var entry = 0;

        for (var position = 0; position < rows; position++)
        {
            var row = candidate.GetRow(position);
            var name = row.Key.Bytes;

            while (entry < count && ArlingtonModel.Compare(name, _candidateEntries[entry].Key.Value) > 0)
            {
                entry++;
            }

            if (row.IsWildcard || row.IsRepeating)
            {
                continue;
            }

            var kind = ValueClass.Null;
            PdfObject? raw = null;
            PdfObject? resolved = null;

            if (entry < count && ArlingtonModel.Compare(name, _candidateEntries[entry].Key.Value) == 0)
            {
                raw = _candidateEntries[entry].Value;
                kind = Classify(raw, out resolved, out _);
            }

            if (kind == ValueClass.Null)
            {
                // "Unconditional": required whatever the version, for an ISO key. A test on the version would favor
                // candidates newer than the file, whose keys it does not require (the prototype's choice 2).
                if (row.IsUnconditionallyRequired && !row.IsInheritable)
                {
                    score += RequiredMissing;
                }

                continue;
            }

            if (kind == ValueClass.Unknown || row.ValueCount == 0)
            {
                continue;
            }

            var match = Matches(row, raw!, resolved, kind);
            score += row.IsDiscriminator
                ? (match ? DiscriminatorMatch : DiscriminatorMismatch)
                : (match ? ValueMatch : ValueMismatch);
        }

        return score;
    }

    /// <summary>Scores an array as <paramref name="candidate"/>, by its fixed elements.</summary>
    private int Score(PdfArray array, ArlingtonObject candidate)
    {
        var score = 0;
        var fixedCount = candidate.FixedElementCount;

        for (var index = 0; index < fixedCount; index++)
        {
            var row = candidate.GetRow(index);

            if (index >= array.Count)
            {
                if (row.IsUnconditionallyRequired)
                {
                    score += RequiredMissing;
                }

                continue;
            }

            if (row.ValueCount == 0)
            {
                continue;
            }

            var raw = array[index];
            var kind = Classify(raw, out var resolved, out _);
            var match = Matches(row, raw, resolved, kind);

            score += index == 0
                ? (match ? FirstElementMatch : FirstElementMismatch)
                : (match ? ValueMatch : ValueMismatch);
        }

        return score;
    }

    /// <summary>Whether a value is one of the plain values its row lists for the type the value is read as.</summary>
    private bool Matches(ArlingtonRow row, PdfObject raw, PdfObject? resolved, ValueClass kind) =>
        kind is ValueClass.Name or ValueClass.Integer or ValueClass.Boolean &&
        row.TryMatch(Accepting(kind), out var slot) &&
        row.HasValue(slot, resolved ?? Resolve(raw));

    /// <summary>
    /// Whether an ancestor of <paramref name="dictionary"/>, through <c>/Parent</c>, gives <paramref name="key"/>.
    /// </summary>
    /// <remarks>
    /// The chain stops at an object met before on it, so a loop of parents ends it; and what each object's ancestors
    /// give is remembered, so that many objects under one long chain walk it once. An ancestor a reader limit cut, or a
    /// guard left out of the index, gives the key: it may lie past the limit.
    /// </remarks>
    private bool Inherits(PdfDictionary dictionary, ArlingtonName key)
    {
        _chain.Clear();
        _chainNumbers.Clear();
        var found = false;
        var parent = dictionary.GetRaw(PdfName.Parent);

        while (parent is not null)
        {
            var kind = Classify(parent, out var resolved, out var number);

            if (kind is not (ValueClass.Dictionary or ValueClass.Stream))
            {
                // An ancestor a reader limit cut, unknown whatever was read of it, or one a guard left out of the index, gives
                // the key: it may lie past the limit.
                found = IsCut(number) || (number != 0 && _reader.GetPresence(number) == ObjectPresence.Unindexed);
                break;
            }

            if (number != 0)
            {
                if (_inherits.TryGetValue(Memo(number, key), out var known))
                {
                    found = known;
                    break;
                }

                if (!_chain.Add(number))
                {
                    break;
                }

                _chainNumbers.Add(number);
            }

            // An ancestor a rebuild of the index turned into something else says nothing of the key: as one a limit
            // cut, it is taken to give it.
            if (DictionaryOf(resolved ?? Resolve(parent)) is not { } ancestor)
            {
                found = true;
                break;
            }

            if (Find(ancestor, key) is { } given && Classify(given, out _, out _) != ValueClass.Null)
            {
                found = true;
                break;
            }

            parent = ancestor.GetRaw(PdfName.Parent);
        }

        foreach (var number in _chainNumbers)
        {
            _inherits[Memo(number, key)] = found;
        }

        return found;

        static long Memo(int number, ArlingtonName key) => ((long)number << 16) | (uint)key.Id;
    }

    /// <summary>The value of the key named <paramref name="key"/>, found by its text, without making a name of it.</summary>
    private static PdfObject? Find(PdfDictionary dictionary, ArlingtonName key)
    {
        var bytes = key.Bytes;

        foreach (var (name, value) in dictionary)
        {
            if (ArlingtonModel.Compare(bytes, name.Value) == 0)
            {
                return value;
            }
        }

        return null;
    }

    private static bool TryFindRow(ArlingtonObject type, ArlingtonName key, out ArlingtonRow row)
    {
        var rows = type.RowCount;

        for (var position = 0; position < rows; position++)
        {
            row = type.GetRow(position);

            if (row.Key == key)
            {
                return true;
            }
        }

        row = default;
        return false;
    }

    /// <summary>
    /// Whether a rule stays silent on a row of the object checked, as a "covered by" row of <c>overrides.tsv</c> asks:
    /// wherever the rule that covers it reports the fault. A page tree rule reports it only on what the page tree's walk
    /// judged, as the model types it: a page the tree lists, a node, one of their arrays of kids, and a <c>/Parent</c>
    /// only where it could compare it with the node listing the object. A page the tree does not list, which a
    /// destination names, is the generated rules' to judge. A page or a node written inside another object is taken
    /// for a kid the tree lists, whose <c>/Parent</c> names no node.
    /// </summary>
    private bool Silenced(in Work work, ArlingtonRow row, ArlingtonOverride silence)
    {
        var overrides = row.Overrides;

        if ((overrides & silence) == 0)
        {
            return false;
        }

        if ((overrides & ArlingtonOverride.SilentWherePageTreeJudges) == 0)
        {
            return true;
        }

        var parent = row.Key.Is("Parent");
        var number = work.Holder.Number;

        if (work.Direct is not null)
        {
            return !parent;
        }

        if (parent)
        {
            return _pages.JudgedParent(number);
        }

        return row.Object.Index switch
        {
            ArlingtonModel.PageObject => _pages.IsPage(number),
            ArlingtonModel.PageTreeNode or ArlingtonModel.PageTreeNodeRoot => _pages.Nodes.Contains(number),
            _ => _pages.KidsArrays.Contains(number),
        };
    }

    /// <summary>
    /// Whether the model requires the row's key of a file of this version: <c>TRUE</c> from its ISO version on (2.0
    /// when the version is unknown), never for an extension-only key; a version-only predicate only when the version
    /// is known.
    /// </summary>
    private bool IsRequired(ArlingtonRow row) =>
        !row.IsWildcard && !row.IsRepeating && row.Requirement switch
        {
            ArlingtonRequirement.Yes => !row.IsExtensionOnly && row.Since <= _applicable,
            ArlingtonRequirement.InVersions => Version != ArlingtonVersion.None && row.IsRequiredIn(Version),
            _ => false,
        };

    /// <summary>
    /// Says what a value is, resolving a reference once per object number: its class, <see cref="ValueClass.Null"/>
    /// for a <c>null</c> the file writes, <see cref="ValueClass.Unknown"/> for one the file lacks or the reader could
    /// not produce. Through a chain of references, the value is the object the chain leads to, whose value a resolution
    /// gives; one that reaches no value — looping, or too long — is unknown, as an object a limit cut: nothing is judged of
    /// it, and the chain is <see cref="PdfValidationRuleIds.ObjectReferenceChainUnresolved"/>'s (#173). A reference, or a
    /// chain, that names a generation other than the one its object carries names an object the file lacks, unknown as
    /// one: it stands for no object, and neither takes nor gives the class of the object of its number, which is remembered
    /// by number (#185).
    /// </summary>
    /// <param name="raw">The value as its holder holds it.</param>
    /// <param name="resolved">The value resolved, when this call resolved it; null when it was known already.</param>
    /// <param name="number">
    /// The object number of a reference — of the object a chain leads to, or the one it starts from where it reaches no
    /// value —, or 0 for a direct value, and for a reference or a chain under a generation its object does not carry.
    /// </param>
    private ValueClass Classify(PdfObject raw, out PdfObject? resolved, out int number)
    {
        if (raw is not PdfReference reference)
        {
            number = 0;
            resolved = raw;
            return ClassOf(raw);
        }

        var id = reference.Id;
        number = id.Number;
        resolved = null;

        // An object is read before its number is remembered, and its generation known once read: a reference under another
        // generation is told before what is remembered of the number is taken, and after the first read of it.
        if (_reader.NamesAnotherGeneration(id))
        {
            return Lacked(out number);
        }

        if (_chainTargets?.TryGetValue(number, out var target) == true)
        {
            if (target.Number == 0)
            {
                return ValueClass.Unknown;
            }

            if (_reader.NamesAnotherGeneration(target))
            {
                return Lacked(out number);
            }

            id = target;
            number = id.Number;
        }

        if (_numbers.TryGetValue(number, out var known))
        {
            return (ValueClass)(known & ~Typed);
        }

        var value = _reader.GetObject(id);

        if (_reader.NamesAnotherGeneration(id))
        {
            return Lacked(out number);
        }

        if (value is PdfReference && !_reader.IsCutAtLimit(number))
        {
            // The first reference met to an object that starts a chain: the object it leads to is the one judged.
            id = reference.Target();
            value = _reader.GetObject(id);
            var cut = value is PdfReference;
            (_chainTargets ??= new(SeededComparer.Instance))[number] = cut ? default : id;

            if (cut)
            {
                return ValueClass.Unknown;
            }

            if (_reader.NamesAnotherGeneration(id))
            {
                return Lacked(out number);
            }

            number = id.Number;

            if (_numbers.TryGetValue(number, out known))
            {
                resolved = value;
                return (ValueClass)(known & ~Typed);
            }
        }

        // An object a limit cut is unknown, whatever was read of it — nothing, which is no null the file writes, the "12" of
        // "12 0 R", the "<" of "<<" —: nothing written in it is judged, its kind among the rest.
        var kind = _reader.IsCutAtLimit(number) ? ValueClass.Unknown
            : value is PdfNull ? (_reader.GetPresence(number) == ObjectPresence.Defined ? ValueClass.Null : ValueClass.Unknown)
            : ClassOf(value);

        _numbers[number] = (byte)kind;
        resolved = value;
        return kind;

        // Numbered 0, as a direct value is: it names no object, and nothing a guard did to the object of its number is its.
        static ValueClass Lacked(out int number)
        {
            number = 0;
            return ValueClass.Unknown;
        }
    }

    /// <summary>The object <paramref name="reference"/> leads to: the one it names, or the one a chain from it leads to.</summary>
    private PdfObjectId IdOf(PdfReference reference) =>
        _chainTargets?.TryGetValue(reference.Id.Number, out var target) == true && target.Number != 0 ? target : reference.Id;

    /// <summary>Whether <paramref name="type"/> is the model's universal dictionary or array, which says nothing of an object.</summary>
    private static bool IsUniversal(ArlingtonObject type) => type.NameIs("_UniversalDictionary") || type.NameIs("_UniversalArray");

    /// <summary>
    /// Gives the value <paramref name="raw"/> leads to: itself, or what a reference names, through a chain of references the
    /// walk has yet to classify too (#173).
    /// </summary>
    private PdfObject Resolve(PdfObject raw)
    {
        if (raw is not PdfReference reference)
        {
            return raw;
        }

        var value = _reader.GetObject(IdOf(reference));
        return value is PdfReference ? _reader.GetObject(reference.Target()) : value;
    }

    private static ValueClass ClassOf(PdfObject value) => value switch
    {
        PdfBoolean => ValueClass.Boolean,
        PdfInteger => ValueClass.Integer,
        PdfReal => ValueClass.Real,
        PdfName => ValueClass.Name,
        PdfString => ValueClass.String,
        PdfArray => ValueClass.Array,
        PdfStream => ValueClass.Stream,
        PdfDictionary => ValueClass.Dictionary,
        PdfNull or PdfReference => ValueClass.Null,
    };

    /// <summary>The types a value of <paramref name="kind"/> can be: <see cref="ArlingtonModel.TypesAccepting"/>, by class.</summary>
    private static ArlingtonTypes Accepting(ValueClass kind) => kind switch
    {
        ValueClass.Boolean => ArlingtonTypes.Boolean,
        ValueClass.Integer => ArlingtonTypes.Integer | ArlingtonTypes.Bitmask | ArlingtonTypes.Number,
        ValueClass.Real => ArlingtonTypes.Number,
        ValueClass.Name => ArlingtonTypes.Name,
        ValueClass.String => ArlingtonTypes.String | ArlingtonTypes.StringAscii | ArlingtonTypes.StringByte | ArlingtonTypes.StringText | ArlingtonTypes.Date,
        ValueClass.Array => ArlingtonTypes.Array | ArlingtonTypes.Rectangle | ArlingtonTypes.Matrix,
        ValueClass.Stream => ArlingtonTypes.Stream,
        ValueClass.Dictionary => ArlingtonTypes.Dictionary | ArlingtonTypes.NameTree | ArlingtonTypes.NumberTree,
        ValueClass.Null => ArlingtonTypes.Null,
        _ => ArlingtonTypes.None,
    };

    private static bool IsContainer(ValueClass kind) => kind is ValueClass.Array or ValueClass.Dictionary or ValueClass.Stream;

    /// <summary>
    /// Gives the dictionary of <paramref name="value"/>, its own or a stream's, or null when a rebuild of the reader's
    /// index, after the walk first met the object as a dictionary, made it something else.
    /// </summary>
    private static PdfDictionary? DictionaryOf(PdfObject value) => value switch
    {
        PdfDictionary dictionary => dictionary,
        PdfStream stream => stream.Dictionary,
        _ => null,
    };

    /// <summary>Copies a dictionary's entries into <paramref name="buffer"/>, in ordinal order of their keys.</summary>
    private static int Fill(PdfDictionary dictionary, ref KeyValuePair<PdfName, PdfObject>[] buffer)
    {
        var count = dictionary.Count;

        if (buffer.Length < count)
        {
            buffer = new KeyValuePair<PdfName, PdfObject>[Math.Max(count, buffer.Length * 2)];
        }

        var index = 0;

        foreach (var entry in dictionary)
        {
            buffer[index++] = entry;
        }

        buffer.AsSpan(0, count).Sort(ByKey);
        return count;
    }

    private int AddStep(int parent, PdfName? key, int element)
    {
        _steps.Add(new Step(parent, key, element));
        return _steps.Count - 1;
    }

    private void Record(Rule rule, ArlingtonRow row, in Work work, PdfName? key, int element, PdfObject? detail, int length)
    {
        var id = ((int)rule << 16) | row.Index;

        if (_tallyIndex.TryGetValue(id, out var index))
        {
            // Objects are counted, not occurrences: a wildcard or a repeating group can break a row several times in
            // one object, whose occurrences are recorded one after the other, as it is checked.
            var tally = _tallies[index];

            if (tally.LastHolder != work.Holder || tally.LastStep != work.Step)
            {
                tally.Count++;
                tally.LastHolder = work.Holder;
                tally.LastStep = work.Step;
            }

            return;
        }

        _tallyIndex.Add(id, _tallies.Count);
        _tallies.Add(new Tally(rule, row, work.Holder, work.Step, key, element, detail, length));
    }

    /// <summary>Writes the findings, once the walk is over: one per rule, type and key, at its first occurrence.</summary>
    private void Describe()
    {
        foreach (var tally in _tallies)
        {
            var finding = new ProbeFinding(LocationOf(tally.Holder), ArlingtonText.Message(tally, Where(tally), Version));

            switch (tally.Rule)
            {
                case Rule.KeyMissing:
                    KeysMissing.Add(finding);
                    break;
                case Rule.ValueTypeWrong:
                    ValueTypesWrong.Add(finding);
                    break;
                case Rule.TypeValueWrong:
                    TypeValuesWrong.Add(finding);
                    break;
                case Rule.KeyDeprecated:
                    KeysDeprecated.Add(finding);
                    break;
                default:
                    DatesMalformed.Add(finding);
                    break;
            }
        }
    }

    /// <summary>Names where a tally's first occurrence lies: <c>object 12 0</c>, <c>the dictionary under /Resources of object 12 0</c>.</summary>
    private string Where(Tally tally)
    {
        var owner = tally.Holder.Number > 0
            ? string.Create(CultureInfo.InvariantCulture, $"object {tally.Holder.Number} {tally.Holder.Generation}")
            : "the trailer";

        if (tally.Step < 0)
        {
            return owner;
        }

        var path = new List<int>();

        for (var step = tally.Step; step >= 0; step = _steps[step].Parent)
        {
            path.Add(step);
        }

        var text = new StringBuilder();

        for (var index = path.Count - 1; index >= 0; index--)
        {
            var step = _steps[path[index]];

            if (step.Key is not null)
            {
                FileQuote.AppendName(text, step.Key);
            }

            if (step.Element >= 0)
            {
                text.Append(CultureInfo.InvariantCulture, $"[{step.Element}]");
            }
        }

        var what = tally.Row.Object.IsArray ? "array" : "dictionary";

        // A value written in an array that is an object of its own lies at an index, not under a key.
        return text.Length > 0 && text[0] == '['
            ? $"the {what} at {RuleText.Path(text)} in {owner}"
            : $"the {what} under {RuleText.Path(text)} of {owner}";
    }

    private PdfValidationLocation LocationOf(PdfObjectId holder)
    {
        if (holder.Number > 0)
        {
            return _pages.Locate(holder);
        }

        // At the newest trailer the reader merged, read by the chain or found by a rebuild (#126); at the document when it
        // merged none, which leaves on the trailer only a /Root the reader recovered, never located there, and what a
        // caller set on it.
        var trailer = _reader.TrailerLocation;
        return trailer >= 0 ? PdfValidationLocation.AtPosition(trailer) : default;
    }

    /// <summary>
    /// Determines whether the document's strings may be ciphertext: it was found encrypted, or a trailer the reader read
    /// gives <c>/Encrypt</c>, whatever it reads as — damage may have left the document read as unencrypted (#514).
    /// </summary>
    private static bool MayBeEncrypted(PdfDocument document)
    {
        if (document.IsEncrypted || document.Trailer.ContainsKey(PdfName.Encrypt))
        {
            return true;
        }

        foreach (var section in document.Reader.Structure.Sections)
        {
            if (section.Trailer?.ContainsKey(PdfName.Encrypt) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="date"/> may be ciphertext of a document whose index was rebuilt: a rebuild may have
    /// lost the trailer that gives <c>/Encrypt</c>, and a string with a byte outside printable ASCII, no text string's byte
    /// order mark before it, is then left unjudged, as an encrypted document's dates are.
    /// </summary>
    private bool MayBeCiphertext(PdfString date)
    {
        var bytes = date.Bytes.Span;

        if (!_reader.WasRepaired || bytes is [0xFE, 0xFF, ..] or [0xEF, 0xBB, 0xBF, ..])
        {
            return false;
        }

        foreach (var value in bytes)
        {
            if (value is < 0x20 or > 0x7E)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The string types beside <c>date</c> a row may allow, under which any string is a value it allows.</summary>
    private const ArlingtonTypes OtherStrings = ArlingtonTypes.String | ArlingtonTypes.StringAscii | ArlingtonTypes.StringByte | ArlingtonTypes.StringText;

    internal enum Rule
    {
        KeyMissing,
        ValueTypeWrong,
        TypeValueWrong,
        KeyDeprecated,
        DateMalformed,
    }

    /// <summary>What a value is, as the rules judge it: its class, or why it is not judged.</summary>
    internal enum ValueClass : byte
    {
        /// <summary>A <c>null</c> the file writes, directly or as an object.</summary>
        Null,

        /// <summary>A reference to an object the file lacks, or that the reader could not produce.</summary>
        Unknown,

        Boolean,
        Integer,
        Real,
        Name,
        String,
        Array,
        Dictionary,
        Stream,
    }

    /// <summary>A rule's findings on one row of the model: the first occurrence, and how many there were.</summary>
    internal sealed class Tally(
        Rule rule, ArlingtonRow row, PdfObjectId holder, int step, PdfName? key, int element, PdfObject? detail, int length)
    {
        public Rule Rule { get; } = rule;

        public ArlingtonRow Row { get; } = row;

        /// <summary>Gets the indirect object the first occurrence lies in; object 0 for the trailer.</summary>
        public PdfObjectId Holder { get; } = holder;

        /// <summary>Gets the step, in the walk's list, that leads from the holder to the value checked; -1 for the holder itself.</summary>
        public int Step { get; } = step;

        /// <summary>Gets the key of the first occurrence, as the file writes it; null for an array's element or a missing key.</summary>
        public PdfName? Key { get; } = key;

        /// <summary>Gets the element of the first occurrence, for an array; -1 otherwise.</summary>
        public int Element { get; } = element;

        /// <summary>Gets the value of the first occurrence, for the rules that say what it was.</summary>
        public PdfObject? Detail { get; } = detail;

        /// <summary>Gets the length of an array that lacks a required element; -1 otherwise.</summary>
        public int Length { get; } = length;

        /// <summary>Gets or sets how many objects break the row.</summary>
        public int Count { get; set; } = 1;

        /// <summary>Gets or sets the holder of the last object counted.</summary>
        public PdfObjectId LastHolder { get; set; } = holder;

        /// <summary>Gets or sets the step of the last object counted, which with its holder tells it from any other.</summary>
        public int LastStep { get; set; } = step;
    }

    /// <summary>
    /// An object to check: its type, the indirect object that holds it (object 0 for the trailer), and — for a value
    /// written inside another object — the value and the step that leads to it.
    /// </summary>
    /// <param name="Type">The type the object is checked against.</param>
    /// <param name="Holder">The indirect object that holds it.</param>
    /// <param name="Step">The step that leads to it from its holder, or -1 for the holder itself.</param>
    /// <param name="Direct">The value written inside the holder, or null for the holder itself.</param>
    /// <param name="Level">
    /// How deep it lies, counting each object and each value written inside another as a level: the order a breadth-first
    /// walk of every value would reach it in.
    /// </param>
    /// <param name="Filters">For an array of filter parameters, the filters of its stream; null otherwise.</param>
    /// <param name="Claimed">
    /// For an object a context claims, the number <see cref="Classify"/> judges it under, which the claim types once it
    /// ranks first among those left; 0 for a value written inside another.
    /// </param>
    /// <param name="Rank">For a claim, its level twice, one more for a universal type: the queue gives the lowest first.</param>
    private readonly record struct Work(
        ArlingtonObject Type, PdfObjectId Holder, int Step, PdfObject? Direct, int Level, PdfObject? Filters = null, int Claimed = 0, int Rank = 0);

    /// <summary>A step from an object to a value written inside it: a key, an element, or a key's element.</summary>
    private readonly record struct Step(int Parent, PdfName? Key, int Element);

    /// <summary>A node of a name or number tree still to walk, and where it lies.</summary>
    private readonly record struct TreeNode(PdfObject Raw, PdfObjectId Holder, int ParentStep, PdfName? Key, int Element);

    /// <summary>
    /// An indirect node of a name or number tree waiting to be expanded: its reference and where it lies, the kind of tree
    /// and the link its values take, and the level of the value that holds the tree.
    /// </summary>
    private readonly record struct TreeWork(
        PdfObject Raw, PdfObjectId Holder, int Step, PdfName? Key, int Element, bool Names, ArlingtonLink Link, int Level);
}
