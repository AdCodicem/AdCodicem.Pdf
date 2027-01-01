using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A resource a render holds.</summary>
/// <param name="Address">Its address, which those it names are relative to.</param>
/// <param name="Bytes">Its bytes.</param>
/// <param name="MediaType">What it was given as; null where whoever held it did not say.</param>
internal sealed record LoadedResource(ResourceAddress Address, ReadOnlyMemory<byte> Bytes, PdfMediaType? MediaType);
