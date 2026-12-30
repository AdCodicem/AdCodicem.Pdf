namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The page a stamp's drawing lies on, given to a <see cref="PdfStampPerPageDrawing"/>: as the document has it once its edits are made. Immutable, and compared by
/// what it holds.
/// </summary>
public sealed record PdfMarkPage
{
    /// <summary>Says which page a drawing lies on, as a save does: a test of a drawing gives one.</summary>
    /// <param name="number">The page's number in the document, from 1.</param>
    /// <param name="count">How many pages the document has.</param>
    /// <param name="label">The page's label; empty where it is.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is under 1, or over <paramref name="count"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is null.</exception>
    public PdfMarkPage(int number, int count, string label)
    {
        CheckPlace(number, count, nameof(number));
        ArgumentNullException.ThrowIfNull(label);
        (Number, Count, Label) = (number, count, label);
    }

    /// <summary>Gets the page's number in the document, from 1: what <c>{page}</c> says in a text.</summary>
    public int Number { get; }

    /// <summary>Gets how many pages the document has: what <c>{pages}</c> says.</summary>
    public int Count { get; }

    /// <summary>Gets the page's label, as viewers show it: what <c>{label}</c> says; its number where the document labels none, and empty where its label is.</summary>
    public string Label { get; }

    /// <summary>Refuses a <paramref name="place"/> that is not one of <paramref name="count"/>.</summary>
    internal static void CheckPlace(int place, int count, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(place, 1, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(place, count, name);
    }
}
