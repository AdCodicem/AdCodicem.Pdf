using System.Buffers;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// What version 2.4 of SIX's <em>Swiss Implementation Guidelines for the QR-bill</em> says, dated 24 February 2026 and in force since 14 November 2026: with
/// <see cref="SwissQrHeadings"/>, its glossary, and <see cref="SwissQrSlip"/>, where each section lies, what a later version changes. Each value is followed by
/// the section it was read in.
/// </summary>
internal static class SwissQrGuidelines
{
    /// <summary>How many characters a code holds at most, and how many bytes version 25 of a QR code holds at level M (6.1, 6.2).</summary>
    public const int MaximumPayloadLength = 997;

    /// <summary>The first line of a code (4.2.2).</summary>
    public const string Type = "SPC";

    /// <summary>The second line of a code, the same for every version 2 (4.2.2).</summary>
    public const string Version = "0200";

    /// <summary>The third line of a code: UTF-8 (4.2.2).</summary>
    public const string Coding = "1";

    /// <summary>The line that ends what a payment needs (4.2.2).</summary>
    public const string Trailer = "EPD";

    /// <summary>The type of an address whose parts are apart, the only one left (4.2.2).</summary>
    public const string StructuredAddress = "S";

    /// <summary>How many characters a name has at most (4.2.2).</summary>
    public const int MaximumName = 70;

    /// <summary>How many characters a street has at most (4.2.2).</summary>
    public const int MaximumStreet = 70;

    /// <summary>How many characters the number of a building has at most (4.2.2).</summary>
    public const int MaximumBuildingNumber = 16;

    /// <summary>How many characters a postal code has at most (4.2.2).</summary>
    public const int MaximumPostalCode = 16;

    /// <summary>How many characters a town has at most (4.2.2).</summary>
    public const int MaximumTown = 35;

    /// <summary>How many characters the message and the billing information have at most, together (4.3.3).</summary>
    public const int MaximumAdditionalInformation = 140;

    /// <summary>How many characters an alternative scheme has at most (4.2.2).</summary>
    public const int MaximumAlternativeScheme = 100;

    /// <summary>How many alternative schemes a bill has at most (4.2.2).</summary>
    public const int MaximumAlternativeSchemes = 2;

    /// <summary>The least amount to pay (4.2.2).</summary>
    public const decimal MinimumAmount = 0.01m;

    /// <summary>The greatest amount (4.2.2).</summary>
    public const decimal MaximumAmount = 999_999_999.99m;

    /// <summary>How wide a slip is, in millimeters (3.3).</summary>
    public const double Width = 210;

    /// <summary>How high a slip is, in millimeters (3.3).</summary>
    public const double Height = 105;

    /// <summary>How wide the receipt is, on the left of a slip, in millimeters (3.3).</summary>
    public const double ReceiptWidth = 62;

    /// <summary>What is left blank around each section, in millimeters (3.5).</summary>
    public const double Margin = 5;

    /// <summary>How wide and how high a code is, without what is left blank around it, in millimeters (6.4).</summary>
    public const double CodeSize = 46;

    /// <summary>How wide and how high the Swiss cross over a code is, in millimeters (6.4.2).</summary>
    public const double CrossSize = 7;

    /// <summary>How wide the corners of a box are drawn, in points (3.5.3).</summary>
    public const double CornerWidth = 0.75;

    /// <summary>The box for an amount in the payment part, in millimeters (3.5.3).</summary>
    public static readonly (double Width, double Height) PaymentAmountBox = (40, 15);

    /// <summary>The box for who pays in the payment part, in millimeters (3.5.4).</summary>
    public static readonly (double Width, double Height) PaymentDebtorBox = (65, 25);

    /// <summary>The box for an amount in the receipt, in millimeters (3.6.3).</summary>
    public static readonly (double Width, double Height) ReceiptAmountBox = (30, 10);

    /// <summary>The box for who pays in the receipt, in millimeters (3.6.2).</summary>
    public static readonly (double Width, double Height) ReceiptDebtorBox = (52, 20);

    /// <summary>The families a slip may be written in (3.4).</summary>
    public static readonly string[] Fonts = ["Liberation Sans", "Arial", "Helvetica", "Frutiger"];

    // What a message says exactly where the bill, of 0.00, is not to be paid, in the five languages (4.4).
    private static readonly string[] NotForPayment =
    [
        "NICHT ZUR ZAHLUNG VERWENDEN",
        "NE PAS UTILISER POUR LE PAIEMENT",
        "NON UTILIZZARE PER IL PAGAMENTO",
        "DO NOT USE FOR PAYMENT",
        "BETG DUVRAR PER IL PAJAMENT",
    ];

    // Basic Latin, Latin-1 Supplement and Latin Extended-A without their control characters, S and T with a comma below, and the euro sign (4.1.1).
    private static readonly SearchValues<char> Characters = SearchValues.Create(
        [.. Range(0x20, 0x7E), .. Range(0xA0, 0x17F), .. Range(0x218, 0x21B), '\u20AC']);

    /// <summary>Gives the code of a currency (4.2.2).</summary>
    public static string CodeOf(SwissQrCurrency currency) => currency switch
    {
        SwissQrCurrency.Francs => "CHF",
        SwissQrCurrency.Euros => "EUR",
        _ => throw new ArgumentOutOfRangeException(nameof(currency)),
    };

    /// <summary>Tells whether an account is a QR-IBAN, its bank being numbered from 30000 to 31999 (2.8).</summary>
    /// <param name="account">A Swiss or Liechtenstein IBAN.</param>
    public static bool IsQrIban(Iban account) => account.Value.AsSpan(4, 2) is "30" or "31";

    /// <summary>Tells whether a message is one of those that say a bill is not to be paid (4.4).</summary>
    public static bool ForbidsPayment(string? message) => Array.IndexOf(NotForPayment, message) >= 0;

    /// <summary>Finds the first character of a text a code may not hold (4.1.1).</summary>
    /// <returns>Its place, or -1.</returns>
    public static int FindForbidden(ReadOnlySpan<char> text) => text.IndexOfAnyExcept(Characters);

    private static IEnumerable<char> Range(int first, int last) => Enumerable.Range(first, last - first + 1).Select(static code => (char)code);
}
