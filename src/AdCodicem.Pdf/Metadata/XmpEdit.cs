namespace AdCodicem.Pdf.Metadata;

/// <summary>A property the packet written is given, with its value.</summary>
/// <param name="Property">The property.</param>
/// <param name="Value">Its value, as text.</param>
/// <param name="Whole">
/// Whether the value stands for the whole property: a language alternative then keeps none of the packet's items in other
/// languages, which it keeps otherwise (<see cref="XmpPacketWriter.Edit"/>).
/// </param>
internal readonly record struct XmpEdit(XmpPropertyInfo Property, string Value, bool Whole = false);
