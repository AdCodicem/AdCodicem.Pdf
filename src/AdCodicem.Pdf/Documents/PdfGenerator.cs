using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>Makes new documents, a page at a time, under the options it was built with (<see cref="IPdfGenerator"/>).</summary>
/// <remarks>
/// A generator holds its options and the registry of its fonts, which do not change, so one instance serves any number of threads and can be registered as a singleton.
/// What <see cref="Begin"/> gives belongs to one thread at a time.
/// </remarks>
public sealed class PdfGenerator : IPdfGenerator
{
    private readonly Lazy<PdfFontRegistry> _fonts;

    /// <summary>Initializes a generator.</summary>
    /// <param name="options">How documents are written; <see cref="PdfGenerationOptions.Default"/> when null.</param>
    /// <param name="fonts">The fonts they are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfGenerator(PdfGenerationOptions? options = null, IPdfFontRegistry? fonts = null)
    {
        Options = options ?? PdfGenerationOptions.Default;
        _fonts = fonts switch
        {
            null => new Lazy<PdfFontRegistry>(static () => new PdfFontRegistry()),
            PdfFontRegistry registry => new Lazy<PdfFontRegistry>(registry),
            _ => throw new ArgumentException("The registry is not one the library made: a document embeds the fonts of a PdfFontRegistry.", nameof(fonts)),
        };
    }

    /// <summary>Initializes a generator with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how documents are written, from <see cref="PdfGenerationOptions.Default"/>.</param>
    /// <param name="fonts">The fonts they are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    public PdfGenerator(Action<PdfGenerationOptionsBuilder> configure, IPdfFontRegistry? fonts = null)
        : this(PdfGenerationOptionsBuilder.Apply(PdfGenerationOptions.Default, configure), fonts)
    {
    }

    /// <inheritdoc/>
    public PdfGenerationOptions Options { get; }

    /// <inheritdoc/>
    public IPdfDocumentWriter Begin(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        return new GeneratedDocument(output, Options, _fonts.Value);
    }
}
