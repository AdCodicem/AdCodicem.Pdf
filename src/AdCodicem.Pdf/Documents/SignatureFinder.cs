using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Counts the signatures a document holds, for the save that would invalidate them (ADR 60): the signature fields that are
/// signed, and the signature dictionaries the catalog's <c>/Perms</c> names.
/// </summary>
/// <remarks>
/// A signature field is a field whose <c>/FT</c>, its own or the nearest ancestor's (ISO 32000-1, 12.7.3.1), is
/// <c>/Sig</c>, and it is signed when its <c>/V</c> is a signature dictionary whose <c>/ByteRange</c> is pairs of integers,
/// two pairs or more — an array of pairs, ISO 32000-1 Table 252, which a signature over two ranges or more gives —
/// (12.8.1): a field without a value, or one whose value says no range yet — the placeholder a signing tool fills —, signs
/// nothing a rewrite could invalidate. <c>/Perms</c> names the signatures of the document's MDP and usage rights (12.8.4),
/// which are fields' values too in a conforming file: a signature dictionary already counted — through a field, or named
/// twice — is not counted again. The field tree is the file's, hence hostile: it is walked with stacks of its own, never by recursion. A field or an array
/// of kids reached again — a cycle, or a node two parents name — is entered again only when it was first entered not
/// inheriting <c>/Sig</c>, has no type of its own, and now inherits <c>/Sig</c>, so that the order of the walk decides
/// nothing; an indirect node is known by its number before it is read, so that each is read twice at most however many
/// references name it, and the walk ends whatever the tree. An indirect leaf — a field's <c>/FT</c>, a signature value, its
/// <c>/ByteRange</c>, the range's elements — is read once, what it gave kept by its number. A field's own <c>/V</c> is read, not one inherited from a
/// parent, which no signing tool writes (#625).
/// </remarks>
internal static class SignatureFinder
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName FieldType = PdfName.Get("FT");
    private static readonly PdfName Signature = PdfName.Get("Sig");
    private static readonly PdfName Value = PdfName.Get("V");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");

    /// <summary>
    /// Returns where each signature <paramref name="catalog"/> holds stands, in the order met — the fields in the order of
    /// the tree, then <c>/Perms</c>'s entries —, for a message: <c>the signature field 4 0 R</c>, <c>/Perms /UR3</c>.
    /// </summary>
    public static List<string> Find(PdfDictionary? catalog)
    {
        var found = new List<string>();

        if (catalog is null)
        {
            return found;
        }

        var walk = new FieldWalk(found);

        if (catalog.GetDictionary(AcroForm).GetRaw(Fields) is { } fields)
        {
            walk.Run(fields);
        }

        if (catalog.GetDictionary(Perms) is { } perms)
        {
            foreach (var (key, permission) in perms)
            {
                if (walk.IsNewSignature(permission))
                {
                    found.Add($"/Perms {key}");
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The walk of the field tree. An indirect field or array of kids is an entry, decided by its number before the object is
    /// read, so that reaching it again costs no read: entered once, or a second time where it was first entered not
    /// inheriting <c>/Sig</c> and is reached inheriting it. The direct fields and arrays an entry holds are walked with it,
    /// before any other entry, known within it by their identity; in the second entry, a direct field with a type of its
    /// own is passed over, its inheritance owing nothing to the entry's and already walked in the first.
    /// </summary>
    private sealed class FieldWalk(List<string> found)
    {
        /// <summary>Entered not inheriting <c>/Sig</c>, with no type of its own: entered again if it is reached inheriting it.</summary>
        private const byte Untyped = 1;

        /// <summary>Entered for good: inheriting <c>/Sig</c>, with a type of its own, or neither a field nor an array.</summary>
        private const byte Final = 2;

        /// <summary>The direct nodes an entry may meet before its table is made anew rather than cleared.</summary>
        private const int DirectTableReuse = 256;

        private readonly Dictionary<PdfObjectId, byte> _fields = [];
        private readonly Dictionary<PdfObjectId, byte> _arrays = [];
        private readonly Stack<(PdfReference Node, bool IsField, bool Typed)> _pending = new();
        private readonly Stack<(PdfObject Node, bool IsField, bool Typed)> _direct = new();
        private Dictionary<PdfObject, byte> _directStates = new(ReferenceEqualityComparer.Instance);

        /// <summary>The signature dictionaries counted, by number: one that fields or <c>/Perms</c> name again is counted once.</summary>
        private readonly HashSet<PdfObjectId> _counted = [];

        /// <summary>
        /// What each indirect leaf the walk reads gave, by number — a field's <c>/FT</c>, here, then a signature value, its
        /// <c>/ByteRange</c> and the range's elements —, so that each is read once however many fields name it.
        /// </summary>
        private readonly Dictionary<PdfObjectId, PdfName?> _types = [];

        private readonly Dictionary<PdfObjectId, bool> _signed = [];
        private readonly Dictionary<PdfObjectId, bool> _ranges = [];
        private readonly Dictionary<PdfObjectId, bool> _integers = [];

        /// <summary>Walks the tree from <paramref name="fields"/>, the form's <c>/Fields</c>.</summary>
        public void Run(PdfObject fields)
        {
            Push(fields, isField: false, typed: false);
            Drain(again: false);

            while (_pending.TryPop(out var item))
            {
                var (node, isField, typed) = item;
                var states = isField ? _fields : _arrays;
                _ = states.TryGetValue(node.Id, out var state);

                if (state == Final || (state == Untyped && !typed))
                {
                    continue;
                }

                // A table that once held many direct nodes is made anew, so that clearing it costs what an entry holds.
                if (_directStates.Count > DirectTableReuse)
                {
                    _directStates = new Dictionary<PdfObject, byte>(ReferenceEqualityComparer.Instance);
                }
                else
                {
                    _directStates.Clear();
                }

                var again = state == Untyped;
                Enter(node.Resolve(), node, isField, typed, again, states);
                Drain(again);
            }
        }

        private void Push(PdfObject node, bool isField, bool typed)
        {
            if (node is PdfReference reference)
            {
                _pending.Push((reference, isField, typed));
            }
            else
            {
                _direct.Push((node, isField, typed));
            }
        }

        /// <summary>Walks the direct nodes the current entry holds.</summary>
        private void Drain(bool again)
        {
            while (_direct.TryPop(out var item))
            {
                var (node, isField, typed) = item;
                _ = _directStates.TryGetValue(node, out var state);

                if (state == Final || (state == Untyped && !typed))
                {
                    continue;
                }

                Enter(node, null, isField, typed, again, null);
            }
        }

        /// <summary>
        /// Enters <paramref name="value"/>, the object <paramref name="at"/> names, or a direct one when it is null, as a field
        /// or an array of kids, inheriting <c>/Sig</c> or not.
        /// </summary>
        private void Enter(PdfObject value, PdfReference? at, bool isField, bool typed, bool again, Dictionary<PdfObjectId, byte>? states)
        {
            if (!isField)
            {
                if (value is not PdfArray kids)
                {
                    Mark(at, value, Final, states);
                    return;
                }

                Mark(at, value, typed ? Final : Untyped, states);

                for (var i = kids.Count - 1; i >= 0; i--)
                {
                    Push(kids[i], isField: true, typed);
                }

                return;
            }

            if (value is not PdfDictionary field)
            {
                Mark(at, value, Final, states);
                return;
            }

            var own = TypeOf(field);
            Mark(at, value, own is not null || typed ? Final : Untyped, states);

            if (again && own is not null)
            {
                return;
            }

            var signature = own is not null ? Signature.Equals(own) : typed;
            var signed = field.GetRaw(Value);

            if (signature && IsNewSignature(signed))
            {
                found.Add(at is not null ? $"the signature field {at.Id}" : "a signature field written direct");
            }

            if (field.GetRaw(PdfName.Kids) is { } children)
            {
                Push(children, isField: false, signature);
            }
        }

        /// <summary>
        /// Whether <paramref name="value"/> is a signature dictionary that signed bytes, not counted yet: one named by a
        /// number counted already — a value two fields share, or one <c>/Perms</c> names too — is not counted again.
        /// </summary>
        public bool IsNewSignature(PdfObject? value)
        {
            if (value is not PdfReference reference)
            {
                return IsSignature(value);
            }

            if (_counted.Contains(reference.Id))
            {
                return false;
            }

            if (!_signed.TryGetValue(reference.Id, out var signed))
            {
                signed = IsSignature(reference.Resolve());
                _signed.Add(reference.Id, signed);
            }

            return signed && _counted.Add(reference.Id);
        }

        /// <summary>The name <paramref name="field"/>'s own <c>/FT</c> gives, or null.</summary>
        private PdfName? TypeOf(PdfDictionary field)
        {
            var type = field.GetRaw(FieldType);

            if (type is not PdfReference reference)
            {
                return type as PdfName;
            }

            if (!_types.TryGetValue(reference.Id, out var name))
            {
                name = reference.Resolve() as PdfName;
                _types.Add(reference.Id, name);
            }

            return name;
        }

        /// <summary>
        /// Whether <paramref name="value"/> is a signature dictionary that signed bytes: its <c>/ByteRange</c> is integers, an
        /// even count of four or more.
        /// </summary>
        private bool IsSignature(PdfObject? value)
        {
            if (value is not PdfDictionary signature)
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

        private void Mark(PdfReference? at, PdfObject value, byte state, Dictionary<PdfObjectId, byte>? states)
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
}
