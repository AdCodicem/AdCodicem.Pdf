using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfHeaderFooter"/> a call at a time, from nothing (<see cref="PdfHeaderFooter.CreateBuilder"/>) or from an instance
/// (<see cref="PdfHeaderFooter.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfHeaderFooterBuilder : PdfMarkBuilder<PdfHeaderFooterBuilder>
{
    private PdfHeaderFooterSlots _header = PdfHeaderFooterSlots.Empty;
    private PdfHeaderFooterSlots _footer = PdfHeaderFooterSlots.Empty;

    /// <summary>What the mark holds but its texts, and what every mark holds: those of this one say something, for the record to take them.</summary>
    private PdfHeaderFooter _rest = new(PdfHeaderFooterSlots.Empty with { Center = PdfStampText.Create("-") }, PdfHeaderFooterSlots.Empty);

    internal PdfHeaderFooterBuilder()
        : base(PdfMarkId.HeaderFooter)
    {
    }

    internal PdfHeaderFooterBuilder(PdfHeaderFooter mark)
        : base(mark) => (_header, _footer, _rest) = (mark.Header, mark.Footer, mark);

    /// <summary>Sets <see cref="PdfHeaderFooter.Header"/>.</summary>
    /// <param name="slots">What the header says; <see cref="PdfHeaderFooterSlots.Empty"/> for no header.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slots"/> is null.</exception>
    public PdfHeaderFooterBuilder Header(PdfHeaderFooterSlots slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        _header = slots;
        return this;
    }

    /// <summary>Changes <see cref="PdfHeaderFooter.Header"/>.</summary>
    /// <param name="configure">Sets what the header says, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfHeaderFooterBuilder Header(Action<PdfHeaderFooterSlotsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _header.ToBuilder();
        configure(builder);
        _header = builder.Build();
        return this;
    }

    /// <summary>Sets <see cref="PdfHeaderFooter.Footer"/>.</summary>
    /// <param name="slots">What the footer says; <see cref="PdfHeaderFooterSlots.Empty"/> for no footer.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slots"/> is null.</exception>
    public PdfHeaderFooterBuilder Footer(PdfHeaderFooterSlots slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        _footer = slots;
        return this;
    }

    /// <summary>Changes <see cref="PdfHeaderFooter.Footer"/>.</summary>
    /// <param name="configure">Sets what the footer says, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfHeaderFooterBuilder Footer(Action<PdfHeaderFooterSlotsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _footer.ToBuilder();
        configure(builder);
        _footer = builder.Build();
        return this;
    }

    /// <summary>Sets <see cref="PdfHeaderFooter.Style"/>.</summary>
    /// <param name="style">How the texts look.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public PdfHeaderFooterBuilder StyledAs(PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _rest = _rest with { Style = style };
        return this;
    }

    /// <summary>Changes <see cref="PdfHeaderFooter.Style"/>.</summary>
    /// <param name="configure">Sets how the texts look, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfHeaderFooterBuilder StyledAs(Action<PdfTextStyleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = _rest.Style.ToBuilder();
        configure(builder);
        return StyledAs(builder.Build());
    }

    /// <summary>Sets <see cref="PdfHeaderFooter.SideMargin"/> and <see cref="PdfHeaderFooter.EdgeMargin"/>.</summary>
    /// <param name="fromSides">How far the texts stay from the left and right edges, in points, 0 or more.</param>
    /// <param name="fromEdges">How far the header stays from the top edge, and the footer from the bottom one, in points, 0 or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A margin is negative, or no finite number a reader holds.</exception>
    public PdfHeaderFooterBuilder KeepMargins(double fromSides, double fromEdges)
    {
        _rest = _rest with { SideMargin = fromSides, EdgeMargin = fromEdges };
        return this;
    }

    /// <summary>Puts them on the document's first page as on the others: <see cref="PdfHeaderFooter.SkipFirstPage"/> is false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterBuilder IncludeFirstPage()
    {
        _rest = _rest with { SkipFirstPage = false };
        return this;
    }

    /// <summary>Leaves the document's first page without: <see cref="PdfHeaderFooter.SkipFirstPage"/> is true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterBuilder SkipFirstPage()
    {
        _rest = _rest with { SkipFirstPage = true };
        return this;
    }

    /// <summary>Puts them on every page: <see cref="PdfHeaderFooter.Pages"/> is <see cref="PdfPageSelection.EveryPage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfHeaderFooterBuilder OnEveryPage()
    {
        _rest = _rest with { Pages = PdfPageSelection.EveryPage };
        return this;
    }

    /// <summary>Sets <see cref="PdfHeaderFooter.Pages"/>.</summary>
    /// <param name="pages">The pages: <c>OnPages(1..)</c>, or <c>OnPages(PdfPageSelection.Parse("1-z:odd"))</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="pages"/> holds no item.</exception>
    public PdfHeaderFooterBuilder OnPages(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _rest = _rest with { Pages = pages };
        return this;
    }

    /// <summary>Gives the header and the footer as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    /// <exception cref="InvalidOperationException">Neither the header nor the footer says anything.</exception>
    public PdfHeaderFooter Build() => _header.IsEmpty && _footer.IsEmpty
        ? throw new InvalidOperationException("Neither the header nor the footer says anything: give one of them a text at least (Header, Footer).")
        : new PdfHeaderFooter(_header, _footer)
        {
            Id = Id,
            Depth = Depth,
            Opacity = Opacity,
            Layer = Layer,
            Visibility = Visibility,
            Style = _rest.Style,
            SideMargin = _rest.SideMargin,
            EdgeMargin = _rest.EdgeMargin,
            SkipFirstPage = _rest.SkipFirstPage,
            Pages = _rest.Pages,
        };
}
