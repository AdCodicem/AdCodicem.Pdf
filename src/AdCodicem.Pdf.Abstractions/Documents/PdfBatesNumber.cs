using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>A Bates number, the one number a page has across a set of documents: 1 or more, without its prefix, its zeros or its suffix.</summary>
/// <remarks>
/// It converts to <see cref="long"/> where one is expected, and from one with a cast, <c>(PdfBatesNumber)1001</c>, which refuses a
/// number under 1 as <see cref="Create"/> does.
/// </remarks>
[ValueObject<long>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A Bates number: 1 or more, without its prefix, its zeros or its suffix.")]
public readonly partial struct PdfBatesNumber : IValueObjectMinimum<long>
{
    /// <summary>1, where a set starts unless it follows another.</summary>
    [KnownValue]
    public static readonly PdfBatesNumber First = Known(1);

    /// <summary>Gets the lowest number, 1.</summary>
    public static long Minimum => 1;
}
