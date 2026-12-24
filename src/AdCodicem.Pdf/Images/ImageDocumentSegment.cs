namespace AdCodicem.Pdf.Images;

/// <summary>A stretch of the document written around an image.</summary>
/// <param name="Start">Where it starts in the document.</param>
/// <param name="Origin">Where its bytes come from.</param>
/// <param name="Offset">Where they lie in the text, or in the image file; 0 for data made as it is read.</param>
/// <param name="Data">What makes the bytes, where it is not one of the two.</param>
internal readonly record struct ImageDocumentSegment(long Start, ImageSegmentOrigin Origin, long Offset, ImageComputedData? Data = null);
