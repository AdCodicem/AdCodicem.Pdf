namespace AdCodicem.Pdf.Images;

/// <summary>
/// The data of a stream made of an image file: stretches of the file, as it encodes them (<see cref="ImagePieces"/>), or
/// bytes made of it as they are read (<see cref="ImageComputedData"/>).
/// </summary>
internal union ImageData(ImagePieces, ImageComputedData);
