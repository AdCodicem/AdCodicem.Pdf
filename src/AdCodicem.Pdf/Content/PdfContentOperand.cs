namespace AdCodicem.Pdf.Content;

/// <summary>
/// An operand of a content stream, as <see cref="PdfContentReader"/> gives it: a number's value, and for any other where the
/// content writes it, read as an object only when it is asked for (<see cref="PdfContentReader.ToObject"/>).
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Start">Where it starts in the content.</param>
/// <param name="End">Where it ends, past its last byte.</param>
/// <param name="Number">A number's value; 1 for true.</param>
internal readonly record struct PdfContentOperand(PdfContentOperandKind Kind, int Start, int End, double Number = 0);
