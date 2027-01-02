using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.Html.Style;
using ShapingBuffer = HarfBuzzSharp.Buffer;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Gives the glyphs of the texts of a document, from the computed styles of its elements. It serves one thread, and holds native memory until it is disposed of.</summary>
/// <param name="fonts">The fonts.</param>
/// <param name="limit">What a font may have HarfBuzz do.</param>
/// <param name="cache">The glyphs found again, under the same limit; one of its own when null.</param>
internal sealed class TextShaper(PdfFontRegistry fonts, ShapingLimit limit, ShapeCache? cache = null) : IDisposable
{
    /// <summary>How many characters are shaped at once at most, which bounds what HarfBuzz allocates: some pages without the end of a paragraph, or a change of font.</summary>
    internal const int MostShaped = 4096;

    /// <summary>How many faces are open at most, those asked for last: more than the text of a page needs.</summary>
    internal const int MostFaces = 32;

    /// <summary>How many styles and ways to choose a face are kept at most.</summary>
    internal const int MostStyles = 1024;
    internal const int MostResolvers = 32;

    /// <summary>How many characters beside a run its letters may look at to join: five, each of two units at most, as HarfBuzz keeps.</summary>
    private const int MostBeside = 10;

    /// <summary>What the size of small capitals is to that of the text, where capitals imitate them: as browsers have it.</summary>
    private const double SmallCapitalScale = 0.7;

    private readonly ShapeCache _cache = cache ?? new ShapeCache();
    private readonly ShapingBuffer _buffer = new();
    private readonly Dictionary<(StyleGroup Font, bool IsSpread), TextFont> _styles = [];
    private readonly Dictionary<PdfFamilyTextFont, FontResolver> _resolvers = [];
    private readonly Dictionary<PdfFontFace, ShapedFace> _faces = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PdfFontFace> _unsound = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PdfFontFace> _overLimit = new(ReferenceEqualityComparer.Instance);
    private long _uses;

    /// <summary>Gets the faces that drew a text without their tables of layout, which drew nothing for it: what the caller reports, under <see cref="Diagnostics.PdfDiagnosticCode.TextLayoutTablesIgnored"/>.</summary>
    public IReadOnlyCollection<PdfFontFace> Unsound => _unsound;

    /// <summary>Gets the faces that drew a text without their tables of layout, or without placing all its marks, for what they asked for: what the caller reports, under <see cref="Diagnostics.PdfDiagnosticCode.LimitShapingCost"/>.</summary>
    public IReadOnlyCollection<PdfFontFace> OverLimit => _overLimit;

    /// <summary>Gets how many faces are open.</summary>
    internal int OpenFaces => _faces.Count;

    /// <summary>Gets how many styles, and ways to choose a face, are kept.</summary>
    internal (int Styles, int Resolvers) Kept => (_styles.Count, _resolvers.Count);

    /// <summary>Gives the glyphs of a paragraph.</summary>
    /// <param name="text">Its text, in the order it is read.</param>
    /// <param name="levels">The level of each of its UTF-16 units (<see cref="BidiLevels"/>).</param>
    /// <param name="parts">What its elements say of it, in order, to its end. A change that is none of fonts does not part a ligature.</param>
    /// <param name="runs">Where they are added, in the order the text is read.</param>
    /// <param name="cancellationToken">What stops it, between two runs.</param>
    /// <exception cref="OperationCanceledException">It was stopped.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">A font's file no longer holds the font.</exception>
    /// <exception cref="IOException">A font's file can no longer be read.</exception>
    public void Shape(ReadOnlyMemory<char> text, ReadOnlySpan<byte> levels, ReadOnlySpan<TextPart> parts, List<TextRun> runs, CancellationToken cancellationToken = default) =>
        Shape(text, 0, levels, parts, runs, cancellationToken);

    /// <summary>Gives the glyphs of a part of a paragraph, whose first letters join none before it.</summary>
    /// <param name="text">The text of the paragraph, in the order it is read.</param>
    /// <param name="start">Where the part starts.</param>
    /// <param name="levels">The level of each of the UTF-16 units of the paragraph (<see cref="BidiLevels"/>).</param>
    /// <param name="parts">What its elements say of it, in order, from its start to its end.</param>
    /// <param name="runs">Where they are added, in the order the text is read.</param>
    /// <param name="cancellationToken">What stops it, between two runs.</param>
    /// <exception cref="OperationCanceledException">It was stopped.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">A font's file no longer holds the font.</exception>
    /// <exception cref="IOException">A font's file can no longer be read.</exception>
    public void Shape(ReadOnlyMemory<char> text, int start, ReadOnlySpan<byte> levels, ReadOnlySpan<TextPart> parts, List<TextRun> runs, CancellationToken cancellationToken = default)
    {
        var length = 0;

        foreach (var part in parts)
        {
            length += part.Length;
        }

        text = text[..(start + length)];

        // Those of the part alone: the text before it may be as long as a document.
        var scripts = ArrayPool<byte>.Shared.Rent(length);

        try
        {
            ScriptRuns.Find(text.Span[start..], scripts.AsSpan(0, length));
            var paragraph = new Paragraph(text.Span, levels[..text.Length], scripts.AsSpan(0, length), start, runs, cancellationToken);
            var (isolated, place) = (0, start);

            for (var part = 0; part < parts.Length;)
            {
                if (part == 0 || parts[part].Kind == TextPartKind.Isolated)
                {
                    // Up to what an isolate parts from it, which is looked for once for all that is before.
                    var from = parts[part].Kind == TextPartKind.Isolated ? start : 0;

                    do
                    {
                        place += parts[isolated++].Length;
                    }
                    while (isolated < parts.Length && parts[isolated].Kind != TextPartKind.Isolated);

                    paragraph = paragraph with { Joins = (from, isolated < parts.Length ? place : int.MaxValue) };
                }

                var (font, language, kind) = (FontOf(parts[part].Style), parts[part].Language, parts[part].Kind);
                var end = start + parts[part].Length;

                while (++part < parts.Length && kind != TextPartKind.Object && parts[part].Kind == TextPartKind.Joined && parts[part].Language == language && FontOf(parts[part].Style).Equals(font))
                {
                    end += parts[part].Length;
                }

                if (kind != TextPartKind.Object)
                {
                    ShapePart(paragraph, text, start, end, font, ShapingLanguage.Of(language));
                }

                start = end;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scripts);
        }
    }

    /// <summary>Gives a part of a run, whose glyphs at either end of a line are those of a text that ends there.</summary>
    /// <param name="text">The text of the paragraph.</param>
    /// <param name="run">The run.</param>
    /// <param name="start">Where the part starts in the text, within the run.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The part, shaped again where a ligature, a kerning or a joined letter was across an end of it (CSS Text 3, section 5.6).</returns>
    public TextRun Cut(ReadOnlySpan<char> text, TextRun run, int start, int end)
    {
        var shaped = run.Shaped;
        var part = shaped.IsSafeToBreakAt(start - run.Start) && shaped.IsSafeToBreakAt(end - run.Start)
            ? shaped.Slice(start - run.Start, end - start)
            : Spread(ShapeText(text, run.Joins, start, end, run.Settings), run.Size, run.LetterSpacing, run.WordSpacing);

        return run with { Start = start, Length = end - start, Shaped = part };
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var face in _faces.Values)
        {
            face.Dispose();
        }

        _faces.Clear();
        _buffer.Dispose();
    }

    /// <summary>Gives the font of a style.</summary>
    private TextFont FontOf(ComputedStyle style)
    {
        // Letters that a line is to spread are not in one glyph, no more than those set apart (CSS Text 4, section 7.5.1, leaves it to us).
        var group = (style[StyleGroupId.Font], style.Text is { TextJustify: Keyword.InterCharacter } and ({ TextAlign: Keyword.Justify } or { TextAlignLast: Keyword.Justify }));

        if (!_styles.TryGetValue(group, out var font))
        {
            if (_styles.Count == MostStyles)
            {
                _styles.Clear();
            }

            _styles.Add(group, font = TextFont.Of(style.Font, group.Item2));
        }

        return font;
    }

    private FontResolver ResolverOf(PdfFamilyTextFont family)
    {
        if (!_resolvers.TryGetValue(family, out var resolver))
        {
            if (_resolvers.Count == MostResolvers)
            {
                _resolvers.Clear();
            }

            _resolvers.Add(family, resolver = fonts.ResolverOf(family));
        }

        return resolver;
    }

    /// <summary>Parts a text where its face changes, then its level or its script.</summary>
    private void ShapePart(in Paragraph paragraph, ReadOnlyMemory<char> text, int start, int end, TextFont font, string language)
    {
        var resolver = ResolverOf(font.Family);
        resolver.Begin(MirroredIn(paragraph, text[start..end], start));
        var (from, face, isMissing, isFallback) = (start, default(RegisteredFont), false, false);

        while (resolver.TryRead(out var cluster))
        {
            // What shows nothing is drawn by what is before it.
            var isMissingToo = cluster.Kind == FontClusterKind.Missing || (cluster.Kind == FontClusterKind.Nothing && isMissing);

            // Nor does it, or a space the font before it draws, end what that font was found for.
            var isFallbackToo = cluster.IsFallback || (isFallback && (cluster.Kind == FontClusterKind.Nothing || text.Span[start + cluster.Start] is ' ' or '\u00A0'));

            if (face is not null && (cluster.Font != face || isMissingToo != isMissing || isFallbackToo != isFallback))
            {
                ShapeFace(paragraph, from, start + cluster.Start, new Look(font, face.Face, language, isMissing, isFallback));
                from = start + cluster.Start;
            }

            (face, isMissing, isFallback) = (cluster.Font, isMissingToo, isFallbackToo);
        }

        if (face is not null)
        {
            ShapeFace(paragraph, from, end, new Look(font, face.Face, language, isMissing, isFallback));
        }
    }

    /// <summary>Gives a text with the mirror image of each sign that has one and is read from right to left: a font is asked for the one that is drawn (UAX #9, L4). HarfBuzz is given the text as it is.</summary>
    private static ReadOnlyMemory<char> MirroredIn(in Paragraph paragraph, ReadOnlyMemory<char> text, int start)
    {
        var letters = text.Span;
        var levels = paragraph.Levels.Slice(start, letters.Length);
        var mirrored = default(char[]?);

        for (var at = levels.IndexOfAnyExcept((byte)0); (uint)at < (uint)letters.Length; at++)
        {
            if ((levels[at] & 1) != 0 && BidiPairs.MirrorOf(letters[at]) is var mirror && mirror != letters[at])
            {
                mirrored ??= text.ToArray();
                mirrored[at] = (char)mirror;
            }
        }

        return mirrored ?? text;
    }

    private void ShapeFace(in Paragraph paragraph, int start, int end, Look look)
    {
        var face = FaceOf(look.Face);

        for (var at = start; at < end;)
        {
            paragraph.CancellationToken.ThrowIfCancellationRequested();
            var (level, script) = (paragraph.Levels[at], paragraph.ScriptAt(at));
            var (next, ignorable, isFull) = (at, 0, false);

            while (next < end && !isFull && paragraph.Levels[next] == level && paragraph.ScriptAt(next) == script)
            {
                ignorable += Unicode.UnicodeText.IsIgnorable(Unicode.UnicodeText.CodePointAt(paragraph.Text, next, out var length)) ? length : 0;
                isFull = next > at && (next + length - at > face.MostShaped || face.IsTooMuch(next + length - at, ignorable));
                next += isFull ? 0 : length;
            }

            if (isFull)
            {
                next = at + CutOf(paragraph.Text[at..next]);
            }

            ShapeRun(paragraph, at, next, look);
            at = next;
        }
    }

    /// <summary>Gives where a text too long to be shaped at once is cut: after its last space, or else its last whole letter.</summary>
    private static int CutOf(ReadOnlySpan<char> text)
    {
        var space = text.LastIndexOf(' ') + 1;

        if (space > text.Length / 2)
        {
            return space;
        }

        var boundaries = default(GraphemeBoundaries);
        var cut = 0;

        for (var at = 0; at < text.Length;)
        {
            if (boundaries.StartsWith(Unicode.UnicodeText.CodePointAt(text, at, out var length)))
            {
                cut = at;
            }

            at += length;
        }

        // A letter of thousands of marks is cut between two of them.
        return cut > 0 ? cut : text.Length;
    }

    /// <summary>Chooses the forms of a text of one face, one level and one script, imitating those the face lacks.</summary>
    private void ShapeRun(in Paragraph paragraph, int start, int end, Look look)
    {
        var (font, face) = (look.Font, look.Face);
        var imitations = (FontMatcher.SynthesizesBold(face, font.Family.Weight) ? GlyphImitations.Bold : GlyphImitations.None)
            | (FontMatcher.SynthesizesOblique(face, font.Family.Slope) ? GlyphImitations.Oblique : GlyphImitations.None);
        var form = new Form(font.Features, font.Size, 0, imitations & font.Allowed);

        if (font.Position != Keyword.Normal && !look.IsMissing)
        {
            // All of a run or none of it: an exponent of two sizes reads worse than an imitated one (CSS Fonts 4, 6.5).
            if (HasForms(paragraph, start, end, look, font.PositionFeatures, static _ => true))
            {
                form = form with { Features = font.PositionFeatures };
            }
            else if (font.Allowed.HasFlag(GlyphImitations.Position))
            {
                var (scale, rise) = FaceOf(face).PositionOf(font.Position == Keyword.Super);
                form = form with { Size = font.Size * scale, Rise = font.Size * rise, Imitations = form.Imitations | GlyphImitations.Position };
            }
        }

        if (font.CapitalForm is { } capitals && !look.IsMissing)
        {
            ShapeCapitals(paragraph, start, end, look, form, capitals);
        }
        else
        {
            Add(paragraph, start, end, look, form);
        }
    }

    private void ShapeCapitals(in Paragraph paragraph, int start, int end, Look look, Form form, CapitalForm capitals)
    {
        for (var tried = capitals; tried is not null; tried = tried.Otherwise)
        {
            if ((!tried.ChangesLowercase || HasForms(paragraph, start, end, look, tried.Features, Capitals.Has))
                && (!tried.ChangesUppercase || HasForms(paragraph, start, end, look, tried.Features, char.IsUpper)))
            {
                Add(paragraph, start, end, look, form with { Features = form.Features.Equals(look.Font.Features) ? tried.Features : tried.Features.With(form.Features) });

                return;
            }
        }

        if (!look.Font.Allowed.HasFlag(GlyphImitations.SmallCapitals))
        {
            Add(paragraph, start, end, look, form);

            return;
        }

        var small = form with { Size = form.Size * SmallCapitalScale, Imitations = form.Imitations | GlyphImitations.SmallCapitals, IsCapitalized = true };

        for (var at = start; at < end;)
        {
            var isSmall = IsSmall(paragraph.Text[at]);
            var next = at + 1;

            // A mark is of the letter it is on.
            while (next < end && (IsSmall(paragraph.Text[next]) == isSmall || IsMark(paragraph.Text[next])))
            {
                next++;
            }

            Add(paragraph, at, next, look, isSmall ? small : form);
            at = next;
        }

        bool IsSmall(char letter) => (capitals.ChangesLowercase && Capitals.Has(letter, look.Language, look.Face)) || (capitals.ChangesUppercase && char.IsUpper(letter));

        static bool IsMark(char character) => char.GetUnicodeCategory(character) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark;
    }

    /// <summary>Gives whether a face has the forms some features ask for: each letter they are for is drawn otherwise than without them.</summary>
    private bool HasForms(in Paragraph paragraph, int start, int end, Look look, FontFeatures features, Func<char, bool> isFor)
    {
        var settings = SettingsOf(paragraph, start, look, features, isCapitalized: false);
        var (with, without) = (ShapeText(paragraph.Text, paragraph.Joins, start, end, settings).Run, ShapeText(paragraph.Text, paragraph.Joins, start, end, settings with { Features = look.Font.Features }).Run);

        var isAscending = with.Glyphs is [var first, .., var last] && first.Cluster <= last.Cluster;

        for (var (i, j) = (0, 0); i < with.Glyphs.Length; i++)
        {
            var (glyph, cluster) = (with.Glyphs[i].Id, with.Glyphs[i].Cluster);

            if (i > 0 && with.Glyphs[i - 1].Cluster == cluster)
            {
                continue;
            }

            // Both are in the same order; a cluster the other lacks is drawn otherwise.
            while (j < without.Glyphs.Length && without.Glyphs[j].Cluster != cluster && (without.Glyphs[j].Cluster < cluster) == isAscending)
            {
                j++;
            }

            if (isFor(with.Text[cluster]) && !char.IsWhiteSpace(with.Text[cluster]) && j < without.Glyphs.Length && without.Glyphs[j].Cluster == cluster && without.Glyphs[j].Id == glyph)
            {
                return false;
            }
        }

        return true;
    }

    private void Add(in Paragraph paragraph, int start, int end, Look look, Form form)
    {
        var settings = SettingsOf(paragraph, start, look, form.Features, form.IsCapitalized);
        var font = look.Font;

        // Letters that join are not set apart (CSS Text 4, 8.3).
        var letterSpacing = ScriptRuns.Joins(paragraph.ScriptAt(start)) ? 0 : font.LetterSpacing;

        var shaped = Spread(ShapeText(paragraph.Text, paragraph.Joins, start, end, settings), form.Size, letterSpacing, font.WordSpacing);
        paragraph.Runs.Add(new TextRun(start, end - start, paragraph.Levels[start], shaped, form.Size, form.Rise, letterSpacing, form.Imitations, look.IsMissing, look.IsFallback)
        {
            Settings = settings,
            WordSpacing = font.WordSpacing,
            Joins = paragraph.Joins,
        });
    }

    private static ShapedText Spread(ShapedText shaped, double size, double letterSpacing, double wordSpacing)
    {
        var toUnits = shaped.Run.Face.UnitsPerEm / size;

        return (wordSpacing != 0 || letterSpacing != 0) && size > 0 ? shaped.Spread(wordSpacing * toUnits, letterSpacing * toUnits) : shaped;
    }

    private static ShapeSettings SettingsOf(in Paragraph paragraph, int start, Look look, FontFeatures features, bool isCapitalized) =>
        new(look.Face, features, paragraph.ScriptAt(start), look.Language, (paragraph.Levels[start] & 1) != 0, isCapitalized);

    private ShapedText ShapeText(ReadOnlySpan<char> text, (int From, int To) joins, int start, int end, ShapeSettings settings)
    {
        var (first, last) = (start, end);

        if (ScriptRuns.Joins(settings.Script))
        {
            while (first > joins.From && start - first < MostBeside && !char.IsWhiteSpace(text[first - 1]))
            {
                first--;
            }

            while (last < Math.Min(text.Length, joins.To) && last - end < MostBeside && !char.IsWhiteSpace(text[last]))
            {
                last++;
            }
        }

        var query = new ShapeQuery(text[first..last], start - first, end - start) { Settings = settings };

        if (_cache.Find(query) is not { } shaped)
        {
            shaped = FaceOf(settings.Face).Shape(_buffer, query);
            _cache.Add(query, shaped);
        }

        switch (shaped.Layout)
        {
            case LayoutUse.OverLimit:
                _overLimit.Add(settings.Face);
                break;

            case LayoutUse.Unsound:
                _unsound.Add(settings.Face);
                break;
        }

        return shaped;
    }

    private ShapedFace FaceOf(PdfFontFace face)
    {
        if (!_faces.TryGetValue(face, out var shaped))
        {
            if (_faces.Count == MostFaces)
            {
                var oldest = _faces.Values.MinBy(static held => held.LastUse)!;
                _faces.Remove(oldest.Face);
                oldest.Dispose();
            }

            shaped = ShapedFace.Of(face, ((IFontProgramSource)fonts).Open(face), limit);
            _faces.Add(face, shaped);
        }

        shaped.LastUse = ++_uses;

        return shaped;
    }

    /// <summary>A paragraph, and what is known of each of its characters.</summary>
    private readonly ref struct Paragraph(ReadOnlySpan<char> text, ReadOnlySpan<byte> levels, ReadOnlySpan<byte> scripts, int shaped, List<TextRun> runs, CancellationToken cancellationToken)
    {
        private readonly ReadOnlySpan<byte> _scripts = scripts;
        private readonly int _shaped = shaped;

        public ReadOnlySpan<char> Text { get; } = text;

        public ReadOnlySpan<byte> Levels { get; } = levels;

        public List<TextRun> Runs { get; } = runs;

        /// <summary>Gives the script of a character that is shaped, which those before the part are not.</summary>
        public byte ScriptAt(int place) => _scripts[place - _shaped];

        public CancellationToken CancellationToken { get; } = cancellationToken;

        /// <summary>Gets where what the letters may join starts and ends.</summary>
        public (int From, int To) Joins { get; init; } = (0, int.MaxValue);
    }

    /// <summary>What the style and the fonts say of a text.</summary>
    private readonly record struct Look(TextFont Font, PdfFontFace Face, string Language, bool IsMissing, bool IsFallback);

    /// <summary>How a text is drawn with them.</summary>
    private readonly record struct Form(FontFeatures Features, double Size, double Rise, GlyphImitations Imitations, bool IsCapitalized = false);
}
