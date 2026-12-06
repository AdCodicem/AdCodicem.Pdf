using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// What judging each font of the census found (<see cref="FontCensus"/>): the analysis the seven font rules share, each font
/// read once, through the document's cache.
/// </summary>
/// <remarks>
/// <para>
/// A font whose <c>/Subtype</c> is missing, or names no font a resource dictionary may name — <c>/Type0</c>,
/// <c>/Type1</c>, <c>/MMType1</c>, <c>/Type3</c> or <c>/TrueType</c> —, is judged by that alone: what else it should hold
/// depends on its kind. A simple font is judged on its metrics, its descriptor, its encoding, whether its program is
/// embedded and whether its text maps to Unicode; a Type 0 font on its encoding, and on its CIDFont's descriptor, program
/// and character collection. The checks read dictionaries and arrays, never a font program or a stream's data.
/// </para>
/// <para>
/// Each kind of fault is a finding per font, naming the first such fault of it, in the census's order; the analysis writes
/// of each kind the first findings the report had room for, and counts the rest (#168).
/// </para>
/// </remarks>
internal sealed class FontCheck
{
    private static readonly PdfName Type0 = PdfName.Get("Type0");
    private static readonly PdfName Type1 = PdfName.Get("Type1");
    private static readonly PdfName MMType1 = PdfName.Get("MMType1");
    private static readonly PdfName Type3 = PdfName.Get("Type3");
    private static readonly PdfName TrueType = PdfName.Get("TrueType");
    private static readonly PdfName BaseFont = PdfName.Get("BaseFont");
    private static readonly PdfName FirstChar = PdfName.Get("FirstChar");
    private static readonly PdfName LastChar = PdfName.Get("LastChar");
    private static readonly PdfName Widths = PdfName.Get("Widths");
    private static readonly PdfName FontDescriptor = PdfName.Get("FontDescriptor");
    private static readonly PdfName FontName = PdfName.Get("FontName");
    private static readonly PdfName Flags = PdfName.Get("Flags");
    private static readonly PdfName Encoding = PdfName.Get("Encoding");
    private static readonly PdfName BaseEncoding = PdfName.Get("BaseEncoding");
    private static readonly PdfName Differences = PdfName.Get("Differences");
    private static readonly PdfName ToUnicode = PdfName.Get("ToUnicode");
    private static readonly PdfName DescendantFonts = PdfName.Get("DescendantFonts");
    private static readonly PdfName CIDSystemInfo = PdfName.Get("CIDSystemInfo");
    private static readonly PdfName Registry = PdfName.Get("Registry");
    private static readonly PdfName Ordering = PdfName.Get("Ordering");
    private static readonly PdfName[] Programs = [PdfName.Get("FontFile"), PdfName.Get("FontFile2"), PdfName.Get("FontFile3")];

    private readonly PdfFileReader _reader;
    private readonly PageTreeWalk _pages;

    /// <summary>The font being judged, and the object that holds it when it is written in a resource dictionary.</summary>
    private FontEntry _current;
    private PdfObjectId _holder;

    /// <summary>The <c>/Font</c> dictionary of the holder whose written fonts are being judged, and that holder.</summary>
    private PdfDictionary? _fonts;
    private int _fontsHolder;
    private FontHolder _fontsKind;

    private FontCheck(PdfDocument document, PageTreeWalk pages, int room)
    {
        _reader = document.Reader;
        _pages = pages;
        MetricsMissing = new(room);
        WidthsMismatch = new(room);
        DescriptorMismatch = new(room);
        EncodingInvalid = new(room);
        SubtypeInvalid = new(room);
        NotEmbedded = new(room);
        UnicodeUnmapped = new(room);
    }

    /// <summary>Gets the fonts that lack <c>/FirstChar</c>, <c>/LastChar</c>, <c>/Widths</c> or a <c>/FontDescriptor</c>.</summary>
    public ProbeFindings MetricsMissing { get; }

    /// <summary>Gets the fonts whose <c>/Widths</c> is not as long as <c>/FirstChar</c> to <c>/LastChar</c> says.</summary>
    public ProbeFindings WidthsMismatch { get; }

    /// <summary>Gets the fonts whose descriptor's <c>/FontName</c> is not their <c>/BaseFont</c>.</summary>
    public ProbeFindings DescriptorMismatch { get; }

    /// <summary>Gets the fonts whose <c>/Encoding</c> names no encoding they may use, or is malformed.</summary>
    public ProbeFindings EncodingInvalid { get; }

    /// <summary>Gets the fonts whose <c>/Subtype</c> is missing or names no font a resource dictionary may name.</summary>
    public ProbeFindings SubtypeInvalid { get; }

    /// <summary>Gets the fonts whose program is not embedded and that are not one of the standard 14.</summary>
    public ProbeFindings NotEmbedded { get; }

    /// <summary>Gets the fonts whose text no method of ISO 32000-1 9.10.2 maps to Unicode.</summary>
    public ProbeFindings UnicodeUnmapped { get; }

    /// <summary>
    /// Judges every font of <paramref name="census"/>, a font written in a page's own <c>/Resources</c> located on that page
    /// of <paramref name="pages"/>.
    /// </summary>
    public static FontCheck Run(PdfDocument document, FontCensus census, PageTreeWalk pages, int room)
    {
        var check = new FontCheck(document, pages, room);

        foreach (var entry in census.Fonts)
        {
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            check._reader.Monitor.Check();

            if (check.Read(entry, out var font, out var location))
            {
                check.Judge(font, location);
            }
        }

        return check;
    }

    /// <summary>Says how the font being judged is named, built only for a finding the report has room for.</summary>
    private string Subject() => _current.IsWritten
        ? string.Create(CultureInfo.InvariantCulture, $"The font {FileQuote.Name(_current.Key!)} written in object {_holder.Number} {_holder.Generation}")
        : string.Create(CultureInfo.InvariantCulture, $"The font in object {_current.Id.Number} {_current.Id.Generation}");

    /// <summary>Reads the font <paramref name="entry"/> names again, and says where a finding on it is placed.</summary>
    private bool Read(FontEntry entry, out PdfDictionary font, out PdfValidationLocation location)
    {
        _current = entry;

        if (!entry.IsWritten)
        {
            font = (_reader.GetObject(entry.Id) as PdfDictionary)!;
            location = PdfValidationLocation.OfObject(entry.Id);
            return font is not null;
        }

        // The census gives the fonts a holder writes one after another: the holder's /Font is read once for all of them, and
        // kept until the next holder's, one at a time (#168).
        if (entry.Holder != _fontsHolder || entry.Kind != _fontsKind)
        {
            var holder = FontCensus.Load(_reader, entry.Holder);
            _fonts = entry.Kind switch
            {
                FontHolder.FontDictionary => holder.AsDictionary(),
                FontHolder.ResourcesObject => holder.AsDictionary().GetRaw(PdfName.Font).AsDictionary(),
                _ => FontCensus.ResourcesOf(holder, entry.Kind).GetRaw(PdfName.Font).AsDictionary(),
            };
            _fontsHolder = entry.Holder;
            _fontsKind = entry.Kind;
        }

        font = (_fonts.GetRaw(entry.Key!) as PdfDictionary)!;
        var id = _reader.TryGetCarriedGeneration(entry.Holder, out var generation) ? new PdfObjectId(entry.Holder, generation) : new PdfObjectId(entry.Holder);
        _holder = id;

        // A font written in a page's own resources is about an object the page holds: the finding gives the page, as every
        // rule's does for that object.
        location = _pages.Locate(id);
        return font is not null;
    }

    private void Judge(PdfDictionary font, PdfValidationLocation location)
    {
        var subtype = font.GetRaw(PdfName.Subtype).Resolved();

        if (subtype is not PdfName kind || (kind != Type0 && kind != Type1 && kind != MMType1 && kind != Type3 && kind != TrueType))
        {
            if (SubtypeInvalid.Take())
            {
                SubtypeInvalid.Keep(new ProbeFinding(location, subtype is PdfName other
                ? $"{Subject()} has /Subtype {FileQuote.Name(other)}, which names no font a resource dictionary may name; readers draw its text as they guess."
                : subtype is null or PdfNull
                    ? $"{Subject()} has no /Subtype, which tells a font's kinds apart; readers draw its text as they guess."
                    : $"{Subject()} has a /Subtype that is {RuleText.Kind(subtype)}, not the name of a kind of font; readers draw its text as they guess."));
            }
            return;
        }

        var baseFont = font.GetName(BaseFont);
        var standard = baseFont is not null && FontNames.Standard14.Contains(baseFont.Value);

        if (kind == Type0)
        {
            JudgeComposite(font, location);
        }
        else
        {
            JudgeSimple(font, kind, baseFont, location, standard);
        }
    }

    private void JudgeSimple(PdfDictionary font, PdfName kind, PdfName? baseFont, PdfValidationLocation location, bool standard)
    {
        var descriptor = font.GetRaw(FontDescriptor).AsDictionary();

        // ISO 32000-1 (Table 111) spares the standard 14 the metrics; a Type 3 font needs no descriptor before PDF 2.0.
        if (!standard || kind != Type1)
        {
            var lacks = (Absent(font, FirstChar) ? 1 : 0) | (Absent(font, LastChar) ? 2 : 0) | (Absent(font, Widths) ? 4 : 0) |
                (kind != Type3 && descriptor is null ? 8 : 0);

            if (lacks != 0 && MetricsMissing.Take())
            {
                MetricsMissing.Keep(new ProbeFinding(location, string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Subject()} lacks {Lacking(lacks)}, which a {kind.Value} font must give; readers take its glyphs' widths from its program, or guess them.")));
            }
        }

        if (font.GetInteger(FirstChar) is { } first && font.GetInteger(LastChar) is { } last && font.GetRaw(Widths).AsArray() is { } widths)
        {
            var expected = (Int128)last - first + 1;

            if (last < first)
            {
                if (WidthsMismatch.Take())
                {
                    WidthsMismatch.Keep(new ProbeFinding(location, string.Create(
                    CultureInfo.InvariantCulture, $"{Subject()} has /FirstChar {first} past its /LastChar {last}: no code has a width.")));
                }
            }
            else if (widths.Count != expected)
            {
                if (WidthsMismatch.Take())
                {
                    WidthsMismatch.Keep(new ProbeFinding(location, string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Subject()} has {CountText.Of(widths.Count, "width", "widths")} for the {(expected == 1 ? "1 code" : string.Create(CultureInfo.InvariantCulture, $"{expected} codes"))} /FirstChar {first} to /LastChar {last} names; {(widths.Count < expected ? "the codes past them have no width" : "the widths past them name no code")}.")));
                }
            }
        }

        if (kind != Type3 && baseFont is not null && descriptor?.GetName(FontName) is { } fontName && fontName != baseFont)
        {
            if (DescriptorMismatch.Take())
            {
                DescriptorMismatch.Keep(new ProbeFinding(location, $"{Subject()} has /BaseFont {FileQuote.Name(baseFont)}, but its descriptor's /FontName is {FileQuote.Name(fontName)}; a reader that looks the font up by one finds another."));
            }
        }

        var encoding = font.GetRaw(Encoding).Resolved();

        // A Type 3 font's encoding, which must be a dictionary (Table 112), is the object-shape rules' to judge as a type.
        if (kind != Type3 || encoding is PdfDictionary)
        {
            JudgeSimpleEncoding(encoding, location);
        }

        if (kind != Type3 && !standard && !HasProgram(descriptor))
        {
            if (NotEmbedded.Take())
            {
                NotEmbedded.Keep(new ProbeFinding(location, baseFont is null
                ? $"{Subject()} embeds no program, and names none of the standard 14: readers draw its text with a font of their own."
                : $"{Subject()}, {FileQuote.Name(baseFont)}, embeds no program and is not one of the standard 14: readers draw its text with a font of their own."));
            }
        }

        // A symbolic font's codes name glyphs of its own, which no method maps (ISO 32000-1, 9.10.2): left out.
        var symbolic = (descriptor.GetInteger(Flags) is { } flags && (flags & 4) != 0) || (baseFont is not null && (baseFont.Value is "Symbol" or "ZapfDingbats"));

        if (font.Get(ToUnicode) is not PdfStream && !symbolic && UnmappedName(encoding) is { } unmapped && UnicodeUnmapped.Take())
        {
            UnicodeUnmapped.Keep(new ProbeFinding(
                location,
                $"{Subject()} has no /ToUnicode, and its encoding's /Differences names {FileQuote.Name(unmapped)}, outside the standard Latin set and the Symbol font: its text does not map to Unicode, and cannot be extracted or searched."));
        }
    }

    private void JudgeComposite(PdfDictionary font, PdfValidationLocation location)
    {
        var encoding = font.GetRaw(Encoding).Resolved();
        var predefined = encoding is PdfName name && FontNames.CMaps.Contains(name.Value);

        if (encoding is PdfName unknown && !predefined)
        {
            if (EncodingInvalid.Take())
            {
                EncodingInvalid.Keep(new ProbeFinding(location, $"{Subject()} has /Encoding {FileQuote.Name(unknown)}, which names no predefined CMap; its codes select no glyph a reader can tell."));
            }
        }
        else if (encoding is not (PdfName or PdfStream))
        {
            if (EncodingInvalid.Take())
            {
                EncodingInvalid.Keep(new ProbeFinding(location, encoding is null or PdfNull
                ? $"{Subject()} has no /Encoding, which a Type0 font must give, a predefined CMap's name or an embedded CMap."
                : $"{Subject()} has an /Encoding that is {RuleText.Kind(encoding)}, neither a predefined CMap's name nor an embedded CMap."));
            }
        }

        var descendant = font.GetRaw(DescendantFonts).AsArray() is { Count: > 0 } descendants ? descendants.Resolved(0) as PdfDictionary : null;

        if (descendant is null)
        {
            // A Type 0 font without a CIDFont is the object-shape rules' to judge: nothing more to read.
            return;
        }

        var descriptor = descendant.GetRaw(FontDescriptor).AsDictionary();

        if (descriptor is null)
        {
            if (MetricsMissing.Take())
            {
                MetricsMissing.Keep(new ProbeFinding(location, $"{Subject()} has a CIDFont that lacks /FontDescriptor, which a CIDFont must give; readers guess its glyphs' metrics."));
            }
        }

        var baseFont = font.GetName(BaseFont);

        if (!HasProgram(descriptor) && !(baseFont is not null && FontNames.Standard14.Contains(baseFont.Value)))
        {
            if (NotEmbedded.Take())
            {
                NotEmbedded.Keep(new ProbeFinding(location, baseFont is null
                ? $"{Subject()} embeds no program for its CIDFont: readers draw its text with a font of their own."
                : $"{Subject()}, {FileQuote.Name(baseFont)}, embeds no program for its CIDFont: readers draw its text with a font of their own."));
            }
        }

        if (font.Get(ToUnicode) is not PdfStream && !CompositeMaps(encoding, descendant))
        {
            if (UnicodeUnmapped.Take())
            {
                UnicodeUnmapped.Keep(new ProbeFinding(location, $"{Subject()} has no /ToUnicode, and neither a predefined CMap other than Identity nor a CIDFont of the Adobe-GB1, -CNS1, -Japan1 or -Korea1 collection: its text does not map to Unicode, and cannot be extracted or searched."));
            }
        }
    }

    private void JudgeSimpleEncoding(PdfObject? encoding, PdfValidationLocation location)
    {
        switch (encoding)
        {
            case null or PdfNull:
                return;

            case PdfName name when !FontNames.Encodings.Contains(name.Value):
                if (EncodingInvalid.Take())
                {
                    EncodingInvalid.Keep(new ProbeFinding(location, $"{Subject()} has /Encoding {FileQuote.Name(name)}, which names none of MacRomanEncoding, MacExpertEncoding and WinAnsiEncoding; readers take the font's own encoding."));
                }
                return;

            case PdfName:
                return;

            case PdfDictionary dictionary:
                if (dictionary.GetRaw(BaseEncoding).Resolved() is { } baseEncoding and not PdfNull &&
                    (baseEncoding is not PdfName baseName || !FontNames.Encodings.Contains(baseName.Value)))
                {
                    if (EncodingInvalid.Take())
                    {
                        EncodingInvalid.Keep(new ProbeFinding(location, baseEncoding is PdfName wrong
                        ? $"{Subject()} has an encoding whose /BaseEncoding {FileQuote.Name(wrong)} names none of MacRomanEncoding, MacExpertEncoding and WinAnsiEncoding."
                        : $"{Subject()} has an encoding whose /BaseEncoding is {RuleText.Kind(baseEncoding)}, not the name of an encoding."));
                    }
                    return;
                }

                if (dictionary.GetRaw(Differences).Resolved() is { } differences and not PdfNull && DifferencesFault(differences) is { } fault)
                {
                    if (EncodingInvalid.Take())
                    {
                        EncodingInvalid.Keep(new ProbeFinding(location, $"{Subject()} has an encoding whose /Differences {fault}"));
                    }
                }

                return;

            default:
                if (EncodingInvalid.Take())
                {
                    EncodingInvalid.Keep(new ProbeFinding(location, $"{Subject()} has an /Encoding that is {RuleText.Kind(encoding)}, neither the name of an encoding nor an encoding dictionary."));
                }
                return;
        }
    }

    /// <summary>Says what is wrong with a <c>/Differences</c> array, or null: codes followed by the names they take.</summary>
    private static string? DifferencesFault(PdfObject differences)
    {
        if (differences is not PdfArray array)
        {
            return $"is {RuleText.Kind(differences)}, not an array.";
        }

        for (var index = 0; index < array.Count; index++)
        {
            var element = array.Resolved(index);

            if (index == 0 && element is not PdfInteger)
            {
                return "does not start with a code: the names before one take no code.";
            }

            if (element is not (PdfInteger or PdfName))
            {
                return string.Create(
                    CultureInfo.InvariantCulture, $"holds {RuleText.Kind(element)} at element {index}, neither a code nor a character's name.");
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the first character name a simple font's <c>/Differences</c> uses outside the standard Latin set and the Symbol
    /// font, by which its codes map to Unicode by none of ISO 32000-1 9.10.2's methods; null when they map by method (b).
    /// </summary>
    /// <remarks>
    /// A predefined encoding maps; so does none, or a dictionary without <c>/Differences</c>, for a font that is not symbolic,
    /// whose codes then take the standard encoding's names, all in the standard Latin set; and <c>.notdef</c>, which draws no
    /// character, leaves none to map.
    /// </remarks>
    private static PdfName? UnmappedName(PdfObject? encoding)
    {
        if (encoding is not PdfDictionary dictionary || dictionary.GetRaw(Differences).AsArray() is not { } differences)
        {
            return null;
        }

        for (var index = 0; index < differences.Count; index++)
        {
            // .notdef draws no character, and leaves none to map.
            if (differences.Resolved(index) is PdfName name && name.Value != ".notdef" && !FontNames.Characters.Contains(name.Value))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Determines whether a Type 0 font maps its codes to Unicode by ISO 32000-1 9.10.2's method (c).</summary>
    private static bool CompositeMaps(PdfObject? encoding, PdfDictionary descendant)
    {
        if (encoding is PdfName name && FontNames.CMaps.Contains(name.Value) && name.Value is not ("Identity-H" or "Identity-V"))
        {
            return true;
        }

        var info = descendant.GetRaw(CIDSystemInfo).AsDictionary();
        var registry = info.GetRaw(Registry).AsString()?.ToText();
        var ordering = info.GetRaw(Ordering).AsString()?.ToText();
        return registry == "Adobe" && ordering is "GB1" or "CNS1" or "Japan1" or "Korea1";
    }

    private static bool HasProgram(PdfDictionary? descriptor)
    {
        foreach (var key in Programs)
        {
            if (descriptor.GetRaw(key).Resolved() is PdfStream)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Absent(PdfDictionary font, PdfName key) => font.Get(key) is null or PdfNull;

    /// <summary>Names the keys <paramref name="lacks"/> flags: 1 <c>/FirstChar</c>, 2 <c>/LastChar</c>, 4 <c>/Widths</c>, 8 <c>/FontDescriptor</c>.</summary>
    private static string Lacking(int lacks)
    {
        var keys = new List<string>(4);

        foreach (var (flag, key) in (ReadOnlySpan<(int, string)>)[(1, "/FirstChar"), (2, "/LastChar"), (4, "/Widths"), (8, "/FontDescriptor")])
        {
            if ((lacks & flag) != 0)
            {
                keys.Add(key);
            }
        }

        return keys.Count switch
        {
            1 => keys[0],
            2 => keys[0] + " and " + keys[1],
            _ => string.Join(", ", keys[..^1]) + " and " + keys[^1],
        };
    }
}
