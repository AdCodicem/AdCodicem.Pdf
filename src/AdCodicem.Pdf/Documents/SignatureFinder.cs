using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds the signature dictionaries a document holds: the values of its signature fields, and the dictionaries the catalog's
/// <c>/Perms</c> names — for <see cref="PdfDocument.GetSignatures"/>, and for the full rewrite that would invalidate them
/// (ADR 60).
/// </summary>
/// <remarks>
/// <para>
/// A signature field is a field whose <c>/FT</c>, its own or the nearest ancestor's, is <c>/Sig</c>; its value is its
/// <c>/V</c>, its own or the nearest ancestor's — both are inheritable (ISO 32000-1, 12.7.3.1, Table 220; #625). A <c>/V</c>
/// that is <c>null</c>, or a reference to nothing, is no value (7.3.9, 7.3.10). A value that is a dictionary is found once,
/// however many fields or <c>/Perms</c> entries name it — by the number its chain of references ends at when it is
/// indirect; when it is direct, by the indirect object it is written in and the keys and indexes that lead to it there,
/// by its identity only where the walk knows no such object, a value written direct being taken at its own field and
/// handed down to no kid.
/// <c>/Perms</c> is read before the fields, so that each dictionary is handed to the sink, with what <c>/Perms</c> says of
/// it, as soon as it is found, and nothing found is kept.
/// </para>
/// <para>
/// The field tree is the file's, hence hostile: it is walked with stacks of its own, never by recursion. A field or an array
/// of kids reached again — a cycle, or a node two parents name — is entered again only when the walk now brings it what no
/// earlier entry did and it has not of its own: an inherited <c>/Sig</c>, or an inherited value; it is then entered with what
/// the entries brought, so that the order of the walk decides nothing but which of two inherited values a node reached
/// through two parents takes — a shape only a tree that is not one has. Each node is entered three times at most, whatever
/// the tree. An indirect node is known by its number before it is read, so that reaching it again costs no read; an
/// indirect leaf — a field's <c>/FT</c> or <c>/T</c> — is read once, the name or string it gave kept by its number, and a
/// value three times at most: once to find the object its chain of references ends at, once to know what it is, once when
/// it is found.
/// </para>
/// </remarks>
internal static class SignatureFinder
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");
    private static readonly PdfName FieldType = PdfName.Get("FT");
    private static readonly PdfName SignatureType = PdfName.Get("Sig");
    private static readonly PdfName Value = PdfName.Get("V");
    private static readonly PdfName PartialName = PdfName.Get("T");
    private static readonly PdfName Lock = PdfName.Get("Lock");

    /// <summary>
    /// Returns where each signature <paramref name="catalog"/> holds that signed bytes stands, in the order met — the fields
    /// in the order of the tree, then <c>/Perms</c>'s entries —, for a message: <c>the signature field 4 0 R</c>,
    /// <c>/Perms /UR3</c>.
    /// </summary>
    /// <remarks>
    /// A dictionary signed bytes when its <c>/ByteRange</c> is pairs of integers, two pairs or more (12.8.1, Table 252; ADR
    /// 60): a field without a value, or one whose value says no range yet — the placeholder a signing tool fills —, signs
    /// nothing a rewrite could invalidate. Every entry of <c>/Perms</c> counts, whatever its key.
    /// </remarks>
    public static List<string> Find(PdfDictionary? catalog)
    {
        var sink = new SignedSink();
        _ = Search(catalog, sink, monitor: null);
        return sink.Found;
    }

    /// <summary>
    /// Hands <paramref name="sink"/> each signature dictionary <paramref name="catalog"/> holds, once, in the order met: the
    /// fields' values in the order of the tree, then what <c>/Perms</c> alone names, in its order.
    /// </summary>
    /// <param name="catalog">The catalog, or null.</param>
    /// <param name="sink">What takes each dictionary found.</param>
    /// <param name="monitor">The reader whose monitor is advanced once a node entered, or null for none.</param>
    /// <param name="catalogReference">The reference that names the catalog, which a direct entry of a direct <c>/Perms</c> is written in; null when unknown.</param>
    /// <returns>The nodes of the field tree entered.</returns>
    public static long Search(PdfDictionary? catalog, SignatureSink sink, PdfFileReader? monitor, PdfReference? catalogReference = null)
    {
        if (catalog is null)
        {
            return 0;
        }

        var walk = new FieldWalk(sink, monitor);
        var perms = catalog.GetDictionary(Perms);
        walk.PermsContainer = catalog.GetRaw(Perms) as PdfReference ?? catalogReference;
        walk.PermsInCatalog = catalog.GetRaw(Perms) is not PdfReference;
        walk.ReadPermissions(perms);

        if (catalog.GetDictionary(AcroForm).GetRaw(Fields) is { } fields)
        {
            // Where a direct /Fields is written, which a direct field's value is known by (#714): an indirect /AcroForm, or
            // the catalog.
            var form = catalog.GetRaw(AcroForm) as PdfReference;
            walk.Run(fields, form ?? catalogReference, new PathLink(null, -1, form is not null ? "/Fields" : "/AcroForm/Fields"));
        }

        walk.TakePermissions(perms);
        return walk.Entered;
    }

    /// <summary>The sink of <see cref="Find"/>: where each dictionary that signed bytes stands.</summary>
    private sealed class SignedSink : SignatureSink
    {
        private readonly Dictionary<PdfObjectId, bool> _ranges = [];
        private readonly Dictionary<PdfObjectId, bool> _integers = [];

        public List<string> Found { get; } = [];

        public override void Take(FoundSignature signature, PdfDictionary dictionary)
        {
            if (IsSigned(dictionary))
            {
                Found.Add(signature.Describe());
            }
        }

        private bool IsSigned(PdfDictionary signature)
        {
            var range = signature.GetRaw(ByteRange);

            if (range is not PdfReference reference)
            {
                return IsPairsOfIntegers(range);
            }

            if (!_ranges.TryGetValue(reference.Id, out var pairs))
            {
                pairs = IsPairsOfIntegers(reference.Resolve());
                _ranges.Add(reference.Id, pairs);
            }

            return pairs;
        }

        /// <summary>
        /// Whether <paramref name="value"/> is a range of two pairs or more, each an offset and a length: an even count of
        /// four integers or more (ADR 60). A count the parser read bounds the elements read, each indirect one once.
        /// </summary>
        private bool IsPairsOfIntegers(PdfObject? value)
        {
            if (value is not PdfArray range || range.Count < 4 || range.Count % 2 != 0)
            {
                return false;
            }

            for (var i = 0; i < range.Count; i++)
            {
                if (!IsInteger(range[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsInteger(PdfObject element)
        {
            if (element is not PdfReference reference)
            {
                return element is PdfInteger;
            }

            if (!_integers.TryGetValue(reference.Id, out var integer))
            {
                integer = reference.Resolve() is PdfInteger;
                _integers.Add(reference.Id, integer);
            }

            return integer;
        }
    }

    /// <summary>
    /// The walk of the field tree. An indirect field or array of kids is an entry, decided by its number before the object is
    /// read, so that reaching it again costs no read. The direct fields and arrays an entry holds are walked with it, before
    /// any other entry, known within it by their identity.
    /// </summary>
    private sealed class FieldWalk(SignatureSink sink, PdfFileReader? monitor)
    {
        /// <summary>Entered once at least.</summary>
        private const byte EnteredFlag = 1;

        /// <summary>Its type settled: a type of its own, entered inheriting <c>/Sig</c>, or neither a field nor an array.</summary>
        private const byte TypeSettled = 2;

        /// <summary>Its value settled: a value of its own, entered inheriting one, or neither a field nor an array.</summary>
        private const byte ValueSettled = 4;

        /// <summary>What <see cref="_values"/> says of a value: it reads as null.</summary>
        private const byte Nothing = 0;

        /// <summary>What <see cref="_values"/> says of a value: an object that is no dictionary.</summary>
        private const byte Other = 1;

        /// <summary>What <see cref="_values"/> says of a value: a dictionary not handed to the sink yet.</summary>
        private const byte Dictionary = 2;

        /// <summary>What <see cref="_values"/> says of a value: a dictionary handed to the sink.</summary>
        private const byte Handed = 3;

        /// <summary>The direct nodes an entry may meet before its table is made anew rather than cleared.</summary>
        private const int DirectTableReuse = 256;

        private readonly Dictionary<PdfObjectId, NodeState> _fields = [];
        private readonly Dictionary<PdfObjectId, NodeState> _arrays = [];
        private readonly Stack<Pending> _pending = new();
        private readonly Stack<Pending> _direct = new();
        private Dictionary<PdfObject, NodeState> _directStates = new(ReferenceEqualityComparer.Instance);

        /// <summary>What each indirect value read gave, by number: <see cref="Nothing"/> to <see cref="Handed"/>.</summary>
        private readonly Dictionary<PdfObjectId, byte> _values = [];

        /// <summary>
        /// The object each reference number's chain ends at (<see cref="PdfReference.Target"/>), found once: a value known by
        /// that object is not read again however many fields name it, nor however often the reader's cache lets it go.
        /// </summary>
        private readonly Dictionary<PdfObjectId, PdfObjectId> _ends = [];

        /// <summary>
        /// The direct values handed to the sink, by the number of the indirect object they are written in and the path of keys
        /// and indexes that leads to them there — a field's <c>/V</c>, an entry of <c>/Perms</c> —: the same whichever instance
        /// of that object the reader's cache gives, so that a node entered again after its object was let go hands its value no
        /// second time (#714).
        /// </summary>
        private readonly HashSet<(PdfObjectId Holder, string Path)> _handedAt = [];

        /// <summary>
        /// The direct values written where the walk knows no indirect object that holds them, by identity, held weakly: a
        /// direct value lives as long as the reader keeps the object that holds it, which the walk does not prolong.
        /// </summary>
        private readonly ConditionalWeakTable<PdfObject, object> _handedDirect = [];

        /// <summary>What each indirect <c>/FT</c> read gave, by number.</summary>
        private readonly Dictionary<PdfObjectId, PdfName?> _types = [];

        /// <summary>What each indirect <c>/T</c> read gave, by number.</summary>
        private readonly Dictionary<PdfObjectId, PdfString?> _names = [];

        /// <summary>What <c>/Perms</c> says of each indirect dictionary it names, by number: its first key, and its keys.</summary>
        private readonly Dictionary<PdfObjectId, (PdfName First, PermissionKeys Keys)> _permissions = [];

        /// <summary>Gets the nodes entered so far.</summary>
        public long Entered { get; private set; }

        /// <summary>Gets or sets the indirect object <c>/Perms</c>'s direct entries are written in: <c>/Perms</c>, or the catalog.</summary>
        public PdfReference? PermsContainer { get; set; }

        /// <summary>Gets or sets a value indicating whether <c>/Perms</c> is written direct in the catalog.</summary>
        public bool PermsInCatalog { get; set; }

        /// <summary>Records what <paramref name="perms"/>, the catalog's <c>/Perms</c>, says of each indirect dictionary it names.</summary>
        public void ReadPermissions(PdfDictionary? perms)
        {
            if (perms is null)
            {
                return;
            }

            foreach (var (key, value) in perms)
            {
                if (value is PdfReference reference)
                {
                    // Known by the object the chain of references ends at, as a field's value is (#717).
                    var id = EndOf(reference);
                    _permissions[id] = _permissions.TryGetValue(id, out var known)
                        ? (known.First, known.Keys | KeysOf(key))
                        : (key, KeysOf(key));
                }
            }
        }

        /// <summary>Hands the sink each dictionary <paramref name="perms"/> names that no field held, in its order.</summary>
        public void TakePermissions(PdfDictionary? perms)
        {
            if (perms is null)
            {
                return;
            }

            foreach (var (key, value) in perms)
            {
                Take(value, field: null, name: null, inField: false, fieldLock: null, directKey: key, PermsContainer, new PathLink(null, -1, key.Value));
            }
        }

        /// <summary>
        /// Walks the tree from <paramref name="fields"/>, the form's <c>/Fields</c>, written in <paramref name="holder"/> at
        /// <paramref name="path"/> when it is direct.
        /// </summary>
        public void Run(PdfObject fields, PdfReference? holder = null, PathLink? path = null)
        {
            Push(new Pending(fields, IsField: false, Typed: false, Value: null, Name: null, holder, path));
            Drain();

            while (_pending.TryPop(out var item))
            {
                var node = (PdfReference)item.Node;
                var states = item.IsField ? _fields : _arrays;
                _ = states.TryGetValue(node.Id, out var state);

                if (!Brings(state, item))
                {
                    continue;
                }

                // A table that once held many direct nodes is made anew, so that clearing it costs what an entry holds.
                if (_directStates.Count > DirectTableReuse)
                {
                    _directStates = new Dictionary<PdfObject, NodeState>(ReferenceEqualityComparer.Instance);
                }
                else
                {
                    _directStates.Clear();
                }

                Enter(node.Resolve(), node, Union(state, item), state, states);
                Drain();
            }
        }

        private static PermissionKeys KeysOf(PdfName key) => key.Value switch
        {
            "DocMDP" => PermissionKeys.DocMdp,
            "UR3" => PermissionKeys.UsageRights,
            "UR" => PermissionKeys.LegacyUsageRights,
            _ => PermissionKeys.Other,
        };

        /// <summary>Whether entering <paramref name="item"/> brings the node what no earlier entry did and it lacks.</summary>
        private static bool Brings(NodeState state, Pending item) =>
            (state.Flags & EnteredFlag) == 0
            || (item.Typed && (state.Flags & TypeSettled) == 0)
            || (item.Value is not null && (state.Flags & ValueSettled) == 0);

        /// <summary>What the entries brought: an inherited <c>/Sig</c> from any, this one's value or the one kept, this one's name.</summary>
        private static Pending Union(NodeState state, Pending item) =>
            item with { Typed = item.Typed || state.Typed, Value = item.Value ?? state.Value };

        private void Push(Pending item)
        {
            if (item.Node is PdfReference)
            {
                _pending.Push(item);
            }
            else
            {
                _direct.Push(item);
            }
        }

        /// <summary>Walks the direct nodes the current entry holds.</summary>
        private void Drain()
        {
            while (_direct.TryPop(out var item))
            {
                _ = _directStates.TryGetValue(item.Node, out var state);

                if (!Brings(state, item))
                {
                    continue;
                }

                Enter(item.Node, null, Union(state, item), state, null);
            }
        }

        /// <summary>
        /// Enters <paramref name="value"/>, the object <paramref name="at"/> names, or a direct one when it is null, as a field
        /// or an array of kids, with what <paramref name="item"/> brings.
        /// </summary>
        private void Enter(PdfObject value, PdfReference? at, Pending item, NodeState before, Dictionary<PdfObjectId, NodeState>? states)
        {
            // Counted whether a monitor is there or not: a null-conditional call evaluates no argument.
            var completed = Entered++;
            monitor?.Monitor.Advance(completed);
            var state = new NodeState((byte)(before.Flags | EnteredFlag), item.Typed, item.Value);

            // The indirect object a direct node is written in, and where in it: what a direct value is known by (#714).
            var holder = at ?? item.Holder;
            var path = at is not null ? null : item.Path;

            if (!item.IsField)
            {
                if (value is not PdfArray kids)
                {
                    Mark(at, value, state with { Flags = EnteredFlag | TypeSettled | ValueSettled }, states);
                    return;
                }

                Mark(at, value, Settle(state, item.Typed, item.Value is not null), states);

                for (var i = kids.Count - 1; i >= 0; i--)
                {
                    var kid = kids[i];
                    Push(item with
                    {
                        Node = kid,
                        IsField = true,
                        Holder = holder,
                        Path = kid is PdfReference ? null : new PathLink(path, i, null),
                    });
                }

                return;
            }

            if (value is not PdfDictionary field)
            {
                Mark(at, value, state with { Flags = EnteredFlag | TypeSettled | ValueSettled }, states);
                return;
            }

            var own = TypeOf(field.GetRaw(FieldType));
            var signature = own is not null ? SignatureType.Equals(own) : item.Typed;
            var children = field.GetRaw(PdfName.Kids);

            // A value is read only where it can matter: a signature field's, or one its kids may inherit.
            var ownValue = signature || children is not null ? ValueOf(field.GetRaw(Value)) : null;
            Mark(at, value, Settle(state, own is not null || item.Typed, ownValue is not null || item.Value is not null), states);

            var inherited = ownValue ?? item.Value;

            // A value written direct is taken where it is written, and handed down to no kid: ISO 32000-1 wants a signature
            // field's value indirect (12.7.4.5, Table 232), and carrying a direct one down would keep its field's content alive
            // for as long as the walk holds a node under it.
            var handedDown = ownValue is null ? item.Value : ownValue as PdfReference;
            var name = field.GetRaw(PartialName) is { } partial ? new FieldNameLink(NameOf(partial), item.Name) : item.Name;

            if (signature && inherited is not null)
            {
                Take(inherited, at, name, inField: true, field.GetRaw(Lock), directKey: null, holder, new PathLink(path, -1, "/V"));
            }

            if (children is not null)
            {
                Push(new Pending(children, IsField: false, signature, handedDown, name, holder, new PathLink(path, -1, "/Kids")));
            }
        }

        private static NodeState Settle(NodeState state, bool type, bool value) => state with
        {
            Flags = (byte)(state.Flags | (type ? TypeSettled : 0) | (value ? ValueSettled : 0)),
        };

        /// <summary>
        /// Hands the sink <paramref name="value"/> when it is a dictionary not handed yet, with what <c>/Perms</c> says of it:
        /// by number for an indirect one, by <paramref name="directKey"/>, the entry of <c>/Perms</c> that holds it, for a
        /// direct one. A direct one is known by <paramref name="holder"/>, the indirect object it is written in, and
        /// <paramref name="at"/>, where in it.
        /// </summary>
        private void Take(
            PdfObject value,
            PdfReference? field,
            FieldNameLink? name,
            bool inField,
            PdfObject? fieldLock,
            PdfName? directKey,
            PdfReference? holder,
            PathLink at)
        {
            PdfDictionary dictionary;
            var written = value as PdfReference;
            var first = directKey;
            var keys = directKey is null ? PermissionKeys.None : KeysOf(directKey);

            if (value is PdfReference reference)
            {
                // A reference to a reference is known by the object the chain ends at: /Perms and a field naming one
                // dictionary through different links name it once (#717).
                var id = EndOf(reference);

                if (_values.TryGetValue(id, out var known) && known != Dictionary)
                {
                    // A field that reaches a dictionary handed at another still locks what its /Lock names (#725).
                    if (known == Handed && inField && fieldLock is not null)
                    {
                        sink.TakeLock(id, fieldLock);
                    }

                    return;
                }

                if (reference.Resolve() is not PdfDictionary resolved)
                {
                    _values[id] = Other;
                    return;
                }

                _values[id] = Handed;
                dictionary = resolved;

                // Handed as the object the chain ends at, which holds the dictionary's bytes: a link holds only a reference.
                written = id == reference.Id ? reference : new PdfReference(id, reference.Source);
                (first, keys) = _permissions.TryGetValue(id, out var permission) ? permission : (null, PermissionKeys.None);
            }
            else
            {
                // A direct dictionary met again — a node entered again, or a value direct fields share — was handed already.
                if (value is not PdfDictionary direct || !FirstHanding(value, holder, at))
                {
                    return;
                }

                dictionary = direct;
            }

            // A direct dictionary is written in a field's own /V, or in an entry of /Perms: its bytes are found from there.
            var (container, path) = value is PdfReference ? (null, null)
                : directKey is null ? (field, field is null ? null : new[] { "V" })
                : PermsInCatalog ? (PermsContainer, new[] { "Perms", directKey.Value }) : (PermsContainer, new[] { directKey.Value });
            sink.Take(new FoundSignature(written, field, name, inField, fieldLock, first, keys, container, path), dictionary);
        }

        /// <summary>
        /// Whether the direct value <paramref name="value"/> is handed for the first time: known by the indirect object it is
        /// written in, <paramref name="holder"/>, and the path of keys and indexes from it, <paramref name="path"/>, where the
        /// walk knows them; by its identity otherwise.
        /// </summary>
        private bool FirstHanding(PdfObject value, PdfReference? holder, PathLink path)
        {
            if (holder is not null)
            {
                return _handedAt.Add((EndOf(holder), path.ToPath()));
            }

            if (_handedDirect.TryGetValue(value, out _))
            {
                return false;
            }

            _handedDirect.Add(value, value);
            return true;
        }

        /// <summary>
        /// The value a <c>/V</c> written as <paramref name="value"/> gives: null for none — absent, <c>null</c>, or a reference
        /// that reads as null —, the value as written otherwise. An indirect one is read once to know it, by its number.
        /// </summary>
        private PdfObject? ValueOf(PdfObject? value)
        {
            if (value is null or PdfNull)
            {
                return null;
            }

            if (value is not PdfReference reference)
            {
                return value;
            }

            var id = EndOf(reference);

            if (!_values.TryGetValue(id, out var known))
            {
                known = reference.Resolve() switch
                {
                    PdfNull => Nothing,
                    PdfDictionary => Dictionary,
                    _ => Other,
                };
                _values.Add(id, known);
            }

            return known == Nothing ? null : value;
        }

        /// <summary>The object the chain <paramref name="reference"/> starts ends at, found once for each number.</summary>
        private PdfObjectId EndOf(PdfReference reference)
        {
            if (!_ends.TryGetValue(reference.Id, out var end))
            {
                end = reference.Target();
                _ends.Add(reference.Id, end);
            }

            return end;
        }

        /// <summary>The name a field's <c>/FT</c> written as <paramref name="value"/> gives, an indirect one read once; null for none.</summary>
        private PdfName? TypeOf(PdfObject? value)
        {
            if (value is not PdfReference reference)
            {
                return value as PdfName;
            }

            if (!_types.TryGetValue(reference.Id, out var name))
            {
                name = reference.Resolve() as PdfName;
                _types.Add(reference.Id, name);
            }

            return name;
        }

        /// <summary>The string a field's <c>/T</c> written as <paramref name="value"/> gives, an indirect one read once; null for none.</summary>
        private PdfString? NameOf(PdfObject value)
        {
            if (value is not PdfReference reference)
            {
                return value as PdfString;
            }

            if (!_names.TryGetValue(reference.Id, out var text))
            {
                text = reference.Resolve() as PdfString;
                _names.Add(reference.Id, text);
            }

            return text;
        }

        private void Mark(PdfReference? at, PdfObject value, NodeState state, Dictionary<PdfObjectId, NodeState>? states)
        {
            if (at is not null)
            {
                states![at.Id] = state;
            }
            else
            {
                _directStates[value] = state;
            }
        }
    }

    /// <summary>A node waiting to be entered, with what its parent hands it down.</summary>
    /// <param name="Node">The field or array of kids, or a reference to it.</param>
    /// <param name="IsField">Whether it is entered as a field rather than as an array of kids.</param>
    /// <param name="Typed">Whether it inherits <c>/FT /Sig</c>.</param>
    /// <param name="Value">The <c>/V</c> it inherits — a reference, a direct one being handed down to no kid —, or null.</param>
    /// <param name="Name">The partial names of the fields above it, the nearest first, or null.</param>
    /// <param name="Holder">The indirect object a direct node is written in, or null when the walk knows none.</param>
    /// <param name="Path">Where in <paramref name="Holder"/> a direct node is written: its keys and indexes.</param>
    private readonly record struct Pending(
        PdfObject Node, bool IsField, bool Typed, PdfReference? Value, FieldNameLink? Name, PdfReference? Holder = null, PathLink? Path = null);

    /// <summary>
    /// A step of the path from an indirect object to a direct node written in it — a key, or an index in an array —, linked to
    /// the step before: a node costs one step however deep, and a path is made into a string only for a direct value handed
    /// to the sink, at a cost of its depth (#714).
    /// </summary>
    /// <param name="Parent">The step before, or null for the first.</param>
    /// <param name="Index">The index in an array, or −1 for a key.</param>
    /// <param name="Key">The key, with its slash, when <paramref name="Index"/> is −1.</param>
    private sealed record PathLink(PathLink? Parent, int Index, string? Key)
    {
        /// <summary>Makes the path into a string, its first step first.</summary>
        public string ToPath()
        {
            var steps = new List<PathLink>();

            for (var step = this; step is not null; step = step.Parent)
            {
                steps.Add(step);
            }

            var text = new StringBuilder();

            for (var i = steps.Count - 1; i >= 0; i--)
            {
                _ = steps[i].Key is { } key ? text.Append(key) : text.Append('[').Append(steps[i].Index).Append(']');
            }

            return text.ToString();
        }
    }

    /// <summary>What a node's entries brought it so far.</summary>
    /// <param name="Flags">Entered, and what is settled: <see cref="FieldWalk"/>'s flags.</param>
    /// <param name="Typed">Whether an entry brought it an inherited <c>/Sig</c>.</param>
    /// <param name="Value">An inherited value an entry brought it, or null.</param>
    private readonly record struct NodeState(byte Flags, bool Typed, PdfReference? Value);
}
