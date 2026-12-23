namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What <see cref="PdfOutline.FromJson"/> reads an outline within: JSON may come from anywhere, and each bound stops one no
/// document's outline needs. Every bound can be raised, up to <see cref="int.MaxValue"/>.
/// </summary>
public sealed record PdfOutlineJsonOptions
{
    /// <summary>Gets the options an outline is read with where none are given.</summary>
    public static PdfOutlineJsonOptions Default { get; } = new();

    /// <summary>Gets how many levels the outline may have; 1,000 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxDepth
    {
        get;
        init => field = Positive(value, nameof(MaxDepth));
    } = 1_000;

    /// <summary>Gets how many items the outline may hold, at every level; 1,000,000 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxItems
    {
        get;
        init => field = Positive(value, nameof(MaxItems));
    } = 1_000_000;

    /// <summary>Gets how many characters an item's title may have; 65,536 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxTitleLength
    {
        get;
        init => field = Positive(value, nameof(MaxTitleLength));
    } = 65_536;

    private static int Positive(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        return value;
    }
}
