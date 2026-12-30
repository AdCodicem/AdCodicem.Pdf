using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a stamp is made of (M09, slice 2): its lines and the fields each page fills, its rules and drawings, its frame, its
/// opacity; and what the document holds once of it.
/// </summary>
public sealed class StampContentTests
{
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfName Group = PdfName.Get("Group");

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void What_every_page_says_alike_is_written_once(PdfSaveMode mode)
    {
        using var document = Open(3);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("RECEIVED").Rule().Line("by post").Framed(_ => { }).AtTopRight().Build());
        using var saved = Save(document, mode).Saved;

        var pages = Enumerable.Range(0, 3).Select(page => StampedPage.Of(saved, page)).ToArray();
        pages.Should().OnlyContain(page => StampedPage.OperatorsOf(page.Suffix).EndsWith("BDC q cm Do Q EMC", StringComparison.Ordinal));
        pages.Select(page => FormsOf(page).Should().ContainSingle().Subject).Distinct().Should().ContainSingle();
        Texts(pages[2]).Should().Equal("RECEIVED", "by post");
        pages[0].Resources.ContainsKey(PdfName.Font).Should().BeFalse("the form names the font, and the page does not");
    }

    [Fact]
    public void A_field_says_what_each_page_has()
    {
        using var document = Open(3, "/PageLabels << /Nums [0 << /S /r >> 1 << /S /D /P (A-) >>] >>", "/Title (The file)");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{title}: {page} of {pages}, {{{label}}}").Build());
        var (saved, result) = Save(document);

        using (saved)
        {
            Enumerable.Range(0, 3).SelectMany(page => Texts(StampedPage.Of(saved, page))).Should()
                .Equal("The file: 1 of 3, {i}", "The file: 2 of 3, {A-1}", "The file: 3 of 3, {A-2}");
            result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public void A_text_without_fields_is_written_once_and_says_its_braces()
    {
        using var document = Open(2);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{{draft}}").Build());
        using var saved = Save(document).Saved;
        Texts(StampedPage.Of(saved, 1)).Should().Equal("{draft}");
        FormsOf(StampedPage.Of(saved)).Should().Equal(FormsOf(StampedPage.Of(saved, 1)));
    }

    [Theory]
    [InlineData("/Title ( )", "The title of the metadata")]
    [InlineData("", "The title of the metadata")]
    [InlineData("/Title 12", "The title of the metadata")]
    [InlineData("/Title (Its own)", "Its own")]
    public void The_title_is_the_information_dictionarys_or_the_metadatas(string information, string title)
    {
        const string Packet = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
            <dc:title><rdf:Alt><rdf:li xml:lang="x-default">The title of the metadata</rdf:li></rdf:Alt></dc:title></rdf:Description></rdf:RDF></x:xmpmeta>
            """;
        using var document = Open(1, "/Metadata 50 0 R", information, builder => builder.Stream(50, "/Type /Metadata /Subtype /XML", Packet));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{title}").Build());
        using var saved = Save(document).Saved;
        Texts(StampedPage.Of(saved)).Should().Equal(title);
    }

    [Fact]
    public void A_field_with_nothing_to_say_is_left_out_and_reported()
    {
        using var document = Open(3, "/PageLabels << /Nums [0 << >> 2 << /S /D >>] >>");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("[{title}] [{label}]").Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{title}").KnownAs("title").Build());
        var (saved, result) = Save(document);

        using (saved)
        {
            Texts(StampedPage.Of(saved)).Should().Equal("[] []");
            Texts(StampedPage.Of(saved, 2)).Should().Equal("[] [1]");
            result.Report.Entries.Select(entry => (entry.Code, entry.PageIndex)).Should().Equal(
                (PdfOperationCode.StampFieldEmpty, null),
                (PdfOperationCode.StampFieldEmpty, (PdfPageIndex)0),
                (PdfOperationCode.StampFieldEmpty, (PdfPageIndex)1));
            result.Report.Entries[2].Message.Should().Be("The page at index 1 has an empty label: its mark says nothing for {label}.");
        }
    }

    [Theory]
    [InlineData("{title}")]
    [InlineData("{label}")]
    public void What_the_file_holds_once_is_not_said_on_every_page_past_a_limit(string text)
    {
        var said = new string('n', 1000);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } })
            .Open(File(20, $"/PageLabels << /Nums [0 << /P ({said}) >>] >>", $"/Title ({said})"));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line(text).Build());
        FluentActions.Invoking(() => Save(document)).Should().Throw<PdfLimitExceededException>().WithMessage("*title and labels*");
    }

    /// <summary>Laying out a line holds hundreds of bytes a character: one that long is refused before it is.</summary>
    [Fact]
    public void One_title_of_megabytes_is_refused()
    {
        using var document = Open(1, information: $"/Title ({new string('n', 2_000_000)})");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{title}").Build());
        FluentActions.Invoking(() => Save(document)).Should().Throw<PdfLimitExceededException>().WithMessage("*title and labels*MaxContentCheckLength*");
    }

    [Theory]
    [InlineData(4096, 68_000, false)]
    [InlineData(4097, 68_000, true)]
    [InlineData(4297, 893_000, false)]
    public void A_character_past_a_long_line_weighs_as_much_as_what_laying_it_out_holds(int length, int limit, bool isRefused)
    {
        // The line of 4,096 weighs 65,536, each character past it 4,112, whichever field says it.
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } })
            .Open(File(1, information: $"/Title ({new string('n', length - 1)})"));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{title}{page}").Build());
        var saving = FluentActions.Invoking(() => Save(document));

        if (isRefused)
        {
            saving.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            saving.Should().NotThrow();
        }
    }

    [Fact]
    public void Metadata_cut_by_a_limit_gives_no_title()
    {
        const string Packet = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
            <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Cut</rdf:li></rdf:Alt></dc:title></rdf:Description></rdf:RDF></x:xmpmeta>
            """;
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = Packet.Length + 10 } })
            .Open(File(1, "/Metadata 50 0 R", objects: builder => builder.Stream(50, "/Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode", Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(Packet + new string(' ', 100))) + ">")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("[{title}]").Build());
        var (saved, result) = Save(document);
        using var _ = saved;
        Texts(StampedPage.Of(saved)).Should().Equal("[]");
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StampFieldEmpty);
    }

    [Fact]
    public void An_empty_label_is_reported_once_a_page()
    {
        using var document = Open(2, "/PageLabels << /Nums [0 << >>] >>");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{label}{label}").Line("{label}!").Build());
        var (saved, result) = Save(document);
        saved.Dispose();
        result.Report.Entries.Select(entry => entry.PageIndex).Should().Equal((PdfPageIndex)0, (PdfPageIndex)1);
    }

    [Fact]
    public void What_a_field_changes_the_width_of_is_drawn_on_each_page_around_what_does_not_change()
    {
        using var document = Open(12);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Seen").Rule(2).Line("a page numbered {page}").Framed(frame => frame.Padded(5)).Build());
        using var saved = Save(document).Saved;
        var (first, last) = (StampedPage.Of(saved), StampedPage.Of(saved, 11));

        FormsOf(first).Should().ContainSingle().And.Equal(FormsOf(last));
        Texts(last).Should().Equal("Seen", "a page numbered 12");

        foreach (var page in new[] { first, last })
        {
            var line = ShownText.Of(page.Suffix, page.Resources)[1];
            var shapes = DrawnShape.Of(page.Suffix, page.Resources);
            shapes.Should().HaveCount(2, "the frame, then the rule");

            // The middle of a line half a point within the frame's outer edge, past the padding.
            shapes[0].Origin.X.Should().BeApproximately(line.X - 5.5, 0.01);
            shapes[0].Across.X.Should().BeApproximately(line.End + 5.5, 0.01);
            shapes[1].Origin.X.Should().BeApproximately(line.X, 0.01);
            shapes[1].Across.X.Should().BeApproximately(line.End, 0.01);
            (shapes[1].Up.Y - shapes[1].Origin.Y).Should().BeApproximately(2, 0.001);
        }
    }

    [Fact]
    public void Lines_have_the_stamps_style_but_where_they_have_their_own()
    {
        using var document = Open(1);
        var bold = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"STIX").OfSize(20).Build();
        new PdfStamper(new PdfFontRegistry(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)).AddFont(TestFonts.PathOf(TestFonts.Stix)))).Stamp(document, PdfStamp.CreateBuilder().Line("one").Line("two", bold).Line("three").StyledAs(style => style.InFamily((PdfFontFamily)"Noto Sans").OfSize(30)).Build());
        using var saved = Save(document).Saved;
        var lines = Shown(StampedPage.Of(saved));

        lines.Select(line => line.Font.Contains("Noto", StringComparison.Ordinal)).Should().Equal(true, false, true);
        lines[1].Font.Should().Contain("STIX");

        // One above the other, each in the middle of a line one and a fifth of its size high.
        (lines[0].Y - lines[2].Y).Should().BeApproximately((30 * 1.2) + (20 * 1.2), 0.01);
    }

    [Theory]
    [InlineData(PdfFrameCorners.Squared, PdfFrameLines.One, false, "q RG w re S Q")]
    [InlineData(PdfFrameCorners.Squared, PdfFrameLines.Two, false, "q RG w re re S Q")]
    [InlineData(PdfFrameCorners.Squared, PdfFrameLines.One, true, "q rg re f RG w re S Q")]
    [InlineData(PdfFrameCorners.Rounded, PdfFrameLines.One, false, "q RG w m l c l c l c l c h S Q")]
    [InlineData(PdfFrameCorners.Rounded, PdfFrameLines.Two, true, "q rg m l c l c l c l c h f RG w m l c l c l c l c h m l c l c l c l c h S Q")]
    public void A_frame_is_drawn_first(PdfFrameCorners corners, PdfFrameLines lines, bool filled, string operators)
    {
        using var document = Open(1);
        var red = new PdfRgbColor(1, 0, 0);
        Stamper.Stamp(document, Block(40, 10) with { Frame = new PdfLineFrame { Corners = corners, Lines = lines, Color = red, Fill = filled ? red : null } });
        using var saved = Save(document).Saved;
        StampedPage.OperatorsOf(TextOf(FormOf(saved))).Should().Be($"{operators} q cm Do Q");
    }

    [Fact]
    public void The_lines_of_a_frame_are_around_what_it_holds_and_its_padding()
    {
        using var document = Open(1);
        Stamper.Stamp(document, Block(40, 10) with { Frame = new PdfLineFrame { Lines = PdfFrameLines.Two, Fill = PdfColor.White, Padding = 4 }, Place = new PdfMarkPlace { Anchor = PdfMarkAnchor.BottomLeft } });
        using var saved = Save(document).Saved;
        var page = StampedPage.Of(saved);
        var shapes = DrawnShape.Of(page.Suffix, page.Resources);

        // Two lines of a point, a point and a half apart, then the padding: seven and a half points a side.
        (double, double, double, double)[] expected = [(0, 0, 55, 25), (0.5, 0.5, 54, 24), (3, 3, 49, 19), (7.5, 7.5, 40, 10)];
        shapes.Select(shape => (Rounded(shape.Origin.X), Rounded(shape.Origin.Y), Rounded(shape.Across.X - shape.Origin.X), Rounded(shape.Up.Y - shape.Origin.Y))).Should().Equal(expected);

        static double Rounded(double value) => Math.Round(value, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_faded_stamp_is_taken_as_one_object(bool filled)
    {
        using var document = Open(2, version: "1.3");
        var stamp = PdfStamp.CreateBuilder().Line(filled ? "Page {page}" : "COPY").Framed(frame => frame.Filled(PdfColor.White)).Faded(0.4).Build();
        Stamper.Stamp(document, stamp);
        Stamper.Stamp(document, stamp with { Id = PdfMarkId.Create("again") });
        var (saved, result) = Save(document);

        using (saved)
        {
            var pages = Enumerable.Range(0, 2).Select(page => StampedPage.Of(saved, page)).ToArray();

            foreach (var page in pages)
            {
                StampedPage.OperatorsOf(page.Suffix).Should().Be("Q BDC q gs cm Do Q EMC BDC q gs cm Do Q EMC");
                DrawnShape.Of(page.Suffix, page.Resources).Should().OnlyContain(shape => Math.Abs(shape.Opacity - 0.4) < 1e-9);
                FormsOf(page).Should().HaveCount(2);

                foreach (var id in FormsOf(page))
                {
                    var group = ((PdfStream)saved.GetObject(id)).Dictionary.Get(Group).AsDictionary()!;
                    group.Get(PdfName.Get("S")).Should().Be(PdfName.Get("Transparency"));
                }
            }

            pages.SelectMany(page => page.Resources.Get(PdfName.Get("ExtGState")).AsDictionary()!).Select(state => ((PdfReference)state.Value).Id).Distinct().Should().ContainSingle();
            FormsOf(pages[0]).SequenceEqual(FormsOf(pages[1])).Should().Be(!filled);
            saved.Version.ToString().Should().Be("1.4");
            result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised);
        }
    }

    [Fact]
    public void An_opaque_stamp_needs_no_transparency()
    {
        using var document = Open(1, version: "1.3");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Faded(1).Build());
        using var saved = Save(document).Saved;
        saved.Version.ToString().Should().Be("1.3");
        FormOf(saved).Dictionary.ContainsKey(Group).Should().BeFalse();
    }

    [Fact]
    public void Stamps_are_equal_where_all_they_hold_is()
    {
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Build();
        stamp.Should().Be(PdfStamp.CreateBuilder().Line("COPY").Build()).And.Be(stamp with { });
        stamp.GetHashCode().Should().Be(PdfStamp.CreateBuilder().Line("COPY").Build().GetHashCode());

        PdfStamp[] others =
        [
            PdfStamp.CreateBuilder().Line("copy").Build(),
            stamp with { Style = PdfTextStyle.CreateBuilder().OfSize(9).Build() },
            stamp with { Frame = PdfLineFrame.Default },
            stamp with { Place = new PdfMarkPlace { Anchor = PdfMarkAnchor.TopLeft } },
            stamp with { Angle = PdfMarkAngle.Create(3) },
            stamp with { Pages = PdfPageSelection.Create(0) },
            stamp with { Id = PdfMarkId.Create("other") },
            stamp with { Opacity = (PdfOpacity)0.5 },
            stamp with { Depth = PdfMarkDepth.Under },
        ];
        others.Should().NotContain(stamp).And.OnlyHaveUniqueItems();
        stamp.Equals(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public async Task An_asynchronous_save_writes_the_same_bytes(PdfSaveMode mode)
    {
        using var document = Open(2);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(20, 10, canvas => canvas.Content.Rectangle(0, 0, 20, 10).Fill()).Line("{page}").Faded(0.5).Build());
        var output = new MemoryStream();
        _ = await document.SaveAsync(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().Should().Equal(Bytes(document, mode));
    }

    [Fact]
    public void A_drawing_is_drawn_once_by_each_save_and_shown_within_its_box()
    {
        var drawn = 0;
        using var document = Open(3);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(50, 20, canvas =>
        {
            drawn++;
            canvas.Content.Rectangle(-10, -10, 500, 500).Fill();
            canvas.DrawText("drawn", 2, 2, PdfTextStyle.Default);
        }).Line("{page}").Build());
        drawn.Should().Be(0);
        using var saved = Save(document).Saved;
        drawn.Should().Be(1);

        var page = StampedPage.Of(saved, 2);
        Texts(page).Should().Equal("drawn", "3");
        var form = DrawnShape.Of(page.Suffix, page.Resources).Should().ContainSingle().Which.Forms[^1];
        ((PdfStream)saved.GetObject(form)).Dictionary.Get(PdfName.Get("BBox")).AsArray()!.Select(number => number.AsNumber()).Should().Equal(0, 0, 50, 20);
        _ = Bytes(document);
        drawn.Should().Be(2);
    }

    [Fact]
    public void What_a_drawing_throws_ends_the_save_and_its_canvas_serves_no_more()
    {
        IPdfCanvas? kept = null;
        using var document = Open(1);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(50, 20, Fail).Build());
        FluentActions.Invoking(() => Save(document)).Should().Throw<InvalidDataException>().WithMessage("mine");
        FluentActions.Invoking(() => kept!.DrawText("late", 0, 0, PdfTextStyle.Default)).Should().Throw<InvalidOperationException>();

        void Fail(IPdfCanvas canvas)
        {
            kept = canvas;
            throw new InvalidDataException("mine");
        }
    }

    [Fact]
    public void Two_marks_a_page_would_know_by_one_name_are_refused()
    {
        using var document = Open(3);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(1).Build());
        var second = PdfStamp.CreateBuilder().Line("PAID").Build();

        FluentActions.Invoking(() => Stamper.Stamp(document, second)).Should().Throw<InvalidOperationException>().WithMessage("*\"stamp\"*KnownAs*");
        document.Changes!.PageEdits.Should().ContainSingle("no page is marked where one is refused");
        Stamper.Stamp(document, second with { Pages = PdfPageSelection.Create(0, 2) });
        Stamper.Stamp(document, second.ToBuilder().KnownAs("paid").Build());

        using var saved = Save(document).Saved;
        Texts(StampedPage.Of(saved, 1)).Should().Equal("COPY", "PAID");
        Texts(StampedPage.Of(saved, 2)).Should().Equal("PAID", "PAID");
        FluentActions.Invoking(() => Stamper.Stamp(document, second)).Should().Throw<InvalidOperationException>("a save leaves the marks on the document it saves");
    }

    [Fact]
    public void A_stamp_drawn_with_two_registries_is_written_with_each()
    {
        using var document = Open(2);
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Build();
        Stamper.Stamp(document, stamp);
        new PdfStamper().Stamp(document, stamp with { Id = PdfMarkId.Create("other") });
        using var saved = Save(document).Saved;
        FormsOf(StampedPage.Of(saved)).Should().HaveCount(2).And.Equal(FormsOf(StampedPage.Of(saved, 1)));
    }

    private static PdfStamp Block(double width, double height) =>
        PdfStamp.CreateBuilder().Drawing(width, height, canvas => canvas.Content.Rectangle(0, 0, width, height).Fill()).Build();

    private static List<ShownText> Shown(StampedPage page) => ShownText.Of(page.Suffix, page.Resources);

    private static IEnumerable<string> Texts(StampedPage page) => Shown(page).Select(line => line.Text);

    private static PdfObjectId[] FormsOf(StampedPage page) =>
        [.. page.Resources.Get(PdfName.XObject).AsDictionary()!.Select(entry => ((PdfReference)entry.Value).Id)];

    private static PdfStream FormOf(PdfDocument saved) => (PdfStream)saved.GetObject(FormsOf(StampedPage.Of(saved))[0]);

    private static string TextOf(PdfStream stream) => System.Text.Encoding.Latin1.GetString(stream.Decode().Span);

    private static PdfDocument Open(int pages, string catalog = "", string information = "", Action<TestPdfBuilder>? objects = null, string version = "1.7") =>
        new PdfReader().Open(File(pages, catalog, information, objects, version));

    private static byte[] File(int pages, string catalog = "", string information = "", Action<TestPdfBuilder>? objects = null, string version = "1.7")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, pages).Select(page => string.Create(CultureInfo.InvariantCulture, $"{page} 0 R ")))}] /Count {pages} /MediaBox [0 0 200 200] >>")
            .WithObject(3, $"<< {information} >>")
            .Stream(4, "", "0 0 10 10 re f");
        objects?.Invoke(builder);

        for (var page = 0; page < pages; page++)
        {
            _ = builder.WithObject(10 + page, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        }

        return builder.BuildClassic(1, trailerEntries: "/Info 3 0 R", version: version);
    }

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static (PdfDocument Saved, PdfSaveResult Result) Save(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode });
        return (new PdfReader().Open(output.ToArray()), result);
    }
}
