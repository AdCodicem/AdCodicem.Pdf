using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A page's index in its document, counted from 0 in the order the page tree lists the pages: never negative, page 1 of a
/// viewer being index 0.
/// </summary>
/// <remarks>
/// It converts to <see cref="int"/> where one is expected, and from one with a cast, <c>(PdfPageIndex)2</c>, which refuses a
/// negative number as <see cref="Create"/> does. Whether a document has a page at that index is for the document to say.
/// The default is the first page.
/// </remarks>
[ValueObject<int>(
    AllowDefault = true,
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A page's index in its document, counted from 0.")]
public readonly partial struct PdfPageIndex : IValueObjectMinimum<int>
{
    /// <summary>Gets the lowest index, 0: the first page.</summary>
    public static int Minimum => 0;

    /// <summary>Gets the index <paramref name="index"/> names, or null: for the library's own counts, never negative.</summary>
    /// <param name="index">The index, or null.</param>
    /// <returns>The index, or null.</returns>
    internal static PdfPageIndex? From(int? index) => index is { } value ? Create(value) : null;
}
