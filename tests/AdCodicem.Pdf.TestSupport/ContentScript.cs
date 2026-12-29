using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A content stream drawn from a seed: verbs of <see cref="PdfContentWriter"/> taken at random, those the graphics objects of
/// ISO 32000-2, figure 9, allow where they come written, the others refused — by a model of the figure of its own —, with
/// the operations each writes, as <see cref="ContentLines"/> says them.
/// </summary>
public sealed class ContentScript
{
    /// <summary>Numbers a content stream may meet: the integers, the reals and the edges of four decimals.</summary>
    private static readonly double[] Edges = [0, -0.0, 1, -1, 0.5, 1e-5, -1e-5, 0.0001, -0.0001, 1e9, -1e9, 123456.7891, 1e12, 0.1 + 0.2, 1 / 3d, 72 / 2540d, 1 / 12700d, 1e-11];

    private readonly Random _random;
    private readonly PdfContentWriter _writer;
    private readonly ArrayBufferWriter<byte> _output = new();
    private readonly List<string> _operations = [];
    private readonly List<string> _mistakes = [];
    private readonly Stack<State> _states = new();
    private readonly Dictionary<string, List<string>> _named = new(StringComparer.Ordinal);
    private readonly Stack<bool> _marks = new();
    private Place _place;
    private State _state;

    /// <summary>How many operations there are before an image may come.</summary>
    private int _nextImage;

    /// <summary>The resource named last, which has its name once the writer takes it.</summary>
    private (string? Prefix, string Resource) _naming;

    private ContentScript(int seed)
    {
        _random = new Random(seed);
        _writer = new PdfContentWriter(_output);
    }

    private enum Place
    {
        Page,
        Path,
        Clipping,
        Text,
    }

    /// <summary>What the graphics state in force has: a font, the color spaces of resources, a rendering mode that clips.</summary>
    private readonly record struct State(bool Font, bool Fill, bool Stroke, bool Clips);

    /// <summary>Gets the content written.</summary>
    public ReadOnlyMemory<byte> Content => _output.WrittenMemory;

    /// <summary>Gets the operations it holds, one a line, as they were asked for.</summary>
    public IReadOnlyList<string> Operations => _operations;

    /// <summary>Gets what the writer did otherwise than the model: a verb out of place that it took, or wrote something of.</summary>
    public IReadOnlyList<string> Mistakes => _mistakes;

    /// <summary>Gets the resources the content names.</summary>
    public PdfDictionary Resources { get; private set; } = new();

    /// <summary>Gets how many verbs were refused, as the model has it.</summary>
    public int Refused { get; private set; }

    /// <summary>Writes a content stream of <paramref name="verbs"/> verbs drawn from <paramref name="seed"/>, and closes what they leave open.</summary>
    public static ContentScript Run(int seed, int verbs)
    {
        var script = new ContentScript(seed);

        for (var i = 0; i < verbs; i++)
        {
            script.Next();
        }

        script.Close();
        return script;
    }

    private void Close()
    {
        if (_place is Place.Path or Place.Clipping)
        {
            Do(true, "n", writer => writer.EndPath());
            _place = Place.Page;
        }

        while (_marks.Count > 0 || _place == Place.Text || _states.Count > 0)
        {
            if (_marks.TryPeek(out var inText) && (inText || _place == Place.Page))
            {
                EndMark();
            }
            else if (_place == Place.Text)
            {
                EndText();
            }
            else
            {
                Restore();
            }
        }

        Resources = _writer.Finish();
    }

    private void Next()
    {
        var page = _place == Place.Page;
        var state = page || _place == Place.Text;
        var path = _place == Place.Path;
        var painted = path || _place == Place.Clipping;
        var text = _place == Place.Text;
        var (a, b, c, d, e, f) = (Number(), Number(), Number(), Number(), Number(), Number());
        var positive = Math.Abs(a);

        switch (_random.Next(56))
        {
            case 0:
                if (Do(page, "q", writer => writer.Save()))
                {
                    _states.Push(_state);
                }

                break;
            case 1:
                Restore();
                break;
            case 2:
                Do(page, MatrixLine("cm", a, b, c, d, e, f), writer => writer.Transform(a, b, c, d, e, f));
                break;
            case 3:
                Do(state, "w", writer => writer.SetLineWidth(positive), positive);
                break;
            case 4:
                Do(state, "J", writer => writer.SetLineCap(PdfLineCap.Round), 1);
                break;
            case 5:
                Do(state, "j", writer => writer.SetLineJoin(PdfLineJoin.Bevel), 2);
                break;
            case 6:
                Do(state, "M", writer => writer.SetMiterLimit(positive + 1), positive + 1);
                break;
            case 7:
                Do(state, ContentLines.Line("d", new PdfArray([Real(positive), Real(3)]), Real(2)), writer => writer.SetDash([positive, 3], 2));
                break;
            case 8:
                Do(state, "/" + Hex("Perceptual") + " ri", writer => writer.SetRenderingIntent(PdfRenderingIntent.Perceptual));
                break;
            case 9:
                var opacity = _random.Next(4) / 4d;
                Do(state, Named("GS", new PdfReal(opacity), "gs"), writer => writer.UseGraphicsState(new PdfGraphicsState { FillOpacity = (PdfOpacity)opacity }));
                break;
            case 10 or 11 or 12:
                Begin(Do(page || path, "m", writer => writer.MoveTo(a, b), a, b));
                break;
            case 13 or 14:
                Do(path, "l", writer => writer.LineTo(a, b), a, b);
                break;
            case 15:
                Do(path, "c", writer => writer.CurveTo(a, b, c, d, e, f), a, b, c, d, e, f);
                break;
            case 16:
                Do(path, "h", writer => writer.ClosePath());
                break;
            case 17:
                Begin(Do(page || path, "re", writer => writer.Rectangle(a, b, c, d), a, b, c, d));
                break;
            case 18:
                End(Do(painted, "S", writer => writer.Stroke()));
                break;
            case 19:
                End(Do(painted, "f", writer => writer.Fill()));
                break;
            case 20:
                End(Do(painted, "f*", writer => writer.FillEvenOdd()));
                break;
            case 21:
                End(Do(painted, "B", writer => writer.FillAndStroke()));
                break;
            case 22:
                End(Do(painted, "B*", writer => writer.FillEvenOddAndStroke()));
                break;
            case 23:
                End(Do(painted, "n", writer => writer.EndPath()));
                break;
            case 24:
                Clip(Do(path, "W", writer => writer.Clip()));
                break;
            case 25:
                Clip(Do(path, "W*", writer => writer.ClipEvenOdd()));
                break;
            case 26:
                Fill(Do(state, "g", writer => writer.SetFillColor(PdfColor.White), 1), false);
                break;
            case 27:
                Stroke(Do(state, "RG", writer => writer.SetStrokeColor(new PdfRgbColor(0.25, 0, 1)), 0.25, 0, 1), false);
                break;
            case 28:
                Fill(Do(state, "k", writer => writer.SetFillColor(new PdfCmykColor(0, 0.5, 1, 0.2)), 0, 0.5, 1, 0.2), false);
                break;
            case 29:
                Fill(Do(state, Named("CS", Resource(), "cs", out var space), writer => writer.SetFillColorSpace(space)), true);
                break;
            case 30:
                Stroke(Do(state, Named("CS", Resource(), "CS", out space), writer => writer.SetStrokeColorSpace(space)), true);
                break;
            case 31:
                Do(state && _state.Fill, "scn", writer => writer.SetFillComponents(a, b), a, b);
                break;
            case 32:
                Do(state && _state.Stroke, "SCN", writer => writer.SetStrokeComponents(c), c);
                break;
            case 33:
                Fill(Do(state, "/" + Hex("Pattern") + " cs\n" + Named("P", Resource(), "scn", out var pattern), writer => writer.SetFillPattern(pattern)), false);
                break;
            case 34:
                Stroke(Do(state, "/" + Hex("Pattern") + " CS\n" + Named("P", Resource(), "SCN", out pattern), writer => writer.SetStrokePattern(pattern)), false);
                break;
            case 35:
                Do(page, Named("Sh", Resource(), "sh", out var shading), writer => writer.DrawShading(shading));
                break;
            case 36:
                Do(page, Named("X", Resource(), "Do", out var form), writer => writer.DrawForm(new PdfFormReference(form)));
                break;
            case 37:
                Do(page, Named("X", Resource(), "Do", out var image), writer => writer.DrawImage(new PdfImageReference(image)));
                break;
            case 38:
                Image(page);
                break;
            case 39 or 40 or 41 or 42:
                if (Do(page, "BT", writer => writer.BeginText()))
                {
                    _place = Place.Text;
                }

                break;
            case 43:
                EndText();
                break;
            case 44 or 45:
                var line = Named("F", Resource(), string.Empty, out var font);
                _state = _state with { Font = Do(state, line + ContentLines.Line("Tf", Real(a)), writer => writer.SetFont(new PdfFontReference(font), a)) || _state.Font };
                break;
            case 46:
                Do(state, "Tc", writer => writer.SetCharacterSpacing(a), a);
                Do(state, "Tw", writer => writer.SetWordSpacing(b), b);
                break;
            case 47:
                Do(state, "Tz", writer => writer.SetHorizontalScaling(a), a);
                Do(state, "TL", writer => writer.SetLeading(b), b);
                break;
            case 48:
                var mode = _random.Next(8);

                if (Do(state && !(text && _state.Clips && mode < 4), "Tr", writer => writer.SetTextRenderingMode((PdfTextRenderingMode)mode), mode))
                {
                    _state = _state with { Clips = mode >= 4 };
                }

                Do(state, "Ts", writer => writer.SetTextRise(b), b);
                break;
            case 49:
                Do(text, "Td", writer => writer.MoveText(a, b), a, b);
                Do(text, "T*", writer => writer.NextLine());
                break;
            case 50:
                Do(text, MatrixLine("Tm", a, b, c, d, e, f), writer => writer.SetTextMatrix(a, b, c, d, e, f));
                break;
            case 51:
                var codes = Bytes();
                Do(text && _state.Font, ContentLines.Line("Tj", new PdfString(codes)), writer => writer.ShowText(codes));
                break;
            case 52:
                var glyphs = new ushort[] { 0, 0xFFFF, (ushort)_random.Next(0x10000) };
                byte[] pairs = [0, 0, 0xFF, 0xFF, (byte)(glyphs[2] >> 8), (byte)glyphs[2]];
                Do(text && _state.Font, ContentLines.Line("Tj", new PdfString(pairs)), writer => writer.ShowText(glyphs));
                break;
            case 53:
                codes = Bytes();
                PdfArray pieces = codes.Length == 0 ? new([Real(-250)]) : new([new PdfString(codes), Real(-250)]);
                Do(text && _state.Font, ContentLines.Line("TJ", pieces), writer => writer.ShowText(new PdfTextPiece(codes, -250), new PdfTextPiece(default)));
                break;
            case 54:
                Mark(state);
                break;
            default:
                EndMark();
                break;
        }
    }

    private void Image(bool page)
    {
        // qpdf, which reads these too, takes an EI for data where one of the ten tokens after it is none it knows, as another image's data is.
        if (page && _operations.Count < _nextImage)
        {
            return;
        }

        _nextImage = _operations.Count + 11;
        var data = Bytes();
        var parameters = new PdfDictionary();
        parameters.Set(PdfName.Get("W"), PdfInteger.Create(data.Length));
        parameters.Set(PdfName.Get("CS"), PdfName.Get("G"));
        var entries = new PdfDictionary();
        entries.Set(PdfName.Get("Width"), PdfInteger.Create(data.Length));
        entries.Set(PdfName.Get("ColorSpace"), PdfName.Get("DeviceGray"));
        entries.Set(PdfName.Length, PdfInteger.Create(data.Length));
        Do(page, ContentLines.ImageLine(entries, data), writer => writer.DrawInlineImage(parameters, data));
    }

    private void Mark(bool state)
    {
        var tag = PdfName.Get("Spa n");
        var properties = new PdfDictionary();
        properties.Set(PdfName.Get("ActualText"), new PdfString(Bytes()));
        properties.Set(PdfName.Get("MCID"), PdfInteger.Create(_random.Next()));

        var began = _random.Next(5) switch
        {
            0 => Do(state, ContentLines.Line("BMC", tag), writer => writer.BeginMarkedContent(tag)),
            1 => Do(state, ContentLines.Line("BDC", tag, properties), writer => writer.BeginMarkedContent(tag, properties)),
            2 => Do(state, ContentLines.Line(string.Empty, tag) + Named("MC", Resource(), "BDC", out var list), writer => writer.BeginMarkedContent(tag, list)),
            3 => Do(state, ContentLines.Line("MP", tag), writer => writer.MarkPoint(tag)) && false,
            _ => Do(state, ContentLines.Line("DP", tag, properties), writer => writer.MarkPoint(tag, properties)) && false,
        };

        if (began)
        {
            _marks.Push(_place == Place.Text);
        }
    }

    private void EndMark()
    {
        var allowed = _marks.TryPeek(out var inText) && _place == (inText ? Place.Text : Place.Page);

        if (Do(allowed, "EMC", writer => writer.EndMarkedContent()))
        {
            _marks.Pop();
        }
    }

    private void EndText()
    {
        if (Do(_place == Place.Text && !(_marks.TryPeek(out var inText) && inText), "ET", writer => writer.EndText()))
        {
            _place = Place.Page;
        }
    }

    private void Restore()
    {
        if (Do(_place == Place.Page && _states.Count > 0, "Q", writer => writer.Restore()))
        {
            _state = _states.Pop();
        }
    }

    private void Fill(bool done, bool space) => _state = done ? _state with { Fill = space } : _state;

    private void Stroke(bool done, bool space) => _state = done ? _state with { Stroke = space } : _state;

    private void Begin(bool begun) => _place = begun ? Place.Path : _place;

    private void Clip(bool clipped) => _place = clipped ? Place.Clipping : _place;

    private void End(bool ended) => _place = ended ? Place.Page : _place;

    private bool Do(bool allowed, string operation, Action<PdfContentWriter> verb, params double[] operands) =>
        Do(allowed, ContentLines.Line(operation, [.. operands.Select(Real)]), verb);

    /// <summary>Says a verb, and holds the writer to writing it where the model allows it, and to refusing it, nothing written, where it does not.</summary>
    private bool Do(bool allowed, string lines, Action<PdfContentWriter> verb)
    {
        var before = _output.WrittenCount;

        try
        {
            verb(_writer);
        }
        catch (InvalidOperationException) when (!allowed)
        {
            Refused++;
            _naming = default;

            if (_output.WrittenCount != before)
            {
                _mistakes.Add($"{lines} was refused in {_place}, and written in part");
            }

            return false;
        }

        if (!allowed)
        {
            _mistakes.Add($"{lines} was taken in {_place}");
            return false;
        }

        _operations.AddRange(lines.Split('\n'));

        if (_named.TryGetValue(_naming.Prefix ?? string.Empty, out var known) && !known.Contains(_naming.Resource))
        {
            known.Add(_naming.Resource);
        }

        _naming = default;
        return true;
    }

    /// <summary>Gives the line of an operator that names a resource, by the name the first use of it gave.</summary>
    private string Named(string prefix, PdfObject resource, string operation)
    {
        if (!_named.TryGetValue(prefix, out var known))
        {
            _named.Add(prefix, known = []);
        }

        _naming = (prefix, resource.ToString()!);
        var at = known.IndexOf(_naming.Resource);
        return $"/{Hex(prefix + (at < 0 ? known.Count + 1 : at + 1))} {operation}";
    }

    private string Named(string prefix, PdfReference resource, string operation, out PdfReference same)
    {
        same = resource;
        return Named(prefix, resource, operation);
    }

    private PdfReference Resource() => new(new PdfObjectId(_random.Next(1, 4), 0));

    private byte[] Bytes()
    {
        var bytes = new byte[_random.Next(12)];
        _random.NextBytes(bytes);

        for (var i = 0; i < bytes.Length; i += 3)
        {
            bytes[i] = "()\\\r\nEI \0"u8[_random.Next(9)];
        }

        return bytes;
    }

    private double Number() => _random.Next(3) switch
    {
        0 => Edges[_random.Next(Edges.Length)],
        1 => _random.Next(-1000, 1000),
        _ => _random.Next(-10_000_000, 10_000_000) / 10_000d,
    };

    /// <summary>The number a value is written as: four decimals, and no negative zero.</summary>
    private static PdfReal Real(double value) => Rounded(value, 4);

    /// <summary>A matrix, whose first four elements have ten decimals, below a magnitude where four are as precise.</summary>
    private static string MatrixLine(string operation, params double[] elements) =>
        ContentLines.Line(operation, [.. elements.Select((element, i) => Rounded(element, i < 4 && Math.Abs(element) < 1e5 ? 10 : 4))]);

    private static PdfReal Rounded(double value, int decimals) => new((double)decimal.Round((decimal)value, decimals, MidpointRounding.AwayFromZero) + 0.0);

    private static string Hex(string name) => Convert.ToHexStringLower(System.Text.Encoding.Latin1.GetBytes(name));
}
