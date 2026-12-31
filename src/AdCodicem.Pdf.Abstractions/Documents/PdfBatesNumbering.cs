using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How the pages of a set of documents are numbered, one number a page and none twice: <c>ABC000001</c>, <c>ABC000002</c>, across all of
/// them (<see cref="IPdfStamper.Number"/>). Immutable, compared by what it holds, and built by <see cref="CreateBuilder"/>.
/// </summary>
/// <remarks>
/// The number stands and reads upright as the page's reader sees it, whatever the page's rotation, unit and origin; its size is in points
/// on paper. One larger than the room its place leaves it is scaled down to fit there, which the save reports where it has a drawing (<see cref="PdfOperationCode.MarkScaledDown"/>).
/// </remarks>
/// <example>
/// <code>
/// var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").PaddedTo(6).MirrorInPageLabels().Build();
/// </code>
/// </example>
public sealed record PdfBatesNumbering : PdfMark
{
    /// <summary>Initializes a numbering: six digits alone, at the bottom right of every page.</summary>
    public PdfBatesNumbering()
        : base(PdfMarkId.Bates)
    {
    }

    /// <summary>Gets the text before each number; empty by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds a control character, or a lone surrogate.</exception>
    public string Prefix { get; init => field = BatesText.CheckedAffix(value, nameof(Prefix)); } = string.Empty;

    /// <summary>Gets the text after each number; empty by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds a control character, or a lone surrogate.</exception>
    public string Suffix { get; init => field = BatesText.CheckedAffix(value, nameof(Suffix)); } = string.Empty;

    /// <summary>Gets how many digits a number is written with, zeros before it; 6 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is under 1, or over 19.</exception>
    public int Digits { get; init => field = BatesText.CheckedDigits(value, nameof(Digits)); } = 6;

    /// <summary>Gets what happens where a number needs more digits than <see cref="Digits"/>; <see cref="PdfBatesOverflow.Widen"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfBatesOverflow"/>'s.</exception>
    public PdfBatesOverflow Overflow
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Overflow), value, "The value is not a way to handle an overflow.");
    }

    /// <summary>Gets what happens to the document's page labels; <see cref="PdfBatesPageLabels.Keep"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfBatesPageLabels"/>'s.</exception>
    public PdfBatesPageLabels PageLabels
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(PageLabels), value, "The value is not a way to handle page labels.");
    }

    /// <summary>Gets how the numbers look; <see cref="PdfTextStyle.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfTextStyle Style
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Style));
            field = value;
        }
    } = PdfTextStyle.Default;

    /// <summary>Gets where the number stands; the bottom right corner by default, 24 points from its edges.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfMarkPlace Place
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Place));
            field = value;
        }
    } = BottomRight;

    /// <summary>Gets what is drawn above each number, in the middle of what the two take together; null, the default, for nothing.</summary>
    public PdfBatesDrawing? Drawing { get; init; }

    /// <summary>
    /// Gets the pages numbered; every page by default. They are numbered in the document's order, whatever the order they are named in.
    /// Where they name none of a document's, none is.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds no item.</exception>
    public PdfPageSelection Pages
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Pages));
            field = value.Items.Count > 0
                ? value
                : throw new ArgumentException("No page is named: a numbering goes on one page at least.", nameof(Pages));
        }
    } = PdfPageSelection.EveryPage;

    /// <summary>Gets where a number stands unless its numbering says otherwise.</summary>
    internal static PdfMarkPlace BottomRight { get; } = new() { Anchor = PdfMarkAnchor.BottomRight, HorizontalOffset = 24, VerticalOffset = 24 };

    /// <summary>Starts a numbering of six digits alone, at the bottom right of every page.</summary>
    /// <returns>The builder.</returns>
    public static PdfBatesNumberingBuilder CreateBuilder() => new(new PdfBatesNumbering());

    /// <summary>Starts a numbering from this one.</summary>
    /// <returns>A builder that holds what this numbering holds.</returns>
    public PdfBatesNumberingBuilder ToBuilder() => new(this);
}
