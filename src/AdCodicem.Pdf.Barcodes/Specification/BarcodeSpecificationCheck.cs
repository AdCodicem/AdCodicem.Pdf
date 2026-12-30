namespace AdCodicem.Pdf.Barcodes;

/// <summary>What checking a text gives (<see cref="BarcodeSpecification.Check"/>): the code and its size, or why there is none.</summary>
public union BarcodeSpecificationCheck(BarcodeSpecification, BarcodeSpecificationFault);
