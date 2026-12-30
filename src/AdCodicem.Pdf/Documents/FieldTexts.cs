using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Tells the fields that hold text a viewer draws where they have no appearance: a value, of a field of text or of choice, or a push
/// button's caption, which is the mark of another button.
/// </summary>
/// <remarks>
/// A widget takes its type and its value from the fields above it (ISO 32000-1, 12.7.3.1). A field is climbed through once, whatever number
/// of widgets lie under it, and what it gives them is kept: a chain of fields costs what the file writes, and one that loops ends.
/// </remarks>
/// <param name="ends">Gives the object a chain of references ends at.</param>
internal sealed class FieldTexts(ChainEnds ends)
{
    private const long PushButton = 1 << 16;

    private static readonly PdfName AppearanceCharacteristics = PdfName.Get("MK");
    private static readonly PdfName Button = PdfName.Get("Btn");
    private static readonly PdfName Caption = PdfName.Get("CA");
    private static readonly PdfName Choice = PdfName.Get("Ch");
    private static readonly PdfName FieldFlags = PdfName.Get("Ff");
    private static readonly PdfName FieldType = PdfName.Get("FT");
    private static readonly PdfName Text = PdfName.Get("Tx");
    private static readonly PdfName V = PdfName.Get("V");

    /// <summary>What each field climbed through gives those under it.</summary>
    private readonly Dictionary<PdfObjectId, Given> _known = [];

    /// <summary>The fields being climbed through, with what each writes itself.</summary>
    private readonly List<(PdfObjectId Id, Given Own)> _climbed = [];

    /// <summary>Whether <paramref name="widget"/> holds such a text.</summary>
    public bool Has(PdfDictionary widget)
    {
        var given = Of(widget);
        return given.Type == Button
            ? given.IsPushed == true && IsText(widget.GetDictionary(AppearanceCharacteristics).GetRaw(Caption)?.Resolve())
            : (given.Type == Text || given.Type == Choice) && given.HasValue == true;
    }

    /// <summary>Whether <paramref name="value"/> is text with something in it: a string, those chosen in a list, or a stream.</summary>
    public static bool IsText(PdfObject? value) => value switch
    {
        PdfString text => text.Bytes.Length > 0,
        PdfArray chosen => chosen.Count > 0,
        PdfStream => true,
        _ => false,
    };

    private Given Of(PdfDictionary widget)
    {
        _climbed.Clear();
        var above = default(Given);

        for (var at = widget; at.GetRaw(PdfName.Parent) is PdfReference reference;)
        {
            var id = ends.Of(reference);

            // Kept as giving nothing until what is above it is known: a loop ends there.
            if (!_known.TryAdd(id, default))
            {
                above = _known[id];
                break;
            }

            if (reference.Resolve() is not PdfDictionary field)
            {
                break;
            }

            _climbed.Add((id, Own(field)));
            at = field;
        }

        for (var at = _climbed.Count - 1; at >= 0; at--)
        {
            var (id, own) = _climbed[at];
            above = own.Under(above);
            _known[id] = above;
        }

        return Own(widget).Under(above);
    }

    private static Given Own(PdfDictionary field) => new(
        field.GetName(FieldType),
        field.GetRaw(V)?.Resolve() is { } value and not PdfNull ? IsText(value) : null,
        field.GetRaw(FieldFlags)?.Resolve() is PdfInteger flags ? (flags.Value & PushButton) != 0 : null);

    /// <summary>What a field gives those under it.</summary>
    /// <param name="Type">Its type; null where neither it nor a field above it says one.</param>
    /// <param name="HasValue">Whether its value is text; null where neither it nor a field above it has one.</param>
    /// <param name="IsPushed">Whether its flags make a button a push button; null where neither it nor a field above it has flags.</param>
    private readonly record struct Given(PdfName? Type, bool? HasValue, bool? IsPushed)
    {
        /// <summary>Gives what it is once under a field that gives <paramref name="above"/>.</summary>
        public Given Under(Given above) => new(Type ?? above.Type, HasValue ?? above.HasValue, IsPushed ?? above.IsPushed);
    }
}
