namespace AdCodicem.Pdf.Metadata;

/// <summary>Where a property stands in a packet's text: its element, from <c>&lt;</c> to <c>&gt;</c>, or its attribute, with the white space before it.</summary>
/// <param name="Start">The offset of its first character.</param>
/// <param name="End">The offset past its last character.</param>
internal readonly record struct XmpSpan(int Start, int End);
