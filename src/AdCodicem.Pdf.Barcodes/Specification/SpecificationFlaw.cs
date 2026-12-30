namespace AdCodicem.Pdf.Barcodes;

/// <summary>What is wrong with the value of an option.</summary>
/// <param name="Option">The option.</param>
/// <param name="Message">What is wrong, as a sentence.</param>
/// <param name="ContentPlace">Which character of the content, its escapes decoded, for <see cref="SpecificationOption.Data"/>; 0 for the whole value.</param>
internal sealed record SpecificationFlaw(SpecificationOption Option, string Message, int ContentPlace = 0);
