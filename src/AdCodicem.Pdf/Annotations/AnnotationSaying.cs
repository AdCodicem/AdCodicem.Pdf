using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What an annotation we write says, whatever it draws: what a caller's annotation does, or the options of a stamp put as one.</summary>
internal sealed record AnnotationSaying
{
    /// <inheritdoc cref="PdfAnnotationSpec.Name"/>
    public PdfAnnotationName? Name { get; init; }

    /// <inheritdoc cref="PdfAnnotationSpec.Contents"/>
    public string? Contents { get; init; }

    /// <inheritdoc cref="PdfAnnotationSpec.Date"/>
    public DateTimeOffset? Date { get; init; }

    /// <inheritdoc cref="PdfAnnotationSpec.IsLocked"/>
    public bool IsLocked { get; init; }

    /// <summary>Gets the name of the layer the annotation is in; null for none.</summary>
    public string? Layer { get; init; }

    /// <inheritdoc cref="PdfAnnotationSpec.Visibility"/>
    public PdfVisibility Visibility { get; init; }

    /// <summary>Gets what it says as one someone makes; null for a link.</summary>
    public OfMarkup? Markup { get; init; }

    /// <summary>Gives what <paramref name="annotation"/> says.</summary>
    public static AnnotationSaying Of(PdfAnnotationSpec annotation) => new()
    {
        Name = annotation.Name,
        Contents = annotation.Contents,
        Date = annotation.Date,
        IsLocked = annotation.IsLocked,
        Layer = annotation.Layer?.Value,
        Visibility = annotation.Visibility,
        Markup = annotation is PdfMarkupAnnotationSpec markup ? new OfMarkup(ColorOf(markup), markup.Author, markup.Subject, markup.Opacity) : null,
    };

    /// <summary>Gives what <paramref name="stamp"/> is told by <paramref name="options"/> to say: it has colors of its own, and none as an annotation.</summary>
    public static AnnotationSaying Of(PdfStampAnnotationOptions options, PdfStamp stamp) => new()
    {
        Name = options.Name,
        Contents = options.Contents,
        Date = options.Date,
        IsLocked = options.IsLocked,
        Layer = stamp.Layer?.Value,
        Visibility = stamp.Visibility,
        Markup = new OfMarkup(null, options.Author, options.Subject, stamp.Opacity),
    };

    /// <summary>Gives what <paramref name="reply"/> says: nothing shows it on the page, and it has no color.</summary>
    public static AnnotationSaying Of(PdfReply reply) => new()
    {
        Name = reply.Name,
        Contents = reply.Contents,
        Date = reply.Date,
        Markup = new OfMarkup(null, reply.Author, reply.Subject, PdfOpacity.Opaque),
    };

    /// <summary>Gives the color <c>/C</c> says: for a free text, viewers take it for that of the inside of its box.</summary>
    private static PdfColor? ColorOf(PdfMarkupAnnotationSpec markup) => markup switch
    {
        PdfColoredAnnotationSpec colored => colored.Color,
        PdfFreeText text => (text.Frame as PdfLineFrame)?.Fill,
    };

    /// <summary>What an annotation someone makes says.</summary>
    /// <param name="Color">Its color; null for none.</param>
    /// <param name="Author">Who made it.</param>
    /// <param name="Subject">What it is about.</param>
    /// <param name="Opacity">How much it hides.</param>
    internal sealed record OfMarkup(PdfColor? Color, string? Author, string? Subject, PdfOpacity Opacity);
}
