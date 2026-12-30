namespace AdCodicem.Pdf.Barcodes;

/// <summary>An option of a <see cref="BarcodeSpecification"/>.</summary>
internal enum SpecificationOption
{
    /// <summary><c>data</c>: the content.</summary>
    Data,

    /// <summary><c>width</c>, in points.</summary>
    Width,

    /// <summary><c>height</c>, in points.</summary>
    Height,

    /// <summary><c>correct</c>: the level of correction.</summary>
    Correct,

    /// <summary><c>gs1</c>: the content is GS1 data.</summary>
    Gs1,

    /// <summary><c>text</c>: whether it is printed.</summary>
    Text,
}
