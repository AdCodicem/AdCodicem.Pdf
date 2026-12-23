namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where the pages of a <see cref="PdfAssemblyPart"/> come from: a file (<see cref="PdfFilePath"/>), the streams a factory gives
/// (<see cref="PdfStreamFactory"/>), a document the caller opened (<see cref="IPdfDocument"/>), or an image file
/// (<see cref="PdfImagePart"/>), a page for each of its frames.
/// </summary>
/// <remarks>
/// The assembler opens a file, a stream or an image for as long as it reads the part, then closes it; it leaves a document
/// the caller gave open. The source of a part is always one of the four; the default of the type is none, which a switch meets
/// as null.
/// </remarks>
public union PdfAssemblyPartSource(PdfFilePath, PdfStreamFactory, IPdfDocument, PdfImagePart);
