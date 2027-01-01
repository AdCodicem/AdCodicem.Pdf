using System.Collections.Frozen;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>The quotation marks each language uses: what <c>quotes: auto</c> gives (CSS Content 3, section 3.1).</summary>
/// <remarks>From the delimiters of the Unicode Common Locale Data Repository 48.2, without the languages that have those of English (NOTICE).</remarks>
internal static class UsualQuotes
{
    private const string English = "“”‘’";

    /// <summary>The longest language there is here. A document can name one of any length.</summary>
    private const int Longest = 10;

    private static readonly (string Quotes, string Languages)[] Rows =
    [
        ("«»“”", "ast blo bm br ca cv dyo el es-US eu ewo ie it kab kk lij mg mua nnh pms pt-AO pt-CH pt-CV pt-GQ pt-GW pt-LU pt-MO pt-MZ pt-PT pt-ST pt-TL sc sg ti"),
        ("„“‚‘", "bs-Cyrl cs de dsb et hr hsb is ksh lb luy mk nds sk sl"),
        ("«»‹›", "am az-Arab az-Cyrl fa fr-CH gsw jgo kkj mzn rm sdh wae"),
        ("«»„“", "bas be bua ky os ru sah tyv uk"),
        ("””’’", "fi he lag rn se sn sv yi"),
        ("«»‘’", "dua el-polyton ksf nb nn no rw"),
        ("「」『』", "ja yue zh-HK zh-Hant zh-MO zh-TW"),
        ("”“’‘", "ar lld ms-Arab syr ur"),
        ("«»«»", "fr ht hy oc yav"),
        ("„“„“", "bg lt prg sgs"),
        ("“”‘’", "bm-Nkoo ff-Adlm uz-Arab uz-Cyrl"),
        ("‘’“”", "fur ia ti-ER tn"),
        ("„”«»", "nmg pl ro"),
        ("„”‚’", "agq ff"),
        ("„”»«", "hu szl"),
        ("«»„”", "shi zgh"),
        ("»«›‹", "kk-Arab ug"),
        ("„”‘’", "bs"),
        ("“”«»", "eo"),
        ("«»”“", "fr-CA"),
        ("„“«»", "ka"),
        ("‘’‘’", "nl"),
        ("„”’’", "sr"),
        ("“’“”", "st"),
        ("“”“”", "tk"),
        ("“”’‘", "uz"),
    ];

    private static readonly FrozenDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> ByLanguage = Rows
        .SelectMany(row => row.Languages.Split(' '), (row, language) => KeyValuePair.Create(language, row.Quotes))
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
        .GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Gives the quotation marks of a language.</summary>
    /// <param name="language">The language, as a document has it: what is known of the longest part of it is given.</param>
    /// <returns>The mark that opens, the one that closes, and both of a quotation within another.</returns>
    internal static string Of(ReadOnlySpan<char> language)
    {
        for (var end = Math.Min(language.Length, Longest); end > 0; end--)
        {
            if ((end == language.Length || language[end] == '-') && ByLanguage.TryGetValue(language[..end], out var quotes))
            {
                return quotes;
            }
        }

        return English;
    }
}
