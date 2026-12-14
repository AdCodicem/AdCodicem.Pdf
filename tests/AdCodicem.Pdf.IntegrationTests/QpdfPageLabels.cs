using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Writes out the labels <c>qpdf --json --json-key=pages</c> gives each page: the dictionary of its range, its <c>/St</c> the
/// number qpdf has counted to, as ISO 32000-1 (12.4.2) and pdf.js write it — letters repeated past <c>Z</c>, <c>M</c>
/// repeated past 3,999. The library's own formatting is not used: what is compared is qpdf's answer.
/// </summary>
internal static class QpdfPageLabels
{
    private static readonly string[][] Roman =
    [
        ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"],
        ["", "X", "XX", "XXX", "XL", "L", "LX", "LXX", "LXXX", "XC"],
        ["", "C", "CC", "CCC", "CD", "D", "DC", "DCC", "DCCC", "CM"],
    ];

    /// <summary>The label of each page of qpdf's answer, in page order.</summary>
    /// <param name="answer">The root of qpdf's JSON, with its <c>pages</c> key.</param>
    public static string[] Of(JsonElement answer) =>
        [.. answer.GetProperty("pages").EnumerateArray().Select(page => page.TryGetProperty("label", out var label) ? Render(label) : string.Empty)];

    /// <summary>A page's label from the dictionary qpdf gives it, or from null for a page before the first range.</summary>
    public static string Render(JsonElement label)
    {
        if (label.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        var prefix = label.TryGetProperty("/P", out var p) ? Text(p.GetString()!) : string.Empty;
        var number = label.TryGetProperty("/St", out var st) ? st.GetInt64() : 1;
        var style = label.TryGetProperty("/S", out var s) ? s.GetString() : null;

        return style switch
        {
            "/D" => prefix + number.ToString(CultureInfo.InvariantCulture),
            "/R" => prefix + Numeral(number),
            "/r" => prefix + Numeral(number).ToLowerInvariant(),
            "/A" => prefix + Letters(number),
            "/a" => prefix + Letters(number).ToLowerInvariant(),
            _ => prefix,
        };
    }

    /// <summary>A text string as qpdf's JSON writes it, <c>u:</c> and the text; one it gives as bytes is no text to compare.</summary>
    private static string Text(string value) =>
        value.StartsWith("u:", StringComparison.Ordinal) ? value[2..] : throw new InvalidOperationException($"qpdf gives a prefix as bytes: {value}");

    private static string Numeral(long number)
    {
        var text = new StringBuilder();
        text.Append('M', (int)(number / 1000));
        var rest = (int)(number % 1000);
        return text.Append(Roman[2][rest / 100]).Append(Roman[1][rest / 10 % 10]).Append(Roman[0][rest % 10]).ToString();
    }

    private static string Letters(long number) => new((char)('A' + ((number - 1) % 26)), (int)((number - 1) / 26) + 1);
}
