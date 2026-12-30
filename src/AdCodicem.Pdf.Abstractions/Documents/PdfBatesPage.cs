namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The page a Bates number's drawing lies on, given to a <see cref="PdfBatesDrawing"/>: as the document has it once its edits are made, and the number it was given.
/// Immutable, and compared by what it holds.
/// </summary>
public sealed record PdfBatesPage
{
    /// <summary>Says which page a drawing lies on, as a save does: a test of a drawing gives one.</summary>
    /// <param name="number">The page's number in the document, from 1.</param>
    /// <param name="count">How many pages the document has.</param>
    /// <param name="label">The page's label; empty where it is.</param>
    /// <param name="bates">The Bates number the page shows.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is under 1, or over <paramref name="count"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> or <paramref name="bates"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="bates"/> is empty.</exception>
    public PdfBatesPage(int number, int count, string label, string bates)
    {
        PdfMarkPage.CheckPlace(number, count, nameof(number));
        ArgumentNullException.ThrowIfNull(label);
        ArgumentException.ThrowIfNullOrEmpty(bates);
        (Number, Count, Label, Bates) = (number, count, label, bates);
    }

    /// <summary>Gets the page's number in the document, from 1: what <c>{page}</c> says in a text.</summary>
    public int Number { get; }

    /// <summary>Gets how many pages the document has: what <c>{pages}</c> says.</summary>
    public int Count { get; }

    /// <summary>Gets the page's label, as viewers show it: what <c>{label}</c> says; its number where the document labels none, and empty where its label is.</summary>
    public string Label { get; }

    /// <summary>Gets the Bates number the page shows, its prefix, its zeros and its suffix included: <c>ABC000118</c>.</summary>
    public string Bates { get; }
}
