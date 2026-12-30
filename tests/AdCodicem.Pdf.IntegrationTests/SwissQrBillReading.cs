namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What SwissQRBill reads in the text of a Swiss QR code.</summary>
/// <param name="Messages">What it finds wrong, each its type, <c>ERROR</c> or <c>WARNING</c>, its field and its key.</param>
/// <param name="Written">The text it writes for what it read, or null where that is no bill.</param>
/// <param name="Fields">What it read, by the name of each field, those with nothing left out.</param>
public sealed record SwissQrBillReading(IReadOnlyList<string> Messages, string? Written, IReadOnlyDictionary<string, string> Fields);
