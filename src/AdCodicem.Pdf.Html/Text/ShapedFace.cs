using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;
using HarfBuzzSharp;
using ShapingBuffer = HarfBuzzSharp.Buffer;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>A face HarfBuzz shapes with. It serves one thread, and releases what it holds of native memory when it is disposed of.</summary>
/// <remarks>
/// <para>
/// A font is hostile, and HarfBuzz is native code: it is given the tables of layout alone — <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c>, which it checks
/// before it follows an offset of them —, in a copy of their own. The glyph of a character, its advance and its box are the library's to read, so that a run advances by
/// what the document writes. A table that would have it work without end is not given (<see cref="LayoutWork"/>). Apple's own tables of layout (<c>morx</c>, <c>kerx</c>) are not given: a font that has these alone is drawn without.
/// </para>
/// <para>What HarfBuzz gives back is checked as what a file says is: the number of a glyph, how far it goes, and how many there are. A text whose glyphs are not believed is shaped again without the tables.</para>
/// </remarks>
internal sealed class ShapedFace : IDisposable
{
    /// <summary>How many ways of shaping HarfBuzz keeps for a face before it is asked to start again: it forgets none, and looks through them for each text.</summary>
    internal const int MostPlans = 256;

    /// <summary>How many glyphs a character is drawn by at most, in a text long enough: more than any writing needs. A font that gives more is drawn without its tables.</summary>
    internal const int MostGlyphsOfCharacter = 16;

    /// <summary>How many glyphs a text may have whatever its length: what the decompositions of a single character may give.</summary>
    internal const int MostGlyphsOfAny = 64;

    /// <summary>How far a glyph goes or is moved at most, in units of the face: more than sixty times the size of a letter in the finest face.</summary>
    private const int Farthest = 1 << 20;

    /// <summary>How many glyphs HarfBuzz compares in a call at most, near enough: less than half a second's. Only one that asks for more for the fewest characters goes past it.</summary>
    private const long WorkAtOnce = 1 << 26;

    /// <summary>How many boxes are kept from a text to the next.</summary>
    internal const int MostBoxes = 4096;

    /// <summary>The fewest characters shaped at once: some words, which the forms of letters need.</summary>
    private const int LeastShaped = 128;

    /// <summary>What a text may ask for, however long: a second or two's.</summary>
    private const long MostOfText = 1 << 28;

    /// <summary>How many tables <c>kern</c> may have: HarfBuzz goes through the text for each. The most found is eight.</summary>
    private const int MostKernTables = 64;

    /// <summary>How many operators may be run to find the boxes of the glyphs of a text: a quarter of a second's, more than four thousand ideographs take. The marks after are left where they fall.</summary>
    private const int MostBoxOperations = 1 << 20;

    /// <summary>What HarfBuzz asks a font, answered by the face: one for the process, since it holds nothing of any.</summary>
    private static readonly Lazy<FontFunctions> Functions = new(CreateFunctions);

    private readonly OpenedFont _opened;
    private readonly HashSet<(FontFeatures Features, byte Script, string Language, bool IsRightToLeft)> _plans = [];
    private readonly bool _isSound = true;

    /// <summary>What HarfBuzz holds of the face with its tables of layout, and without them: none before a text asks for it.</summary>
    private (Face Face, Font Font)? _full;
    private (Face Face, Font Font)? _plain;

    /// <summary>What went wrong while HarfBuzz was asking: an exception does not cross native code.</summary>
    private ExceptionDispatchInfo? _fault;

    private (double Scale, double Rise)? _superior;
    private (double Scale, double Rise)? _inferior;
    private readonly LookupWork _work = new(1);

    /// <summary>What counts while HarfBuzz works; null where nothing is counted. No font is spared: HarfBuzz may write a character as four by itself, where the font lacks it, and a walk is then sixteen times as long.</summary>
    private readonly LayoutWatch? _watch;

    /// <summary>The boxes of the glyphs asked for, what each took to find, and the last text that asked.</summary>
    private readonly Dictionary<int, (GlyphExtents? Extents, int Operations, int Call)> _boxes = new(SeededComparer.Instance);
    private int _call;
    private int _boxOperations;
    private readonly ShapingLimit _limit;

    /// <summary>Takes a face.</summary>
    /// <param name="face">The face.</param>
    /// <param name="opened">Its program, which is disposed of with this.</param>
    /// <param name="limit">What it may have HarfBuzz do.</param>
    public ShapedFace(PdfFontFace face, OpenedFont opened, ShapingLimit limit)
    {
        _limit = limit;
        Face = face;
        _opened = opened;

        if (limit.IsNone)
        {
            return;
        }

        // Its tables are all set aside where one asks for too much.
        var kern = _opened.Program.CopyOf(FontTag.Kern, most: 8).Span;
        long kernTables = kern.UInt16At(0) == 0 ? kern.UInt16At(2) : kern.UInt32At(4);
        ReadOnlySpan<LookupWork> works =
        [
            LayoutWork.Of(_opened.Program.CopyOf(FontTag.Gsub).Span, isPlacing: false, limit, out var substitutions),
            LayoutWork.Of(_opened.Program.CopyOf(FontTag.Gpos).Span, isPlacing: true, limit, out var placements),

            // HarfBuzz goes through the text once for each table kern has: their number is in the form of Microsoft, or in Apple's.
            new(kernTables, Subtables: kernTables),
        ];

        foreach (var work in works)
        {
            _isSound &= work.Compared <= limit.Of(LayoutWork.Most);
            _work += work with { Compared = Math.Min(work.Compared, limit.Of(LayoutWork.Most)) };
        }

        _isSound &= kernTables <= limit.Of(MostKernTables) && LayoutWork.AreMarkSetsSound(_opened.Program.CopyOf(FontTag.Gdef).Span, limit) && _work.Over(LeastShaped) <= MostFor(LeastShaped);

        while (_isSound && MostShaped > LeastShaped && _work.Over(MostShaped) > WorkAtOnce)
        {
            MostShaped /= 2;
        }

        var both = new LookupWork[Math.Max(substitutions.Length, placements.Length)];

        for (var i = 0; i < both.Length; i++)
        {
            both[i] = LookupWork.Max(substitutions.ElementAtOrDefault(i), placements.ElementAtOrDefault(i));
        }

        _watch = new LayoutWatch(both, _work);
    }

    /// <summary>Gets the face.</summary>
    public PdfFontFace Face { get; }

    /// <summary>Gets how many characters it shapes at once at most: fewer for a font whose tables ask for much, so that no call is long.</summary>
    public int MostShaped { get; } = TextShaper.MostShaped;

    /// <summary>Gets or sets when it was last asked for, in the count of who holds it.</summary>
    public long LastUse { get; set; }

    /// <summary>Gets how many ways of shaping HarfBuzz keeps for it.</summary>
    internal int PlanCount => _plans.Count;

    /// <summary>Gets how many boxes of glyphs are kept.</summary>
    internal int BoxCount => _boxes.Count;

    /// <summary>Takes a face, and disposes of its program where its tables can no longer be read.</summary>
    /// <param name="face">The face.</param>
    /// <param name="opened">Its program.</param>
    /// <param name="limit">What it may have HarfBuzz do.</param>
    /// <returns>The face.</returns>
    /// <exception cref="Diagnostics.PdfFontFormatException">The font's file no longer holds the font.</exception>
    /// <exception cref="IOException">The font's file can no longer be read.</exception>
    public static ShapedFace Of(PdfFontFace face, OpenedFont opened, ShapingLimit limit)
    {
        try
        {
            return new ShapedFace(face, opened, limit);
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>Gives a distance, no farther than a glyph goes.</summary>
    /// <param name="distance">The distance, in units of the face.</param>
    /// <returns>The distance, whole.</returns>
    public static int Bounded(double distance) => (int)Math.Round(Math.Clamp(distance, -Farthest, Farthest));

    /// <summary>Gives whether a text asks for too much at once for its characters that show nothing.</summary>
    /// <param name="length">How long it is.</param>
    /// <param name="ignorable">How many of its characters show nothing.</param>
    /// <returns>Whether it is to be cut.</returns>
    public bool IsTooMuch(int length, int ignorable) => _isSound && _work.Across(length, ignorable) > WorkAtOnce;

    /// <summary>Shapes a text.</summary>
    /// <param name="buffer">What HarfBuzz works in.</param>
    /// <param name="query">The text, of this face.</param>
    /// <returns>Its glyphs.</returns>
    /// <exception cref="Diagnostics.PdfFontFormatException">The font's file no longer holds the font.</exception>
    /// <exception cref="IOException">The font's file can no longer be read.</exception>
    public ShapedText Shape(ShapingBuffer buffer, ShapeQuery query)
    {
        if (!query.Settings.IsCapitalized)
        {
            return Shape(buffer, query, query.Text, query.Start, query.Length, places: []);
        }

        // Nothing around small capitals is joined to them.
        var capitals = ArrayPool<char>.Shared.Rent(Capitals.Longest * query.Length);
        var places = ArrayPool<int>.Shared.Rent(Capitals.Longest * query.Length);

        try
        {
            var count = Capitals.Write(query.Text.Slice(query.Start, query.Length), query.Settings.Language, capitals, places);

            return Shape(buffer, query, capitals.AsSpan(0, count), 0, count, places);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(capitals);
            ArrayPool<int>.Shared.Return(places);
        }
    }

    /// <summary>Gives the size and the place of the superior or the inferior characters its others imitate, as the font says they are.</summary>
    /// <param name="isSuperior">Which.</param>
    /// <returns>The size, to that of the text, and how far over the baseline they are, to it too.</returns>
    public (double Scale, double Rise) PositionOf(bool isSuperior) => isSuperior ? _superior ??= ReadPosition(true) : _inferior ??= ReadPosition(false);

    private (double Scale, double Rise) ReadPosition(bool isSuperior)
    {
        // OS/2: ySubscriptYSize, ySubscriptYOffset, then the same of a superscript, 8 bytes on.
        var table = _opened.Program.CopyOf(FontTag.Os2, most: 26).Span;
        var at = isSuperior ? 20 : 12;

        if (table.Length == 26)
        {
            var scale = BinaryPrimitives.ReadInt16BigEndian(table[at..]) / (double)Face.UnitsPerEm;
            var rise = BinaryPrimitives.ReadInt16BigEndian(table[(at + 4)..]) / (double)Face.UnitsPerEm;

            if (scale is >= 0.25 and <= 1 && rise is >= 0 and <= 1)
            {
                return (scale, isSuperior ? rise : -rise);
            }
        }

        return isSuperior ? (0.65, 0.45) : (0.65, -0.15);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Renew();
        _opened.Dispose();
    }

    /// <summary>Gives how many glyphs may be compared for a text.</summary>
    private double MostFor(int length) => Math.Min(_limit.OfText(length), _limit.Of(MostOfText));

    private (Face Face, Font Font) Create(GetTableDelegate tables)
    {
        var face = new Face(tables) { UnitsPerEm = Face.UnitsPerEm, GlyphCount = Face.GlyphCount };
        var font = new Font(face);
        font.SetScale(Face.UnitsPerEm, Face.UnitsPerEm);
        font.SetFontFunctions(Functions.Value, this);

        return (face, font);
    }

    /// <summary>Has HarfBuzz forget the ways of shaping it keeps, where the next would be one too many.</summary>
    private void CountPlan(ShapeSettings settings)
    {
        var plan = (settings.Features, settings.Script, settings.Language, settings.IsRightToLeft);

        if (_plans.Contains(plan))
        {
            return;
        }

        if (_plans.Count == MostPlans)
        {
            Renew();
        }

        _plans.Add(plan);
    }

    /// <summary>Has HarfBuzz forget what it keeps of the face.</summary>
    private void Renew()
    {
        _plans.Clear();

        foreach (var held in (ReadOnlySpan<(Face Face, Font Font)?>)[_full, _plain])
        {
            held?.Font.Dispose();
            held?.Face.Dispose();
        }

        (_full, _plain) = (null, null);
    }

    /// <summary>Shapes a text, its capitals written: three times as long as it was at most, which a font that walks over it may make too much of.</summary>
    private ShapedText Shape(ShapingBuffer buffer, ShapeQuery query, ReadOnlySpan<char> text, int start, int length, ReadOnlySpan<int> places)
    {
        var layout = !_isSound || _work.Over(length) > MostFor(length) ? LayoutUse.OverLimit : LayoutUse.Whole;

        if (layout == LayoutUse.Whole && Shape(buffer, query, text, start, length, places, ref layout) is { } shaped)
        {
            return shaped;
        }

        return Shape(buffer, query, text, start, length, places, ref layout)!;
    }

    /// <summary>Shapes a text with the tables of layout where <paramref name="layout"/> says they are used, and without otherwise; gives null, and says why in it, where they have to be set aside.</summary>
    private ShapedText? Shape(ShapingBuffer buffer, ShapeQuery query, ReadOnlySpan<char> text, int start, int length, ReadOnlySpan<int> places, ref LayoutUse layout)
    {
        var isPlain = layout != LayoutUse.Whole;
        var settings = query.Settings;
        CountPlan(settings);

        buffer.Reset();
        buffer.AddUtf16(text, start, length);
        buffer.Direction = settings.IsRightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        buffer.Script = (Script)FontFeature.TagOf(UnicodeScript.CodeOf(settings.Script));

        if (settings.Language.Length > 0)
        {
            buffer.Language = new Language(settings.Language);
        }

        _fault = null;
        _call++;
        _boxOperations = 0;

        if (_boxes.Count > MostBoxes)
        {
            _boxes.Clear();
        }

        var (_, font) = isPlain ? _plain ??= Create(static (_, _) => null) : _full ??= Create(CopyTable);
        var isStopped = false;

        if (isPlain || _watch is null)
        {
            font.Shape(buffer, settings.Features.ForShaper);
        }
        else
        {
            isStopped = !_watch.Shape(font, buffer, text.Slice(start, length), start, settings.Features.ForShaper, MostFor(length));
        }

        if (_fault is { } fault)
        {
            // It took the table that could not be read for one the font lacks, and would again.
            Renew();
            fault.Throw();
        }

        var drawn = query.Text.Slice(query.Start, query.Length).ToString();
        var infos = buffer.GetGlyphInfoSpan();
        var positions = buffer.GetGlyphPositionSpan();

        if (!isPlain && (isStopped || infos.Length > _limit.Of(MostGlyphsOfAny + ((long)MostGlyphsOfCharacter * length))))
        {
            layout = LayoutUse.OverLimit;
            return null;
        }

        if (!isPlain && infos.IsEmpty && CountIgnorable(drawn) < drawn.Length)
        {
            layout = LayoutUse.Unsound;
            return null;
        }

        if (layout == LayoutUse.Whole && _boxOperations > _limit.Of(MostBoxOperations))
        {
            layout = LayoutUse.OverLimit;
        }

        var glyphs = ArrayPool<PdfGlyph>.Shared.Rent(infos.Length);
        var joined = new bool[infos.Length];

        for (var i = 0; i < infos.Length; i++)
        {
            var (info, position) = (infos[i], positions[i]);
            var place = (int)info.Cluster - start;
            glyphs[i] = new PdfGlyph(
                info.Codepoint < (uint)Face.GlyphCount ? (int)info.Codepoint : 0,
                places.IsEmpty ? place : places[place],
                Bounded(position.XAdvance),
                Bounded(position.XOffset),
                Bounded(position.YOffset));
            joined[i] = (info.GlyphFlags & GlyphFlags.UnsafeToBreak) != 0;
        }

        var run = new PdfGlyphRun(Face, drawn, glyphs.AsSpan(0, infos.Length));
        ArrayPool<PdfGlyph>.Shared.Return(glyphs);

        return new ShapedText(run, joined, layout);
    }

    /// <summary>Counts the UTF-16 units of the characters of a text that show nothing.</summary>
    internal static int CountIgnorable(ReadOnlySpan<char> text)
    {
        var count = 0;

        for (var at = 0; at < text.Length;)
        {
            count += UnicodeText.IsIgnorable(UnicodeText.CodePointAt(text, at, out var length)) ? length : 0;
            at += length;
        }

        return count;
    }

    /// <summary>Gives the glyph of a character; that of the space for a tab and the end of a line, whose place the layout gives.</summary>
    private int GlyphOf(int codePoint) => _opened.Program.GlyphOf(codePoint == '\t' || (codePoint <= char.MaxValue && UnicodeText.IsLineBreak((char)codePoint)) ? ' ' : codePoint);

    /// <summary>Gives HarfBuzz a table of layout; null for any other, for one the font lacks.</summary>
    private Blob? CopyTable(Face face, Tag tag) =>
        (uint)tag is (FontTag.Gdef or FontTag.Gpos or FontTag.Gsub or FontTag.Kern) ? Answer(static (shaped, tag) => CopyOf(shaped._opened.Program.CopyOf(tag)), (uint)tag) : null;

    /// <summary>Copies a table to memory of its own, which HarfBuzz releases.</summary>
    private static Blob? CopyOf(ReadOnlyMemory<byte> table)
    {
        if (table.IsEmpty)
        {
            return null;
        }

        var bytes = MemoryMarshal.TryGetArray(table, out var held) ? held : new ArraySegment<byte>(table.ToArray());
        var copy = Marshal.AllocHGlobal(table.Length);
        Marshal.Copy(bytes.Array!, bytes.Offset, copy, bytes.Count);

        return new Blob(copy, table.Length, MemoryMode.ReadOnly, () => Marshal.FreeHGlobal(copy));
    }

    /// <summary>Gives the box of a glyph, for HarfBuzz; null where it has none, or where those of the text take too long to find. What is counted is the same whether one was kept or not: a text is drawn as it is whatever came before.</summary>
    private GlyphExtents? ExtentsOf(int glyph)
    {
        if (_boxOperations > _limit.Of(MostBoxOperations))
        {
            return null;
        }

        if (!_boxes.TryGetValue(glyph, out var held))
        {
            var box = _opened.Program.BoxOf(glyph, out var operations);
            held = (box is { } found ? new GlyphExtents { XBearing = Bounded(found.Left), YBearing = Bounded(found.Top), Width = Bounded(found.Width), Height = Bounded(-found.Height) } : null, operations, 0);
        }

        if (held.Call != _call)
        {
            _boxOperations += held.Operations;
            _boxes[glyph] = held with { Call = _call };
        }

        return held.Extents;
    }

    private static FontFunctions CreateFunctions()
    {
        var functions = new FontFunctions();
        functions.SetNominalGlyphDelegate(static (_, face, character, out glyph) =>
        {
            glyph = (uint)((ShapedFace)face).Answer(static (shaped, character) => shaped.GlyphOf((int)character), character);

            return glyph != 0;
        });
        functions.SetVariationGlyphDelegate(static (_, face, character, selector, out glyph) =>
        {
            glyph = (uint)((ShapedFace)face).Answer(static (shaped, pair) => shaped._opened.Program.GlyphOf((int)pair.character, (int)pair.selector), (character, selector));

            return glyph != 0;
        });
        functions.SetHorizontalGlyphAdvanceDelegate(static (_, face, glyph) => ((ShapedFace)face).Answer(static (shaped, glyph) => shaped._opened.Program.AdvanceOf((int)glyph), glyph));
        functions.SetGlyphExtentsDelegate(static (_, face, glyph, out extents) =>
        {
            // Asked for where a font has no table that places its marks, which then go by the boxes.
            var box = ((ShapedFace)face).Answer(static (shaped, glyph) => shaped.ExtentsOf((int)glyph), glyph);
            extents = box.GetValueOrDefault();

            return box is not null;
        });
        functions.MakeImmutable();

        return functions;
    }

    /// <summary>Answers HarfBuzz, with nothing where the font cannot be read: <see cref="Shape(ShapingBuffer, ShapeQuery)"/> then says why.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An exception that reaches native code ends the process; it is thrown again once out of it.")]
    private T? Answer<TQuestion, T>(Func<ShapedFace, TQuestion, T> answer, TQuestion question)
    {
        try
        {
            return answer(this, question);
        }
        catch (Exception exception)
        {
            _fault ??= ExceptionDispatchInfo.Capture(exception);

            return default;
        }
    }
}
