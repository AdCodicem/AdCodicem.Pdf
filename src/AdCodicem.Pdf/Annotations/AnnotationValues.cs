using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Reads the values of a document's annotations, each long one that is an object of its own once a page: a file may have a million annotations name one
/// text or one list of points as long as itself, which reading it for each would make a million times the file.
/// </summary>
/// <remarks>
/// All that is read is weighed against <see cref="PdfReaderLimits.MaxContentCheckLength"/>, and, where it is written, what each annotation is given that was read
/// for another: whatever a file shares, and however, listing it ends there, which is reported once.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="use">What the values are read for.</param>
internal sealed class AnnotationValues(PdfDocument document, AnnotationUse use)
{
    /// <summary>What a string is long from, in bytes: a shorter one costs about what the reference to it does.</summary>
    private const int LongText = 64;

    /// <summary>What an array is long from: its items are kept as numbers, and a million references may name it.</summary>
    private const int LongArray = 8;

    /// <summary>What an annotation weighs besides what is weighed of it, a stroke of a drawing as well: about what holds it.</summary>
    private const int Holder = 64;

    /// <summary>What a character or a number takes as JSON, which is kept until it is given, for one read.</summary>
    private const int WritingCost = 8;

    /// <summary>What a byte of the JSON weighs at least, however little was read for it: the text it makes is held twice over, in buffers that double.</summary>
    private const int WrittenCost = 4;

    /// <summary>What a rich text weighs besides its length: a reader of XML is made for it, which the shortest takes too.</summary>
    private const int RichTextCost = 512;

    /// <summary>What an edit keeps of a rich text until it ends, for each byte of its markup, with room to spare.</summary>
    private const int KeptCost = 4;

    /// <summary>What the guard lets be read, but for an edit, and what it lets a rich text take, and all those an edit keeps: reading more could end the process.</summary>
    private readonly long _bound = document.Reader.Guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue ? bound : long.MaxValue;

    /// <summary>What the page read made of each long value, by the object it is and by each that leads to it, with what it weighs.</summary>
    private readonly Dictionary<(PdfObjectId Id, string What), (object? Value, long Weight)> _read = [];

    private readonly Dictionary<string, Numbers> _met = new(StringComparer.Ordinal);

    private long _weight;

    /// <summary>What reading the markup of the heaviest rich text written as JSON took: what it let go of may be held still while the JSON is made.</summary>
    private long _heaviest;

    /// <summary>Whether a rich text was left out for what it takes: it is reported once.</summary>
    private bool _isMarkupReached;

    /// <summary>What the rich texts an edit read take: it keeps them all, and lists nothing that could be cut.</summary>
    private long _kept;

    /// <summary>Gets a value indicating whether no more is read: what was asked last may lack some of what it has.</summary>
    public bool IsSpent { get; private set; }

    /// <summary>Gets a value indicating whether an annotation, or some of a page's list of them, was kept from the reader by one of its limits.</summary>
    public bool IsCutByGuard { get; private set; }

    /// <summary>Gets or sets a value indicating whether a rich text met since this was last set was left out, not being well-formed XML.</summary>
    public bool HasIllFormedText { get; set; }

    /// <summary>Gets what was weighed so far.</summary>
    public long Weight => _weight;

    /// <summary>Notes whether what <paramref name="value"/> leads to, once it is resolved, was kept from the reader by one of its limits.</summary>
    public void Note(PdfObject? value) => IsCutByGuard |= value is PdfReference reference && document.Reader.LeftByGuard(reference);

    /// <summary>Lets go of what was read: another page is.</summary>
    public void Clear() => _read.Clear();

    /// <summary>Tells whether an object is met for the first time as <paramref name="what"/>.</summary>
    public bool IsNew(PdfObjectId id, string what)
    {
        if (!_met.TryGetValue(what, out var met))
        {
            _met.Add(what, met = new Numbers());
        }

        return met.Add(id.Number);
    }

    /// <summary>Weighs an entry of a page's annotations, or a stroke of a drawing, and tells whether to go on.</summary>
    public bool TakeEntry() => TakesWeighed(Holder);

    /// <summary>Weighs an annotation, but for its long values, and tells whether to go on.</summary>
    public bool TakeAnnotation() => Takes(Holder);

    /// <summary>Weighs what the reader loaded since it had loaded <paramref name="before"/>, by the byte, and tells whether to go on.</summary>
    public bool TakeLoaded(long before) => TakesWeighed((document.Reader.LoadingCost - before) / PdfFileReader.ParsingCost);

    /// <summary>Weighs where a link leads, as it is written for each link though many may share it, and tells whether to go on.</summary>
    public bool TakeTarget(PdfLinkTarget target) => use != AnnotationUse.Written || Takes(OutlineReader.LengthOf(target));

    /// <summary>Weighs <paramref name="bytes"/> of JSON, but for what was weighed since <paramref name="before"/>, and tells whether to go on.</summary>
    public bool TakeWritten(long bytes, long before) => TakesWeighed(Math.Max(0, (WrittenCost * bytes) - (_weight - before)));

    /// <summary>Reads the text of an entry.</summary>
    public string? Text(PdfDictionary? holder, PdfName key) => Once(holder.GetRaw(key), "text", static value => value.AsText());

    /// <summary>Reads the text of an entry of rich text; null where it takes more memory to read than may be, and for an edit, once those it read do.</summary>
    public string? RichText(PdfDictionary holder, PdfName key) => Once(holder.GetRaw(key), "rich text", value => Markup(value, looks: null));

    /// <summary>Reads what the styles of an entry of rich text ask for, under the bounds of <see cref="RichText"/>; null where it is not read, or has no style.</summary>
    /// <param name="holder">The dictionary that has it.</param>
    /// <param name="key">The entry.</param>
    /// <param name="fonts">The fonts the text is drawn with, the same each time.</param>
    public TextLooks? RichLooks(PdfDictionary holder, PdfName key, Lazy<PdfFontRegistry> fonts) => Once(holder.GetRaw(key), "rich text's looks", value =>
    {
        var looks = new TextLooks(fonts);
        return Markup(value, looks) is null ? null : looks;
    });

    private string? Markup(PdfObject? value, TextLooks? looks)
    {
        if (value?.Resolve() is not { } held)
        {
            return null;
        }

        if (use == AnnotationUse.Edited && _kept > _bound)
        {
            // Before it is decoded: a file of a few kilobytes may have thousands, each long.
            ReachMarkup();
            return null;
        }

        var text = AnnotationRichText.Read(held, document.Diagnostics, TakesMarkup, out var decoded, out var isIllFormed, looks);
        HasIllFormedText |= isIllFormed;

        // Nothing may encode a stream, or what it holds decode to nothing: it is read all the same, again for each page that names it.
        var length = held is PdfStream stream ? Math.Max(decoded, stream.Data.Length) : LengthOf(held);
        _kept += RichTextCost + (KeptCost * length);
        _ = TakesWeighed(RichTextCost + length) && Takes(text?.Length ?? 0);
        return text;
    }

    /// <summary>Gives what <paramref name="read"/> makes of <paramref name="value"/>, read once a page where it is a long object; null once there is no room for it.</summary>
    /// <param name="value">The value, as its holder has it.</param>
    /// <param name="what">What it is read as: one object may be read as several things.</param>
    /// <param name="read">Reads it.</param>
    public T? Once<T>(PdfObject? value, string what, Func<PdfObject?, T?> read)
        where T : class
    {
        // By the reference as it is written first: what it leads to may have to be loaded again.
        if (value is PdfReference named && _read.TryGetValue((named.Id, what), out var known))
        {
            return Again<T>(known);
        }

        var held = value?.Resolve();

        if (value is not PdfReference reference || !IsLong(held))
        {
            return Takes(LengthOf(held)) ? read(value) : null;
        }

        var target = reference.Target();

        if (!_read.TryGetValue((target, what), out known))
        {
            var before = _weight;
            var made = Takes(LengthOf(held)) ? read(value) : null;
            known = (made, _weight - before);
            _read[(target, what)] = known;
            _read[(reference.Id, what)] = known;
            return made;
        }

        _read[(reference.Id, what)] = known;
        return Again<T>(known);
    }

    /// <summary>Tells whether to keep what is made of a value; a dictionary may hold a long one, and is shared by many annotations as a layer is.</summary>
    [SuppressMessage("Style", "IDE0072", Justification = "Every other object is as short as a number.")]
    private static bool IsLong(PdfObject? value) => value switch
    {
        PdfString text => text.Length >= LongText,
        PdfArray array => array.Count >= LongArray || HoldsOthers(array),
        PdfDictionary or PdfStream => true,
        _ => false,
    };

    /// <summary>Tells whether an array of a few objects leads to others, which may be long: a list of strokes, or a border and its dashes.</summary>
    private static bool HoldsOthers(PdfArray array)
    {
        foreach (var item in array)
        {
            if (item is PdfReference or PdfArray)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives what a value weighs of its own: its bytes, or what its numbers take. What it holds is weighed as it is read.</summary>
    [SuppressMessage("Style", "IDE0072", Justification = "Every other object is as short as a number.")]
    private static long LengthOf(PdfObject? value) => value switch
    {
        PdfString text => text.Length,
        PdfArray array => sizeof(double) * (long)array.Count,
        _ => 1,
    };

    /// <summary>Tells whether to read a rich text whose markup takes <paramref name="cost"/> bytes, which are let go of once it is read: each is weighed alone.</summary>
    private bool TakesMarkup(long cost)
    {
        if (cost > _bound)
        {
            ReachMarkup();
            return false;
        }

        var more = use == AnnotationUse.Written ? Math.Max(0, cost - _heaviest) : 0;
        _heaviest += more;
        return TakesWeighed(more);
    }

    private void ReachMarkup()
    {
        if (!_isMarkupReached)
        {
            _isMarkupReached = true;
            document.Reader.Guard.Reach(PdfLimit.ContentCheck, "The rich text of the document's annotations takes more memory than may be: one that is too long, or has too many elements or attributes, is left out, and so are those an edit meets once it keeps too much.", -1);
        }
    }

    private T? Again<T>((object? Value, long Weight) known)
        where T : class =>
        use != AnnotationUse.Written || TakesWeighed(known.Weight) ? (T?)known.Value : null;

    private bool Takes(long weight) => TakesWeighed(use == AnnotationUse.Written ? WritingCost * weight : weight);

    private bool TakesWeighed(long weight)
    {
        _weight += weight;

        if (use != AnnotationUse.Edited && _weight > _bound && !IsSpent)
        {
            IsSpent = true;
            document.Reader.Guard.Reach(PdfLimit.ContentCheck, "The document's annotations are, or name again and again, more than may be read: those left are not listed.", -1);
        }

        return !IsSpent;
    }

    /// <summary>The numbers of objects, a bit each: a document may have a million annotations.</summary>
    private sealed class Numbers
    {
        private readonly Dictionary<int, ulong> _bits = new(SeededComparer.Instance);

        /// <summary>Adds a number; false where it is there.</summary>
        public bool Add(int number)
        {
            ref var bits = ref CollectionsMarshal.GetValueRefOrAddDefault(_bits, number >> 6, out _);
            var bit = 1UL << (number & 63);
            var isNew = (bits & bit) == 0;
            bits |= bit;
            return isNew;
        }
    }
}
