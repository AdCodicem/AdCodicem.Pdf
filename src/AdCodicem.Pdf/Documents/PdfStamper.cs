using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>Puts marks on the pages of existing documents, under the options it was built with (<see cref="IPdfStamper"/>).</summary>
/// <remarks>
/// A stamper holds its options and the registry of its fonts, which do not change, so one instance serves any number of threads and
/// can be registered as a singleton. A document it marks belongs to one thread at a time.
/// </remarks>
/// <example>
/// <code>
/// using var document = new PdfReader().Open("report.pdf");
/// new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
/// document.Save("report-stamped.pdf");
/// </code>
/// </example>
public sealed class PdfStamper : IPdfStamper
{
    private readonly Lazy<PdfFontRegistry> _fonts;

    /// <summary>Initializes a stamper.</summary>
    /// <param name="fonts">The fonts marks are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <param name="options">How marks are put on documents; <see cref="PdfStampOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfStamper(IPdfFontRegistry? fonts = null, PdfStampOptions? options = null)
    {
        Options = options ?? PdfStampOptions.Default;
        _fonts = fonts switch
        {
            null => new Lazy<PdfFontRegistry>(static () => new PdfFontRegistry()),
            PdfFontRegistry registry => new Lazy<PdfFontRegistry>(registry),
            _ => throw new ArgumentException("The registry is not one the library made: a mark embeds the fonts of a PdfFontRegistry.", nameof(fonts)),
        };
    }

    /// <summary>Initializes a stamper with the options <paramref name="configure"/> builds.</summary>
    /// <param name="fonts">The fonts marks are drawn with, beside the 14 standard ones; those of <see cref="PdfFontRegistryOptions.Default"/> when null.</param>
    /// <param name="configure">Sets how marks are put on documents, from <see cref="PdfStampOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="fonts"/> is not the library's own registry.</exception>
    public PdfStamper(IPdfFontRegistry? fonts, Action<PdfStampOptionsBuilder> configure)
        : this(fonts, PdfStampOptionsBuilder.Apply(PdfStampOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfStampOptions Options { get; }

    /// <inheritdoc/>
    public void Stamp(IPdfDocument document, PdfStamp stamp)
    {
        var marked = PdfDocument.Of(document);
        ArgumentNullException.ThrowIfNull(stamp);
        marked.Pages.Mark(stamp, stamp.Pages, _fonts.Value);
    }
}
