namespace AdCodicem.Pdf.Documents;

/// <summary>What a <see cref="StampLayout"/> stacks: an element of a stamp, a line of an exhibit stamp among them, or the drawing under those.</summary>
internal union StampPart(PdfStampElement, PdfExhibitDrawing);
