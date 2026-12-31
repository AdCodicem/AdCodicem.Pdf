namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfLine"/> a call at a time (<see cref="PdfLine.CreateBuilder"/>), or from an instance (<see cref="PdfLine.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfLineBuilder : PdfFilledShapeBuilder<PdfLineBuilder>
{
    internal PdfLineBuilder(PdfLine shape)
        : base(shape)
    {
    }

    /// <summary>Sets <see cref="PdfLine.StartEnding"/>.</summary>
    /// <param name="ending">What it is ended with at its first point, one of those <see cref="PdfLineEnding"/> names.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="ending"/> is no ending the standard lists.</exception>
    public PdfLineBuilder StartingIn(PdfLineEnding ending)
    {
        Spec = (PdfLine)Spec with { StartEnding = ending };
        return this;
    }

    /// <summary>Sets <see cref="PdfLine.EndEnding"/>.</summary>
    /// <param name="ending">What it is ended with at its last point, one of those <see cref="PdfLineEnding"/> names.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="ending"/> is no ending the standard lists.</exception>
    public PdfLineBuilder EndingIn(PdfLineEnding ending)
    {
        Spec = (PdfLine)Spec with { EndEnding = ending };
        return this;
    }

    /// <summary>Writes nothing along the line, the default (<see cref="PdfLine.IsCaptioned"/>); what the annotation says stays.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineBuilder Uncaptioned()
    {
        Spec = (PdfLine)Spec with { IsCaptioned = false };
        return this;
    }

    /// <summary>Writes a text along the line (<see cref="PdfLine.IsCaptioned"/>), which is what the annotation says.</summary>
    /// <remarks>A line has one text: <c>Saying</c> called after this one changes what is written along it.</remarks>
    /// <param name="text">What is written along the line.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is blank, or has a lone surrogate.</exception>
    public PdfLineBuilder Captioned(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("A caption is not blank.", nameof(text));
        }

        Spec = (PdfLine)Spec with { Contents = SpecText.Checked(text, nameof(text)), IsCaptioned = true };
        return this;
    }

    /// <summary>Draws the line between its two points, the default (<see cref="PdfLine.LeaderLength"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfLineBuilder WithoutLeaders()
    {
        Spec = (PdfLine)Spec with { LeaderLength = 0 };
        return this;
    }

    /// <summary>Sets <see cref="PdfLine.LeaderLength"/>.</summary>
    /// <param name="length">How far the line is drawn from its two points, in points: to its left where positive, to its right where negative.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is no finite number a reader holds.</exception>
    public PdfLineBuilder WithLeaders(double length)
    {
        Spec = (PdfLine)Spec with { LeaderLength = length };
        return this;
    }

    /// <summary>Gives the line as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfLine Build() => (PdfLine)Spec;
}
