using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>Goes through a text once, giving each of its clusters the face that draws it, as <see cref="IPdfFontRegistry.Resolve"/> says.</summary>
internal sealed class FontResolver
{
    /// <summary>How many characters <see cref="_found"/> holds at most: more than a text of any writing has.</summary>
    private const int MostFound = 8192;

    /// <summary>How far a sign that opens a text looks for the letters it goes with: some lines, past which nothing ties them.</summary>
    private const int MostAhead = 256;

    private readonly FontSet _fonts;
    private readonly PdfTextStyle _style;
    private ReadOnlyMemory<char> _text;

    /// <summary>The faces of the style's families, nearest to it, in order.</summary>
    private readonly List<RegisteredFont> _asked;

    /// <summary>The same of the families the options name for a script, once one is needed.</summary>
    private readonly List<RegisteredFont>?[] _ofScript = new List<RegisteredFont>?[UnicodeScript.Count];

    /// <summary>The same of every family registered, then every face, once one is needed.</summary>
    private List<RegisteredFont> Others => field ??= EachOnce(_fonts.Families.Select(Match).Concat(_fonts.Fonts));

    /// <summary>What was found among <see cref="Others"/> for the characters looked for there, the first of them: a text says few again and again.</summary>
    private readonly Dictionary<int, RegisteredFont?> _found = new(SeededComparer.Instance);

    private int _position;
    private RegisteredFont? _current;

    /// <summary>The script of the cluster read last, or -1, and whether its face is one the style does not ask for.</summary>
    private int _clusterScript;
    private bool _isFallback;

    /// <summary>
    /// The face of the last character that has a script to itself, and whether it is one of the style's families: a font of symbols is not
    /// fallen back on for an ordinary character.
    /// </summary>
    private (RegisteredFont Font, bool IsAsked)? _written;

    /// <summary>The script of that character.</summary>
    private int _script = UnicodeScript.Unknown;

    /// <summary>The same of the next such character, once one before it asks for it, and where it is; past the end of the text for none.</summary>
    private (RegisteredFont Font, bool IsAsked)? _ahead;
    private int _aheadScript = UnicodeScript.Unknown;
    private int _aheadAt = -1;

    /// <summary>What the cluster looked for composes into, once a face is asked for it: the same for every face.</summary>
    private readonly int[] _composed = new int[UnicodeComposition.Room];
    private int? _composedCount;

    /// <param name="fonts">The faces, one at least.</param>
    /// <param name="families">The style's families.</param>
    /// <param name="style">The style.</param>
    public FontResolver(FontSet fonts, PdfFamilyTextFont families, PdfTextStyle style)
    {
        (_fonts, _style) = (fonts, style);
        _asked = Match(families.Families);
    }

    /// <summary>Starts a text: nothing is kept of the one before but what its characters were found in.</summary>
    public void Begin(ReadOnlyMemory<char> text)
    {
        _text = text;
        _position = 0;
        (_current, _written, _ahead) = (null, null, null);
        (_script, _aheadScript, _aheadAt) = (UnicodeScript.Unknown, UnicodeScript.Unknown, -1);
    }

    /// <summary>Gets the face whose box shows a character that no face has: the first the style asks for, or the first of all.</summary>
    public RegisteredFont Primary => _asked.Count > 0 ? _asked[0] : _fonts.Fonts[0];

    /// <summary>Determines whether a face the style asks for has a character.</summary>
    public bool AsksForOneWith(int codePoint)
    {
        foreach (var font in _asked)
        {
            if (font.Face.Coverage.Covers(codePoint))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives the next cluster of the text; false once it is over.</summary>
    public bool TryRead(out FontCluster cluster)
    {
        var start = _position;

        while (_position < _text.Length)
        {
            var at = _position;
            var kind = Next(out var length);
            _position += length;

            // What shows nothing goes with what comes before it, and with what comes after where the text opens with it.
            if (kind != FontClusterKind.Nothing || _current is not null)
            {
                (_clusterScript, _isFallback) = (-1, false);
                kind = kind == FontClusterKind.Nothing ? kind : Choose(kind, _text.Span.Slice(at, length));
                cluster = new FontCluster(start, _position - start, kind == FontClusterKind.Missing ? Primary : _current!, kind, _clusterScript, _isFallback);
                return true;
            }
        }

        // A text of nothing that shows is one run all the same.
        cluster = start < _position ? new FontCluster(start, _position - start, Primary, FontClusterKind.Nothing) : default;
        return start < _position;
    }

    /// <summary>Gives how many characters the next cluster is, and what it is before a face is chosen for it.</summary>
    private FontClusterKind Next(out int length)
    {
        var text = _text.Span[_position..];
        var character = text[0];

        if (UnicodeText.IsLineBreak(character) || character == '\t')
        {
            length = character == '\r' && text.Length > 1 && text[1] == '\n' ? 2 : 1;
            return FontClusterKind.Space;
        }

        // No character under U+0300 joins the one before it, but for the soft hyphen, which shows nothing.
        length = character < '\u0300' && (text.Length == 1 || text[1] < '\u0300') ? 1 : StringInfo.GetNextTextElementLength(text);

        if (character == ' ' && length == 1)
        {
            return FontClusterKind.Space;
        }

        for (var at = 0; at < length;)
        {
            var codePoint = UnicodeText.CodePointAt(text, at, out var taken);

            if (!UnicodeText.IsIgnorable(codePoint))
            {
                return FontClusterKind.Glyphs;
            }

            at += taken;
        }

        return FontClusterKind.Nothing;
    }

    /// <summary>Chooses the face of a cluster, which becomes the current one; gives what draws the cluster in it.</summary>
    private FontClusterKind Choose(FontClusterKind kind, ReadOnlySpan<char> cluster)
    {
        ReadOnlySpan<char> drawn = kind == FontClusterKind.Space ? " " : cluster;
        var script = ScriptOf(drawn, out var shared);
        _composedCount = null;
        var (font, isAsked) = script >= 0 ? FindWritten(script, drawn) : FindShared(shared, drawn);
        _current = font ?? Primary;

        // A character that stays with the writing before or after it is no fallback where a font asked for has it.
        _clusterScript = script;
        _isFallback = font is not null && !isAsked && !_asked.Contains(font) && (script >= 0 || Find(_asked, drawn, isAsked: true) is null);

        if (script >= 0)
        {
            _script = script;
            _written = font is null ? (Primary, _asked.Count > 0) : (font, isAsked);
        }

        return font is null ? FontClusterKind.Missing : KindIn(font, kind, cluster);
    }

    /// <summary>Finds a face for a cluster of a script.</summary>
    private (RegisteredFont? Font, bool IsAsked) FindWritten(int script, ReadOnlySpan<char> cluster) =>
        Find(_asked, cluster, isAsked: true) is { } asked ? (asked, true) : (Find(OfScript(script), cluster) ?? FindAnywhere(cluster, script), false);

    /// <summary>Finds a face for a cluster of no script: it stays with the writing before it, and else goes with the one after it.</summary>
    private (RegisteredFont? Font, bool IsAsked) FindShared(ReadOnlySpan<byte> shared, ReadOnlySpan<char> cluster)
    {
        if (_written is { } written && Covers(written.Font, written.IsAsked, cluster))
        {
            return written;
        }

        if (Find(_asked, cluster, isAsked: true) is { } asked)
        {
            return (asked, true);
        }

        var script = _script;

        // What opens a text, or is not of the script before it, as the brackets of East Asian writing after a Latin word.
        if (_written is null || (!shared.IsEmpty && !shared.Contains((byte)_script)))
        {
            LookAhead();
            script = _aheadScript;

            if (_ahead is { } ahead && Covers(ahead.Font, ahead.IsAsked, cluster))
            {
                return ahead;
            }
        }

        // A character several scripts share, and no other, is looked for as one of the text's script where that is one of them.
        if ((shared.IsEmpty || shared.Contains((byte)script)) && Find(OfScript(script), cluster) is { } same)
        {
            return (same, false);
        }

        foreach (var other in shared)
        {
            if (other != script && Find(OfScript(other), cluster) is { } font)
            {
                return (font, false);
            }
        }

        return (FindAnywhere(cluster, UnicodeScript.Common), false);
    }

    /// <summary>
    /// Finds the face of the next character that has a script to itself, once for all that is before it, and not past
    /// <see cref="MostAhead"/> characters, so that a text is read twice at most however many times what is left of it is drawn on.
    /// </summary>
    private void LookAhead()
    {
        if (_aheadAt >= _position)
        {
            return;
        }

        var end = Math.Min(_text.Length, _position + MostAhead);
        (_ahead, _aheadScript, _aheadAt) = (null, UnicodeScript.Unknown, end);

        var text = _text.Span;

        for (var at = _position; at < end;)
        {
            var codePoint = UnicodeText.CodePointAt(text, at, out var length);
            var script = UnicodeScript.Of(codePoint);

            if (IsWritten(script))
            {
                _composedCount = null;
                var (font, isAsked) = FindWritten(script, text.Slice(at, StringInfo.GetNextTextElementLength(text[at..])));
                (_ahead, _aheadScript, _aheadAt) = (font is null ? null : (font, isAsked), script, at);

                // The cluster that looked ahead goes on.
                _composedCount = null;
                break;
            }

            at += length;
        }
    }

    private RegisteredFont? FindAnywhere(ReadOnlySpan<char> cluster, int script)
    {
        var codePoint = UnicodeText.CodePointAt(cluster, 0, out var length);

        if (length < cluster.Length)
        {
            return Find(Others, cluster) ?? FindApart(cluster, script);
        }

        if (!_found.TryGetValue(codePoint, out var font))
        {
            font = Find(Others, cluster) ?? FindApart(cluster, script);

            if (_found.Count < MostFound)
            {
                _found.Add(codePoint, font);
            }
        }

        return font;
    }

    /// <summary>Finds a face that has a letter and its accents apart, where none has them whole: drawn without shaping, they show better so than as a box.</summary>
    private RegisteredFont? FindApart(ReadOnlySpan<char> cluster, int script)
    {
        Span<int> parts = stackalloc int[UnicodeComposition.Room];

        // A single character that is made of no others is asked of no face again.
        if (cluster.Length == 1 && UnicodeComposition.IsWhole(cluster[0]))
        {
            return null;
        }

        foreach (var fonts in (ReadOnlySpan<List<RegisteredFont>>)[_asked, OfScript(script), Others])
        {
            foreach (var font in fonts)
            {
                if ((ReferenceEquals(fonts, _asked) || !font.Face.IsSymbolic) && UnicodeComposition.TakeApart(cluster, font.Face.Coverage, parts) > 0)
                {
                    return font;
                }
            }
        }

        return null;
    }

    private RegisteredFont? Find(List<RegisteredFont> fonts, ReadOnlySpan<char> cluster, bool isAsked = false)
    {
        foreach (var font in fonts)
        {
            if (Covers(font, isAsked, cluster))
            {
                return font;
            }
        }

        return null;
    }

    /// <summary>Tells a white space the face has from one its space is drawn for.</summary>
    private static FontClusterKind KindIn(RegisteredFont font, FontClusterKind kind, ReadOnlySpan<char> cluster) =>
        cluster.Length == 1 && UnicodeText.IsWhiteSpace(cluster[0]) && !font.Face.Coverage.Covers(cluster[0]) ? FontClusterKind.WhiteSpace : kind;

    /// <summary>Tells whether a face draws every character of a cluster that shows something, as they are or composed.</summary>
    private bool Covers(RegisteredFont font, bool isAsked, ReadOnlySpan<char> cluster)
    {
        var coverage = font.Face.Coverage;

        for (var at = 0; at < cluster.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(cluster, at, out var length);
            at += length;

            if (!UnicodeText.IsIgnorable(codePoint) && !Allows(codePoint) && !(cluster.Length == 1 && UnicodeText.IsWhiteSpace(codePoint) && Allows(' ')))
            {
                _composedCount ??= Compose(cluster, _composed);
                return IsComposedFor(cluster, coverage, _composed.AsSpan(0, _composedCount.Value)) && (isAsked || !font.Face.IsSymbolic);
            }
        }

        return true;

        // A sign a font of symbols has for a letter is not that letter: only who asks for the font asks for its signs.
        bool Allows(int codePoint) => coverage.Covers(codePoint) && (isAsked || !font.Face.IsSymbolic || codePoint > byte.MaxValue);
    }

    /// <summary>
    /// Gives the characters to draw for a cluster in place of its own: those it composes into, where the face has them all and they are
    /// fewer, since a face draws a letter and its accent better as one glyph than as two; or where it lacks the cluster's own.
    /// </summary>
    /// <param name="cluster">The cluster.</param>
    /// <param name="coverage">What the face has.</param>
    /// <param name="composed">Where to write them: <see cref="UnicodeComposition.Room"/> code points.</param>
    /// <returns>How many there are; 0 where the cluster is drawn as it is, or not at all.</returns>
    internal static int ComposeFor(ReadOnlySpan<char> cluster, PdfFontCoverage coverage, Span<int> composed)
    {
        var count = Compose(cluster, composed);
        return IsComposedFor(cluster, coverage, composed[..count]) ? count : 0;
    }

    /// <summary>Gives how many characters a cluster composes into; 0 for none, or for more of them than any writing has.</summary>
    /// <remarks>No character under U+0340 is equal to another.</remarks>
    private static int Compose(ReadOnlySpan<char> cluster, Span<int> composed) =>
        cluster.Length == 1 && cluster[0] < '\u0340' ? 0 : Math.Max(0, UnicodeComposition.Compose(cluster, composed));

    private static bool IsComposedFor(ReadOnlySpan<char> cluster, PdfFontCoverage coverage, ReadOnlySpan<int> composed)
    {
        foreach (var codePoint in composed)
        {
            if (!coverage.Covers(codePoint))
            {
                return false;
            }
        }

        var (shown, lacks) = (0, false);

        for (var at = 0; at < cluster.Length && !composed.IsEmpty;)
        {
            var codePoint = UnicodeText.CodePointAt(cluster, at, out var length);
            at += length;

            if (UnicodeText.IsVariationSelector(codePoint) && !lacks)
            {
                // The way of drawing it asks for is of the characters as they are.
                return false;
            }

            if (!UnicodeText.IsIgnorable(codePoint))
            {
                shown++;
                lacks |= !coverage.Covers(codePoint);
            }
        }

        return !composed.IsEmpty && (lacks || composed.Length < shown);
    }

    /// <summary>Gives the script of a cluster, or -1 where every character of it is one several share.</summary>
    /// <param name="cluster">The cluster.</param>
    /// <param name="shared">Of a cluster of no script, those that share the first of its characters that Unicode lists some for.</param>
    private static int ScriptOf(ReadOnlySpan<char> cluster, out ReadOnlySpan<byte> shared)
    {
        shared = [];

        for (var at = 0; at < cluster.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(cluster, at, out var length);
            var script = UnicodeScript.Of(codePoint);
            at += length;

            if (IsWritten(script))
            {
                shared = [];
                return script;
            }

            shared = shared.IsEmpty ? UnicodeScript.SharedBy(codePoint) : shared;
        }

        return -1;
    }

    /// <summary>Tells a script from the marks of any, what several share, and what is no character or one a font gives its own meaning.</summary>
    private static bool IsWritten(int script) => script != UnicodeScript.Common && script != UnicodeScript.Inherited && script != UnicodeScript.Unknown;

    private List<RegisteredFont> OfScript(int script) => _ofScript[script] ??= _fonts.OfScript(script) is { } families ? Match(families) : [];

    private List<RegisteredFont> Match(IReadOnlyList<PdfFontFamily> names)
    {
        var families = new List<List<RegisteredFont>>(names.Count);

        foreach (var name in names)
        {
            _fonts.Find(name, families);
        }

        return families.ConvertAll(Match);
    }

    private static List<RegisteredFont> EachOnce(IEnumerable<RegisteredFont> fonts)
    {
        var taken = new HashSet<RegisteredFont>();
        var once = new List<RegisteredFont>();

        foreach (var font in fonts)
        {
            if (taken.Add(font))
            {
                once.Add(font);
            }
        }

        return once;
    }

    private RegisteredFont Match(List<RegisteredFont> family) => FontMatcher.Match(family, _style.Weight, _style.Width, _style.Slope);
}
