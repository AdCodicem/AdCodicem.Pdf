namespace AdCodicem.Pdf.Barcodes;

/// <summary>Digits a retail code prints together.</summary>
/// <param name="Digits">Which of its digits.</param>
/// <param name="Left">Where their room starts, in modules from the left edge of the quiet zone.</param>
/// <param name="Right">Where it ends.</param>
/// <param name="Side">
/// Where in it they are: 0.5 in its middle, under the bars that say them; 0 at its left edge, and 1 at its right, where a digit in a quiet zone shows
/// how far it goes.
/// </param>
/// <param name="Scale">Their size, as a part of that of the others.</param>
internal sealed record DigitGroup(Range Digits, int Left, int Right, double Side = 0.5, double Scale = 1);
