namespace AdCodicem.Pdf.Barcodes;

/// <summary>Where a retail code prints its digits, and which of its bars go down between them.</summary>
/// <param name="Groups">The digits printed together, from left to right.</param>
/// <param name="FirstGuard">How many elements of the pattern, from its first, are the bars and spaces of its left guard.</param>
/// <param name="Center">The elements of its center guard.</param>
/// <param name="LastGuard">How many elements, up to its last, are its right guard; none where the center ends the code.</param>
internal sealed record DigitLayout(DigitGroup[] Groups, int FirstGuard, Range Center, int LastGuard)
{
    /// <summary>Tells whether a bar goes down between the digits.</summary>
    /// <param name="element">Its place in the pattern.</param>
    /// <param name="count">How many elements the pattern has.</param>
    public bool IsGuard(int element, int count) =>
        element < FirstGuard || element >= count - LastGuard || (element >= Center.Start.Value && element < Center.End.Value);
}
