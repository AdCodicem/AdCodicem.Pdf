namespace AdCodicem.Pdf.Barcodes;

/// <summary>What encoding a QR Code gives.</summary>
/// <param name="Modules">Its modules, masked.</param>
/// <param name="Version">Its version, 1 to 40.</param>
/// <param name="Mask">Its mask, 0 to 7.</param>
internal readonly record struct QrCodeSymbol(ModuleMatrix Modules, int Version, int Mask);
