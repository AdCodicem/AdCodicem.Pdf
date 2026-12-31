using System.ComponentModel;
using AdCodicem.Pdf.Content;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfExhibitStamp"/> a call at a time (<see cref="PdfExhibitStamp.CreateBuilder"/>), or from an instance
/// (<see cref="PdfExhibitStamp.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfExhibitStampBuilder : PdfPlacedMarkBuilder<PdfExhibitStampBuilder>
{
    private readonly List<PdfStampLine> _lines = [];
    private PdfTextStyle _style = PdfTextStyle.Default;
    private PdfStampFrame _frame = PdfStampFrame.None;
    private PdfExhibitExtent _extent;
    private PdfStampText? _pageNumbers;
    private PdfStampText? _separators;
    private PdfExhibitDrawing? _drawing;

    internal PdfExhibitStampBuilder()
        : base(PdfMarkId.Exhibit, PdfExhibitStamp.TopRight)
    {
    }

    internal PdfExhibitStampBuilder(PdfExhibitStamp stamp)
        : base(stamp, stamp.Place)
    {
        _lines.AddRange(stamp.Lines);
        (_style, _frame, _extent, _pageNumbers, _separators, _drawing) = (stamp.Style, stamp.Frame, stamp.Extent, stamp.PageNumbers, stamp.Separators, stamp.Drawing);
    }

    /// <summary>Adds a line of text under what the stamp has already, as the rest of it looks (<see cref="PdfExhibitStamp.Style"/>).</summary>
    /// <param name="text">What it says, with fields: <c>Exhibit {piece}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has a field that does not exist, or a brace alone.</exception>
    public PdfExhibitStampBuilder Line(string text)
    {
        _lines.Add(new PdfStampLine(PdfExhibitStamp.TextOf(text)));
        return this;
    }

    /// <summary>Adds a line of text under what the stamp has already, with a style of its own.</summary>
    /// <param name="text">What it says, with fields: <c>Exhibit {piece}</c>.</param>
    /// <param name="style">How it looks.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has a field that does not exist, or a brace alone.</exception>
    public PdfExhibitStampBuilder Line(string text, PdfTextStyle style)
    {
        var read = PdfExhibitStamp.TextOf(text);
        ArgumentNullException.ThrowIfNull(style);
        _lines.Add(new PdfStampLine(read, style));
        return this;
    }

    /// <summary>Draws nothing under the lines: <see cref="PdfExhibitStamp.Drawing"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder WithoutDrawing()
    {
        _drawing = null;
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfExhibitStamp.Drawing"/>, a drawing of your own under the lines, which knows the page it lies on and its piece, in the place of the one set before.
    /// </summary>
    /// <remarks>
    /// What it draws that breaks a PDF/A or PDF/UA claim ends the save with a <see cref="Diagnostics.PdfConformanceException"/>, or takes the claim out, as
    /// what <see cref="IPdfStamper.Draw(IPdfDocument, PdfPageIndex, Action{IPdfCanvas}, PdfMarkDepth)"/> draws does.
    /// </remarks>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">Draws it for the page given, from its lower-left corner, at the origin.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not above 0, or no finite number a reader holds.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    public PdfExhibitStampBuilder Drawing(double width, double height, Action<IPdfCanvas, PdfExhibitPage> draw)
    {
        _drawing = new PdfExhibitDrawing(width, height, draw);
        return this;
    }

    /// <summary>Refuses, as the caller compiles, a drawing that awaits: each page is drawn when the call returns.</summary>
    /// <remarks>
    /// Without it an <c>async</c> lambda would be an action whose drawing past its first <c>await</c> is lost. The compiler chooses it too for a lambda
    /// that always throws, which a method says instead.
    /// </remarks>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">The drawing.</param>
    /// <returns>Nothing.</returns>
    /// <exception cref="NotSupportedException">Always, where a caller reaches it all the same.</exception>
    [Obsolete("A drawing is drawn at once: await the data before the save, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public PdfExhibitStampBuilder Drawing(double width, double height, Func<IPdfCanvas, PdfExhibitPage, Task> draw) =>
        throw new NotSupportedException("A drawing is drawn at once: await the data before the save, then draw.");

    /// <summary>Leaves the pages of each piece without a number: <see cref="PdfExhibitStamp.PageNumbers"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder LeavePagesUnnumbered()
    {
        _pageNumbers = null;
        return this;
    }

    /// <summary>Sets <see cref="PdfExhibitStamp.PageNumbers"/>, which says where each page has it.</summary>
    /// <param name="text">What it says, with fields: <c>p. {piece-page}/{piece-pages}</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has a field that does not exist, or a brace alone.</exception>
    public PdfExhibitStampBuilder NumberPages(string text)
    {
        _pageNumbers = PdfExhibitStamp.TextOf(text);
        return this;
    }

    /// <summary>Puts the stamp on each piece's first page alone: <see cref="PdfExhibitStamp.Extent"/> is <see cref="PdfExhibitExtent.FirstPage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder OnFirstPage()
    {
        _extent = PdfExhibitExtent.FirstPage;
        return this;
    }

    /// <summary>Puts the stamp on each page of each piece: <see cref="PdfExhibitStamp.Extent"/> is <see cref="PdfExhibitExtent.EveryPage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder OnEveryPage()
    {
        _extent = PdfExhibitExtent.EveryPage;
        return this;
    }

    /// <summary>Inserts no separator page: <see cref="PdfExhibitStamp.Separators"/> is null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder WithoutSeparators()
    {
        _separators = null;
        return this;
    }

    /// <summary>
    /// Inserts a page before each piece, as large as the piece's first, with <paramref name="text"/> in its middle and the piece's title under it, where it has one.
    /// </summary>
    /// <remarks>
    /// A separator is no page of its piece: it bears no stamp, and <c>{piece-pages}</c> does not count it. What it says is a part of the mark, known by its
    /// identifier (<see cref="PdfMark.Id"/>), but the page is one of the document's from then on: removing the mark clears the text, and leaves the page,
    /// which a later stamping no longer takes for a separator.
    /// </remarks>
    /// <param name="text">What it says, with fields: <c>Exhibit {piece}</c>; the piece's number alone where nothing is given.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has <c>{piece-page}</c>.</exception>
    /// <exception cref="ValueObjectException"><paramref name="text"/> has a field that does not exist, or a brace alone.</exception>
    public PdfExhibitStampBuilder InsertSeparators(string text = "{piece}")
    {
        _separators = PdfExhibitStamp.CheckedSeparators(PdfExhibitStamp.TextOf(text), nameof(text));
        return this;
    }

    /// <summary>Sets <see cref="PdfExhibitStamp.Style"/>.</summary>
    /// <param name="style">How the lines look.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public PdfExhibitStampBuilder StyledAs(PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _style = style;
        return this;
    }

    /// <summary>Changes <see cref="PdfExhibitStamp.Style"/>.</summary>
    /// <param name="configure">Sets how the lines look, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfExhibitStampBuilder StyledAs(Action<PdfTextStyleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _style.ToBuilder();
        configure(builder);
        _style = builder.Build();
        return this;
    }

    /// <summary>Puts nothing around the stamp: <see cref="PdfExhibitStamp.Frame"/> is <see cref="PdfStampFrame.None"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfExhibitStampBuilder Unframed()
    {
        _frame = PdfStampFrame.None;
        return this;
    }

    /// <summary>Sets <see cref="PdfExhibitStamp.Frame"/>.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public PdfExhibitStampBuilder Framed(PdfLineFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        return this;
    }

    /// <summary>Sets <see cref="PdfExhibitStamp.Frame"/> to the frame <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets the frame, from <see cref="PdfLineFrame.Default"/>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfExhibitStampBuilder Framed(Action<PdfLineFrameBuilder> configure)
    {
        _frame = PdfLineFrameBuilder.Apply(PdfLineFrame.Default, configure);
        return this;
    }

    /// <summary>Gives the stamp as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="InvalidOperationException">The stamp has no line.</exception>
    public PdfExhibitStamp Build() => _lines.Count > 0
        ? new PdfExhibitStamp(_lines)
        {
            Id = Id,
            Depth = Depth,
            Opacity = Opacity,
            Layer = Layer,
            Visibility = Visibility,
            Style = _style,
            Frame = _frame,
            Place = Place,
            Extent = _extent,
            PageNumbers = _pageNumbers,
            Separators = _separators,
            Drawing = _drawing,
        }
        : throw new InvalidOperationException("The exhibit stamp says nothing: give it a line of text at least (Line).");
}
