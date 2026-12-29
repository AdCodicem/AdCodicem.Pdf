using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Distances and corners in points, as the command line writes them: numbers with a decimal point, separated by commas.</summary>
internal static class Points
{
    /// <summary>Reads a distance: a number that is not negative, or null for what is none.</summary>
    public static double? Distance(ReadOnlySpan<char> text) => Number(text, NumberStyles.AllowDecimalPoint);

    /// <summary>Reads a number that may be negative, or gives null for what is none.</summary>
    public static double? Signed(ReadOnlySpan<char> text) => Number(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign);

    /// <summary>Reads four numbers, <paramref name="signed"/> where they may be negative, or gives null for anything else.</summary>
    public static (double First, double Second, double Third, double Fourth)? Four(string text, bool signed)
    {
        var styles = signed ? NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign : NumberStyles.AllowDecimalPoint;

        return text.Split(',') is [var first, var second, var third, var fourth]
            && Number(first, styles) is { } one
            && Number(second, styles) is { } two
            && Number(third, styles) is { } three
            && Number(fourth, styles) is { } four
            ? (one, two, three, four)
            : null;
    }

    /// <summary>Reads two opposite corners, <c>X0,Y0,X1,Y1</c>, or gives null for anything else.</summary>
    public static PdfRectangle? Corners(string text) =>
        Four(text, signed: true) is var (left, bottom, right, top) ? new PdfRectangle(left, bottom, right, top) : null;

    // Digits enough make an infinity.
    private static double? Number(ReadOnlySpan<char> text, NumberStyles styles) =>
        double.TryParse(text, styles, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;
}
