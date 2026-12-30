namespace AdCodicem.Pdf.Barcodes;

/// <summary>What reading a text gives: its elements, each checked by itself, or its first fault.</summary>
internal union Gs1Reading(List<Gs1Element>, Gs1Fault);
