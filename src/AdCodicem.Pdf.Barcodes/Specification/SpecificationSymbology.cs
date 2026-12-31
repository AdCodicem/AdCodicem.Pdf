using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A symbology a <see cref="BarcodeSpecification"/> names.</summary>
/// <param name="Name">Its name there.</param>
/// <param name="MaximumLength">How many characters its largest code holds, digits.</param>
/// <param name="Takes">The options it takes beside its content and its width.</param>
/// <param name="Make">Makes the code of a content, by the value of <c>correct</c> or null, and whether the content is GS1 data.</param>
internal sealed record SpecificationSymbology(
    string Name, int MaximumLength, SpecificationOption[] Takes, Func<string, string?, bool, SpecifiedCode> Make)
{
    private const string CorrectsQr = "The correction of a qr is low, medium, quartile or high.";
    private const string CorrectsPdf417 = "The correction of a pdf417 is a level, 0 to 8.";

    /// <summary>The symbologies, in the order a message lists them.</summary>
    public static readonly SpecificationSymbology[] All =
    [
        new("code128", 250, [SpecificationOption.Height, SpecificationOption.Gs1, SpecificationOption.Text],
            static (content, _, isGs1) => isGs1 ? OfGs1(content, Code128.Create)
                : Foreign(content, '\0', '\x7F', "A Code 128 holds ASCII characters alone") is { } flaw ? flaw
                : Code128.Create(content)),
        Retail("ean13", 13, "An EAN-13", Ean13.Create),
        Retail("ean8", 8, "An EAN-8", Ean8.Create),
        Retail("upca", 12, "A UPC-A", UpcA.Create),
        Retail("upce", 12, [7, 11], "A UPC-E", CompressedNumber.Whole, CompressedNumber.Completed, UpcE.Create),
        new("pdf417", 2710, [SpecificationOption.Height, SpecificationOption.Correct],
            static (content, correct, _) => correct switch
            {
                null => Pdf417.Create(content),
                [>= '0' and <= '8' and var level] => Pdf417.Create(content, options => options.CorrectAtLevel(level - '0')),
                _ => new SpecificationFlaw(SpecificationOption.Correct, CorrectsPdf417),
            }),
        new("qr", 7089, [SpecificationOption.Correct, SpecificationOption.Gs1],
            static (content, correct, isGs1) => CorrectionOf(correct) is not { } level ? new SpecificationFlaw(SpecificationOption.Correct, CorrectsQr)
                : new QrCodeOptions { Correction = level } is var options && isGs1 ? OfGs1(content, data => QrCode.Create(data, options))
                : QrCode.Create(content, options)),
        new("datamatrix", 3116, [SpecificationOption.Gs1],
            static (content, _, isGs1) => isGs1 ? OfGs1(content, static data => DataMatrix.Create(data)) : DataMatrix.Create(content)),
    ];

    /// <summary>Finds the symbology of a name, or gives null.</summary>
    public static SpecificationSymbology? Find(ReadOnlySpan<char> name)
    {
        foreach (var symbology in All)
        {
            if (name.SequenceEqual(symbology.Name))
            {
                return symbology;
            }
        }

        return null;
    }

    /// <summary>Whether it takes an option.</summary>
    public bool Accepts(SpecificationOption option) =>
        option is SpecificationOption.Data or SpecificationOption.Width || Takes.Contains(option);

    private static QrCodeCorrection? CorrectionOf(string? value) =>
        value switch
        {
            null or "medium" => QrCodeCorrection.Medium,
            "low" => QrCodeCorrection.Low,
            "quartile" => QrCodeCorrection.Quartile,
            "high" => QrCodeCorrection.High,
            _ => null,
        };

    private static SpecifiedCode OfGs1(string content, Func<Gs1Data, Barcode> make) =>
        Gs1Data.Check(content) switch
        {
            Gs1Data data => make(data),
            Gs1Fault fault => new SpecificationFlaw(SpecificationOption.Data, fault.Message, fault.Position),
            null => throw new InvalidOperationException("A check gives the data or the fault."),
        };

    private static SpecificationSymbology Retail(string name, int length, string called, Func<string, LinearBarcode> make) =>
        Retail(name, length, [length - 1], called, digits => RetailNumber.Whole(digits, length, called), digits => RetailNumber.Completed(digits, length, called), make);

    private static SpecificationSymbology Retail(
        string name, int length, int[] lacking, string called, Func<string, RetailNumber> whole, Func<string, RetailNumber> completed, Func<string, LinearBarcode> make) =>
        new(name, length, [SpecificationOption.Height, SpecificationOption.Text], (digits, _, _) =>
            Foreign(digits, '0', '9', $"{called} holds digits alone") is { } flaw ? flaw
            // One that lacks its check digit is told which it would be, and never given it: a digit left out would make another article's.
            : (lacking.Contains(digits.Length) ? completed(digits) : whole(digits)) switch
            {
                RefusedRetailNumber refused => new SpecificationFlaw(SpecificationOption.Data, refused.Reason),
                CheckedRetailNumber when !lacking.Contains(digits.Length) => make(digits),
                CheckedRetailNumber number => new SpecificationFlaw(SpecificationOption.Data, FormattableString.Invariant(
                    $"These {digits.Length} digits lack their check digit, the last of the number: where none of them is missing or wrong, it is {number.Digits[^1]}.{OrUpcA(digits)}")),
            });

    /// <summary>Says that digits that lack a check digit are also a whole UPC-A, where they are: one in ten of the first 12 of an EAN-13 is.</summary>
    private static string OrUpcA(string digits) =>
        RetailNumber.Whole(digits, 12, "A UPC-A") is CheckedRetailNumber ? " They can also be a whole UPC-A, which upca draws." : string.Empty;

    /// <summary>Refuses the first character a code does not hold, at its place in the content; null where it holds them all.</summary>
    private static SpecificationFlaw? Foreign(string content, char first, char last, string rule) =>
        content.AsSpan().IndexOfAnyExceptInRange(first, last) is >= 0 and var place
            ? new(SpecificationOption.Data, FormattableString.Invariant($"{rule}, and U+{Rune.GetRuneAt(content, place).Value:X4} is none."), place)
            : null;
}
