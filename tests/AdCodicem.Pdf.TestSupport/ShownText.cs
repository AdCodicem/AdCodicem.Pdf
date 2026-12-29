using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>What a page shows with the embedded fonts, read back from its operators and the fonts' own dictionaries, none of the code that wrote it.</summary>
/// <param name="Text">The characters, those of an <c>/ActualText</c> where one says them.</param>
/// <param name="Font">The name of the font, without its subset tag.</param>
/// <param name="X">Where the text object starts, once taken by the matrices around it.</param>
/// <param name="Y">Its baseline.</param>
/// <param name="End">Where it ends, by the widths the font declares.</param>
/// <param name="Mode">The rendering mode.</param>
/// <param name="Lean">How much the text matrix slants it.</param>
/// <param name="Codes">The codes shown.</param>
/// <param name="Moves">How far left it goes between two of them, in thousandths of the size, or right.</param>
public sealed partial record ShownText(string Text, string Font, double X, double Y, double End, int Mode, double Lean, IReadOnlyList<int> Codes, double[] Moves)
{
    /// <summary>How high it ends: <see cref="Y"/>, but in a text turned.</summary>
    public double EndY { get; init; }

    /// <summary>How large a point of its own is drawn.</summary>
    public double Scale { get; init; } = 1;

    /// <summary>Reads the text objects of a page, in their order.</summary>
    public static List<ShownText> Of(byte[] file, int page = 0)
    {
        using var document = new PdfReader().Open(file);
        var dictionary = document.Pages[(PdfPageIndex)page];
        return Of(((PdfStream)dictionary.Dictionary.Get(PdfName.Contents)!).Decode(), dictionary.Resources!);
    }

    /// <summary>Reads the text objects of a content stream and of the forms it draws, in their order.</summary>
    public static List<ShownText> Of(string content, PdfDictionary resources) => Of(Encoding.Latin1.GetBytes(content), resources);

    private static List<ShownText> Of(ReadOnlyMemory<byte> content, PdfDictionary resources, Matrix3x2D matrix = default)
    {
        matrix = matrix == default ? Matrix3x2D.Identity : matrix;
        var saved = new Stack<Matrix3x2D>();
        var fonts = resources.Get(PdfName.Font).AsDictionary();
        using var reader = new PdfContentReader(content, new PdfDiagnostics());
        var shown = new List<ShownText>();
        var said = new Stack<string?>();
        var (text, codes, moves) = (new StringBuilder(), new List<int>(), new List<double>());
        var font = default(EmbeddedFont);
        var (size, spacing, scale, mode, x, y, lean, position) = (0d, 0d, 1d, 0, 0d, 0d, 0d, 0d);

        while (reader.Read())
        {
            var operands = new PdfObject[reader.Operands.Length];

            for (var i = 0; i < operands.Length; i++)
            {
                operands[i] = reader.ToObject(reader.Operands[i]);
            }

            switch (Encoding.Latin1.GetString(reader.Operator))
            {
                case "q":
                    saved.Push(matrix);
                    break;
                case "Q":
                    matrix = saved.TryPop(out var before) ? before : matrix;
                    break;
                case "cm":
                    matrix = Matrix3x2D.Of(operands).Then(matrix);
                    break;
                case "Do" when resources.Get(PdfName.XObject).AsDictionary()!.Get((PdfName)operands[0]) is PdfStream form && form.Dictionary.Get(PdfName.Subtype) is PdfName { Value: "Form" }:
                    var own = form.Dictionary.Get(PdfName.Get("Matrix")).AsArray() is { } placed ? Matrix3x2D.Of([.. placed]) : Matrix3x2D.Identity;
                    shown.AddRange(Of(form.Decode(), form.Dictionary.Get(PdfName.Resources).AsDictionary() ?? new PdfDictionary(0), own.Then(matrix)));
                    break;
                case "Tf":
                    (font, size) = (EmbeddedFont.Of(fonts!.Get((PdfName)operands[0]).AsDictionary()!), Number(operands[1]));
                    break;
                case "Tc":
                    spacing = Number(operands[0]);
                    break;
                case "Tz":
                    scale = Number(operands[0]) / 100;
                    break;
                case "Tr":
                    mode = (int)Number(operands[0]);
                    break;
                case "BT":
                    (x, y, lean, position) = (0, 0, 0, 0);
                    codes = [];
                    moves.Clear();
                    break;
                case "Td":
                    (x, y) = (Number(operands[0]), Number(operands[1]));
                    break;
                case "Tm":
                    (lean, x, y) = (Number(operands[2]), Number(operands[4]), Number(operands[5]));
                    break;
                case "BDC":
                    var actual = operands[1].AsDictionary()?.Get(PdfName.Get("ActualText")) as PdfString;
                    said.Push(actual?.ToText());
                    text.Append(actual?.ToText());
                    break;
                case "BMC":
                    said.Push(null);
                    break;
                case "EMC":
                    said.Pop();
                    break;
                case "Tj":
                    Show((PdfString)operands[0]);
                    break;
                case "TJ":
                    foreach (var element in operands[0].AsArray()!)
                    {
                        if (element is PdfString characters)
                        {
                            Show(characters);
                        }
                        else
                        {
                            moves.Add(Number(element));
                            position -= Number(element) / 1000 * size * scale;
                        }
                    }

                    break;
                case "ET":
                    var (start, end) = (matrix.Apply(x, y), matrix.Apply(x + position, y));
                    shown.Add(new ShownText(text.ToString(), font!.Name, start.X, start.Y, end.X, mode, lean, codes, [.. moves])
                    {
                        EndY = end.Y,
                        Scale = Math.Sqrt(Math.Abs((matrix.A * matrix.D) - (matrix.B * matrix.C))),
                    });
                    text.Clear();
                    break;
            }
        }

        return shown;

        void Show(PdfString characters)
        {
            var bytes = characters.Bytes.Span;

            for (var i = 0; i < bytes.Length; i += 2)
            {
                var code = (bytes[i] << 8) | bytes[i + 1];
                codes.Add(code);
                position += ((font!.Widths.GetValueOrDefault(code, font.Missing) / 1000 * size) + spacing) * scale;

                if (said.All(characters => characters is null))
                {
                    text.Append(font.Characters.GetValueOrDefault(code, "\uFFFD"));
                }
            }
        }
    }

    private static double Number(PdfObject value) => value.AsNumber()!.Value;

    /// <summary>A matrix as content writes one, apart from the library's own.</summary>
    private readonly record struct Matrix3x2D(double A, double B, double C, double D, double E, double F)
    {
        public static Matrix3x2D Identity => new(1, 0, 0, 1, 0, 0);

        public static Matrix3x2D Of(ReadOnlySpan<PdfObject> values) =>
            new(Number(values[0]), Number(values[1]), Number(values[2]), Number(values[3]), Number(values[4]), Number(values[5]));

        public Matrix3x2D Then(Matrix3x2D next) => new(
            (A * next.A) + (B * next.C),
            (A * next.B) + (B * next.D),
            (C * next.A) + (D * next.C),
            (C * next.B) + (D * next.D),
            (E * next.A) + (F * next.C) + next.E,
            (E * next.B) + (F * next.D) + next.F);

        public (double X, double Y) Apply(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);
    }

    private sealed partial record EmbeddedFont(string Name, Dictionary<int, string> Characters, Dictionary<int, double> Widths, double Missing)
    {
        public static EmbeddedFont Of(PdfDictionary font)
        {
            var map = Encoding.Latin1.GetString(((PdfStream)font.Get(PdfName.Get("ToUnicode"))!).Decode().Span);
            var characters = new Dictionary<int, string>();

            foreach (Match entry in Single().Matches(map))
            {
                characters.Add(Code(entry.Groups[1].Value), Decoded(entry.Groups[2].Value));
            }

            foreach (Match entry in Range().Matches(map))
            {
                var (first, last, start) = (Code(entry.Groups[1].Value), Code(entry.Groups[2].Value), Decoded(entry.Groups[3].Value));

                for (var code = first; code <= last; code++)
                {
                    characters.Add(code, start[..^1] + (char)(start[^1] + code - first));
                }
            }

            var descendant = font.Get(PdfName.Get("DescendantFonts")).AsArray()![0].AsDictionary()!;
            var widths = new Dictionary<int, double>();
            var listed = descendant.Get(PdfName.Get("W")).AsArray();

            for (var i = 0; i < (listed?.Count ?? 0);)
            {
                var first = (int)Number(listed![i]);

                if (listed[i + 1].AsArray() is { } each)
                {
                    for (var j = 0; j < each.Count; j++)
                    {
                        widths.Add(first + j, Number(each[j]));
                    }

                    i += 2;
                    continue;
                }

                for (var code = first; code <= (int)Number(listed[i + 1]); code++)
                {
                    widths.Add(code, Number(listed[i + 2]));
                }

                i += 3;
            }

            var name = ((PdfName)font.Get(PdfName.Get("BaseFont"))!).Value;
            return new EmbeddedFont(name[(name.IndexOf('+', StringComparison.Ordinal) + 1)..], characters, widths, descendant.Get(PdfName.Get("DW"))?.AsNumber() ?? 1000);
        }

        private static int Code(string digits) => int.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        private static string Decoded(string digits) => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(digits));

        [GeneratedRegex(@"^<([0-9A-Fa-f]{4})> <([0-9A-Fa-f]+)>$", RegexOptions.Multiline)]
        private static partial Regex Single();

        [GeneratedRegex(@"^<([0-9A-Fa-f]{4})> <([0-9A-Fa-f]{4})> <([0-9A-Fa-f]+)>$", RegexOptions.Multiline)]
        private static partial Regex Range();
    }
}
