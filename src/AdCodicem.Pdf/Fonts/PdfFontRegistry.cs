using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The fonts an application draws text with, read when it is built (<see cref="IPdfFontRegistry"/>).</summary>
/// <remarks>
/// A registry does not change once built, so one instance serves any number of threads and can be registered as a singleton. It holds
/// what each face says of itself, a few kilobytes, and what those used last measure a text with, 32 MB at most; it leaves no file open.
/// </remarks>
public sealed class PdfFontRegistry : IPdfFontRegistry, IFontProgramSource
{
    /// <summary>How much the measures held take at most, in bytes: those of some thirty faces of East Asian writing, and of hundreds of others.</summary>
    private const long MeasuresHeld = 32 * 1024 * 1024;

    private readonly PdfLimitGuard _guard;
    private readonly FontSet _fonts;
    private readonly FontMeasuresCache _measures;

    /// <summary>Builds a registry, reading each font.</summary>
    /// <param name="options">The fonts it holds; <see cref="PdfFontRegistryOptions.Default"/>, the library's own alone, when null.</param>
    /// <exception cref="PdfFontFormatException">A file or bytes given as a font hold none the library draws.</exception>
    /// <exception cref="PdfLimitExceededException">A web font given is longer than <see cref="Documents.PdfReaderLimits.MaxFontLength"/>, or decodes to more.</exception>
    /// <exception cref="IOException">A file or a folder cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may not read a file or a folder.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfFontRegistry(PdfFontRegistryOptions? options = null)
    {
        Options = options ?? PdfFontRegistryOptions.Default;
        _guard = new PdfLimitGuard(Options.Limits, throwOnLimit: false);
        var loader = new FontLoader(Options, _guard);
        loader.Load();
        _fonts = loader.Fonts;
        _measures = new FontMeasuresCache(_guard, MeasuresHeld);
        Diagnostics = loader.Diagnostics;
        Faces = Array.AsReadOnly(_fonts.Fonts.Select(font => font.Face).ToArray());
    }

    /// <summary>Builds a registry with the options <paramref name="configure"/> builds, reading each font.</summary>
    /// <param name="configure">Adds the fonts, from <see cref="PdfFontRegistryOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="PdfFontFormatException">A file or bytes given as a font hold none the library draws.</exception>
    /// <exception cref="PdfLimitExceededException">A web font given is longer than <see cref="Documents.PdfReaderLimits.MaxFontLength"/>, or decodes to more.</exception>
    /// <exception cref="IOException">A file or a folder cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may not read a file or a folder.</exception>
    public PdfFontRegistry(Action<PdfFontRegistryOptionsBuilder> configure)
        : this(PdfFontRegistryOptionsBuilder.Apply(PdfFontRegistryOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfFontRegistryOptions Options { get; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfFontFace> Faces { get; }

    /// <inheritdoc/>
    public PdfDiagnostics Diagnostics { get; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfFontRun> Resolve(string text, PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);

        var families = style.Font as PdfFamilyTextFont
            ?? throw new ArgumentException($"The style asks for the standard font {style.Font}, which is no face of the registry.", nameof(style));
        var resolver = new FontResolver(_fonts, text, families, style);
        var runs = new List<PdfFontRun>();
        var (start, end, font, isMissing) = (0, 0, default(RegisteredFont), false);

        while (resolver.TryRead(out var cluster))
        {
            var isMissingToo = cluster.Kind == FontClusterKind.Missing || (cluster.Kind == FontClusterKind.Nothing && isMissing);

            if (font is not null && (cluster.Font != font || isMissingToo != isMissing))
            {
                runs.Add(RunOf(font, start, end, isMissing, style));
                start = cluster.Start;
            }

            (end, font, isMissing) = (cluster.Start + cluster.Length, cluster.Font, isMissingToo);
        }

        if (font is not null)
        {
            runs.Add(RunOf(font, start, end, isMissing, style));
        }

        return runs.AsReadOnly();
    }

    /// <inheritdoc/>
    public double Measure(string text, PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);

        return style.Font switch
        {
            PdfStandardTextFont standard => MeasureStandard(text, standard, style),
            PdfFamilyTextFont families => MeasureFaces(new FontResolver(_fonts, text, families, style), text, style),
        };
    }

    /// <inheritdoc/>
    OpenedFont IFontProgramSource.Open(PdfFontFace face)
    {
        foreach (var font in _fonts.Fonts)
        {
            if (ReferenceEquals(font.Face, face))
            {
                return font.OpenProgram(_guard);
            }
        }

        throw new ArgumentException("The face is not one of the registry's (IPdfFontRegistry.Faces).", nameof(face));
    }

    private static double MeasureStandard(string text, PdfStandardTextFont font, PdfTextStyle style)
    {
        var line = new SimpleText();
        line.Begin(text.AsMemory(), new StandardFontResource(StandardFontMetrics.Find(font.Font.Value)!), style);
        line.AddLine();
        return line.LineWidth(0);
    }

    private double MeasureFaces(FontResolver resolver, string text, PdfTextStyle style)
    {
        var (thousandths, spaces, shown) = (0d, 0, 0);
        var (font, measures) = (default(RegisteredFont), default(FontMeasures));

        while (resolver.TryRead(out var cluster))
        {
            if (cluster.Kind == FontClusterKind.Nothing)
            {
                continue;
            }

            if (cluster.Font != font)
            {
                (font, measures) = (cluster.Font, _measures.Get(cluster.Font));
            }

            var characters = text.AsSpan(cluster.Start, cluster.Length);
            shown++;

            // As a standard font does, which has the no-break space as a character of its own.
            spaces += cluster.Kind == FontClusterKind.Space || (UnicodeText.IsWhiteSpace(characters[^1]) && characters[^1] != '\u00A0') ? 1 : 0;
            thousandths += cluster.Kind switch
            {
                FontClusterKind.Space => measures!.SpaceWidth,
                FontClusterKind.WhiteSpace => UnicodeText.WhiteSpaceWidth(characters[^1], measures!.SpaceWidth, measures.DigitWidth, measures.PeriodWidth),
                FontClusterKind.Missing => measures!.MissingWidth,
                _ => WidthOf(characters, font!.Face, measures!),
            };
        }

        return ((thousandths * style.Size / 1000) + (Math.Max(0, shown - 1) * style.CharacterSpacing) + (spaces * style.WordSpacing)) * style.HorizontalScale / 100;
    }

    private static double WidthOf(ReadOnlySpan<char> cluster, PdfFontFace face, FontMeasures measures)
    {
        var width = 0d;
        Span<int> composed = stackalloc int[UnicodeComposition.Room];
        composed = composed[..FontResolver.ComposeFor(cluster, face.Coverage, composed)];

        foreach (var codePoint in composed)
        {
            width += measures.WidthOf(codePoint, 0);
        }

        for (var at = 0; at < cluster.Length && composed.IsEmpty;)
        {
            var codePoint = UnicodeText.CodePointAt(cluster, at, out var length);
            at += length;

            if (!UnicodeText.IsIgnorable(codePoint))
            {
                var next = at < cluster.Length ? UnicodeText.CodePointAt(cluster, at, out _) : 0;
                width += measures.WidthOf(codePoint, UnicodeText.IsVariationSelector(next) ? next : 0);
            }
        }

        return width;
    }

    private static PdfFontRun RunOf(RegisteredFont font, int start, int end, bool isMissing, PdfTextStyle style) => new(
        font.Face,
        start..end,
        style.SynthesizeStyles && FontMatcher.SynthesizesBold(font.Face, style.Weight),
        style.SynthesizeStyles && FontMatcher.SynthesizesOblique(font.Face, style.Slope),
        isMissing);
}
