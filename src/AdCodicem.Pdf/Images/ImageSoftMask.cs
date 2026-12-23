namespace AdCodicem.Pdf.Images;

/// <summary>How opaque each pixel of an image is: a gray image of the same size, 0 for a pixel that is not drawn.</summary>
/// <param name="Data">Its data.</param>
/// <param name="BitsPerComponent">How many bits a pixel takes.</param>
internal sealed record ImageSoftMask(ImageComputedData Data, int BitsPerComponent);
