using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>Makes new documents, a page at a time, under the options it was built with (<see cref="IPdfGenerator"/>).</summary>
/// <remarks>
/// A generator holds no state beyond its options, so one instance serves any number of threads and can be registered as a singleton.
/// What <see cref="Begin"/> gives belongs to one thread at a time.
/// </remarks>
public sealed class PdfGenerator : IPdfGenerator
{
    /// <summary>Initializes a generator.</summary>
    /// <param name="options">How documents are written; <see cref="PdfGenerationOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfGenerator(PdfGenerationOptions? options = null) => Options = options ?? PdfGenerationOptions.Default;

    /// <summary>Initializes a generator with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how documents are written, from <see cref="PdfGenerationOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfGenerator(Action<PdfGenerationOptionsBuilder> configure)
        : this(PdfGenerationOptionsBuilder.Apply(PdfGenerationOptions.Default, configure))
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

        return new GeneratedDocument(output, Options);
    }
}
