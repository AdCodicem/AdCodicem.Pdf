using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Specialized;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M08's third slice: a content stream written verb by verb — each operator's syntax, the numbers, the order of the graphics
/// objects of ISO 32000-2, figure 9, held —, reading back as what was asked.
/// </summary>
public class ContentWriterTests
{
    private static readonly PdfReference Five = new(new PdfObjectId(5, 0));
    private static readonly PdfReference Six = new(new PdfObjectId(6, 0));
    private static readonly PdfFormReference FiveForm = new(Five);
    private static readonly PdfImageReference FiveImage = new(Five);
    private static readonly PdfFontReference FiveFont = new(Five);
    private static readonly PdfImageReference SixImage = new(Six);
    private static readonly PdfFontReference SixFont = new(Six);
    private static readonly PdfName Span = PdfName.Get("Span");

    public static TheoryData<string, Action<PdfContentWriter>> Verbs => new()
    {
        { "q\nQ\n", writer => writer.Save().Restore() },
        { "1 0 0 -1 72.5 0 cm\n", writer => writer.Transform(1, 0, 0, -1, 72.5, 0) },
        { "0.5 w\n", writer => writer.SetLineWidth(0.5) },
        { "0 J\n1 J\n2 J\n", writer => writer.SetLineCap(PdfLineCap.Butt).SetLineCap(PdfLineCap.Round).SetLineCap(PdfLineCap.ProjectingSquare) },
        { "0 j\n1 j\n2 j\n", writer => writer.SetLineJoin(PdfLineJoin.Miter).SetLineJoin(PdfLineJoin.Round).SetLineJoin(PdfLineJoin.Bevel) },
        { "10 M\n", writer => writer.SetMiterLimit(10) },
        { "[]0 d\n[3 0.5]1 d\n", writer => writer.SetDash([]).SetDash([3, 0.5], 1) },
        {
            "/AbsoluteColorimetric ri\n/RelativeColorimetric ri\n/Saturation ri\n/Perceptual ri\n",
            writer => writer.SetRenderingIntent(PdfRenderingIntent.AbsoluteColorimetric).SetRenderingIntent(PdfRenderingIntent.RelativeColorimetric)
                .SetRenderingIntent(PdfRenderingIntent.Saturation).SetRenderingIntent(PdfRenderingIntent.Perceptual)
        },
        { "/GS1 gs\n", writer => writer.UseGraphicsState(new PdfGraphicsState { FillOpacity = (PdfOpacity)0.5 }) },
        { "0 0 m\n1 2 l\n1 2 3 4 5 6 c\nh\nS\n", writer => writer.MoveTo(0, 0).LineTo(1, 2).CurveTo(1, 2, 3, 4, 5, 6).ClosePath().Stroke() },
        { "0 0 1 2 re\nf\n", writer => writer.Rectangle(0, 0, 1, 2).Fill() },
        { "0 0 1 2 re\nf*\n", writer => writer.Rectangle(0, 0, 1, 2).FillEvenOdd() },
        { "0 0 1 2 re\nB\n", writer => writer.Rectangle(0, 0, 1, 2).FillAndStroke() },
        { "0 0 1 2 re\nB*\n", writer => writer.Rectangle(0, 0, 1, 2).FillEvenOddAndStroke() },
        { "0 0 1 2 re\nW\nn\n", writer => writer.Rectangle(0, 0, 1, 2).Clip().EndPath() },
        { "0 0 1 2 re\nW*\nn\n", writer => writer.Rectangle(0, 0, 1, 2).ClipEvenOdd().EndPath() },
        {
            "0.5 g\n1 0 0.25 rg\n0 0.1 0.2 1 k\n",
            writer => writer.SetFillColor(new PdfGrayColor(0.5)).SetFillColor(new PdfRgbColor(1, 0, 0.25)).SetFillColor(new PdfCmykColor(0, 0.1, 0.2, 1))
        },
        {
            "0 G\n1 0 0.25 RG\n0 0.1 0.2 1 K\n",
            writer => writer.SetStrokeColor(PdfColor.Black).SetStrokeColor(new PdfRgbColor(1, 0, 0.25)).SetStrokeColor(new PdfCmykColor(0, 0.1, 0.2, 1))
        },
        { "/CS1 cs\n0.5 scn\n", writer => writer.SetFillColorSpace(Five).SetFillComponents(0.5) },
        { "/CS1 CS\n0.5 1 SCN\n", writer => writer.SetStrokeColorSpace(Five).SetStrokeComponents(0.5, 1) },
        { "/Pattern cs\n/P1 scn\n/Pattern CS\n/P2 SCN\n", writer => writer.SetFillPattern(Five).SetStrokePattern(Six) },
        { "/Sh1 sh\n", writer => writer.DrawShading(Five) },
        { "/X1 Do\n/X2 Do\n/X1 Do\n", writer => writer.DrawForm(FiveForm).DrawImage(SixImage).DrawForm(FiveForm) },
        { "BI\n/W 2\n/F /AHx\n/L 3\nID 41>\nEI\n", writer => writer.DrawInlineImage(Entries("<< /W 2 /F /AHx >>"), "41>"u8) },
        { "BT\nET\n", writer => writer.BeginText().EndText() },
        { "/F1 12 Tf\n", writer => writer.SetFont(FiveFont, 12) },
        {
            "1 Tc\n2 Tw\n90 Tz\n14 TL\n3 Tr\n-2 Ts\n",
            writer => writer.SetCharacterSpacing(1).SetWordSpacing(2).SetHorizontalScaling(90).SetLeading(14).SetTextRenderingMode(PdfTextRenderingMode.Invisible).SetTextRise(-2)
        },
        { "BT\n1 2 Td\n1 0 0 1 3 4 Tm\nT*\nET\n", writer => writer.BeginText().MoveText(1, 2).SetTextMatrix(1, 0, 0, 1, 3, 4).NextLine().EndText() },
        { "/F1 1 Tf\nBT\n(a\\(b\\)\\\\\\r\n) Tj\nET\n", writer => writer.SetFont(FiveFont, 1).BeginText().ShowText("a(b)\\\r\n"u8).EndText() },
        { "/F1 1 Tf\nBT\n(\0\u0001\u00AB\u00CD) Tj\nET\n", writer => writer.SetFont(FiveFont, 1).BeginText().ShowText(new ushort[] { 1, 0xABCD }).EndText() },
        { "/F1 1 Tf\nBT\n(\\(\\)\\\\\\r\n\0) Tj\nET\n", writer => writer.SetFont(FiveFont, 1).BeginText().ShowText(new ushort[] { 0x2829, 0x5C0D, 0x0A00 }).EndText() },
        {
            $"/F1 1 Tf\nBT\n({string.Concat(Enumerable.Repeat("\u0001\\(", 700))}) Tj\nET\n",
            writer => writer.SetFont(FiveFont, 1).BeginText().ShowText([.. Enumerable.Repeat((ushort)0x0128, 700)]).EndText()
        },
        {
            "/F1 1 Tf\nBT\n[ 40(A) -120.5(V)] TJ\nET\n",
            writer => writer.SetFont(FiveFont, 1).BeginText().ShowText(new PdfTextPiece(default, 40), new PdfTextPiece("A"u8.ToArray(), -120.5), new PdfTextPiece("V"u8.ToArray())).EndText()
        },
        { "/Span BMC\nEMC\n/A#20b MP\n", writer => writer.BeginMarkedContent(Span).EndMarkedContent().MarkPoint(PdfName.Get("A b")) },
        { "/Span <</MCID 3>> BDC\nEMC\n/Span <</MCID 3>> DP\n", writer => writer.BeginMarkedContent(Span, Entries("<< /MCID 3 >>")).EndMarkedContent().MarkPoint(Span, Entries("<< /MCID 3 >>")) },
        { "/OC /MC1 DP\n", writer => writer.MarkPoint(PdfName.Get("OC"), Five) },
        { "BT\n7 Tr\n4 Tr\nET\n0 Tr\n", writer => writer.BeginText().SetTextRenderingMode(PdfTextRenderingMode.Clip).SetTextRenderingMode(PdfTextRenderingMode.FillAndClip).EndText().SetTextRenderingMode(PdfTextRenderingMode.Fill) },
        { "[0.0001]0 d\n", writer => writer.SetDash([0.00005]) },
        { "0 w\n[3 0]0 d\n", writer => writer.SetLineWidth(-0.0).SetDash([3, -0.0], -0.0) },
        { "/OC /MC1 BDC\nEMC\n", writer => writer.BeginMarkedContent(PdfName.Get("OC"), Five).EndMarkedContent() },
    };

    /// <summary>What the graphics objects do not allow, by what the call says it is.</summary>
    public static TheoryData<string, Action<PdfContentWriter>, Action<PdfContentWriter>> OutOfPlace()
    {
        var data = new TheoryData<string, Action<PdfContentWriter>, Action<PdfContentWriter>>();
        Action<PdfContentWriter> page = writer => { };
        Action<PdfContentWriter> path = writer => writer.MoveTo(0, 0);
        Action<PdfContentWriter> clipping = writer => writer.MoveTo(0, 0).Clip();
        Action<PdfContentWriter> text = writer => writer.SetFont(FiveFont, 1).BeginText();
        Action<PdfContentWriter> finished = writer => writer.Finish();

        // Outside any object alone.
        Action<PdfContentWriter>[] onPage =
        [
            writer => writer.Save(), writer => writer.Restore(), writer => writer.Transform(1, 0, 0, 1, 0, 0), writer => writer.DrawForm(FiveForm), writer => writer.DrawImage(FiveImage),
            writer => writer.DrawShading(Five), writer => writer.DrawInlineImage(new PdfDictionary(), default), writer => writer.BeginText(), writer => writer.Finish(),
        ];

        foreach (var verb in onPage)
        {
            data.Add("with a path open: a painting operator, or EndPath, ends it first.", path, verb);
            data.Add("on a path that clips: a painting operator, or EndPath, ends it first.", clipping, verb);
            data.Add("in a text object: EndText ends it first.", text, verb);
            data.Add("on content that is finished.", finished, verb);
        }

        // The state, and marked content: outside a path.
        Action<PdfContentWriter>[] state =
        [
            writer => writer.SetLineWidth(1), writer => writer.SetLineCap(PdfLineCap.Butt), writer => writer.SetLineJoin(PdfLineJoin.Miter), writer => writer.SetMiterLimit(1),
            writer => writer.SetDash([]), writer => writer.SetRenderingIntent(PdfRenderingIntent.Perceptual), writer => writer.UseGraphicsState(new PdfGraphicsState()),
            writer => writer.SetFillColor(PdfColor.Black), writer => writer.SetStrokeColor(PdfColor.Black), writer => writer.SetFillColorSpace(Five),
            writer => writer.SetStrokeColorSpace(Five), writer => writer.SetFillComponents(1), writer => writer.SetStrokeComponents(1), writer => writer.SetFillPattern(Five),
            writer => writer.SetStrokePattern(Five), writer => writer.SetFont(FiveFont, 1), writer => writer.SetCharacterSpacing(1), writer => writer.SetWordSpacing(1),
            writer => writer.SetHorizontalScaling(1), writer => writer.SetLeading(1), writer => writer.SetTextRenderingMode(PdfTextRenderingMode.Fill), writer => writer.SetTextRise(1),
            writer => writer.BeginMarkedContent(Span), writer => writer.BeginMarkedContent(Span, new PdfDictionary()), writer => writer.BeginMarkedContent(Span, Five),
            writer => writer.EndMarkedContent(), writer => writer.MarkPoint(Span), writer => writer.MarkPoint(Span, new PdfDictionary()), writer => writer.MarkPoint(Span, Five),
        ];

        foreach (var verb in state)
        {
            data.Add("with a path open: a painting operator, or EndPath, ends it first.", path, verb);
            data.Add("on a path that clips: a painting operator, or EndPath, ends it first.", clipping, verb);
            data.Add("on content that is finished.", finished, verb);
        }

        // A path's.
        Action<PdfContentWriter>[] construction =
        [
            writer => writer.LineTo(1, 1), writer => writer.CurveTo(1, 1, 1, 1, 1, 1), writer => writer.ClosePath(), writer => writer.Clip(), writer => writer.ClipEvenOdd(),
        ];
        Action<PdfContentWriter>[] painting =
        [
            writer => writer.Stroke(), writer => writer.Fill(), writer => writer.FillEvenOdd(), writer => writer.FillAndStroke(), writer => writer.FillEvenOddAndStroke(), writer => writer.EndPath(),
        ];

        foreach (var verb in construction.Concat(painting))
        {
            data.Add("with no path open: MoveTo or Rectangle begins one.", page, verb);
            data.Add("in a text object: EndText ends it first.", text, verb);
            data.Add("on content that is finished.", finished, verb);
        }

        foreach (var verb in construction)
        {
            data.Add("on a path that clips: a painting operator, or EndPath, ends it first.", clipping, verb);
        }

        foreach (var verb in new Action<PdfContentWriter>[] { writer => writer.MoveTo(0, 0), writer => writer.Rectangle(0, 0, 1, 1) })
        {
            data.Add("on a path that clips: a painting operator, or EndPath, ends it first.", clipping, verb);
            data.Add("in a text object: EndText ends it first.", text, verb);
            data.Add("on content that is finished.", finished, verb);
        }

        // Text's.
        Action<PdfContentWriter>[] shown =
        [
            writer => writer.EndText(), writer => writer.MoveText(1, 1), writer => writer.SetTextMatrix(1, 0, 0, 1, 0, 0), writer => writer.NextLine(),
            writer => writer.ShowText("a"u8), writer => writer.ShowText(new ushort[] { 1 }), writer => writer.ShowText(new PdfTextPiece("a"u8.ToArray())),
        ];

        foreach (var verb in shown)
        {
            data.Add("outside a text object: BeginText begins one.", page, verb);
            data.Add("with a path open: a painting operator, or EndPath, ends it first.", path, verb);
            data.Add("on content that is finished.", finished, verb);
        }

        return data;
    }

    /// <summary>What was begun and not ended, or ended and not begun.</summary>
    public static TheoryData<string, Action<PdfContentWriter>, Action<PdfContentWriter>> Unbalanced => new()
    {
        { "Restore is called with no graphics state saved*", writer => writer.Save().Restore(), writer => writer.Restore() },
        { "The content is finished with a graphics state saved*", writer => writer.Save(), writer => writer.Finish() },
        { "The content is finished with marked content open*", writer => writer.BeginMarkedContent(Span), writer => writer.Finish() },
        { "EndMarkedContent is called with no marked content open*", writer => { }, writer => writer.EndMarkedContent() },
        { "EndMarkedContent is called in a text object the marked content began before*", writer => writer.BeginMarkedContent(Span).BeginText(), writer => writer.EndMarkedContent() },
        {
            "EndMarkedContent is called in a text object the marked content began before*",
            writer => writer.BeginMarkedContent(Span).BeginText().BeginMarkedContent(Span).EndMarkedContent(),
            writer => writer.EndMarkedContent()
        },
        { "EndText is called with marked content open that the text object began*", writer => writer.BeginText().BeginMarkedContent(Span), writer => writer.EndText() },
        { "ShowText is called with no font set*", writer => writer.BeginText(), writer => writer.ShowText("a"u8) },
        { "ShowText is called with no font set*", writer => writer.BeginText(), writer => writer.ShowText(new ushort[] { 1 }) },
        { "ShowText is called with no font set*", writer => writer.Save().SetFont(FiveFont, 1).Restore().BeginText(), writer => writer.ShowText(new PdfTextPiece("a"u8.ToArray())) },
    };

    /// <summary>What takes back the color space components are given in, or never set one.</summary>
    public static TheoryData<Action<PdfContentWriter>> SpacesGone => new()
    {
        writer => { },
        writer => writer.SetStrokeColorSpace(Five).SetFillColorSpace(Five).SetFillColor(PdfColor.Black).SetStrokeColor(PdfColor.Black),
        writer => writer.SetStrokeColorSpace(Five).SetFillColorSpace(Five).SetFillPattern(Five).SetStrokePattern(Five),
        writer => writer.Save().SetStrokeColorSpace(Five).SetFillColorSpace(Five).Restore(),
    };

    /// <summary>What an operand may not be.</summary>
    public static TheoryData<Type, Action<PdfContentWriter>> Operands => new()
    {
        { typeof(ArgumentOutOfRangeException), writer => writer.Transform(1, 0, 0, 1, double.NaN, 0) },
        { typeof(ArgumentOutOfRangeException), writer => writer.Transform(1, 0, 0, 1, 0, double.PositiveInfinity) },
        { typeof(ArgumentOutOfRangeException), writer => writer.MoveTo(1e39, 0) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetLineWidth(-1) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetLineWidth(double.NaN) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetLineCap((PdfLineCap)3) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetLineCap((PdfLineCap)(-1)) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetLineJoin((PdfLineJoin)3) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetMiterLimit(0.5) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetMiterLimit(double.NaN) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetDash([1], -1) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetDash([1], double.NaN) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetDash([1, -1]) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetDash([1, double.NaN]) },
        { typeof(ArgumentException), writer => writer.SetDash([0, 0]) },
        { typeof(ArgumentException), writer => writer.SetDash([0.00004, 0.00003]) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetRenderingIntent((PdfRenderingIntent)4) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetFont(FiveFont, double.NaN) },
        { typeof(ArgumentOutOfRangeException), writer => writer.SetTextRenderingMode((PdfTextRenderingMode)8) },
        { typeof(ArgumentException), writer => writer.DrawInlineImage(Entries("<< /L 3 >>"), default) },
        { typeof(ArgumentException), writer => writer.DrawInlineImage(Entries("<< /Length 3 >>"), default) },
        { typeof(PdfWriteException), writer => writer.DrawInlineImage(Referring(), "a"u8) },
        { typeof(PdfWriteException), writer => writer.BeginMarkedContent(Span, Referring()) },
        { typeof(PdfWriteException), writer => writer.MarkPoint(Span, Streaming()) },
        { typeof(ArgumentNullException), writer => writer.UseGraphicsState(null!) },
        { typeof(ArgumentNullException), writer => writer.SetFillColor(null!) },
        { typeof(ArgumentNullException), writer => writer.SetStrokeColor(null!) },
        { typeof(ArgumentNullException), writer => writer.SetFillColorSpace(null!) },
        { typeof(ArgumentNullException), writer => writer.SetStrokeColorSpace(null!) },
        { typeof(ArgumentNullException), writer => writer.SetFillPattern(null!) },
        { typeof(ArgumentNullException), writer => writer.SetStrokePattern(null!) },
        { typeof(ArgumentNullException), writer => writer.DrawShading(null!) },
        { typeof(ArgumentNullException), writer => writer.DrawForm(null!) },
        { typeof(ArgumentNullException), writer => writer.DrawImage(null!) },
        { typeof(ArgumentNullException), writer => writer.DrawInlineImage(null!, default) },
        { typeof(ArgumentNullException), writer => writer.SetFont(null!, 1) },
        { typeof(ArgumentNullException), writer => writer.BeginMarkedContent(null!) },
        { typeof(ArgumentNullException), writer => writer.BeginMarkedContent(Span, (PdfDictionary)null!) },
        { typeof(ArgumentNullException), writer => writer.MarkPoint(null!) },
    };

    [Theory]
    [MemberData(nameof(Verbs))]
    public void A_verb_writes_its_operator(string content, Action<PdfContentWriter> verbs)
    {
        Write(verbs).Should().Be(content);
    }

    [Theory]
    [MemberData(nameof(OutOfPlace))]
    public void A_verb_out_of_place_is_refused_and_writes_nothing(string why, Action<PdfContentWriter> before, Action<PdfContentWriter> verb)
    {
        AssertRefuses(before, verb).WithMessage($"* is called {why}");
    }

    [Theory]
    [MemberData(nameof(Unbalanced))]
    public void What_is_begun_is_ended_and_nothing_else(string why, Action<PdfContentWriter> before, Action<PdfContentWriter> verb)
    {
        AssertRefuses(before, verb).WithMessage(why);
    }

    [Theory]
    [MemberData(nameof(Operands))]
    public void An_operand_no_reader_takes_is_refused_and_writes_nothing(Type exception, Action<PdfContentWriter> verb)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new PdfContentWriter(output);

        FluentActions.Invoking(() => verb(writer)).Should().Throw<Exception>().Which.Should().BeOfType(exception);
        output.WrittenCount.Should().Be(0);
        writer.Finish().Count.Should().Be(0, "nothing refused leaves a resource nor an object open");
    }

    [Theory]
    [MemberData(nameof(SpacesGone))]
    public void Components_are_refused_where_no_color_space_is_set(Action<PdfContentWriter> before)
    {
        AssertRefuses(before, writer => writer.SetFillComponents(0.5)).WithMessage("SetFillComponents is called with no color space set*");
        AssertRefuses(before, writer => writer.SetStrokeComponents(0.5)).WithMessage("SetStrokeComponents is called with no color space set*");
    }

    [Fact]
    public void A_color_space_set_before_a_save_is_given_back()
    {
        Write(writer => writer.SetFillColorSpace(Five).Save().SetFillColor(PdfColor.Black).Restore().SetFillComponents(0.5)).Should().EndWith("Q\n0.5 scn\n");
        AssertRefuses(writer => writer.SetFillColorSpace(Five), writer => writer.SetStrokeComponents(0.5));
        AssertRefuses(writer => writer.SetStrokeColorSpace(Five), writer => writer.SetFillComponents(0.5));
    }

    [Fact]
    public void Components_are_one_to_thirty_two_finite_numbers()
    {
        AssertRefusesWith<ArgumentException>(writer => writer.SetFillColorSpace(Five), writer => writer.SetFillComponents());
        AssertRefusesWith<ArgumentException>(writer => writer.SetStrokeColorSpace(Five), writer => writer.SetStrokeComponents(new double[33]));
        AssertRefusesWith<ArgumentOutOfRangeException>(writer => writer.SetFillColorSpace(Five), writer => writer.SetFillComponents(0, double.NaN));
        Write(writer => writer.SetStrokeColorSpace(Five).SetStrokeComponents(new double[32])).Split(' ').Should().HaveCount(34);
    }

    [Fact]
    public void A_text_object_that_clips_clips_to_its_end()
    {
        AssertRefuses(writer => writer.SetTextRenderingMode(PdfTextRenderingMode.Clip).BeginText(), writer => writer.SetTextRenderingMode(PdfTextRenderingMode.Invisible))
            .WithMessage("SetTextRenderingMode is called in a text object that clips*");
        Write(writer => writer.Save().SetTextRenderingMode(PdfTextRenderingMode.Clip).Restore().BeginText().SetTextRenderingMode(PdfTextRenderingMode.Fill).EndText())
            .Should().EndWith("0 Tr\nET\n");
    }

    [Theory]
    [InlineData(72 / 2540d, "0.0283464567")]
    [InlineData(1 / 12700d, "0.0000787402")]
    [InlineData(-0.70710678118654757, "-0.7071067812")]
    [InlineData(0.00004, "0.00004")]
    [InlineData(1e-11, "0")]
    [InlineData(-1e-11, "0")]
    [InlineData(1.33, "1.33")]
    [InlineData(99999.123456789, "99999.123456789")]
    [InlineData(100000.123456789, "100000.1235")]
    [InlineData(-1e12, "-1000000000000")]
    public void What_multiplies_coordinates_has_ten_decimals(double scale, string written)
    {
        Write(writer => writer.Transform(scale, scale, scale, scale, 72 / 2540d, 1)).Should().Be($"{written} {written} {written} {written} 0.0283 1 cm\n");
        Write(writer => writer.SetTextMatrix(scale, 0, 0, scale, 0.00004, 1), inText: true).Should().Be($"BT\n{written} 0 0 {written} 0 1 Tm\nET\n");
    }

    [Fact]
    public void A_matrix_says_which_element_is_no_number()
    {
        FluentActions.Invoking(() => new PdfContentWriter(new ArrayBufferWriter<byte>()).Transform(1, 0, 0, double.NaN, 0, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("d");
        FluentActions.Invoking(() => new PdfFormWriter(new PdfRectangle(0, 0, 1, 1)).SetMatrix(1, 0, 0, 1, 0, double.NaN)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("f");
    }

    [Fact]
    public void States_nest_as_deep_as_a_caller_saves_them()
    {
        Write(writer =>
        {
            writer.SetFont(FiveFont, 1);

            for (var i = 0; i < 100; i++)
            {
                writer.Save();
            }

            for (var i = 0; i < 100; i++)
            {
                writer.Restore();
            }

            writer.BeginText().ShowText("a"u8).EndText();
        }).Should().EndWith("Q\nBT\n(a) Tj\nET\n");
    }

    [Fact]
    public void A_piece_with_no_finite_adjustment_is_refused_and_writes_nothing()
    {
        AssertRefusesWith<ArgumentOutOfRangeException>(
            writer => writer.SetFont(FiveFont, 1).BeginText(), writer => writer.ShowText(new PdfTextPiece("a"u8.ToArray()), new PdfTextPiece(default, double.NaN)));
    }

    [Fact]
    public void A_font_set_before_a_save_or_after_one_still_open_shows_text()
    {
        Write(writer => writer.SetFont(FiveFont, 1).Save().SetFont(SixFont, 2).Restore().BeginText().ShowText("a"u8).EndText()).Should().EndWith("(a) Tj\nET\n");
        Write(writer => writer.Save().SetFont(FiveFont, 1).Save().Restore().BeginText().ShowText("a"u8).EndText().Restore()).Should().Contain("(a) Tj");
    }

    [Fact]
    public void Marked_content_may_hold_text_objects_and_be_held_by_one()
    {
        Write(writer => writer.BeginMarkedContent(Span).BeginText().BeginMarkedContent(Span).EndMarkedContent().EndText().EndMarkedContent())
            .Should().Be("/Span BMC\nBT\n/Span BMC\nEMC\nET\nEMC\n");
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1e-5, "0")]
    [InlineData(-1e-5, "0")]
    [InlineData(-0.00004, "0")]
    [InlineData(0.00005, "0.0001")]
    [InlineData(-0.00005, "-0.0001")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(-0.5, "-0.5")]
    [InlineData(0.05, "0.05")]
    [InlineData(1.0204, "1.0204")]
    [InlineData(12.99995, "13")]
    [InlineData(12.99994, "12.9999")]
    [InlineData(-2.71828, "-2.7183")]
    [InlineData(1e9, "1000000000")]
    [InlineData(-123456789.25, "-123456789.25")]
    [InlineData(99999999999.9999, "99999999999.9999")]
    [InlineData(1e11, "100000000000")]
    [InlineData(123456789012.5, "123456789012.5")]
    [InlineData(1e16, "10000000000000000")]
    [InlineData(1e20, "100000000000000000000")]
    [InlineData(-1e38, "-100000000000000000000000000000000000000")]
    public void A_number_has_four_decimals_at_most_and_no_exponent(double value, string written)
    {
        Write(writer => writer.MoveText(value, 1), inText: true).Should().Be($"BT\n{written} 1 Td\nET\n");
        Write(writer => writer.SetFillColorSpace(Five).SetFillComponents(1, value)).Should().Be($"/CS1 cs\n1 {written} scn\n");
    }

    [Fact]
    public void A_negative_zero_is_written_as_zero()
    {
        Write(writer => writer.SetTextRise(-0.0)).Should().Be("0 Ts\n");
    }

    [Fact]
    public void The_largest_numbers_fit_the_room_an_operator_is_given()
    {
        const double most = float.MaxValue;
        var written = Write(writer => writer.Transform(-most, -most, -most, -most, -most, -most));

        ContentNumber.IsWritable(most).Should().BeTrue();
        ContentNumber.IsWritable(double.BitIncrement(most)).Should().BeFalse();
        written.Split(' ').Should().HaveCount(7).And.OnlyContain(number => number.Length <= ContentNumber.MaxLength);
        written.Split(' ')[0].Should().StartWith("-3402823466385").And.HaveLength(40);
    }

    [Fact]
    public void Text_longer_than_a_buffer_is_written_whole()
    {
        var codes = Enumerable.Range(0, 1000).Select(code => (ushort)code).ToArray();
        var bytes = Enumerable.Range(0, 5000).Select(value => (byte)value).ToArray();

        var content = Encoding.Latin1.GetBytes(Write(writer => writer.SetFont(FiveFont, 1).ShowText(codes).ShowText(bytes), inText: true));
        using var reader = new PdfContentReader(content, new PdfDiagnostics());

        for (var i = 0; i < 3; i++)
        {
            reader.Read().Should().BeTrue();
        }

        ((PdfString)reader.ToObject(reader.Operands[0])).Bytes.ToArray().Should().Equal(codes.SelectMany(code => new[] { (byte)(code >> 8), (byte)code }));
        reader.Read().Should().BeTrue();
        ((PdfString)reader.ToObject(reader.Operands[0])).Bytes.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Resources_are_named_once_each_and_given_when_the_content_is_finished()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new PdfContentWriter(output);
        var state = new PdfGraphicsState { FillOpacity = (PdfOpacity)0.25 };

        writer.SetFont(FiveFont, 1).SetFont(SixFont, 1).SetFont(new PdfFontReference(new PdfReference(Five.Id)), 2).DrawForm(FiveForm).UseGraphicsState(state).UseGraphicsState(state with { })
            .SetFillColorSpace(Five).SetFillPattern(Five).DrawShading(Five).BeginMarkedContent(Span, Five).EndMarkedContent();
        var resources = writer.Finish();

        Encoding.Latin1.GetString(output.WrittenSpan).Should().Be(
            "/F1 1 Tf\n/F2 1 Tf\n/F1 2 Tf\n/X1 Do\n/GS1 gs\n/GS1 gs\n/CS1 cs\n/Pattern cs\n/P1 scn\n/Sh1 sh\n/Span /MC1 BDC\nEMC\n");
        Text(resources).Should().Be(
            "<</Font <</F1 5 0 R /F2 6 0 R>> /XObject <</X1 5 0 R>> /ExtGState <</GS1 <</Type /ExtGState /ca 0.25>>>> /ColorSpace <</CS1 5 0 R>> /Pattern <</P1 5 0 R>> /Shading <</Sh1 5 0 R>> /Properties <</MC1 5 0 R>>>>");
    }

    [Fact]
    public void Two_documents_resources_of_one_number_are_two_resources()
    {
        var (one, other) = (new Source(), new Source());

        var content = Write(writer => writer.DrawForm(new PdfFormReference(new PdfReference(Five.Id, one))).DrawForm(new PdfFormReference(new PdfReference(Five.Id, other))));

        content.Should().Be("/X1 Do\n/X2 Do\n");
    }

    [Fact]
    public void A_form_an_image_and_a_font_are_the_reference_they_were_said_of()
    {
        new PdfFormReference(Five).Reference.Should().BeSameAs(Five);
        new PdfImageReference(Five).Reference.Should().BeSameAs(Five);
        new PdfFontReference(Five).Reference.Should().BeSameAs(Five);
        new object[] { FiveForm, FiveImage, FiveFont }.Should().OnlyContain(reference => reference.ToString() == "5 0 R");
        FluentActions.Invoking(() => new PdfFormReference(null!)).Should().Throw<ArgumentNullException>().WithParameterName("reference");
        FluentActions.Invoking(() => new PdfImageReference(null!)).Should().Throw<ArgumentNullException>().WithParameterName("reference");
        FluentActions.Invoking(() => new PdfFontReference(null!)).Should().Throw<ArgumentNullException>().WithParameterName("reference");
    }

    [Fact]
    public void A_writer_wants_an_output_and_a_scope()
    {
        FluentActions.Invoking(() => new PdfContentWriter(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfContentWriter(new ArrayBufferWriter<byte>(), null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Every_sequence_the_writer_takes_reads_back_as_it_was_asked()
    {
        var refused = 0;

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(1000).WithReplay(0x3C08_1242UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true),
            Prop.ForAll(Gen.Choose(0, int.MaxValue).ToArbitrary(), Gen.Choose(0, 120).ToArbitrary(), (seed, verbs) =>
            {
                var script = ContentScript.Run(seed, verbs);
                var diagnostics = new PdfDiagnostics();
                refused += script.Refused;

                script.Mistakes.Should().BeEmpty();
                ContentLines.Of(script.Content, diagnostics).Should().Equal(script.Operations);
                diagnostics.Should().BeEmpty();
                PdfContentBalance.Of(script.Content, diagnostics).Should().Match<PdfContentBalance>(balance =>
                    balance.UnansweredRestores == 0 && balance.OpenSaves == 0 && !balance.EndsInText && balance.UnansweredMarkEnds == 0 && balance.OpenMarkedContent == 0);
            }));

        refused.Should().BeGreaterThan(10_000, "the sequences hold verbs out of place too");
    }

    [Fact]
    public void An_operator_allocates_nothing()
    {
        var output = new ArrayBufferWriter<byte>(1 << 20);
        var writer = new PdfContentWriter(output);
        var state = new PdfGraphicsState { FillOpacity = (PdfOpacity)0.5 };
        var color = new PdfRgbColor(0.1, 0.2, 0.3);
        var properties = Entries("<< /MCID 3 /Lang (fr-FR) >>");
        PdfTextPiece[] pieces = [new("Piece"u8.ToArray(), -12.5), new("work"u8.ToArray())];
        ushort[] codes = [1, 2, 3];

        // The first page names the resources, and gives the operands' buffer its size.
        Page();

        Allocations.Least(
            () =>
            {
                output.ResetWrittenCount();

                for (var i = 0; i < 100; i++)
                {
                    Page();
                }

                return output.WrittenCount;
            },
            out var written).Should().Be(0);
        written.Should().BeGreaterThan(10_000);

        void Page() => writer.Save().Transform(1, 0, 0, 1, 72.1234, 700.5).SetLineWidth(0.75).SetDash([3, 1.5], 1).UseGraphicsState(state)
            .MoveTo(0.1, 0.2).LineTo(1 / 3d, 100).CurveTo(1, 2, 3, 4, 5, 6).ClosePath().Rectangle(1, 2, 3, 4).Clip().FillAndStroke()
            .SetFillColor(color).SetStrokeColor(PdfColor.Black).SetFillColorSpace(Five).SetFillComponents(0.1, 0.2).DrawForm(FiveForm).DrawImage(SixImage)
            .BeginMarkedContent(Span, properties).BeginText().SetFont(FiveFont, 11.5).SetTextMatrix(1, 0, 0, 1, 10, 20).ShowText("A (simple) line"u8).ShowText(codes)
            .ShowText(pieces).NextLine().EndText().EndMarkedContent().MarkPoint(Span).Restore();
    }

    private static ExceptionAssertions<InvalidOperationException> AssertRefuses(Action<PdfContentWriter> before, Action<PdfContentWriter> verb) =>
        AssertRefusesWith<InvalidOperationException>(before, verb);

    private static ExceptionAssertions<TException> AssertRefusesWith<TException>(Action<PdfContentWriter> before, Action<PdfContentWriter> verb)
        where TException : Exception
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new PdfContentWriter(output);
        before(writer);
        var written = output.WrittenCount;

        var refusal = FluentActions.Invoking(() => verb(writer)).Should().ThrowExactly<TException>();

        output.WrittenCount.Should().Be(written, "what is refused writes nothing");
        return refusal;
    }

    private static string Write(Action<PdfContentWriter> verbs, bool inText = false)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new PdfContentWriter(output);

        if (inText)
        {
            writer.BeginText();
        }

        verbs(writer);

        if (inText)
        {
            writer.EndText();
        }

        writer.Finish();
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static PdfDictionary Entries(string syntax) => (PdfDictionary)new PdfObjectParser(Encoding.Latin1.GetBytes(syntax)).ParseObject();

    private static PdfDictionary Referring()
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Get("Deep"), new PdfArray([Five]));
        return dictionary;
    }

    private static PdfDictionary Streaming()
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Get("Deep"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(new byte[1])));
        return dictionary;
    }

    private static string Text(PdfObject value)
    {
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().Write(value, output);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private sealed class Source : IPdfObjectSource
    {
        public PdfObject GetObject(PdfObjectId id) => PdfNull.Instance;
    }
}
