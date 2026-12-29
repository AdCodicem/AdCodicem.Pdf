using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M08's third slice: the names content is given, the values a graphics state holds, colors, and forms.</summary>
public class ContentResourceTests
{
    private static readonly PdfReference Five = new(new PdfObjectId(5, 0));

    [Theory]
    [InlineData("F1", "F2")]
    [InlineData("F7", "F8")]
    [InlineData("F007", "F8")]
    [InlineData("F", "F1")]
    [InlineData("F1a", "F1")]
    [InlineData("f1", "F1")]
    [InlineData("TT1", "F1")]
    [InlineData("X9", "F1", "a name another category gives counts there alone")]
    [InlineData("F999999999999999998", "F999999999999999999")]
    [InlineData("F1000000000000000000", "F1", "a name of nineteen digits is none that is given")]
    [InlineData("F\u0661", "F1", "a digit is ASCII's")]
    public void A_name_given_is_past_those_the_page_has(string existing, string given, string because = "")
    {
        var scope = new PdfResourceScope();

        scope.Skip(existing);

        scope.Font(Five).Value.Should().Be(given, because);
    }

    [Fact]
    public void No_name_is_given_past_the_last_one()
    {
        var scope = new PdfResourceScope();
        scope.Skip("F999999999999999999");

        FluentActions.Invoking(() => scope.Font(Five)).Should().Throw<PdfWriteException>().WithMessage("*/F999999999999999999*");
        scope.XObject(Five).Value.Should().Be("X1");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(PdfContentNames.Room - 1)]
    [InlineData(PdfContentNames.Room)]
    [InlineData(PdfContentNames.Room + 1)]
    [InlineData(1000)]
    public void A_name_is_read_whole_however_long(int length)
    {
        var names = new PdfContentNames(Encoding.Latin1.GetBytes($"/{new string('a', length)} /{new string('b', length - 1)}\u00e9"), new byte[PdfContentNames.Room], new char[PdfContentNames.Room]);

        names.MoveNext().Should().BeTrue();
        names.Current.ToString().Should().Be(new string('a', length));
        names.EndsInName.Should().BeFalse();
        names.MoveNext().Should().BeTrue();
        names.Current.Length.Should().Be(length);
        names.EndsInName.Should().BeTrue();
        names.MoveNext().Should().BeFalse();
    }

    [Fact]
    public void Every_category_skips_the_names_of_its_own()
    {
        var scope = new PdfResourceScope();

        foreach (var name in new[] { "F3", "F1", "X3", "GS3", "CS3", "P3", "Sh3", "MC3" })
        {
            scope.Skip(name);
        }

        new[]
        {
            scope.Font(Five), scope.XObject(Five), scope.GraphicsState(new PdfGraphicsState()), scope.ColorSpace(Five), scope.Pattern(Five), scope.Shading(Five), scope.Properties(Five),
        }.Select(name => name.Value).Should().Equal("F4", "X4", "GS4", "CS4", "P4", "Sh4", "MC4");
    }

    [Fact]
    public void A_scope_with_a_prefix_counts_the_names_that_start_with_it_alone()
    {
        var scope = new PdfResourceScope("Adc");

        foreach (var name in new[] { "F9", "AdcF3", "AdcX", "adcGS4" })
        {
            scope.Skip(name);
        }

        new[] { scope.Font(Five), scope.XObject(Five), scope.GraphicsState(new PdfGraphicsState()) }.Select(name => name.Value).Should().Equal("AdcF4", "AdcX1", "AdcGS1");
    }

    [Fact]
    public void A_scope_given_what_another_took_goes_on_past_both()
    {
        var other = new PdfResourceScope("Adc");
        other.Skip("AdcF5");
        other.Skip("AdcX2");
        var scope = new PdfResourceScope("Adc");
        scope.Skip("AdcX7");

        scope.Skip(other.Taken);

        new[] { scope.Font(Five), scope.XObject(Five), scope.Pattern(Five) }.Select(name => name.Value).Should().Equal("AdcF6", "AdcX8", "AdcP1");
    }

    [Fact]
    public void A_name_existing_content_writes_wherever_it_does_is_skipped()
    {
        var names = new PdfContentNames("/#461 Tf (/F2) Tj % /F3\n"u8, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);
        var scope = new PdfResourceScope();

        while (names.MoveNext())
        {
            scope.Skip(names.Current);
        }

        scope.Font(Five).Value.Should().Be("F4");
        names.EndsInName.Should().BeFalse();
    }

    [Fact]
    public void A_graphics_state_gives_the_parameters_it_sets_and_no_other()
    {
        var state = new PdfGraphicsState
        {
            FillOpacity = (PdfOpacity)0.5,
            StrokeOpacity = (PdfOpacity)1,
            BlendMode = PdfBlendMode.ColorBurn,
            LineWidth = 2,
            LineCap = PdfLineCap.Round,
            LineJoin = PdfLineJoin.Bevel,
            MiterLimit = 4.5,
        };

        Entries(state.ToParameters()).Should().Equal("Type /ExtGState", "LW 2", "LC 1", "LJ 2", "ML 4.5", "CA 1", "ca 0.5", "BM /ColorBurn");
        Entries(new PdfGraphicsState().ToParameters()).Should().Equal("Type /ExtGState");
    }

    [Fact]
    public void Graphics_states_that_say_the_same_are_one_value()
    {
        var states = Enumerable.Range(0, 1000).Select(step => new PdfGraphicsState { FillOpacity = (PdfOpacity)(step / 1000d) }).ToList();

        (states[3] with { }).Should().Be(states[3]).And.NotBe(states[4]);
        (states[3] with { }).GetHashCode().Should().Be(states[3].GetHashCode());
        states.Select(state => state.GetHashCode()).Distinct().Should().HaveCountGreaterThan(990);

        // Each parameter counts in the hash.
        PdfGraphicsState[] each =
        [
            new(), new() { FillOpacity = (PdfOpacity)1 }, new() { StrokeOpacity = (PdfOpacity)1 }, new() { BlendMode = PdfBlendMode.Multiply }, new() { LineWidth = 1 },
            new() { LineCap = PdfLineCap.Round }, new() { LineJoin = PdfLineJoin.Round }, new() { MiterLimit = 1 },
        ];
        each.Select(state => state.GetHashCode()).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_graphics_state_refuses_what_no_reader_takes()
    {
        Action[] refused =
        [
            () => _ = new PdfGraphicsState { BlendMode = (PdfBlendMode)16 }, () => _ = new PdfGraphicsState { LineWidth = -1 }, () => _ = new PdfGraphicsState { LineWidth = double.PositiveInfinity },
            () => _ = new PdfGraphicsState { LineCap = (PdfLineCap)3 }, () => _ = new PdfGraphicsState { LineJoin = (PdfLineJoin)3 }, () => _ = new PdfGraphicsState { MiterLimit = 0.9 },
        ];

        foreach (var state in refused)
        {
            state.Should().Throw<ArgumentOutOfRangeException>();
        }

        new PdfGraphicsState { FillOpacity = null, LineCap = null, LineJoin = null, BlendMode = null }.Should().Be(new PdfGraphicsState());
    }

    [Fact]
    public void Every_blend_mode_is_named_as_the_standard_names_it()
    {
        Enum.GetValues<PdfBlendMode>().Select(mode => new PdfGraphicsState { BlendMode = mode }.ToParameters().GetName(PdfName.Get("BM"))!.Value).Should().Equal(
            "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn", "HardLight", "SoftLight", "Difference", "Exclusion", "Hue", "Saturation", "Color", "Luminosity");
    }

    [Fact]
    public void A_color_is_a_value_of_its_own_space()
    {
        PdfColor.Black.Should().Be(new PdfGrayColor(0));
        PdfColor.White.Should().Be(new PdfGrayColor(1));
        ((PdfColor)new PdfRgbColor(0, 0, 0)).Should().NotBe(PdfColor.Black);
        new PdfCmykColor(0.1, 0.2, 0.3, 0.4).Should().Match<PdfCmykColor>(color => color.Cyan == 0.1 && color.Magenta == 0.2 && color.Yellow == 0.3 && color.Black == 0.4);

        foreach (var refused in new Action[]
        {
            () => _ = new PdfGrayColor(-0.1), () => _ = new PdfGrayColor(1.1), () => _ = new PdfGrayColor(double.NaN), () => _ = new PdfCmykColor(2, 0, 0, 0),
            () => _ = new PdfCmykColor(0, 2, 0, 0), () => _ = new PdfCmykColor(0, 0, 2, 0), () => _ = new PdfCmykColor(0, 0, 0, 2),
        })
        {
            refused.Should().Throw<ArgumentOutOfRangeException>();
        }
    }

    [Fact]
    public void A_form_holds_its_box_its_content_and_what_it_names()
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, 200.5, 50)).SetMatrix(1, 0, 0, 1, 10, 0.5).AsTransparencyGroup(isolated: true, knockout: true);
        form.Content.DrawImage(new PdfImageReference(Five));

        var stream = form.Finish();

        Entries(stream.Dictionary).Should().Equal(
            "Type /XObject", "Subtype /Form", "BBox [0 0 200.5 50]", "Matrix [1 0 0 1 10 0.5]", "Group <</Type /Group /S /Transparency /I true /K true>>",
            "Resources <</XObject <</X1 5 0 R>>>>");
        Encoding.Latin1.GetString(stream.Decode(new PdfDiagnostics()).Span).Should().Be("/X1 Do\n");
    }

    [Fact]
    public void A_form_is_compressed_where_that_makes_it_smaller()
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, 200, 50)).AsTransparencyGroup();

        for (var i = 0; i < 100; i++)
        {
            form.Content.Rectangle(i, 0, 1, 1).Fill();
        }

        var stream = form.Finish();

        stream.Dictionary.GetName(PdfName.Filter).Should().Be(PdfName.FlateDecode);
        stream.Data.Length.Should().BeLessThan(600);
        Encoding.Latin1.GetString(stream.Decode(new PdfDiagnostics()).Span).Should().StartWith("0 0 1 1 re\nf\n1 0 1 1 re\nf\n").And.EndWith("99 0 1 1 re\nf\n");
        Entries((PdfDictionary)stream.Dictionary.Get(PdfName.Get("Group"))!).Should().Equal("Type /Group", "S /Transparency");
    }

    [Fact]
    public void A_form_refuses_what_it_cannot_hold()
    {
        FluentActions.Invoking(() => new PdfFormWriter(new PdfRectangle(0, 0, 0, 10))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfFormWriter(new PdfRectangle(0, 0, 1e39, 10))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("box");
        FluentActions.Invoking(() => new PdfFormWriter(new PdfRectangle(0, 0, 1, 1)).SetMatrix(1, 0, 0, double.NaN, 0, 0)).Should().Throw<ArgumentOutOfRangeException>();

        var open = new PdfFormWriter(new PdfRectangle(0, 0, 1, 1));
        open.Content.Save();
        FluentActions.Invoking(open.Finish).Should().Throw<InvalidOperationException>();
        open.Content.Restore();
        open.Finish().Should().NotBeNull("a form refused for what was open is finished once that is closed");

        FluentActions.Invoking(open.Finish).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => open.SetMatrix(1, 0, 0, 1, 0, 0)).Should().Throw<InvalidOperationException>().WithMessage("The form is finished.");
        FluentActions.Invoking(() => open.AsTransparencyGroup()).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_form_given_to_a_document_is_drawn_by_its_reference()
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, 10, 10));
        form.Content.Rectangle(0, 0, 10, 10).Fill();
        using var document = new PdfReader().Open(new TestSupport.TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>").BuildClassic(1));

        var reference = document.AddObject(form.Finish());

        reference.Resolve().Should().BeOfType<PdfStream>().Which.Dictionary.GetName(PdfName.Subtype)!.Value.Should().Be("Form");
        new PdfFormWriter(new PdfRectangle(0, 0, 10, 10)).Content.DrawForm(new PdfFormReference(reference)).Finish().GetDictionary(PdfName.XObject)!.Count.Should().Be(1);
    }

    private static List<string> Entries(PdfDictionary dictionary) => [.. dictionary.Select(entry => $"{entry.Key.Value} {Text(entry.Value)}")];

    private static string Text(PdfObject value)
    {
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        new IO.PdfObjectSerializer().Write(value, output);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }
}
