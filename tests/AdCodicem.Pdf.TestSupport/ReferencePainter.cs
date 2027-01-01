using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// What a viewer paints of a content stream, some of whose marked content it hides: each operation that paints, with the graphics state it paints with and where its text
/// starts. An interpreter of its own, written from ISO 32000-1, clauses 8 and 9, and none of the library's but the reader of tokens, to hold the
/// editor of content to.
/// </summary>
/// <remarks>
/// The graphics state is every operator that set it, in order, those of hidden sections among them, as a viewer executes them: two contents
/// that paint alike have executed the same. Text is placed by the matrices, as numbers.
/// </remarks>
public sealed class ReferencePainter
{
    private readonly Func<string, string, SectionShown> _sections;
    private readonly Func<string, bool> _draws;
    private readonly Func<string, FontModel?> _fonts;
    private readonly Stack<State> _saved = new();
    private readonly List<(bool Hides, string? Shown)> _marks = [];
    private readonly StringBuilder _path = new();
    private State _state = new("", 0, 0, 1, 0, null, 0);
    private double[] _line = [1, 0, 0, 1, 0, 0];
    private double[] _text = [1, 0, 0, 1, 0, 0];
    private bool _clips;

    private ReferencePainter(Func<string, string, SectionShown> sections, Func<string, bool> draws, Func<string, FontModel?> fonts) =>
        (_sections, _draws, _fonts) = (sections, draws, fonts);

    /// <summary>What a viewer makes of a section.</summary>
    /// <param name="IsShown">Whether it shows it.</param>
    /// <param name="Name">The name its property list is to have; null where it is to be a section no more.</param>
    public readonly record struct SectionShown(bool IsShown, string? Name);

    /// <summary>A font: whether it writes down, how far a string's glyphs move for a size of 1, how many there are, and how many are the byte 32 alone.</summary>
    public sealed record FontModel(bool IsVertical, Func<byte[], (double Glyphs, long Characters, long Spaces)> Measure)
    {
        /// <summary>Gives a font of codes of <paramref name="length"/> bytes, each of which moves as <paramref name="advance"/> says.</summary>
        public static FontModel Of(int length, bool isVertical, Func<int, double> advance) => new(isVertical, bytes =>
        {
            var codes = bytes.Chunk(length).Select(code => code.Aggregate(0, (value, part) => (value << 8) | part)).ToList();
            return (codes.Sum(advance), codes.Count, length == 1 ? codes.Count(code => code == 32) : 0);
        });
    }

    /// <summary>An operation that paints.</summary>
    /// <param name="What">The operation, the sections it is in, and the state it paints with.</param>
    /// <param name="Text">The matrix its text starts at, or null where it shows none.</param>
    public sealed record Painted(string What, double[]? Text);

    private readonly record struct State(string Set, double Character, double Word, double Scale, double Leading, FontModel? Font, double Size);

    /// <summary>Gets what was painted.</summary>
    public List<Painted> Operations { get; } = [];

    /// <summary>Gets the state it ends with, and how many it leaves saved.</summary>
    public string End => string.Create(CultureInfo.InvariantCulture, $"{_state.Set} saved {_saved.Count}");

    /// <summary>Paints <paramref name="content"/>.</summary>
    /// <param name="content">The content.</param>
    /// <param name="sections">What becomes of a section, by its tag and the name of its property list.</param>
    /// <param name="draws">Whether an XObject shows.</param>
    /// <param name="fonts">The fonts, by name.</param>
    public static ReferencePainter Paint(
        ReadOnlyMemory<byte> content, Func<string, string, SectionShown> sections, Func<string, bool> draws, Func<string, FontModel?> fonts)
    {
        var painter = new ReferencePainter(sections, draws, fonts);
        using var reader = new PdfContentReader(content, new PdfDiagnostics());

        while (reader.Read())
        {
            if (reader.Operator.SequenceEqual("BI"u8))
            {
                painter.Shown(ContentLines.ImageLine(reader.ToDictionary(reader.Image), content.Span[reader.Image.DataStart..reader.Image.DataEnd]));
                continue;
            }

            var operands = new PdfObject[reader.Operands.Length];

            for (var i = 0; i < operands.Length; i++)
            {
                operands[i] = reader.ToObject(reader.Operands[i]);
            }

            painter.Do(Encoding.Latin1.GetString(reader.Operator), operands);
        }

        return painter;
    }

    private bool IsHidden => _marks.Exists(mark => mark.Hides);

    /// <summary>How many operands each operator that sets a state or builds a path takes at most: those a viewer passes over say nothing of what it paints.</summary>
    private static int? MostTaken(string name) => name switch
    {
        "h" or "W" or "W*" => 0,
        "w" or "J" or "j" or "M" or "ri" or "i" or "gs" or "g" or "G" or "cs" or "CS" or "Tc" or "Tw" or "Tz" or "TL" or "Tr" or "Ts" => 1,
        "m" or "l" or "d" or "Td" or "TD" or "Tf" or "d0" => 2,
        "rg" or "RG" => 3,
        "v" or "y" or "re" or "k" or "K" => 4,
        "c" or "cm" or "Tm" or "d1" => 6,
        "sc" or "SC" or "scn" or "SCN" => 33,
        _ => null,
    };

    private void Do(string name, PdfObject[] operands)
    {
        if (MostTaken(name) is { } most)
        {
            operands = [.. operands.TakeLast(most).Where(each => each.AsNumber() is not null || each is PdfName || (each is PdfArray && name == "d"))
                .Select(each => each is PdfArray dashes ? new PdfArray(dashes.Where(static dash => dash.AsNumber() is not null)) : each)];
        }

        var line = ContentLines.Line(name, operands);

        switch (name)
        {
            case "q":
                _saved.Push(_state);
                break;
            case "Q":
                _state = _saved.TryPop(out var saved) ? saved : _state;
                break;
            case "m" or "l" or "c" or "v" or "y" or "h" or "re":
                _path.Append(line).Append(';');
                break;
            case "W" or "W*":
                _clips = true;
                _path.Append(name).Append(';');
                break;
            case "n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*":
                if (name != "n")
                {
                    Shown($"{_path} {name}");
                }

                if (_clips)
                {
                    Set($"clip {_path}");
                }

                _path.Clear();
                _clips = false;
                break;
            case "BMC":
                _marks.Add((false, line));
                break;
            case "BDC" when operands is [.., PdfName tag, PdfName properties]:
                var shown = _sections(tag.Value, properties.Value);
                _marks.Add((!shown.IsShown, shown.Name is null ? null : ContentLines.Line(name, tag, PdfName.Get(shown.Name))));
                break;
            case "BDC":
                _marks.Add((false, line));
                break;
            case "EMC":
                if (_marks.Count > 0)
                {
                    _marks.RemoveAt(_marks.Count - 1);
                }

                break;
            case "Do":
                if (operands is not [.., PdfName drawn] || _draws(drawn.Value))
                {
                    Shown(line);
                }

                break;
            case "MP" or "DP":
                // It paints nothing, and stays where what is around it does.
                if (!IsHidden)
                {
                    Operations.Add(new Painted(Within(line), null));
                }

                break;
            case "BT":
                (_text, _line) = ([1, 0, 0, 1, 0, 0], [1, 0, 0, 1, 0, 0]);
                break;
            case "ET":
                (_text, _line) = ([1, 0, 0, 1, 0, 0], [1, 0, 0, 1, 0, 0]);
                break;
            case "Td" or "TD" when operands.Length >= 2 && Numbers(operands, 2) is { } move:
                if (name == "TD")
                {
                    _state = _state with { Leading = -move[1] };
                }

                Next(move[0], move[1]);
                break;
            case "Tm" when operands.Length >= 6 && Numbers(operands, 6) is { } matrix:
                (_text, _line) = (matrix, matrix);
                break;
            case "T*":
                Next(0, -_state.Leading);
                break;
            case "Tj" when operands is [.., var text]:
                Show(line, text);
                break;
            case "TJ" when operands is [.., var pieces]:
                Show(line, pieces);
                break;
            case "'":
                Next(0, -_state.Leading);
                Show(line, operands is [.., var next] ? next : PdfNull.Instance);
                break;
            case "\"":
                if (operands is [.., var word, var character, PdfString] && word.AsNumber() is { } w && character.AsNumber() is { } c)
                {
                    Set(ContentLines.Line("Tw", word));
                    Set(ContentLines.Line("Tc", character));
                    _state = _state with { Word = w, Character = c };
                }

                Next(0, -_state.Leading);
                Show(line, operands is [.., var spaced] ? spaced : PdfNull.Instance);
                break;
            case "Tc" when Numbers(operands, 1) is { } values:
                Set(line);
                _state = _state with { Character = values[0] };
                break;
            case "Tw" when Numbers(operands, 1) is { } values:
                Set(line);
                _state = _state with { Word = values[0] };
                break;
            case "Tz" when Numbers(operands, 1) is { } values:
                Set(line);
                _state = _state with { Scale = values[0] / 100 };
                break;
            case "TL" when Numbers(operands, 1) is { } values:
                Set(line);
                _state = _state with { Leading = values[0] };
                break;
            case "Tf" when operands is [.., PdfName font, var size] && size.AsNumber() is { } points:
                Set(line);
                _state = _state with { Font = _fonts(font.Value), Size = points };
                break;
            case "BX" or "EX" or "Tf" or "Tc" or "Tw" or "Tz" or "TL" or "Td" or "TD" or "Tm" or "Tj" or "TJ":
                break;
            case "cm" or "w" or "J" or "j" or "M" or "d" or "ri" or "i" or "gs" or "Tr" or "Ts" or "g" or "G" or "rg" or "RG" or "k" or "K" or "cs" or "CS"
                or "sc" or "SC" or "scn" or "SCN" or "d0" or "d1":
                Set(line);
                break;
            default:
                // A shading, or an operator no one knows, which a viewer that knows it may paint with.
                Shown(line);
                break;
        }
    }

    private void Set(string line) => _state = _state with { Set = _state.Set.Length + line.Length > 4096 ? Digest(_state.Set, line) : $"{_state.Set}{line};" };

    private static string Digest(string before, string line) => ContentLines.Digest([before, line]);

    private string Within(string line) => $"{string.Join('>', _marks.Select(mark => mark.Shown).Where(shown => shown is not null))}|{line}";

    private void Shown(string line, double[]? text = null)
    {
        if (!IsHidden)
        {
            Operations.Add(new Painted($"{Within(line)}|{_state.Set}", text));
        }
    }

    private void Next(double x, double y)
    {
        _line = Moved(_line, x, y);
        _text = _line;
    }

    private void Show(string line, PdfObject text)
    {
        // Text with no size, or no width, shows nothing: where is not to be told.
        Shown(line, _state.Size == 0 || _state.Scale == 0 ? null : _text);

        foreach (var piece in text is PdfArray pieces ? pieces.ToArray() : [text])
        {
            if (piece is PdfString characters)
            {
                Advance(characters.Bytes.ToArray());
            }
            else if (text is PdfArray && piece.AsNumber() is { } number)
            {
                Move(-number / 1000 * _state.Size);
            }
        }
    }

    private void Advance(byte[] bytes)
    {
        if (_state.Font is not { } font)
        {
            return;
        }

        var (glyphs, characters, spaces) = font.Measure(bytes);
        Move((glyphs * _state.Size) + (characters * _state.Character) + (spaces * _state.Word));
    }

    private void Move(double by) =>
        _text = _state.Font?.IsVertical == true ? Moved(_text, 0, by) : Moved(_text, by * _state.Scale, 0);

    private static double[] Moved(double[] matrix, double x, double y) =>
        [matrix[0], matrix[1], matrix[2], matrix[3], (x * matrix[0]) + (y * matrix[2]) + matrix[4], (x * matrix[1]) + (y * matrix[3]) + matrix[5]];

    private static double[]? Numbers(PdfObject[] operands, int count) =>
        operands.Length >= count && operands[^count..].All(operand => operand.AsNumber() is not null) ? [.. operands[^count..].Select(operand => operand.AsNumber()!.Value)] : null;
}
