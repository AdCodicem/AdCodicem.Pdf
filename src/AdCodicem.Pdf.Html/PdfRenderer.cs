using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html;

/// <summary>Renders HTML documents as PDF, under the options it was built with (<see cref="IPdfRenderer"/>), with no browser and no other process.</summary>
/// <remarks>
/// <para>
/// A renderer holds its options and the registry of its fonts, which do not change, so one instance serves any number of threads and is registered as a
/// singleton.
/// </para>
/// <para>
/// In progress: it lays out the text of a document, in lines that fill its pages, with the fonts and the sizes HTML gives headings, emphasis and code. Styles,
/// images, tables and links are not drawn yet.
/// </para>
/// </remarks>
public sealed class PdfRenderer : IPdfRenderer
{
    /// <summary>The fonts of the renderers given none, opened by the first render that draws with them.</summary>
    private static readonly Lazy<PdfFontRegistry> LiberationFonts = new(static () => new PdfFontRegistry(static fonts => fonts.AddLiberationFonts()));

    private readonly Lazy<PdfFontRegistry> _fonts;

    /// <summary>Initializes a renderer.</summary>
    /// <param name="fonts">The fonts it draws with; when null, the Liberation ones, for the families <c>serif</c>, <c>sans-serif</c> and <c>monospace</c> and those they stand for.</param>
    /// <param name="options">How documents are rendered; <see cref="PdfRenderOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="fonts"/> is not the library's own registry; or the margins of <paramref name="options"/> leave no room on their pages.
    /// </exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfRenderer(IPdfFontRegistry? fonts = null, PdfRenderOptions? options = null)
    {
        Options = options ?? PdfRenderOptions.Default;

        if (RenderOptionsValidation.FaultOf(Options) is { } fault)
        {
            throw new ArgumentException(fault, nameof(options));
        }

        _fonts = fonts switch
        {
            null => LiberationFonts,
            PdfFontRegistry registry => new Lazy<PdfFontRegistry>(registry),
            _ => throw new ArgumentException("The registry is not one the library made: a document embeds the fonts of a PdfFontRegistry.", nameof(fonts)),
        };
    }

    /// <summary>Initializes a renderer that draws with the Liberation fonts, with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how documents are rendered, from <see cref="PdfRenderOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException">The margins leave no room on the pages.</exception>
    public PdfRenderer(Action<PdfRenderOptionsBuilder> configure)
        : this(null, Built(configure))
    {
    }

    /// <summary>Initializes a renderer with the options <paramref name="configure"/> builds.</summary>
    /// <param name="fonts">The fonts it draws with.</param>
    /// <param name="configure">Sets how documents are rendered, from <see cref="PdfRenderOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry; or the margins leave no room on the pages.</exception>
    public PdfRenderer(IPdfFontRegistry fonts, Action<PdfRenderOptionsBuilder> configure)
        : this(fonts ?? throw new ArgumentNullException(nameof(fonts)), Built(configure))
    {
    }

    /// <inheritdoc/>
    public PdfRenderOptions Options { get; }

    /// <inheritdoc/>
    public async ValueTask<PdfRenderResult> RenderAsync(HtmlSource source, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        using var operation = new RenderOperation(Options, _fonts.Value, progress, cancellationToken);
        return await operation.RunAsync(source, output).ConfigureAwait(false);
    }

    private static PdfRenderOptions Built(Action<PdfRenderOptionsBuilder> configure)
    {
        var options = PdfRenderOptionsBuilder.Apply(PdfRenderOptions.Default, configure);
        return RenderOptionsValidation.FaultOf(options) is { } fault ? throw new ArgumentException(fault, nameof(configure)) : options;
    }
}
