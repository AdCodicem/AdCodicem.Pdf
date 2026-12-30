namespace AdCodicem.Pdf.Barcodes;

/// <summary>What giving a code its size gives: the specification, or what is wrong with an option.</summary>
internal union SizedCode(BarcodeSpecification, SpecificationFlaw);
