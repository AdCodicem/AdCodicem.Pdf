using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One range of a document's page labels (ISO 32000-1, 12.4.2): from page <see cref="StartIndex"/> to the page before the
/// next range's, each page labeled <see cref="Prefix"/> followed by its number in <see cref="Style"/>, the first numbered
/// <see cref="FirstNumber"/> and each next one more.
/// </summary>
public sealed record PdfPageLabelRange
{
    /// <summary>Initializes a range.</summary>
    /// <param name="startIndex">The index of the range's first page.</param>
    /// <param name="style">How the numbers are written; <see cref="PdfPageLabelStyle.None"/> for none, the prefix alone.</param>
    /// <param name="prefix">The text before each number; null or empty for none.</param>
    /// <param name="firstNumber">The number of the range's first page: 1 at least, as ISO 32000-1 requires of <c>/St</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="style"/> is no <see cref="PdfPageLabelStyle"/>, or <paramref name="firstNumber"/> is less than 1.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="prefix"/> holds a lone surrogate, which no text string encodes (<see cref="Objects.PdfString.FromText"/>).
    /// </exception>
    public PdfPageLabelRange(PdfPageIndex startIndex, PdfPageLabelStyle style, string? prefix = null, long firstNumber = 1)
    {
        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(
                nameof(style),
                style,
                string.Create(CultureInfo.InvariantCulture, $"{(int)style} is no page label style."));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(firstNumber, 1);

        if (prefix is not null && System.Text.Unicode.Utf16.IndexOfInvalidSubsequence(prefix) is var at and >= 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The prefix holds a lone surrogate, U+{(int)prefix[at]:X4} at character {at}, which UTF-16 does not encode."),
                nameof(prefix));
        }

        StartIndex = startIndex;
        Style = style;
        Prefix = prefix ?? string.Empty;
        FirstNumber = firstNumber;
    }

    private PdfPageLabelRange(PdfPageIndex startIndex, PdfPageLabelStyle style, string prefix, long firstNumber, bool _)
    {
        StartIndex = startIndex;
        Style = style;
        Prefix = prefix;
        FirstNumber = firstNumber;
    }

    /// <summary>
    /// Makes a range of values already known to hold: a style the enumeration defines, a first number of 1 at least, and a
    /// prefix the library decoded or took from another range, which holds no lone surrogate. A prefix is not read again, so
    /// that ranges sharing a long one cost no more than one.
    /// </summary>
    internal static PdfPageLabelRange Unchecked(PdfPageIndex startIndex, PdfPageLabelStyle style, string prefix, long firstNumber) =>
        new(startIndex, style, prefix, firstNumber, false);

    /// <summary>Gets the index of the range's first page.</summary>
    public PdfPageIndex StartIndex { get; }

    /// <summary>Gets how the numbers are written.</summary>
    public PdfPageLabelStyle Style { get; }

    /// <summary>Gets the text before each number, empty for none.</summary>
    public string Prefix { get; }

    /// <summary>Gets the number of the range's first page, 1 at least.</summary>
    public long FirstNumber { get; }
}
