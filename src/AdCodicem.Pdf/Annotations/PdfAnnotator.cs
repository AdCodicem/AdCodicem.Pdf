using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Writes annotations on the pages of existing documents, under the options it was built with (<see cref="IPdfAnnotator"/>).</summary>
/// <remarks>
/// An annotator holds its options and the registry of its fonts, which do not change, so one instance serves any number of threads and
/// can be registered as a singleton. A document it annotates belongs to one thread at a time.
/// </remarks>
/// <example>
/// <code>
/// using var document = new PdfReader().Open("contract.pdf");
/// new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(72, 700, 300, 714), highlight => highlight.By("Me Martin").Saying("To check")));
/// document.Save("contract-reviewed.pdf");
/// </code>
/// </example>
public sealed class PdfAnnotator : IPdfAnnotator
{
    private readonly Lazy<PdfFontRegistry> _fonts;

    /// <summary>Initializes an annotator.</summary>
    /// <param name="fonts">The fonts annotations are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <param name="options">How annotations are written; <see cref="PdfAnnotatorOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfAnnotator(IPdfFontRegistry? fonts = null, PdfAnnotatorOptions? options = null)
    {
        Options = options ?? PdfAnnotatorOptions.Default;
        _fonts = fonts switch
        {
            null => new Lazy<PdfFontRegistry>(static () => new PdfFontRegistry()),
            PdfFontRegistry registry => new Lazy<PdfFontRegistry>(registry),
            _ => throw new ArgumentException("The registry is not one the library made: an annotation embeds the fonts of a PdfFontRegistry.", nameof(fonts)),
        };
    }

    /// <summary>Initializes an annotator with the options <paramref name="configure"/> builds, which draws with the fonts of <see cref="PdfFontRegistryOptions.Default"/>.</summary>
    /// <param name="configure">Sets how annotations are written, from <see cref="PdfAnnotatorOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfAnnotator(Action<PdfAnnotatorOptionsBuilder> configure)
        : this(options: PdfAnnotatorOptionsBuilder.Apply(PdfAnnotatorOptions.Default, configure))
    {
    }

    /// <summary>Initializes an annotator with the options <paramref name="configure"/> builds.</summary>
    /// <param name="fonts">The fonts annotations are drawn with, beside the 14 standard ones.</param>
    /// <param name="configure">Sets how annotations are written, from <see cref="PdfAnnotatorOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    public PdfAnnotator(IPdfFontRegistry fonts, Action<PdfAnnotatorOptionsBuilder> configure)
        : this(fonts ?? throw new ArgumentNullException(nameof(fonts)), PdfAnnotatorOptionsBuilder.Apply(PdfAnnotatorOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfAnnotatorOptions Options { get; }

    /// <inheritdoc/>
    public PdfAnnotation Add(IPdfDocument document, PdfPageIndex page, PdfAnnotationSpec annotation)
    {
        var annotated = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(annotation);
        return AnnotationWriter.Add(annotated, page, annotation, Options.Conformance, _fonts);
    }

    /// <inheritdoc/>
    public int Remove(IPdfDocument document, PdfAnnotation annotation)
    {
        var annotated = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(annotation);
        return AnnotationRemover.Remove(annotated, annotation);
    }

    /// <inheritdoc/>
    public int Remove(IPdfDocument document, PdfAnnotationFilter filter)
    {
        var annotated = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(filter);
        return AnnotationRemover.Remove(annotated, filter);
    }

    /// <inheritdoc/>
    public int DrawMissingAppearances(IPdfDocument document, PdfAnnotationFilter filter)
    {
        var annotated = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(filter);
        return MissingAppearances.Draw(annotated, filter, Options.Conformance, _fonts);
    }

    /// <inheritdoc/>
    public int Flatten(IPdfDocument document, PdfFlattenOptions? options = null) =>
        AnnotationFlattener.Flatten(PdfDocument.Of(document), options ?? PdfFlattenOptions.Default, Options.Conformance, _fonts);
}
