using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A stamp: lines of text, rules, drawings, pages of other documents and images stacked in a box, framed or not, at one place of each
/// page it is put on. Immutable, compared by what it holds, and built by <see cref="CreateBuilder"/>.
/// </summary>
/// <remarks>
/// It stands and reads upright as the page's reader sees it, whatever the page's rotation, unit and origin; its sizes are in points
/// on paper. A stamp larger, once turned, than the room its place leaves it in the area is scaled down to fit there, which the save reports where it holds a drawing (<see cref="PdfOperationCode.MarkScaledDown"/>). What it says the same on every
/// page is written once in the document.
/// </remarks>
/// <example>
/// <code>
/// var received = PdfStamp.CreateBuilder()
///     .Line("RECEIVED")
///     .Line("Page {page} of {pages}")
///     .Framed(frame => frame.Rounded())
///     .AtTopRight()
///     .Build();
/// </code>
/// </example>
public sealed record PdfStamp : PdfMark
{
    /// <summary>Initializes a stamp of <paramref name="elements"/>, in the middle of every page.</summary>
    /// <param name="elements">What it is made of, from its top.</param>
    /// <exception cref="ArgumentNullException"><paramref name="elements"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="elements"/> is empty, holds null, or rules alone; or a line has a field an exhibit stamp alone fills.
    /// </exception>
    public PdfStamp(IReadOnlyList<PdfStampElement> elements)
        : base(PdfMarkId.Stamp) => Elements = elements;

    /// <summary>Gets what the stamp is made of, from its top: one element at least that is no rule.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// The value is empty, holds null, or rules alone, which have no width of their own; or a line has a field an exhibit stamp alone fills.
    /// </exception>
    public IReadOnlyList<PdfStampElement> Elements
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Elements));
            var elements = value.ToArray();

            if (elements.Length == 0 || Array.IndexOf(elements, null) >= 0)
            {
                throw new ArgumentException("A stamp is made of one element at least, none of them null.", nameof(Elements));
            }

            if (Array.TrueForAll(elements, static element => element is PdfStampRule))
            {
                throw new ArgumentException("A stamp of rules alone has no width: a rule is as wide as the rest of its stamp.", nameof(Elements));
            }

            foreach (var element in elements)
            {
                if (element is PdfStampLine line)
                {
                    RefuseFieldsOfAPiece(line.Text, nameof(Elements));
                }
            }

            field = Array.AsReadOnly(elements);
        }
    }

    /// <summary>Gets how the lines that have no style of their own look; <see cref="PdfTextStyle.Default"/> by default.</summary>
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

    /// <summary>Gets where the stamp stands; <see cref="PdfMarkPlace.Center"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfMarkPlace Place
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Place));
            field = value;
        }
    } = PdfMarkPlace.Center;

    /// <summary>Gets how far the stamp is turned around its middle; <see cref="PdfMarkAngle.None"/> by default. Its place is that of the upright box that holds it, turned.</summary>
    public PdfMarkAngle Angle { get; init; }

    /// <summary>Gets the pages the stamp is put on; every page by default. Where they name none of a document's, it is put on none.</summary>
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
                : throw new ArgumentException("No page is named: a stamp goes on one page at least.", nameof(Pages));
        }
    } = PdfPageSelection.EveryPage;

    /// <summary>
    /// Gives a watermark: one gray line in the middle of each page, rising at 45° to the right, over what the page shows,
    /// which shows through it. It is as large as the page lets it, up to letters of 144 points.
    /// </summary>
    /// <param name="text">What it says, with fields each page fills: <c>COPY</c>, <c>Page {page}</c>.</param>
    /// <returns>The stamp, which <see cref="ToBuilder"/> changes: <c>Under()</c> and <c>Faded(1)</c> for a document that allows no transparency.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public static PdfStamp Watermark(string text) => CreateBuilder()
        .Line(text)
        .StyledAs(static style => style.OfSize(144).Colored(new PdfGrayColor(0.5)))
        .Turned(45)
        .Faded(0.3)
        .Build();

    /// <summary>Starts a stamp, with nothing on it.</summary>
    /// <returns>The builder.</returns>
    public static PdfStampBuilder CreateBuilder() => new();

    /// <summary>Starts a stamp from this one.</summary>
    /// <returns>A builder that holds what this stamp holds.</returns>
    public PdfStampBuilder ToBuilder() => new(this);

    /// <inheritdoc/>
    public bool Equals(PdfStamp? other) =>
        ReferenceEquals(this, other)
        || (base.Equals(other) && Style.Equals(other.Style) && Frame.Equals(other.Frame) && Place.Equals(other.Place) && Angle == other.Angle
            && Pages.Equals(other.Pages) && Elements.SequenceEqual(other.Elements));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(base.GetHashCode());
        hash.Add(Style);
        hash.Add(Frame);
        hash.Add(Place);
        hash.Add(Angle);
        hash.Add(Pages);

        foreach (var element in Elements)
        {
            hash.Add(element);
        }

        return hash.ToHashCode();
    }

    /// <summary>Reads the text a caller gives a mark that has no piece to name.</summary>
    internal static PdfStampText TextOf(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var read = PdfStampText.Create(text);
        RefuseFieldsOfAPiece(read, nameof(text));
        return read;
    }

    /// <summary>Refuses a text with a field only an exhibit stamp has something to give.</summary>
    internal static void RefuseFieldsOfAPiece(PdfStampText text, string name)
    {
        foreach (var part in text.ReadParts())
        {
            if (part is StampTextFieldPart { Field: StampTextField.Piece or StampTextField.PiecePage or StampTextField.PiecePages } field)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The field at position {field.Position} of the text is a piece's, which an exhibit stamp alone fills."),
                    name);
            }
        }
    }
}
