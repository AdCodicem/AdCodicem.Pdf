namespace AdCodicem.Pdf.Barcodes;

/// <summary>Why a text is no <see cref="BarcodeSpecification"/>, and where: one fault, where it may have several.</summary>
public sealed record BarcodeSpecificationFault
{
    internal BarcodeSpecificationFault(int position, string message)
    {
        Position = position;
        Message = message;
    }

    /// <summary>
    /// Gets the place in the text, from 0, of what is wrong: a character of the content, or the start of the symbology, a content, a value or an option; the text's length where
    /// something is missing at its end.
    /// </summary>
    public int Position { get; }

    /// <summary>Gets what is wrong, as a sentence.</summary>
    public string Message { get; }
}
