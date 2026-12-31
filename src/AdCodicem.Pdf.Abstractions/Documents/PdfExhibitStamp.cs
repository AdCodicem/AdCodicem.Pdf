using System.Globalization;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The stamp of the pieces of a case file: lines that name the piece, in a frame or not, at one place of the piece's first page or of each,
/// with the pages of each piece numbered and a separator page inserted before it where asked. Immutable, compared by what it holds, and built by
/// <see cref="CreateBuilder"/> or a preset (<see cref="French(string)"/>).
/// </summary>
/// <remarks>
/// <para>
/// Its texts take the fields of every mark, and the piece's own (<see cref="PdfStampText"/>): <c>{piece}</c>, <c>{piece-page}</c>,
/// <c>{piece-pages}</c>. The library assumes no wording: what is not written is not drawn.
/// </para>
/// <para>It stands, reads and is scaled as a <see cref="PdfStamp"/> does, and its drawing scaled down is reported alike (<see cref="PdfOperationCode.MarkScaledDown"/>).</para>
/// </remarks>
/// <example>
/// <code>
/// var exhibit = PdfExhibitStamp.CreateBuilder()
///     .Line("Exhibit {piece}")
///     .NumberPages("{piece-page} of {piece-pages}")
///     .Framed(frame => frame.Rounded())
///     .Build();
/// </code>
/// </example>
public sealed record PdfExhibitStamp : PdfMark
{
    /// <summary>Initializes an exhibit stamp of <paramref name="lines"/>, at the top right of each piece's first page.</summary>
    /// <param name="lines">What it says, from its top.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lines"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="lines"/> is empty, or holds null.</exception>
    public PdfExhibitStamp(IReadOnlyList<PdfStampLine> lines)
        : base(PdfMarkId.Exhibit) => Lines = lines;

    /// <summary>Gets what the stamp says, from its top: one line at least.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty, or holds null.</exception>
    public IReadOnlyList<PdfStampLine> Lines
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Lines));
            var lines = value.ToArray();
            field = lines.Length > 0 && Array.IndexOf(lines, null) < 0
                ? Array.AsReadOnly(lines)
                : throw new ArgumentException("An exhibit stamp has one line at least, none of them null.", nameof(Lines));
        }
    }

    /// <summary>Gets how the lines that have no style of their own look, and the page numbers; <see cref="PdfTextStyle.Default"/> by default. Separator pages take its font and its color.</summary>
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

    /// <summary>Gets what is around the stamp; <see cref="PdfStampFrame.None"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfStampFrame Frame
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Frame));
            field = value;
        }
    } = PdfStampFrame.None;

    /// <summary>Gets where the stamp stands; the top right corner by default, 24 points from its edges.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfMarkPlace Place
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Place));
            field = value;
        }
    } = TopRight;

    /// <summary>Gets which pages of a piece bear the stamp; <see cref="PdfExhibitExtent.FirstPage"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfExhibitExtent"/>'s.</exception>
    public PdfExhibitExtent Extent
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Extent), value, "The value is not an exhibit stamp's extent.");
    }

    /// <summary>
    /// Gets what numbers the pages of each piece, <c>p. {piece-page}/{piece-pages}</c>, or null, the default, for nothing. It is the stamp's last line on the pages
    /// that bear the stamp; on the piece's others it is alone, at the same place, without the frame.
    /// </summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default.</exception>
    public PdfStampText? PageNumbers
    {
        get;
        init => field = value is { } text && string.IsNullOrWhiteSpace(text.Value)
            ? throw new ArgumentException("A page number says something, or is null.", nameof(PageNumbers))
            : value;
    }

    /// <summary>
    /// Gets what the separator page inserted before each piece says, <c>{piece}</c> for its number alone, or null, the default, for no separator. The piece's title is
    /// written under it, where it has one.
    /// </summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default; or has <c>{piece-page}</c>, a separator being no page of its piece.</exception>
    public PdfStampText? Separators
    {
        get;
        init => field = value is { } text ? CheckedSeparators(text, nameof(Separators)) : null;
    }

    /// <summary>
    /// Gets what is drawn under the lines and the page number, where the stamp is: neither on a page that has its number alone, nor on a separator page. Null, the default,
    /// for nothing.
    /// </summary>
    public PdfExhibitDrawing? Drawing { get; init; }

    /// <summary>Gets where the stamp stands unless it says otherwise.</summary>
    internal static PdfMarkPlace TopRight { get; } = new() { Anchor = PdfMarkAnchor.TopRight, HorizontalOffset = 24, VerticalOffset = 24 };

    /// <summary>
    /// Gives the stamp of the pieces of a French case file: the firm, then <c>Pièce n° 2.1</c>, in a frame at the top right of each piece's first page, its
    /// last line <c>p. 1/12</c>, which each other page of the piece has alone. No separator page.
    /// </summary>
    /// <param name="firm">The firm, written as it is, braces included.</param>
    /// <returns>The stamp, which <see cref="ToBuilder"/> changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="firm"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="firm"/> is blank.</exception>
    public static PdfExhibitStamp French(string firm) => StartFrench(firm).Build();

    /// <summary>Gives the stamp of <see cref="French(string)"/>, with a date under the piece's number, written <c>29/12/2026</c>.</summary>
    /// <param name="firm">The firm, written as it is, braces included.</param>
    /// <param name="date">The date.</param>
    /// <returns>The stamp, which <see cref="ToBuilder"/> changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="firm"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="firm"/> is blank.</exception>
    public static PdfExhibitStamp French(string firm, DateOnly date) =>
        StartFrench(firm).Line(date.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture)).Build();

    /// <summary>Starts an exhibit stamp, with nothing on it.</summary>
    /// <returns>The builder.</returns>
    public static PdfExhibitStampBuilder CreateBuilder() => new();

    /// <summary>Starts an exhibit stamp from this one.</summary>
    /// <returns>A builder that holds what this stamp holds.</returns>
    public PdfExhibitStampBuilder ToBuilder() => new(this);

    /// <inheritdoc/>
    public bool Equals(PdfExhibitStamp? other) =>
        ReferenceEquals(this, other)
        || (base.Equals(other) && Style.Equals(other.Style) && Frame.Equals(other.Frame) && Place.Equals(other.Place) && Extent == other.Extent
            && PageNumbers == other.PageNumbers && Separators == other.Separators && Equals(Drawing, other.Drawing) && Lines.SequenceEqual(other.Lines));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(base.GetHashCode());
        hash.Add(Style);
        hash.Add(Frame);
        hash.Add(Place);
        hash.Add(Extent);
        hash.Add(PageNumbers);
        hash.Add(Separators);
        hash.Add(Drawing);

        foreach (var line in Lines)
        {
            hash.Add(line);
        }

        return hash.ToHashCode();
    }

    /// <summary>Reads the text a caller gives an exhibit stamp.</summary>
    internal static PdfStampText TextOf(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return PdfStampText.Create(text);
    }

    /// <summary>Gives <paramref name="text"/>, refusing what a separator page cannot say.</summary>
    internal static PdfStampText CheckedSeparators(PdfStampText text, string name)
    {
        if (string.IsNullOrWhiteSpace(text.Value))
        {
            throw new ArgumentException("A separator page says something, or is null.", name);
        }

        foreach (var part in text.ReadParts())
        {
            if (part is StampTextFieldPart { Field: StampTextField.PiecePage } field)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The field at position {field.Position} is a page's place in its piece, and a separator is no page of the piece."),
                    name);
            }
        }

        return text;
    }

    private static PdfExhibitStampBuilder StartFrench(string firm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firm);
        return CreateBuilder()
            .Line(PdfStampText.Escape(firm))
            .Line("Pièce n°\u00A0{piece}")
            .NumberPages("p. {piece-page}/{piece-pages}")
            .Framed(PdfLineFrame.Default);
    }
}
