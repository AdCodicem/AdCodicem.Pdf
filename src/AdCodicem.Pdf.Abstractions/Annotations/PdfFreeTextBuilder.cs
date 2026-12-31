using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfFreeText"/> a call at a time (<see cref="PdfFreeText.CreateBuilder"/>), or from an instance (<see cref="PdfFreeText.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfFreeTextBuilder : PdfMarkupAnnotationBuilder<PdfFreeTextBuilder>
{
    internal PdfFreeTextBuilder(PdfFreeText text)
        : base(text)
    {
    }

    private PdfFreeText Text => (PdfFreeText)Spec;

    /// <summary>Sets <see cref="PdfFreeText.Style"/>.</summary>
    /// <param name="style">How the text looks.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public PdfFreeTextBuilder StyledAs(PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return With(Text with { Style = style });
    }

    /// <summary>Changes <see cref="PdfFreeText.Style"/>.</summary>
    /// <param name="configure">Sets how the text looks, from what is set already.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfFreeTextBuilder StyledAs(Action<PdfTextStyleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = Text.Style.ToBuilder();
        configure(builder);
        return With(Text with { Style = builder.Build() });
    }

    /// <summary>Starts each line at the left of the box, the default (<see cref="PdfFreeText.Alignment"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder AlignedLeft() => With(Text with { Alignment = PdfTextAlignment.Left });

    /// <summary>Puts each line in the middle of the box (<see cref="PdfFreeText.Alignment"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder AlignedCenter() => With(Text with { Alignment = PdfTextAlignment.Center });

    /// <summary>Ends each line at the right of the box (<see cref="PdfFreeText.Alignment"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder AlignedRight() => With(Text with { Alignment = PdfTextAlignment.Right });

    /// <summary>Puts nothing around the text, the default (<see cref="PdfFreeText.Frame"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder Unframed() => With(Text with { Frame = PdfStampFrame.None });

    /// <summary>Puts a frame around the text, within its area (<see cref="PdfFreeText.Frame"/>).</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public PdfFreeTextBuilder Framed(PdfLineFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return With(Text with { Frame = frame });
    }

    /// <summary>Puts a frame around the text, within its area (<see cref="PdfFreeText.Frame"/>).</summary>
    /// <param name="configure">Sets the frame, from <see cref="PdfLineFrame.Default"/>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfFreeTextBuilder Framed(Action<PdfLineFrameBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = PdfLineFrame.CreateBuilder();
        configure(builder);
        return With(Text with { Frame = builder.Build() });
    }

    /// <summary>Makes it a text in a box, the default (<see cref="PdfFreeText.Kind"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder Plain() => With(Text with { Kind = PdfFreeTextKind.Plain });

    /// <summary>Makes it a callout, whose line, red, leads to a point and is ended there by an open arrow (<see cref="PdfFreeText.Kind"/>).</summary>
    /// <param name="tip">The point, out of the text's area, in default user space units.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="tip"/> is within the area.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="tip"/> is no number a reader holds.</exception>
    public PdfFreeTextBuilder PointingAt(PdfPoint tip) => With(Text with { Kind = new PdfCalloutFreeText(tip) });

    /// <summary>Makes it a callout, whose line leads to a point (<see cref="PdfFreeText.Kind"/>).</summary>
    /// <param name="tip">The point, out of the text's area, in default user space units.</param>
    /// <param name="configure">Sets how the line looks.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="tip"/> is within the area.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="tip"/> is no number a reader holds.</exception>
    public PdfFreeTextBuilder PointingAt(PdfPoint tip, Action<PdfCalloutFreeTextBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = PdfCalloutFreeText.CreateBuilder(tip);
        configure(builder);
        return With(Text with { Kind = builder.Build() });
    }

    /// <summary>Makes it a text typed on the page (<see cref="PdfFreeText.Kind"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfFreeTextBuilder Typewritten() => With(Text with { Kind = PdfFreeTextKind.Typewritten });

    /// <summary>Gives the free text as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfFreeText Build() => Text;

    private PdfFreeTextBuilder With(PdfFreeText text)
    {
        Spec = text;
        return this;
    }
}
