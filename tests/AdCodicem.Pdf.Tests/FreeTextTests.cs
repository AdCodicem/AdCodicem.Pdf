using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>Text written on a page (M11, slice 4): what is drawn, in its three kinds, and what is said to the viewers that edit it.</summary>
public sealed class FreeTextTests
{
    private static readonly PdfRectangle Area = new(20, 200, 120, 260);
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_text_is_drawn_in_its_area_and_reads_back(PdfSaveMode mode)
    {
        using var document = Open("");
        var added = (PdfFreeTextAnnotation)Annotator.Add(document, default, PdfFreeText.In(Area, "À vérifier", text => text.By("Me Martin")));
        added.Contents.Should().Be("À vérifier");
        added.IsTypewritten.Should().BeFalse();
        added.Callout.Should().BeNull();
        added.Color.Should().BeNull("its /C is the color inside its frame, and it has none");

        var (written, result) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            result.Report.Entries.Should().BeEmpty();
            var read = written.Annotations.OfType<PdfFreeTextAnnotation>().Should().ContainSingle().Subject;
            read.Area.Should().Be(Area);
            read.RichText.Should().Be("À vérifier");
            var shown = Shown(written, read).Should().ContainSingle().Subject;
            shown.Text.Should().Be("À vérifier");
            shown.X.Should().BeApproximately(20, 0.01);
            shown.Y.Should().BeInRange(260 - 14.4, 260 - 7);
            Validated(written).Should().BeEmpty();
        }
    }

    [Fact]
    public void The_entries_say_how_it_looks_to_the_viewers_that_edit_it()
    {
        using var document = Open("");
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Inter", PdfFontFamily.Serif).Bold().Italic().OfSize(9.5).Colored(new PdfRgbColor(0, 0.5, 1)).Build();

        var entries = Entries(document, PdfFreeText.In(Area, "a <b>\r\n\"c\" & d\n\n  e  f\u0001 \u00E9\uFFFE\U0001F600\U00010000~\u007F ", text => text.StyledAs(style).AlignedRight()));

        Text(entries, "DA").Should().Be("0 0.5 1 rg /TiRo 9.5 Tf");
        const string Style = "font-family:'Inter',Times,serif;font-size:9.5pt;text-align:right;color:#0080FF;font-weight:bold;font-style:italic";
        Text(entries, "DS").Should().Be(Style);
        const string Run = "<span style=\"xfa-spacerun:yes\">";
        Text(entries, "RC").Should().Be(
            "<?xml version=\"1.0\"?><body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0/\" xfa:spec=\"2.0.2\" style=\"" + Style + "\">"
            + "<p>a &lt;b&gt;</p><p>&quot;c&quot; &amp; d</p><p></p>"
            + $"<p>{Run}&#xA0;&#xA0;</span>e{Run}&#xA0;&#xA0;</span>f &#xE9;&#x1F600;&#x10000;~&#x7F;{Run}&#xA0;</span></p></body>");
        entries.GetInteger(PdfName.Get("Q"), 0).Should().Be(2);
        entries.GetName(PdfName.Get("IT"))!.Value.Should().Be("FreeText");
        entries.GetDictionary(PdfName.Get("BS"))!.GetNumber(PdfName.Get("W")).Should().Be(0);
        entries.Entry("C").Should().BeNull();
        entries.Entry("RD").Should().BeNull();
        entries.Entry("Rotate").Should().BeNull();
    }

    public static TheoryData<PdfTextStyle, string, string> Styles => new()
    {
        { PdfTextStyle.Default, "0 g /Helv 12 Tf", "font-family:Helvetica,sans-serif;font-size:12pt;text-align:left;color:#000000" },
        { Of(PdfTextFont.OfFamily((PdfFontFamily)"O'B\\")), "0 g /Helv 12 Tf", "font-family:'O\\'B\\\\',Helvetica,sans-serif;font-size:12pt;text-align:left;color:#000000" },
        { Of(PdfTextFont.OfFamily(PdfFontFamily.Monospace) with { Weight = PdfFontWeight.Light, Slope = PdfFontSlope.Oblique }), "0 g /Cour 12 Tf", "font-family:Courier,monospace;font-size:12pt;text-align:left;color:#000000;font-weight:300;font-style:oblique" },
        { Of(PdfTextFont.Standard(PdfStandardFont.TimesBoldItalic)), "0 g /TiRo 12 Tf", "font-family:Times,serif;font-size:12pt;text-align:left;color:#000000;font-weight:bold;font-style:italic" },
        { Of(PdfTextFont.Standard(PdfStandardFont.HelveticaOblique)), "0 g /Helv 12 Tf", "font-family:Helvetica,sans-serif;font-size:12pt;text-align:left;color:#000000;font-style:oblique" },
        { Of(PdfTextFont.Standard(PdfStandardFont.ZapfDingbats)), "0 g /ZaDb 12 Tf", "font-family:ZapfDingbats;font-size:12pt;text-align:left;color:#000000" },
        { PdfTextStyle.Default with { Color = new PdfCmykColor(1, 0, 0.5, 0.5) }, "1 0 0.5 0.5 k /Helv 12 Tf", "font-family:Helvetica,sans-serif;font-size:12pt;text-align:left;color:#008040" },
    };

    [Theory]
    [MemberData(nameof(Styles), DisableDiscoveryEnumeration = true)]
    public void A_font_is_said_by_the_standard_one_nearest_to_it(PdfTextStyle style, string appearance, string said)
    {
        using var document = Open("");

        var entries = Entries(document, PdfFreeText.In(Area, "x", text => text.StyledAs(style)));

        Text(entries, "DA").Should().Be(appearance);
        Text(entries, "DS").Should().Be(said);
    }

    [Theory]
    [InlineData("/Helv 6 0 R /F1 5 0 R", "Helv")]
    [InlineData("/Odd#20name 5 0 R /F0 6 0 R /F1 5 0 R", "F1")]
    [InlineData("/F0 6 0 R /F2 null", "Helv")]
    public void A_font_is_named_as_the_form_of_the_document_names_it(string fonts, string name)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], $"/AcroForm << /Fields [] /DR << /Font << {fonts} >> >> >>", file => file
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>").WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>")));

        Text(Entries(document, PdfFreeText.In(Area, "x")), "DA").Should().Be($"0 g /{name} 12 Tf");
    }

    [Theory]
    [InlineData(127, 0, true)]
    [InlineData(128, 0, false)]
    [InlineData(1, 255, true)]
    [InlineData(1, 256, false)]
    public void A_form_is_looked_at_no_further_than_its_bounds(int length, int before, bool isNamed)
    {
        var name = new string('F', length);
        var fonts = string.Concat(Enumerable.Range(0, before).Select(at => $"/G{at} 6 0 R ")) + $"/{name} 5 0 R";
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], $"/AcroForm << /Fields [] /DR << /Font << {fonts} >> >> >>", file => file
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>").WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>")));

        Text(Entries(document, PdfFreeText.In(Area, "x")), "DA").Should().Be($"0 g /{(isNamed ? name : "Helv")} 12 Tf");
    }

    [Fact]
    public void No_form_is_made_to_hold_the_font()
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "x"));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        written.Catalog!.Entry("AcroForm").Should().BeNull();
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(90, 0, 1)]
    [InlineData(180, -1, 0)]
    [InlineData(270, 0, -1)]
    public void A_text_is_upright_as_the_page_is_shown(int rotation, double right, double up)
    {
        using var document = Open($"/Rotate {rotation} /UserUnit 2");
        var added = Annotator.Add(document, default, PdfFreeText.In(Area, "one two three four five", text => text.Framed(PdfLineFrame.Default).AlignedCenter()));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var read = written.Annotations.Single();
        Dictionary(written, read).GetInteger(PdfName.Get("Rotate"), 0).Should().Be(rotation);
        added.Area.Should().Be(Area);

        // Two shapes: the frame's line, which lies in the area whichever way it is turned, and starts at its lower left corner as shown.
        var form = Appearance(written, read);
        var frame = DrawnShape.Of(Latin(form), Resources(form)).Should().ContainSingle().Subject;
        frame.IsWhole.Should().BeTrue();
        (frame.Across.X - frame.Origin.X).Should().BeApproximately(right * 99, 0.01);
        (frame.Across.Y - frame.Origin.Y).Should().BeApproximately(up * 59, 0.01);
        Shown(written, read).Should().NotBeEmpty();
    }

    [Fact]
    public void A_text_is_wrapped_and_cut_and_the_annotation_says_it_whole()
    {
        using var document = Open("");
        const string Said = "one two three four five six seven eight nine ten";

        // Two lines of 12 points, 14.4 high each.
        var added = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(20, 200, 90, 229), Said));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var lines = Shown(written, written.Annotations.Single());
            lines.Select(line => line.Y).Distinct().Should().HaveCount(2);
            var drawn = string.Concat(lines.Select(line => line.Text));
            Said.Replace(" ", "", StringComparison.Ordinal).Should().StartWith(drawn.Replace(" ", "", StringComparison.Ordinal));
            added.Contents.Should().Be(Said);
            var entry = result.Report.Entries.Should().ContainSingle().Subject;
            entry.Code.Should().Be(PdfOperationCode.AnnotateTextCut);
            entry.PageIndex!.Value.Value.Should().Be(0);
            entry.Message.Should().Contain(" characters at its end");
        }
    }

    [Fact]
    public void A_frame_that_leaves_no_room_is_drawn_alone()
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(20, 200, 90, 210), "\U0001F600", text => text.Framed(PdfLineFrame.Default)));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            Shown(written, written.Annotations.Single()).Should().BeEmpty();
            result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("1 character at its end was not");
        }
    }

    [Fact]
    public void A_text_that_says_nothing_draws_nothing_and_reports_nothing()
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "x") with { Contents = null });

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Report.Entries.Should().BeEmpty();
            Shown(written, written.Annotations.Single()).Should().BeEmpty();
        }
    }

    [Fact]
    public void Text_that_needs_shaping_is_drawn_and_reported()
    {
        using var document = Open("");
        const string Said = "\u05E9\u05DC\u05D5\u05DD";
        var fonts = Fonts.FaceTextTests.RegistryOf(("Latin", Said));
        _ = new PdfAnnotator(fonts).Add(document, default, PdfFreeText.In(Area, Said, text => text.StyledAs(style => style.InFamily((PdfFontFamily)"Latin"))));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(PdfDiagnosticCode.TextShapingRequired);
            written.Annotations.Single().Contents.Should().Be(Said);
            string.Concat(Shown(written, written.Annotations.Single()).Select(shown => shown.Text)).Should().Be(Said, "in the order it is written");
        }
    }

    [Fact]
    public void A_text_no_save_could_write_is_refused_as_it_is_put()
    {
        const double Largest = float.MaxValue;

        foreach (var far in (PdfRectangle[])[
            new(-1.5 * Largest, 0, -0.9 * Largest, 9), new(0.9 * Largest, 0, 1.5 * Largest, 9), new(0, -1.5 * Largest, 9, -0.9 * Largest), new(0, 0.9 * Largest, 9, 1.5 * Largest)])
        {
            FluentActions.Invoking(() => PdfFreeText.In(far, "x")).Should().Throw<ArgumentOutOfRangeException>();
        }

        FluentActions.Invoking(() => PdfFreeText.In(new PdfRectangle(-Largest, 0, Largest, 100), "x")).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfFreeText.In(new PdfRectangle(0, -Largest, 100, Largest), "x")).Should().Throw<ArgumentOutOfRangeException>();

        using var document = Open("");
        PdfFreeText[] texts = [PdfFreeText.In(new PdfRectangle(0, 0, Largest, 100), "abc"), PdfFreeText.In(Area, "a b", text => text.StyledAs(style => style.SpaceCharactersBy(Largest / 2)))];

        foreach (var text in texts)
        {
            FluentActions.Invoking(() => Annotator.Add(document, default, text)).Should().Throw<ArgumentException>();
        }

        document.Changes.Should().BeNull();
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(0, 0, Largest, 100), string.Empty));
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        written.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData(100, 6)]
    [InlineData(6, 100)]
    [InlineData(10, 100)]
    [InlineData(100, 10)]
    public void A_text_its_frame_leaves_no_room_for_is_cut_whole(double width, double height)
    {
        using var document = Open("");

        // Five points a side: the line, and what is left empty within it.
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(20, 100, 20 + width, 100 + height), "abc", text => text.Framed(frame => frame.Padded(4)).StyledAs(style => style.OfSize(1))));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("3 characters at its end were");
            Shown(written, written.Annotations.Single()).Should().BeEmpty();
        }
    }

    [Fact]
    public void A_text_with_no_room_draws_nothing_a_claim_made_since_would_refuse()
    {
        using var document = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming("", 3));
        using var claiming = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming("pdfuaid:part=\"1\"", 3));
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(20, 100, 120, 110), "abc", text => text
            .Framed(frame => frame.Padded(4)).StyledAs(style => style.UseStandardFont(PdfStandardFont.Helvetica))));
        document.SetObject(new PdfObjectId(4, 0), claiming.GetObject(new PdfObjectId(4, 0)));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateTextCut);
        }
    }

    [Fact]
    public void A_font_of_the_form_whose_name_is_empty_is_not_named()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], "/AcroForm << /Fields [] /DR << /Font << / 5 0 R >> >> >>", file => file
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")));

        Text(Entries(document, PdfFreeText.In(Area, "x")), "DA").Should().Be("0 g /Helv 12 Tf");
    }

    [Fact]
    public void A_character_no_font_draws_is_a_box_and_is_not_cut()
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "a\u0378b"));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(PdfDiagnosticCode.TextCodePointNotCovered);
            result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.AnnotateTextCut);
            string.Concat(Shown(written, written.Annotations.Single()).Select(shown => shown.Text)).Should().StartWith("a").And.EndWith("b");
        }
    }

    [Fact]
    public void A_character_another_font_has_is_drawn_with_it_and_reported()
    {
        using var document = Open("");
        var fonts = Fonts.FaceTextTests.RegistryOf(("Latin", "ab"), ("Other", "\u0416"));
        _ = new PdfAnnotator(fonts).Add(document, default, PdfFreeText.In(Area, "a\u0416b", text => text.StyledAs(style => style.InFamily((PdfFontFamily)"Latin"))));

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(PdfDiagnosticCode.TextFallbackUsed);
            var shown = Shown(written, written.Annotations.Single());
            string.Concat(shown.Select(part => part.Text)).Should().Be("a\u0416b");
            shown.Select(part => part.Font).Distinct().Should().HaveCount(2);
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_page_turned_upright_before_the_save_shows_its_texts_and_stamps_where_they_were(int rotation)
    {
        using var document = Open($"/Rotate {rotation}");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "x", text => text.Framed(PdfLineFrame.Default)));
        _ = Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAID").Build());
        document.Pages.Only(0).FlattenRotation();
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "after"));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        var shown = written.Annotations.ToArray();
        shown.Select(annotation => string.Concat(Shown(written, annotation).Select(part => part.Text))).Should().Equal("x", "PAID", "after");
        Dictionary(written, shown[0]).GetInteger(PdfName.Get("Rotate"), -1).Should().Be(0);
        var turned = PageMatrix.Turn(rotation / 90);
        ImposedDocument.Numbers(Appearance(written, shown[0]).Dictionary.Entry("Matrix")).Should().Equal([turned.A, turned.B, turned.C, turned.D, 0, 0], (left, right) => Math.Abs(left - right) < 1e-6);
        Validated(written).Should().BeEmpty();
    }

    [Theory]
    [InlineData(200, 230, "200 230 120 230")]
    [InlineData(200, 100, "200 100 70 188 70 200")]
    [InlineData(201, 290, "201 290 132 230 120 230")]
    [InlineData(0, 210, "0 210 10 230 20 230")]
    [InlineData(70, 300, "70 300 70 260")]
    [InlineData(60, 300, "60 300 70 272 70 260")]
    public void A_callout_leads_from_the_side_nearest_to_its_tip(double x, double y, string line)
    {
        using var document = Open("");
        var added = (PdfFreeTextAnnotation)Annotator.Add(document, default, PdfFreeText.In(Area, "here", text => text.PointingAt(new PdfPoint(x, y), callout => callout.Colored(new PdfRgbColor(0, 0, 1)))));

        added.Callout!.Ending.Should().Be(PdfLineEnding.OpenArrow);
        var entries = Dictionary(document, added);
        ImposedDocument.Numbers(entries.Entry("CL")).Should().Equal(line.Split(' ').Select(double.Parse));
        entries.GetName(PdfName.Get("IT"))!.Value.Should().Be("FreeTextCallout");
        entries.GetDictionary(PdfName.Get("BS"))!.GetNumber(PdfName.Get("W")).Should().Be(1);

        // What /RD leaves of /Rect is the text's box, in whichever of the two orders its sides are read.
        var (held, sides) = (added.Area!.Value, ImposedDocument.Numbers(entries.Entry("RD")));
        sides[1].Should().BeApproximately(sides[3], 0.0001);
        new[] { held.Left + sides[0], held.Bottom + sides[1], held.Right - sides[2], held.Top - sides[3] }.Should().Equal([20, 200, 120, 260], (left, right) => Math.Abs(left - right) < 0.001);
        held.Left.Should().BeLessThanOrEqualTo(Math.Min(20, x));
        held.Right.Should().BeGreaterThanOrEqualTo(Math.Max(120, x));
        held.Bottom.Should().BeLessThanOrEqualTo(Math.Min(200, y));
        held.Top.Should().BeGreaterThanOrEqualTo(Math.Max(260, y));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Latin(Appearance(written, written.Annotations.Single())).Should().Contain("0 0 1 RG").And.Contain($"{x} {y} m\n");
        Validated(written).Should().BeEmpty();
    }

    [Theory]
    [InlineData(200, "197 230 m\n120 230 l\nS")]
    [InlineData(122, "120 230 m\n120 230 l\nS")]
    public void The_line_of_a_callout_stops_before_an_ending_that_is_hollow(double x, string line)
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "here", text => text.PointingAt(new PdfPoint(x, 230), callout => callout.EndedBy(PdfLineEnding.Circle))));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Latin(Appearance(written, written.Annotations.Single())).Should().Contain(line);
    }

    [Fact]
    public void The_inside_of_its_frame_is_its_color_to_a_reader()
    {
        using var document = Open("");

        var added = Annotator.Add(document, default, PdfFreeText.In(Area, "x", text => text.Framed(frame => frame.Filled(new PdfRgbColor(1, 1, 0))).Typewritten()));

        added.Color.Should().Be(new PdfRgbColor(1, 1, 0));
        added.Should().BeOfType<PdfFreeTextAnnotation>().Which.IsTypewritten.Should().BeTrue();
        Dictionary(document, added).GetDictionary(PdfName.Get("BS"))!.GetNumber(PdfName.Get("W")).Should().Be(1);
    }

    public static TheoryData<string, Action<PdfFreeTextBuilder>> Faded => new()
    {
        { "alone", _ => { } },
        { "in a standard bold", text => text.StyledAs(style => style.UseStandardFont(PdfStandardFont.HelveticaBold)) },
        { "in a bold no one imitates", text => text.StyledAs(style => style.Bold().RefuseSynthesis()) },
        { "in a frame, together", text => text.Framed(PdfLineFrame.Default) },
        { "with a line, together", text => text.PointingAt(new PdfPoint(0, 0)) },
        { "outlined, together", text => text.StyledAs(style => style.Outlined()) },
        { "in a bold, together", text => text.StyledAs(style => style.Bold()) },
    };

    [Theory]
    [MemberData(nameof(Faded), DisableDiscoveryEnumeration = true)]
    public void A_faded_text_is_faded_as_one_object(string which, Action<PdfFreeTextBuilder> configure)
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(Area, "x", text => configure(text.StyledAs(style => style.Colored(new PdfRgbColor(1, 0, 0))).Faded(0.5))));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var annotation = written.Annotations.Single();
        Dictionary(written, annotation).GetNumber(PdfName.Get("CA")).Should().Be(0.5);
        var form = Appearance(written, annotation);
        var state = Resources(form).GetDictionary(PdfName.Get("ExtGState"))!;
        state!.GetDictionary(state.Keys.Single())!.GetNumber(PdfName.Get("ca")).Should().Be(0.5);
        var forms = Resources(form).GetDictionary(PdfName.XObject);

        if (which.EndsWith("together", StringComparison.Ordinal))
        {
            // Composed together, then painted at once.
            var group = (PdfStream)forms!.Get(forms!.Keys.Single())!;
            group.Dictionary.GetDictionary(PdfName.Get("Group")).Should().NotBeNull();
            group.Dictionary.GetDictionary(PdfName.Resources)!.Entry("ExtGState").Should().BeNull();

            // A viewer that edits it reads its size and its color where the form is drawn, set after it.
            Latin(form).Should().MatchRegex(@"^/\w+ gs\n/\w+ Do\n1 0 0 rg\n/\w+ 12 Tf\n$");
            Fonts(form).Should().Equal(Fonts(group)[0]);
        }
        else
        {
            // Or where it is drawn.
            forms.Should().BeNull();
            Latin(form).Should().Contain("1 0 0 rg").And.Contain(" 12 Tf");
        }

        static PdfObjectId[] Fonts(PdfStream form) => [.. form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.Select(font => ((PdfReference)font.Value).Id)];
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("a word longer than the area")]
    public void A_faded_text_that_shows_nothing_names_no_font(string said)
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(10, 10, 60, 12), said, text => text.Framed(PdfLineFrame.Default).Faded(0.5)));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Latin(Appearance(written, written.Annotations.Single())).Should().EndWith("Do\n");
    }

    [Fact]
    public void What_breaks_a_claim_is_refused_before_anything_changes()
    {
        const string A2 = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"";
        PdfFreeText[] refused =
        [
            PdfFreeText.In(Area, "x", text => text.StyledAs(style => style.UseStandardFont(PdfStandardFont.Helvetica))),
            PdfFreeText.In(Area, "x", text => text.StyledAs(style => style.Colored(new PdfCmykColor(1, 0, 0, 0)))),
            PdfFreeText.In(Area, "x", text => text.Framed(frame => frame.Colored(new PdfCmykColor(1, 0, 0, 0)))),
            PdfFreeText.In(Area, "x", text => text.Framed(frame => frame.Filled(new PdfCmykColor(1, 0, 0, 0)))),
            PdfFreeText.In(Area, "x", text => text.PointingAt(new PdfPoint(0, 0), callout => callout.Colored(new PdfCmykColor(1, 0, 0, 0)))),
        ];

        foreach (var text in refused)
        {
            using var document = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(A2, 3));
            FluentActions.Invoking(() => Annotator.Add(document, default, text)).Should().Throw<PdfConformanceException>();
            document.Changes.Should().BeNull();
        }
    }

    [Fact]
    public void What_no_reader_holds_is_refused_by_what_is_told_it()
    {
        FluentActions.Invoking(() => PdfFreeText.In(Area, null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => PdfFreeText.In(Area, "\ud800")).Should().Throw<ArgumentException>().WithParameterName("text");
        FluentActions.Invoking(() => PdfFreeText.In(new PdfRectangle(0, 0, 0, 10), "x")).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfFreeText.In(Area, "x", null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");

        foreach (var area in new PdfRectangle[] { new(-1e39, 0, 1, 1), new(0, -1e39, 1, 1), new(0, 0, 1e39, 1), new(0, 0, 1, 1e39) })
        {
            FluentActions.Invoking(() => PdfFreeText.In(area, "x")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("area");
        }

        FluentActions.Invoking(() => new PdfCalloutFreeText(new PdfPoint(1e39, 0))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("tip");
        FluentActions.Invoking(() => new PdfCalloutFreeText(new PdfPoint(0, 1e39))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("tip");
#pragma warning disable VO0010 // The default instance is what is refused.
        FluentActions.Invoking(() => new PdfCalloutFreeText(default) { Ending = default }).Should().Throw<ArgumentException>().WithParameterName("Ending");
#pragma warning restore VO0010
        FluentActions.Invoking(() => new PdfCalloutFreeText(default) { Color = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Color");
        var plain = PdfFreeText.In(Area, "x");
        FluentActions.Invoking(() => plain with { Style = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Style");
        FluentActions.Invoking(() => plain with { Frame = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Frame");
        FluentActions.Invoking(() => plain with { Kind = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Kind");
        FluentActions.Invoking(() => plain with { Alignment = (PdfTextAlignment)9 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Alignment");

        foreach (var inside in new PdfPoint[] { new(20, 200), new(120, 260), new(70, 230) })
        {
            FluentActions.Invoking(() => plain with { Kind = new PdfCalloutFreeText(inside) }).Should().Throw<ArgumentException>().WithParameterName("Kind");
        }

        foreach (var outside in new PdfPoint[] { new(19, 230), new(121, 230), new(70, 199), new(70, 261) })
        {
            FluentActions.Invoking(() => plain with { Kind = new PdfCalloutFreeText(outside) }).Should().NotThrow();
        }
    }

    [Fact]
    public void A_text_and_a_tip_as_far_as_a_reader_holds_are_written()
    {
        using var document = Open("");
        _ = Annotator.Add(document, default, PdfFreeText.In(new PdfRectangle(3e38, 3e38, 3.3e38, 3.3e38), "x", text => text.PointingAt(new PdfPoint(-3e38, -3e38)).Framed(PdfLineFrame.Default)));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        written.Annotations.Should().ContainSingle();
        written.Diagnostics.Should().BeEmpty();
    }

    private static PdfTextStyle Of(PdfTextFont font) => PdfTextStyle.Default with { Font = font };

    private static PdfDocument Open(string page) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([$"/Resources << >> {page}"]));

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDictionary Entries(PdfDocument document, PdfFreeText text) => Dictionary(document, Annotator.Add(document, default, text));

    private static string Text(PdfDictionary entries, string key) => ((PdfString)entries.Entry(key)!).ToText();

    private static PdfStream Appearance(PdfDocument document, PdfAnnotation annotation) =>
        (PdfStream)Dictionary(document, annotation).GetDictionary(PdfName.Get("AP"))!.Get(PdfName.Get("N"))!;

    private static PdfDictionary Resources(PdfStream form) => form.Dictionary.GetDictionary(PdfName.Resources)!;

    private static string Latin(PdfStream form) => Encoding.Latin1.GetString(form.Decode().Span);

    private static IReadOnlyList<ShownText> Shown(PdfDocument document, PdfAnnotation annotation)
    {
        var form = Appearance(document, annotation);
        return [.. ShownText.Of(Latin(form), Resources(form))];
    }

    private static IEnumerable<string> Validated(PdfDocument document) =>
        new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()!);
}
