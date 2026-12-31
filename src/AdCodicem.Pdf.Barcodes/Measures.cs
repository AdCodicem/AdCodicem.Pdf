namespace AdCodicem.Pdf.Barcodes;

/// <summary>The numbers a caller gives: each refused here, under its own name, before anything is drawn.</summary>
internal static class Measures
{
    /// <summary>
    /// The smallest size drawn, in points. A matrix's elements are written with ten decimals: from here up, a module is within a
    /// ten-millionth of the size asked.
    /// </summary>
    public const double Smallest = 0.001;

    /// <summary>The module of a retail code at its nominal size, 0.33 mm, in points.</summary>
    public const double RetailNominal = 0.33 / 25.4 * 72;

    /// <summary>What a width may miss its bounds by, as a part of the nominal size: what rounding it to a hundredth of a point does.</summary>
    private const double RetailTolerance = 0.005;

    /// <summary>Gives a coordinate, refusing one no reader holds: the numbers of a PDF file go as far as a single's (ISO 32000-1, Annex C).</summary>
    public static double Coordinate(double value, string name) =>
        double.Abs(value) <= float.MaxValue ? value : throw new ArgumentOutOfRangeException(name, value, "The value is no finite number a reader holds.");

    /// <summary>Gives a size, refusing one no reader holds or shows.</summary>
    public static double Size(double value, string name) =>
        value is >= Smallest and <= float.MaxValue
            ? value
            : throw new ArgumentOutOfRangeException(name, value, FormattableString.Invariant($"A size is {Smallest} point or more, and a number a reader holds."));

    /// <summary>Gives a width, refusing one past what the code's standard allows, but for what rounding it to a hundredth of a point adds.</summary>
    public static double Width(double width, double widest, string name) =>
        width > widest + 0.01
            ? throw new ArgumentOutOfRangeException(name, width, FormattableString.Invariant($"This code is {widest:0.##} points wide at most."))
            : width;

    /// <summary>Gives the size of a module of a code of a width, refusing one no reader holds or shows.</summary>
    public static double Module(double width, int modules, string name) =>
        width is <= float.MaxValue && width / modules is >= Smallest and var module
            ? module
            : throw new ArgumentOutOfRangeException(
                name, width, FormattableString.Invariant($"A code of {modules} modules is {modules * Smallest} points wide or more, and its width a number a reader holds."));

    /// <summary>Gives the size of a module of a linear code of a width, refusing one no reader holds or shows, or the standard of a retail code does not allow.</summary>
    public static double Module(LinearBarcode code, double width, string name) =>
        code.Layout is null ? Module(Width(width, code.Widest, name), code.WidthInModules, name) : RetailModule(width, code.WidthInModules, name);

    /// <summary>Gives the size of a module of a retail code of a width, refusing one its standard does not allow.</summary>
    public static double RetailModule(double width, int modules, string name) =>
        width / modules is >= RetailNominal * (0.8 - RetailTolerance) and <= RetailNominal * (2 + RetailTolerance) and var module
            ? module
            : throw new ArgumentOutOfRangeException(name, width, FormattableString.Invariant(
                $"This code is from {modules * RetailNominal * 0.8:0.##} to {modules * RetailNominal * 2:0.##} points wide, 80 % to 200 % of its nominal size."));

    /// <summary>Gives what bars are narrowed by, refusing what was made unchecked and is no part of a module there is.</summary>
    public static BarcodeNarrowing Narrowing(BarcodeNarrowing value, string name) =>
        value.Value is >= 0 and <= 0.5 ? value : throw new ArgumentOutOfRangeException(name, value.Value, "Bars are narrowed by 0 to 0.5 of a module.");
}
