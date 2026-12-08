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
/// <c>/V</c>, its own or the nearest ancestor's — both are inheritable (ISO 32000-1, 12.7.3.1, Table 220; #625). A value that
/// is a dictionary is found, once however many fields or <c>/Perms</c> entries name it: by its number when it is indirect, by
/// its identity when it is direct — a value written direct is taken at its own field and handed down to no kid. <c>/Perms</c> names the signatures of the document's MDP and usage rights (12.8.4), which
/// are fields' values too in a conforming file: an entry naming a dictionary found already marks it, and finds it otherwise.
/// </para>
/// <para>
/// The field tree is the file's, hence hostile: it is walked with stacks of its own, never by recursion. A field or an array
/// of kids reached again — a cycle, or a node two parents name — is entered again only when the walk now brings it what no
/// earlier entry did and it has not of its own: an inherited <c>/Sig</c>, or an inherited value; it is then entered with what
/// every entry brought, so that the order of the walk decides nothing but which of two inherited values a node reached
/// through two parents takes — the first, a shape only a tree that is not one has. Each node is entered three times at most,
/// whatever the tree. An indirect node is known by its number before it is read, so that reaching it again costs no read; an
/// indirect leaf — a field's <c>/FT</c>, <c>/T</c>, a value — is read once, what it gave kept by its number.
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
        var found = new List<string>();
        var ranges = new RangeCheck();

        foreach (var signature in Search(catalog, monitor: null))
        {
            if (ranges.IsSigned(signature.Value))
            {
                found.Add(signature.Describe());
            }
        }

        return found;
    }

    /// <summary>
    /// Returns the signature dictionaries <paramref name="catalog"/> holds, each once, in the order met: the fields' values in
    /// the order of the tree, then what <c>/Perms</c> alone names, in its order.
    /// </summary>
    /// <param name="catalog">The catalog, or null.</param>
    /// <param name="monitor">The reader whose monitor is advanced once a node entered, or null for none.</param>
    public static List<FoundSignature> Search(PdfDictionary? catalog, PdfFileReader? monitor)
    {
        var walk = new FieldWalk(monitor);

        if (catalog is null)
        {
            return walk.Found;
        }

        if (catalog.GetDictionary(AcroForm).GetRaw(Fields) is { } fields)
        {
            walk.Run(fields);
        }

        if (catalog.GetDictionary(Perms) is { } perms)
        {
            foreach (var (key, permission) in perms)
            {
                walk.TakePermission(key, permission);
            }
        }

        return walk.Found;
    }

    /// <summary>
    /// Whether a value signed bytes — its <c>/ByteRange</c> pairs of integers —, each indirect leaf read once whatever names it.
    /// </summary>
    private sealed class RangeCheck
    {
        private readonly Dictionary<PdfObjectId, bool> _ranges = [];
        private readonly Dictionary<PdfObjectId, bool> _integers = [];

        public bool IsSigned(PdfObject value)
        {
            if (value.Resolve() is not PdfDictionary signature)
            {
                return false;
            }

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
    private sealed class FieldWalk(PdfFileReader? monitor)
    {
        /// <summary>Entered once at least.</summary>
        private const byte Entered = 1;

        /// <summary>Its type settled: a type of its own, entered inheriting <c>/Sig</c>, or neither a field nor an array.</summary>
        private const byte TypeSettled = 2;

        /// <summary>Its value settled: a value of its own, entered inheriting one, or neither a field nor an array.</summary>
        private const byte ValueSettled = 4;

        /// <summary>The direct nodes an entry may meet before its table is made anew rather than cleared.</summary>
        private const int DirectTableReuse = 256;

        private readonly Dictionary<PdfObjectId, NodeState> _fields = [];
        private readonly Dictionary<PdfObjectId, NodeState> _arrays = [];
        private readonly Stack<Pending> _pending = new();
        private readonly Stack<Pending> _direct = new();
        private Dictionary<PdfObject, NodeState> _directStates = new(ReferenceEqualityComparer.Instance);

        /// <summary>The indirect values found, by number.</summary>
        private readonly Dictionary<PdfObjectId, FoundSignature> _byNumber = [];

        /// <summary>The direct values found, by identity.</summary>
        private readonly Dictionary<PdfObject, FoundSignature> _byIdentity = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// What each indirect leaf the walk reads gave, by number — a field's <c>/FT</c> or <c>/T</c>, a value —, so that each
        /// is read once however many fields name it.
        /// </summary>
        private readonly Dictionary<PdfObjectId, PdfObject> _leaves = [];

        private long _entered;

        /// <summary>Gets what the walk found, in the order met.</summary>
        public List<FoundSignature> Found { get; } = [];

        /// <summary>Walks the tree from <paramref name="fields"/>, the form's <c>/Fields</c>.</summary>
        public void Run(PdfObject fields)
        {
            Push(new Pending(fields, IsField: false, Typed: false, Value: null, Name: null));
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

        /// <summary>
        /// Takes the entry of <c>/Perms</c> named <paramref name="key"/>: marks the dictionary it names, found already or found
        /// now.
        /// </summary>
        public void TakePermission(PdfName key, PdfObject value)
        {
            var found = Take(value, field: null, name: null, inField: false);
            found?.TakePermission(key);
        }

        /// <summary>Whether entering <paramref name="item"/> brings the node what no earlier entry did and it lacks.</summary>
        private static bool Brings(NodeState state, Pending item) =>
            (state.Flags & Entered) == 0
            || (item.Typed && (state.Flags & TypeSettled) == 0)
            || (item.Value is not null && (state.Flags & ValueSettled) == 0);

        /// <summary>What every entry of the node brought, this one's own name kept.</summary>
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
            monitor?.Monitor.Advance(_entered++);
            var state = new NodeState((byte)(before.Flags | Entered), item.Typed, item.Value);

            if (!item.IsField)
            {
                if (value is not PdfArray kids)
                {
                    Mark(at, value, state with { Flags = Entered | TypeSettled | ValueSettled }, states);
                    return;
                }

                Mark(at, value, Settle(state, item.Typed, item.Value is not null), states);

                for (var i = kids.Count - 1; i >= 0; i--)
                {
                    Push(item with { Node = kids[i], IsField = true });
                }

                return;
            }

            if (value is not PdfDictionary field)
            {
                Mark(at, value, state with { Flags = Entered | TypeSettled | ValueSettled }, states);
                return;
            }

            var own = Leaf(field.GetRaw(FieldType)) as PdfName;
            var ownValue = field.GetRaw(Value);
            Mark(at, value, Settle(state, own is not null || item.Typed, ownValue is not null || item.Value is not null), states);

            var signature = own is not null ? SignatureType.Equals(own) : item.Typed;
            var inherited = ownValue ?? item.Value;

            // A value written direct is taken where it is written, and handed down to no kid: ISO 32000-1 wants a signature
            // field's value indirect (12.7.4.5, Table 232), and carrying a direct one down would keep its field's content alive
            // for as long as the walk holds a node under it.
            var handedDown = ownValue is null ? item.Value : ownValue as PdfReference;
            var name = field.GetRaw(PartialName) is { } partial ? new FieldNameLink(Leaf(partial), item.Name) : item.Name;

            if (signature && inherited is not null)
            {
                _ = Take(inherited, at, name, inField: true);
            }

            if (field.GetRaw(PdfName.Kids) is { } children)
            {
                Push(new Pending(children, IsField: false, signature, handedDown, name));
            }
        }

        private static NodeState Settle(NodeState state, bool type, bool value) => state with
        {
            Flags = (byte)(state.Flags | (type ? TypeSettled : 0) | (value ? ValueSettled : 0)),
        };

        /// <summary>
        /// Finds <paramref name="value"/> when it is a dictionary not found yet, and returns what was found of it — now or before
        /// —, or null when it is no dictionary.
        /// </summary>
        private FoundSignature? Take(PdfObject value, PdfReference? field, FieldNameLink? name, bool inField)
        {
            if (value is PdfReference reference)
            {
                if (_byNumber.TryGetValue(reference.Id, out var known))
                {
                    return known;
                }

                if (Leaf(reference) is not PdfDictionary)
                {
                    return null;
                }

                var found = new FoundSignature(reference, field, name, inField);
                _byNumber.Add(reference.Id, found);
                Found.Add(found);
                return found;
            }

            if (value is not PdfDictionary)
            {
                return null;
            }

            // A direct dictionary met again — a node entered again, or a value direct fields share — is the one found first.
            if (_byIdentity.TryGetValue(value, out var met))
            {
                return met;
            }

            var direct = new FoundSignature(value, field, name, inField);
            _byIdentity.Add(value, direct);
            Found.Add(direct);
            return direct;
        }

        /// <summary>What <paramref name="value"/> gives, an indirect one read once by its number; null for none.</summary>
        private PdfObject? Leaf(PdfObject? value)
        {
            if (value is not PdfReference reference)
            {
                return value;
            }

            if (!_leaves.TryGetValue(reference.Id, out var resolved))
            {
                resolved = reference.Resolve();
                _leaves.Add(reference.Id, resolved);
            }

            return resolved;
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
    private readonly record struct Pending(PdfObject Node, bool IsField, bool Typed, PdfReference? Value, FieldNameLink? Name);

    /// <summary>What a node's entries brought it so far.</summary>
    /// <param name="Flags">Entered, and what is settled: <see cref="FieldWalk"/>'s flags.</param>
    /// <param name="Typed">Whether an entry brought it an inherited <c>/Sig</c>.</param>
    /// <param name="Value">The first inherited value an entry brought it, or null.</param>
    private readonly record struct NodeState(byte Flags, bool Typed, PdfReference? Value);
}
