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

    /// <summary>Tells whether a font registered answers to <paramref name="family"/>, or stands for it.</summary>
    internal bool Has(PdfFontFamily family) => FirstOf(family) is not null;

    /// <summary>Gives the first face of the family registered that answers to <paramref name="family"/>, or stands for it: one for all the names it has; null for none.</summary>
    internal RegisteredFont? FirstOf(PdfFontFamily family)
    {
        var found = new List<List<RegisteredFont>>();
        _fonts.Find(family, found);
        return found.Count > 0 ? found[0][0] : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfFontFace> Faces { get; }

    /// <inheritdoc/>
    public PdfDiagnostics Diagnostics { get; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfFontRun> Resolve(string text, PdfFamilyTextFont font)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);

        var resolver = ResolverOf(text, font);
        var runs = new List<PdfFontRun>();
        var (start, end, face, isMissing) = (0, 0, default(RegisteredFont), false);

        while (resolver.TryRead(out var cluster))
        {
            var isMissingToo = cluster.Kind == FontClusterKind.Missing || (cluster.Kind == FontClusterKind.Nothing && isMissing);

            if (face is not null && (cluster.Font != face || isMissingToo != isMissing))
            {
                runs.Add(RunOf(face, start, end, isMissing, font));
                start = cluster.Start;
            }

            (end, face, isMissing) = (cluster.Start + cluster.Length, cluster.Font, isMissingToo);
        }

        if (face is not null)
        {
            runs.Add(RunOf(face, start, end, isMissing, font));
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
            PdfFamilyTextFont font => MeasureFaces(ResolverOf(text, font), text, style),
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

    private double MeasureStandard(string text, PdfStandardTextFont font, PdfTextStyle style)
    {
        var line = Lay(text.AsMemory(), font, style);
        line.AddLine();
        return line.LineWidth(0);
    }

    /// <summary>Starts to lay a text of several lines as a document drawing with the registry would, without drawing it.</summary>
    /// <exception cref="InvalidOperationException">The style asks for a family, and no font is registered.</exception>
    internal SimpleText Lay(ReadOnlyMemory<char> text, PdfTextStyle style)
    {
        return style.Font switch
        {
            PdfStandardTextFont standard => Lay(text, standard, style),
            PdfFamilyTextFont font => InFaces(font),
        };

        FaceText InFaces(PdfFamilyTextFont font)
        {
            var laid = new FaceText();
            laid.Begin(text, this, font, style, drawsBoxes: true);
            return laid;
        }
    }

    private StandardText Lay(ReadOnlyMemory<char> text, PdfStandardTextFont font, PdfTextStyle style)
    {
        var laid = new StandardText();
        laid.Begin(text, new StandardFontResource(StandardFontMetrics.Find(font.Font.Value)!), this, style);
        return laid;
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
            spaces += ClusterGlyphs.IsSpace(characters, cluster.Kind) ? 1 : 0;
            thousandths += ClusterGlyphs.Add(characters, cluster, measures!);
        }

        return ((thousandths * style.Size / 1000) + (Math.Max(0, shown - 1) * style.CharacterSpacing) + (spaces * style.WordSpacing)) * style.HorizontalScale / 100;
    }

    private static PdfFontRun RunOf(RegisteredFont face, int start, int end, bool isMissing, PdfFamilyTextFont font) => new(
        face.Face,
        start..end,
        font.SynthesizeStyles && FontMatcher.SynthesizesBold(face.Face, font.Weight),
        font.SynthesizeStyles && FontMatcher.SynthesizesOblique(face.Face, font.Slope),
        isMissing);

    /// <summary>Gives what chooses the faces of the texts of a font.</summary>
    internal FontResolver ResolverOf(PdfFamilyTextFont font) => new(_fonts, font);

    /// <summary>Determines whether a face registered has a character; the letters of a font of symbols are signs, and not those characters.</summary>
    internal bool Covers(int codePoint)
    {
        foreach (var font in _fonts.Fonts)
        {
            if (font.Face.Coverage.Covers(codePoint) && (!font.Face.IsSymbolic || codePoint > byte.MaxValue))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives the measures of a face, read where they are not held.</summary>
    /// <exception cref="IOException">The font file can no longer be read.</exception>
    /// <exception cref="PdfFontFormatException">The font file no longer holds the font.</exception>
    internal FontMeasures MeasuresOf(RegisteredFont font) => _measures.Get(font);

    private FontResolver ResolverOf(string text, PdfFamilyTextFont font)
    {
        var resolver = ResolverOf(font);
        resolver.Begin(text.AsMemory());
        return resolver;
    }
}
