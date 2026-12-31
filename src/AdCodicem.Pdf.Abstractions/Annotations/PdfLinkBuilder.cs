using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfLink"/> a call at a time (<see cref="PdfLink.CreateBuilder(PdfRectangle, PdfLinkTarget)"/>), or from an instance (<see cref="PdfLink.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfLinkBuilder : PdfAnnotationBuilder<PdfLinkBuilder>
{
    internal PdfLinkBuilder(PdfLink link)
        : base(link)
    {
    }

    /// <summary>Draws nothing around the link, the default (<see cref="PdfLink.Frame"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLinkBuilder Unframed()
    {
        Spec = (PdfLink)Spec with { Frame = null };
        return this;
    }

    /// <summary>Has viewers draw a frame around the link (<see cref="PdfLink.Frame"/>).</summary>
    /// <param name="width">How wide its line is, in default user space units.</param>
    /// <param name="color">Its color.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException"><paramref name="width"/> is no length (<see cref="PdfLength"/>).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfLinkBuilder Framed(double width, PdfColor color)
    {
        Spec = (PdfLink)Spec with { Frame = new PdfLinkFrame((PdfLength)width, color) };
        return this;
    }

    /// <summary>Gives the link as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfLink Build() => (PdfLink)Spec;
}
