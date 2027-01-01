using System.Buffers;
using System.Text;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Decodes a stylesheet's bytes as CSS Syntax 3 says (section 3.2): by its byte order mark, else by what the protocol that gave it
/// names, else by its first bytes where they are <c>@charset "…";</c>, else by the document that names it, else as UTF-8.
/// </summary>
/// <remarks>
/// An encoding that is none of Unicode's is decoded by .NET's tables, which differ from the Encoding Standard's in a few bytes — the euro
/// sign of ISO-8859-7 and of GBK among them — and in what they make of bytes that are no character.
/// </remarks>
internal static class CssEncoding
{
    /// <summary>The first bytes the declaration is looked for in, the number the specification gives.</summary>
    private const int DeclarationWindow = 1024;

    /// <summary>Decodes a stylesheet. In UTF-8 and UTF-16, bytes that are no character are U+FFFD.</summary>
    /// <param name="bytes">Its bytes.</param>
    /// <param name="protocolLabel">The encoding the protocol names, as the <c>charset</c> of a <c>Content-Type</c> does; none where it names none.</param>
    /// <param name="documentLabel">The encoding of the document or the stylesheet that names this one; none where nothing does.</param>
    /// <returns>Its text, without its byte order mark.</returns>
    internal static string Decode(ReadOnlySpan<byte> bytes, string protocolLabel = "", string documentLabel = "")
    {
        var encoding = EncodingOf(bytes, protocolLabel, documentLabel);
        var mark = bytes.StartsWith("\uFEFF"u8) ? 3 : bytes is [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..] ? 2 : 0;

        return encoding.GetString(bytes[mark..]);
    }

    /// <summary>Gives the encoding a stylesheet is decoded with, which is that of those it imports where nothing else says theirs (Cascade 5, section 2.2).</summary>
    /// <param name="bytes">Its bytes.</param>
    /// <param name="protocolLabel">The encoding the protocol names; none where it names none.</param>
    /// <param name="documentLabel">The encoding of the document or the stylesheet that names this one; none where nothing does.</param>
    internal static Encoding EncodingOf(ReadOnlySpan<byte> bytes, string protocolLabel = "", string documentLabel = "") =>
        bytes.StartsWith("\uFEFF"u8) ? Encoding.UTF8
            : bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode
            : bytes is [0xFF, 0xFE, ..] ? Encoding.Unicode
            : Find(protocolLabel) ?? FindDeclared(bytes) ?? Find(documentLabel) ?? Encoding.UTF8;

    /// <summary>
    /// Gives the encoding of a label of the Encoding Standard, its case and the white space around it aside.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <returns>
    /// The encoding, or null where the label is none of the standard's, or is of one .NET has no decoder for: ISO-8859-10, -14 and -16,
    /// <c>x-user-defined</c>, and those the standard replaces because they were used to attack. The next source of an encoding then answers.
    /// </returns>
    internal static Encoding? Find(ReadOnlySpan<char> label)
    {
        label = label.Trim(" \t\n\r\f");
        Span<char> lowercase = stackalloc char[32];

        if (Ascii.ToLower(label, lowercase, out var length) != OperationStatus.Done)
        {
            return null;
        }

        var page = CodePageOf(lowercase[..length]);

        return page switch
        {
            0 => null,
            65001 => Encoding.UTF8,
            1200 => Encoding.Unicode,
            1201 => Encoding.BigEndianUnicode,
            _ => CodePagesEncodingProvider.Instance.GetEncoding(page, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback),
        };
    }

    /// <summary>Gives the encoding of <c>@charset "…";</c>, read only where these are the very first bytes: one that is UTF-16 is not, and is UTF-8.</summary>
    private static Encoding? FindDeclared(ReadOnlySpan<byte> bytes)
    {
        var start = "@charset \""u8;
        bytes = bytes[..Math.Min(bytes.Length, DeclarationWindow)];

        if (!bytes.StartsWith(start))
        {
            return null;
        }

        var label = bytes[start.Length..];
        var length = label.IndexOf((byte)'"');

        if (length < 0 || !label[length..].StartsWith("\";"u8))
        {
            return null;
        }

        var encoding = Find(Encoding.ASCII.GetString(label[..length]));

        return encoding is UnicodeEncoding ? Encoding.UTF8 : encoding;
    }

    /// <summary>The labels of the Encoding Standard (section 4.2), from its <c>encodings.json</c>, and the code page that decodes each.</summary>
    private static int CodePageOf(ReadOnlySpan<char> label) => label switch
    {
        "unicode-1-1-utf-8" or "unicode11utf8" or "unicode20utf8" or "utf-8" or "utf8" or "x-unicode20utf8" => 65001,
        "866" or "cp866" or "csibm866" or "ibm866" => 866,
        "csisolatin2" or "iso-8859-2" or "iso-ir-101" or "iso8859-2" or "iso88592" or "iso_8859-2" or "iso_8859-2:1987" or "l2" or
            "latin2" => 28592,
        "csisolatin3" or "iso-8859-3" or "iso-ir-109" or "iso8859-3" or "iso88593" or "iso_8859-3" or "iso_8859-3:1988" or "l3" or
            "latin3" => 28593,
        "csisolatin4" or "iso-8859-4" or "iso-ir-110" or "iso8859-4" or "iso88594" or "iso_8859-4" or "iso_8859-4:1988" or "l4" or
            "latin4" => 28594,
        "csisolatincyrillic" or "cyrillic" or "iso-8859-5" or "iso-ir-144" or "iso8859-5" or "iso88595" or "iso_8859-5" or
            "iso_8859-5:1988" => 28595,
        "arabic" or "asmo-708" or "csiso88596e" or "csiso88596i" or "csisolatinarabic" or "ecma-114" or "iso-8859-6" or "iso-8859-6-e" or
            "iso-8859-6-i" or "iso-ir-127" or "iso8859-6" or "iso88596" or "iso_8859-6" or "iso_8859-6:1987" => 28596,
        "csisolatingreek" or "ecma-118" or "elot_928" or "greek" or "greek8" or "iso-8859-7" or "iso-ir-126" or "iso8859-7" or "iso88597"
            or "iso_8859-7" or "iso_8859-7:1987" or "sun_eu_greek" => 28597,
        "csiso88598e" or "csisolatinhebrew" or "hebrew" or "iso-8859-8" or "iso-8859-8-e" or "iso-ir-138" or "iso8859-8" or "iso88598" or
            "iso_8859-8" or "iso_8859-8:1988" or "visual" => 28598,
        "csiso88598i" or "iso-8859-8-i" or "logical" => 38598,
        "iso-8859-13" or "iso8859-13" or "iso885913" => 28603,
        "csisolatin9" or "iso-8859-15" or "iso8859-15" or "iso885915" or "iso_8859-15" or "l9" => 28605,
        "cskoi8r" or "koi" or "koi8" or "koi8-r" or "koi8_r" => 20866,
        "koi8-ru" or "koi8-u" => 21866,
        "csmacintosh" or "mac" or "macintosh" or "x-mac-roman" => 10000,
        "dos-874" or "iso-8859-11" or "iso8859-11" or "iso885911" or "tis-620" or "windows-874" => 874,
        "cp1250" or "windows-1250" or "x-cp1250" => 1250,
        "cp1251" or "windows-1251" or "x-cp1251" => 1251,
        "ansi_x3.4-1968" or "ascii" or "cp1252" or "cp819" or "csisolatin1" or "ibm819" or "iso-8859-1" or "iso-ir-100" or "iso8859-1" or
            "iso88591" or "iso_8859-1" or "iso_8859-1:1987" or "l1" or "latin1" or "us-ascii" or "windows-1252" or "x-cp1252" => 1252,
        "cp1253" or "windows-1253" or "x-cp1253" => 1253,
        "cp1254" or "csisolatin5" or "iso-8859-9" or "iso-ir-148" or "iso8859-9" or "iso88599" or "iso_8859-9" or "iso_8859-9:1989" or
            "l5" or "latin5" or "windows-1254" or "x-cp1254" => 1254,
        "cp1255" or "windows-1255" or "x-cp1255" => 1255,
        "cp1256" or "windows-1256" or "x-cp1256" => 1256,
        "cp1257" or "windows-1257" or "x-cp1257" => 1257,
        "cp1258" or "windows-1258" or "x-cp1258" => 1258,
        "x-mac-cyrillic" or "x-mac-ukrainian" => 10017,
        "chinese" or "csgb2312" or "csiso58gb231280" or "gb2312" or "gb_2312" or "gb_2312-80" or "gbk" or "iso-ir-58" or "x-gbk" or
            "gb18030" => 54936,
        "big5" or "big5-hkscs" or "cn-big5" or "csbig5" or "x-x-big5" => 950,
        "cseucpkdfmtjapanese" or "euc-jp" or "x-euc-jp" => 51932,
        "csiso2022jp" or "iso-2022-jp" => 50220,
        "csshiftjis" or "ms932" or "ms_kanji" or "shift-jis" or "shift_jis" or "sjis" or "windows-31j" or "x-sjis" => 932,
        "cseuckr" or "csksc56011987" or "euc-kr" or "iso-ir-149" or "korean" or "ks_c_5601-1987" or "ks_c_5601-1989" or "ksc5601" or
            "ksc_5601" or "windows-949" => 949,
        "unicodefffe" or "utf-16be" => 1201,
        "csunicode" or "iso-10646-ucs-2" or "ucs-2" or "unicode" or "unicodefeff" or "utf-16" or "utf-16le" => 1200,
        _ => 0,
    };
}
