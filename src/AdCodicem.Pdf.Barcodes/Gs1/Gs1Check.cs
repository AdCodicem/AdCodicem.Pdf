namespace AdCodicem.Pdf.Barcodes;

/// <summary>What checking a text gives (<see cref="Gs1Data.Check"/>): the GS1 data it holds, or why it holds none.</summary>
public union Gs1Check(Gs1Data, Gs1Fault);
