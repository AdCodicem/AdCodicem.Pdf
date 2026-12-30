namespace AdCodicem.Pdf.Barcodes;

/// <summary>The room of the information of the payment part or of the receipt, in points.</summary>
/// <param name="Left">Its left edge, from that of the slip.</param>
/// <param name="Top">Its top edge, from the bottom of the slip.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="BlankWidth">The width of the box for whoever pays, where the bill leaves it blank.</param>
/// <param name="BlankHeight">The height of that box.</param>
/// <param name="EndsWithGap">Whether something is printed under it, which the last block stands apart from.</param>
internal readonly record struct SwissQrSlipArea(double Left, double Top, double Width, double Height, double BlankWidth, double BlankHeight, bool EndsWithGap);
