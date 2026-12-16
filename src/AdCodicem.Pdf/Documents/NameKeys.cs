using System.Buffers;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives each key of a merged name tree, in the order the parts come, the key it is written under (M06, *Catalog structures*):
/// a key whose text is not taken yet keeps itself; a later key whose text collides takes the smallest free suffix <c>~2</c>,
/// <c>~3</c>… whose text collides with nothing — no key given before, and no key any part holds, so that a key renamed never
/// lands on one a later part keeps.
/// </summary>
/// <remarks>
/// <para>
/// Keys are compared as the text they read as (<see cref="PdfString.ToText"/>), as viewers find them (<see cref="NameTreeWriter"/>
/// says which does what), so that <c>(chapter)</c> in PDFDocEncoding and <c>&lt;FEFF0063…&gt;</c> in UTF-16BE are one key. Two
/// keys of one text are two entries a viewer reads as one, and the later is renamed.
/// </para>
/// <para>
/// The suffix is written in the key's own encoding: after a key in UTF-16, as UTF-16 code units of its byte order, after any
/// other, as ASCII bytes — PDFDocEncoding and UTF-8 read them as themselves —, so that a key keeps the encoding its producer
/// chose. A key in UTF-16 of an odd length, whose last byte no unit holds, is written anew with its suffix
/// (<see cref="PdfString.FromText"/>). Whatever the bytes, the text a key renamed is held under is the text it reads as.
/// </para>
/// <para>
/// The search for a free suffix starts, for each text, where the last one for that text ended: a merge of many parts holding
/// one key costs one step a key, not one a key for each key before it. Each suffix tried reads as a text of its own — the
/// suffix is the last thing the key reads as, and a language escape, which <see cref="PdfString.ToText"/> removes, closes
/// before it —, so the tries end once the texts held and given are passed.
/// </para>
/// </remarks>
/// <param name="held">The text of every key any part holds, the keys of entries left out included.</param>
internal sealed class NameKeys(HashSet<string> held)
{
    /// <summary>The characters, each a byte, PDFDocEncoding reads as another character: its eight accents and its codes 80 to A0.</summary>
    private static readonly SearchValues<char> Recoded = SearchValues.Create(
        "\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F\u0080\u0081\u0082\u0083\u0084\u0085\u0086\u0087\u0088\u0089\u008A\u008B\u008C\u008D\u008E\u008F" +
        "\u0090\u0091\u0092\u0093\u0094\u0095\u0096\u0097\u0098\u0099\u009A\u009B\u009C\u009D\u009E\u009F\u00A0");

    private readonly HashSet<string> _given = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _next = new(StringComparer.Ordinal);

    /// <summary>
    /// Gives the text a key reads as, <paramref name="bytes"/> its bytes a character each: <paramref name="bytes"/> itself
    /// where they read as themselves (<see cref="ReadsAsItsBytes"/>), as an ASCII key's do, allocating nothing.
    /// </summary>
    public static string TextOf(string bytes) =>
        ReadsAsItsBytes(bytes) ? bytes : new PdfString(Encoding.Latin1.GetBytes(bytes)).ToText();

    /// <summary>
    /// Tells whether a key whose bytes are <paramref name="bytes"/>, a character each, reads as those characters: in
    /// PDFDocEncoding — no byte order mark starts it — and holding none of the codes that encoding reads as other characters.
    /// </summary>
    public static bool ReadsAsItsBytes(string bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return bytes is not (['\u00FE', '\u00FF', ..] or ['\u00FF', '\u00FE', ..] or ['\u00EF', '\u00BB', '\u00BF', ..])
            && !bytes.AsSpan().ContainsAny(Recoded);
    }

    /// <summary>Gives the key <paramref name="key"/> is written under, and takes its text: <paramref name="key"/> itself where it is free.</summary>
    /// <param name="key">The key, as its part holds it.</param>
    /// <param name="text">The text <paramref name="key"/> reads as, which the caller read already.</param>
    public PdfString Give(PdfString key, string text)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (_given.Add(text))
        {
            return key;
        }

        var suffix = _next.GetValueOrDefault(text, 2);

        while (true)
        {
            var candidate = Suffixed(key, text, suffix);
            suffix++;
            var written = candidate.ToText();

            if (!held.Contains(written) && _given.Add(written))
            {
                _next[text] = suffix;
                return candidate;
            }
        }
    }

    /// <summary>
    /// Gives <paramref name="key"/>, whose text is <paramref name="text"/>, followed by <c>~</c> and <paramref name="suffix"/>,
    /// written in the key's encoding.
    /// </summary>
    internal static PdfString Suffixed(PdfString key, string text, int suffix)
    {
        var digits = suffix.ToString(CultureInfo.InvariantCulture);
        var bytes = key.Bytes.Span;
        var form = PdfTextDecoder.FormOf(bytes, out _);

        if (form is PdfTextForm.Utf16BigEndian or PdfTextForm.Utf16LittleEndian)
        {
            if (bytes.Length % 2 != 0)
            {
                return PdfString.FromText(string.Concat(text, "~", digits));
            }

            // A unit a character, its ASCII byte the low one: second in big-endian, first in little-endian; the high one zero.
            var units = new byte[bytes.Length + (2 * (digits.Length + 1))];
            bytes.CopyTo(units);
            var low = bytes.Length + (form == PdfTextForm.Utf16BigEndian ? 1 : 0);
            units[low] = (byte)'~';

            foreach (var digit in digits)
            {
                low += 2;
                units[low] = (byte)digit;
            }

            return new PdfString(units, key.IsHexadecimal);
        }

        var ascii = new byte[bytes.Length + 1 + digits.Length];
        bytes.CopyTo(ascii);
        ascii[bytes.Length] = (byte)'~';

        for (var i = 0; i < digits.Length; i++)
        {
            ascii[bytes.Length + 1 + i] = (byte)digits[i];
        }

        return new PdfString(ascii, key.IsHexadecimal);
    }
}
