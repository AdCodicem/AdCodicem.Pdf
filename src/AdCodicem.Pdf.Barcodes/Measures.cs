namespace AdCodicem.Pdf.Barcodes;

/// <summary>The numbers a caller gives: each refused here, under its own name, before anything is drawn.</summary>
internal static class Measures
{
    /// <summary>
    /// The smallest size drawn, in points. A matrix's elements are written with ten decimals: from here up, a module is within a
    /// ten-millionth of the size asked.
    /// </summary>
    public const double Smallest = 0.001;

    /// <summary>Gives a coordinate, refusing one no reader holds: the numbers of a PDF file go as far as a single's (ISO 32000-1, Annex C).</summary>
    public static double Coordinate(double value, string name) =>
        double.Abs(value) <= float.MaxValue ? value : throw new ArgumentOutOfRangeException(name, value, "The value is no finite number a reader holds.");

    /// <summary>Gives a size, refusing one no reader holds or shows.</summary>
    public static double Size(double value, string name) =>
        value is >= Smallest and <= float.MaxValue
            ? value
            : throw new ArgumentOutOfRangeException(name, value, FormattableString.Invariant($"A size is {Smallest} point or more, and a number a reader holds."));

    /// <summary>Gives the size of a module of a code of a width, refusing one no reader holds or shows.</summary>
    public static double Module(double width, int modules, string name) =>
        width is <= float.MaxValue && width / modules is >= Smallest and var module
            ? module
            : throw new ArgumentOutOfRangeException(
                name, width, FormattableString.Invariant($"A code of {modules} modules is {modules * Smallest} points wide or more, and its width a number a reader holds."));

    /// <summary>Gives the part of a module bars are narrowed by, refusing more than half of one.</summary>
    public static double Narrowing(double value, string name) =>
        value is >= 0 and <= 0.5 ? value : throw new ArgumentOutOfRangeException(name, value, "Bars are narrowed by 0 to 0.5 of a module.");
}
