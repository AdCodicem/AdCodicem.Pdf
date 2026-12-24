namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The strategy that starts a part after each page that separates two documents, or each run of them
/// (<see cref="PdfSplitStrategy.BySeparator()"/>): a batch scanned with a blank sheet between its documents makes a part of each.
/// </summary>
/// <remarks>
/// <para>
/// A separator is, by default, a page <b>blank by its content</b>: nothing in its content, nor in the forms it draws, can paint,
/// and none of its annotations may show, a pop-up or a link whose border has no width. A page is not taken for one where that is in doubt: where it shows text, spaces
/// alone included, or an image, white as it may be; where what describes it is cut before its end; where its content is not in the file, or does not decode whole, draws what the page does not
/// have or holds an operator the library does not know. The scan of a blank sheet is an image, and so no separator: give a
/// function that knows one (<see cref="PdfSplitStrategy.BySeparator(Func{PdfPage, bool})"/>).
/// </para>
/// <para>
/// No part is empty: separators that follow one another separate once, and one before the first page or after the last
/// separates nothing. A document of several pages with no separator between them makes one part, as does one made of
/// separators alone, which is then whole: the plan reports it
/// (<see cref="PdfOperationCode.SplitBoundaryMissing"/>). <see cref="PdfSplitOptions.Separators"/> says whether the separators are kept.
/// </para>
/// </remarks>
public sealed record PdfSeparatorSplitStrategy : PdfSplitStrategy
{
    internal PdfSeparatorSplitStrategy(PdfPageSeparator separator) => Separator = separator;

    /// <summary>Gets what tells a separator.</summary>
    internal PdfPageSeparator Separator { get; }
}
