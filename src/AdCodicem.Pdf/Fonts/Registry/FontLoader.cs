using System.IO.Enumeration;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.WebFonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>Reads the fonts a registry is built with: what each face states of itself, and nothing of its glyphs.</summary>
/// <remarks>
/// A font file is hostile. A collection lists as many faces as it likes, all of them in the same bytes if it likes: what its faces
/// cost to read (<see cref="PdfFontProgram.Cost"/>) is held to <see cref="PdfReaderLimits.MaxFontLength"/>, each counted
/// <see cref="LeastPerFace"/> at least.
/// </remarks>
/// <param name="options">The fonts, and what is asked of them.</param>
/// <param name="guard">The guards they are read under.</param>
/// <param name="brotli">What decompresses WOFF 2.0, or null for the runtime's own.</param>
internal sealed class FontLoader(PdfFontRegistryOptions options, PdfLimitGuard guard, BrotliDecompression? brotli = null)
{
    /// <summary>What a face counts for at least, in bytes: under the default limit, a collection holds 1,024 faces, several times the largest known.</summary>
    internal const int LeastPerFace = 64 * 1024;

    private int _inMemory;

    /// <summary>Gets the faces read.</summary>
    public FontSet Fonts { get; } = new(options);

    /// <summary>Gets what was noticed, which nothing but the library adds to.</summary>
    public PdfDiagnostics Diagnostics { get; } = new() { IsReaderRecord = true };

    /// <summary>Reads every font of the options, in order; the core's own face where they give none.</summary>
    /// <exception cref="PdfFontFormatException">A file or bytes given as a font hold none the library draws.</exception>
    /// <exception cref="PdfLimitExceededException">A web font given is longer than the limit, or decodes to more.</exception>
    /// <exception cref="IOException">A file or a folder cannot be read.</exception>
    public void Load()
    {
        foreach (var source in options.Fonts)
        {
            switch (source)
            {
                case PdfFontFile file:
                    LoadFile(file.Path, Opening(file.Path), file.Options);
                    break;
                case PdfFontData data:
                    _inMemory++;
                    LoadFile($"font {_inMemory} in memory", () => PdfFileSource.FromMemory(data.Bytes), data.Options);
                    break;
                case PdfFontFolder folder:
                    foreach (var path in FilesOf(folder.Path))
                    {
                        LoadFileOfFolder(path);
                    }

                    break;
            }
        }

        if (Fonts.Fonts.Count == 0)
        {
            // Decompressed again when it is measured, rather than held; and trusted, so that the caller's limits are not for it.
            Func<PdfFileSource> open = static () => PdfFileSource.FromMemory(OwnFace.Read());
            using var font = open();
            Fonts.Add(new RegisteredFont(PdfFontProgram.Open(font, PdfLimitGuard.Default, new PdfDiagnostics()).ReadFace(), open, 0, isOwn: true));
        }
    }

    /// <summary>Lists the font files of a folder and of those within it, in the order of their paths, the same on every system.</summary>
    private static List<string> FilesOf(string folder)
    {
        var files = new FileSystemEnumerable<string>(
            folder,
            static (ref entry) => entry.ToSpecifiedFullPath(),
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
        {
            ShouldIncludePredicate = static (ref entry) => !entry.IsDirectory && IsFontFile(Path.GetExtension(entry.FileName)),

            // A link may lead back to a folder it is in.
            ShouldRecursePredicate = static (ref entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        }.ToList();
        files.Sort(static (left, right) => string.CompareOrdinal(left.Replace('\\', '/'), right.Replace('\\', '/')));
        return files;
    }

    private static bool IsFontFile(ReadOnlySpan<char> extension) =>
        extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase) || extension.Equals(".otf", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".ttc", StringComparison.OrdinalIgnoreCase) || extension.Equals(".otc", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".woff", StringComparison.OrdinalIgnoreCase) || extension.Equals(".woff2", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a file nobody named: one that holds no font is left out, rather than refused with all the others.</summary>
    private void LoadFileOfFolder(string path)
    {
        try
        {
            LoadFile(path, Opening(path), PdfFontOptions.Default);
        }
        catch (Exception exception) when (exception is PdfFontFormatException or IOException or UnauthorizedAccessException)
        {
            Skip(path, exception);
        }
        catch (PdfLimitExceededException exception)
        {
            Diagnostics.ReachLimit(exception.Code, $"{path}: {exception.Message}", -1);
        }
    }

    /// <summary>Opens a file where it is now, whatever the current directory is when it is read again.</summary>
    private static Func<PdfFileSource> Opening(string path)
    {
        var whole = Path.GetFullPath(path);
        return () => PdfFileSource.FromFile(whole);
    }

    private void LoadFile(string name, Func<PdfFileSource> open, PdfFontOptions described)
    {
        var reports = new PdfDiagnostics();
        using var file = open();
        var length = file.Length;
        var font = WebFontSource.Open(file, guard, reports, brotli);
        Report(name, reports);

        // One decoded is memory alone, with nothing to dispose of.
        LoadFaces(name, font ?? throw new PdfFontFormatException("The web font is compressed in a way this runtime does not have."), Unchanged, described);

        PdfFileSource Unchanged()
        {
            var again = open();

            if (again.Length != length)
            {
                again.Dispose();
                throw new PdfFontFormatException("The font file is not as long as when it was registered.");
            }

            return again;
        }
    }

    private void LoadFaces(string name, PdfFileSource font, Func<PdfFileSource> open, PdfFontOptions described)
    {
        var count = PdfFontProgram.CountFaces(font);
        var left = (long)guard.Bound(PdfLimit.FontLength);
        var read = 0;
        var isDrawn = false;

        for (var face = 0; face < Math.Max(count, 1); face++)
        {
            if (left <= 0)
            {
                Diagnostics.ReachLimit(
                    guard.Refusal(PdfLimit.FontLength, string.Empty).Code,
                    $"{name}: " + guard.Describe(PdfLimit.FontLength, $"The first {face} of the collection's {count} faces take as much to read as a font may; the others are left out."),
                    -1);
                break;
            }

            var place = count > 1 ? $"{name}, face {face + 1}" : name;
            var reports = new PdfDiagnostics();
            var program = default(PdfFontProgram);
            var told = default(PdfDiagnosticCode?);

            try
            {
                program = PdfFontProgram.Open(font, guard, reports, face);

                if (program.IsCutByGuard)
                {
                    // Nothing is wrong with the font: it is left out, as one whose license forbids embedding is, for another to draw the text.
                    isDrawn = true;
                    told = PdfDiagnosticCode.LimitFontLength;
                    Diagnostics.ReachLimit(
                        PdfDiagnosticCode.LimitFontLength,
                        $"{place}: " + guard.Describe(
                            PdfLimit.FontLength,
                            $"What the font places and measures its glyphs by does not lie within the first {PdfLimitGuard.FormatLength(guard.Bound(PdfLimit.FontLength))} of its source; it is left out."),
                        -1);
                }
                else if (program is { HasOutlines: true, GlyphCount: > 0 } && (program.Cff is not null || program.Glyphs is not null))
                {
                    // One whose outlines do not read is not registered: nothing could be drawn with it.
                    isDrawn = true;

                    // Read now for what is wrong with the advances to be reported now.
                    _ = program.AdvanceOf(0);
                    Register(place, new RegisteredFont(program.ReadFace().DescribedBy(described), open, face), reports);
                }

                read++;
            }
            catch (PdfFontFormatException exception) when (read > 0 || face < count - 1)
            {
                Skip(place, exception);
            }
            catch (PdfLimitExceededException exception) when (read > 0 || face < count - 1)
            {
                // The program told that it reads on within the bound, before it found nothing of the face there.
                told = exception.Code;
                Diagnostics.ReachLimit(exception.Code, $"{place}: {exception.Message}", -1);
            }

            left -= Math.Max(program?.Cost ?? 0, LeastPerFace);

            Report(place, reports.Where(report => report.Code != told));
        }

        if (!isDrawn)
        {
            throw new PdfFontFormatException("The font holds no outlines the library draws.");
        }
    }

    /// <summary>Determines whether a font states that its license forbids embedding it, or its outlines.</summary>
    internal static bool ForbidsEmbedding(PdfFontFace face) => face.Permissions is { Embedding: PdfFontEmbedding.Restricted } or { AllowsOutlines: false };

    private void Register(string name, RegisteredFont font, PdfDiagnostics reports)
    {
        if (ForbidsEmbedding(font.Face))
        {
            if (!options.EmbedRestrictedFonts)
            {
                reports.Warn(PdfDiagnosticCode.FontProgramEmbeddingRestricted, "The font's license, as the font states it, forbids embedding it; it is left out.");
                return;
            }

            reports.Record(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.FontProgramEmbeddingRestricted,
                "The font's license, as the font states it, forbids embedding it; it is registered, as the options ask.");
        }

        if (Fonts.Add(font) is { } first)
        {
            reports.Record(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.FontRegistryDuplicateFace,
                $"The face has the family, the weight, the width and the slope of '{first.Face.Family}' {first.Face.StyleName}, registered before it, which is chosen for them.");
        }
    }

    private void Skip(string name, Exception exception) =>
        Diagnostics.RecordWarning(PdfDiagnosticCode.FontRegistryFileSkipped, $"{name}: {exception.Message} It is left out.");

    /// <summary>Moves what was noticed of one font to the registry's, under its name.</summary>
    private void Report(string name, IEnumerable<PdfDiagnostic> reports)
    {
        foreach (var report in reports)
        {
            report.ReportOf(name, Diagnostics);
        }
    }
}
