using AdCodicem.Pdf.Content;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfStamp"/> a call at a time (<see cref="PdfStamp.CreateBuilder"/>), or from an instance
/// (<see cref="PdfStamp.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfStampBuilder : PdfPlacedMarkBuilder<PdfStampBuilder>
{
    private readonly List<PdfStampElement> _elements = [];
    private PdfTextStyle _style = PdfTextStyle.Default;
    private PdfStampFrame _frame = PdfStampFrame.None;
    private PdfMarkAngle _angle;
    private PdfPageSelection _pages = PdfPageSelection.EveryPage;

    internal PdfStampBuilder()
        : base(PdfMarkId.Stamp, PdfMarkPlace.Center)
    {
    }

    internal PdfStampBuilder(PdfStamp stamp)
        : base(stamp, stamp.Place)
    {
        _elements.AddRange(stamp.Elements);
        (_style, _frame, _angle, _pages) = (stamp.Style, stamp.Frame, stamp.Angle, stamp.Pages);
    }

    /// <summary>Adds a line of text under what the stamp holds, in the stamp's own style (<see cref="StyledAs(PdfTextStyle)"/>).</summary>
    /// <param name="text">What it says, with fields each page fills (<see cref="PdfStampText"/>): <c>Page {page} of {pages}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public PdfStampBuilder Line(string text) => Add(new PdfStampLine(TextOf(text)));

    /// <summary>Adds a line of text under what the stamp holds.</summary>
    /// <param name="text">What it says, with fields each page fills (<see cref="PdfStampText"/>): <c>Page {page} of {pages}</c>.</param>
    /// <param name="style">How it looks.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a field an exhibit stamp alone fills.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has another field, or a brace alone.</exception>
    public PdfStampBuilder Line(string text, PdfTextStyle style)
    {
        var read = TextOf(text);
        ArgumentNullException.ThrowIfNull(style);
        return Add(new PdfStampLine(read, style));
    }

    /// <summary>Adds a black line across the stamp, under what it holds.</summary>
    /// <param name="thickness">How thick it is, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is not above 0, or no finite number a reader holds.</exception>
    public PdfStampBuilder Rule(double thickness = 1) => Add(new PdfStampRule(thickness));

    /// <summary>Adds a line across the stamp, under what it holds.</summary>
    /// <param name="thickness">How thick it is, in points.</param>
    /// <param name="color">Its color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is not above 0, or no finite number a reader holds.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfStampBuilder Rule(double thickness, PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        return Add(new PdfStampRule(thickness, color));
    }

    /// <summary>Adds a drawing of your own under what the stamp holds, drawn once by each save (<see cref="PdfStampDrawing"/>).</summary>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">Draws it, from its lower-left corner, at the origin.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not above 0, or no finite number a reader holds.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    public PdfStampBuilder Drawing(double width, double height, Action<IPdfCanvas> draw) => Add(new PdfStampDrawing(width, height, draw));

    /// <summary>Sets <see cref="PdfStamp.Style"/>, for the lines given no style of their own, added before or after.</summary>
    /// <param name="style">How they look.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public PdfStampBuilder StyledAs(PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _style = style;
        return this;
    }

    /// <summary>Changes <see cref="PdfStamp.Style"/>, for the lines given no style of their own, added before or after.</summary>
    /// <param name="configure">Sets how they look, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfStampBuilder StyledAs(Action<PdfTextStyleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _style.ToBuilder();
        configure(builder);
        _style = builder.Build();
        return this;
    }

    /// <summary>Puts nothing around the stamp (<see cref="PdfStampFrame.None"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampBuilder Unframed()
    {
        _frame = PdfStampFrame.None;
        return this;
    }

    /// <summary>Puts a frame around the stamp.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public PdfStampBuilder Framed(PdfLineFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        return this;
    }

    /// <summary>Puts a frame around the stamp.</summary>
    /// <param name="configure">Sets the frame, from <see cref="PdfLineFrame.Default"/>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfStampBuilder Framed(Action<PdfLineFrameBuilder> configure)
    {
        _frame = PdfLineFrameBuilder.Apply(PdfLineFrame.Default, configure);
        return this;
    }

    /// <summary>Sets <see cref="PdfStamp.Angle"/>.</summary>
    /// <param name="degrees">How far the stamp is turned, in degrees counterclockwise, negative clockwise.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException"><paramref name="degrees"/> is no finite number.</exception>
    public PdfStampBuilder Turned(double degrees)
    {
        _angle = PdfMarkAngle.Create(degrees);
        return this;
    }

    /// <summary>Sets <see cref="PdfStamp.Pages"/> to every page.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampBuilder OnEveryPage()
    {
        _pages = PdfPageSelection.EveryPage;
        return this;
    }

    /// <summary>Sets <see cref="PdfStamp.Pages"/>.</summary>
    /// <param name="pages">The pages: <c>OnPages(0..3, 5, ^1)</c>, or <c>OnPages(PdfPageSelection.Parse("1-3,6,z"))</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="pages"/> holds no item.</exception>
    public PdfStampBuilder OnPages(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _pages = pages.Items.Count > 0
            ? pages
            : throw new ArgumentException("No page is named: a stamp goes on one page at least.", nameof(pages));
        return this;
    }

    /// <summary>Gives the stamp as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="InvalidOperationException">The stamp has nothing on it, or rules alone.</exception>
    public PdfStamp Build() => _elements.Exists(static element => element is not PdfStampRule)
        ? new PdfStamp(_elements) { Id = Id, Depth = Depth, Opacity = Opacity, Style = _style, Frame = _frame, Place = Place, Angle = _angle, Pages = _pages }
        : throw new InvalidOperationException("The stamp has nothing on it: give it a line of text or a drawing at least (Line, Drawing).");

    private static PdfStampText TextOf(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var read = PdfStampText.Create(text);
        PdfStamp.RefuseFieldsOfAPiece(read, nameof(text));
        return read;
    }

    private PdfStampBuilder Add(PdfStampElement element)
    {
        _elements.Add(element);
        return this;
    }
}
