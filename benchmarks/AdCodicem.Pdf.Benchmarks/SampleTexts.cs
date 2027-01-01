namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Texts of a few writings, and some made to cost the most to those who analyze them.</summary>
internal static class SampleTexts
{
    /// <summary>Gives a text of a length, one sentence after the other.</summary>
    /// <param name="kind">What it is.</param>
    /// <param name="length">How many UTF-16 units it has.</param>
    /// <returns>The text.</returns>
    public static string Repeat(string kind, int length)
    {
        var sentence = kind switch
        {
            "French" => "L’acheteur règle la facture n° 2026-118 (1 234,50 €) sous trente jours, « sans escompte » ; passé ce délai, des pénalités s’appliquent. ",
            "Japanese" => "請求書は、発行日から３０日以内にお支払いください。お問い合わせは「営業部」まで。",
            "Arabic" => "يُرجى سداد الفاتورة رقم 118 (بمبلغ 1,234.50 EUR) خلال ثلاثين يومًا من تاريخ الإصدار. ",
            "Hebrew" => "נא לשלם את החשבונית מס' 118 (סכום: 1,234.50 EUR) בתוך שלושים יום [ראו תנאים]. ",
            "Marks" => "e\u0301\u0301\u0301\u0301\u0301\u0301\u0301",
            "Quotes" => "\"« $(. ",
            "Brackets" => "(א[a{",
            "Isolates" => "\u2068\u2067\u05D0\u2069",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such text."),
        };

        return string.Create(length, sentence, static (text, sentence) =>
        {
            for (var at = 0; at < text.Length; at++)
            {
                text[at] = sentence[at % sentence.Length];
            }
        });
    }
}
