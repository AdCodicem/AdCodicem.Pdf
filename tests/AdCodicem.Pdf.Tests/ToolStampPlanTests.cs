using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>The plan of <c>stamp --plan</c> (M09, slice 14): the marks it reads, and what it refuses, as its schema does.</summary>
public class ToolStampPlanTests
{
    private static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(
        Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "adpdf-stamp-plan-1.json"))));

    /// <summary>What the tool refuses and a schema cannot tell: a repeated member, what is no JSON, a rule between values.</summary>
    private static readonly string[] BeyondTheSchema =
    [
        "{",
        """{ "marks": [], "marks": [] }""",
        """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule" }] }] }""",
        """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "{foo}" }] }] }""",
        """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "{piece}" }] }] }""",
        """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode", "barcode": "qr" }] }] }""",
        """{ "marks": [{ "kind": "headerFooter", "header": { "left": "{piece}" } }] }""",
        """{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "id": " " }] }""",
        """{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "language": "?" } }] }""",
        """{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "separators": "{piece-page}", "pieces": [{ "number": "1" }] }] }""",
        """{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [{ "number": "one" }] }] }""",
        """{ "marks": [{ "kind": "exhibit", "french": { "firm": "a", "date": "2026-02-30" }, "pieces": [{ "number": "1" }] }] }""",
        """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "in.pdf", "page": 4 }] }] }""",
    ];

    [Fact]
    public void A_number_as_large_as_a_plan_takes_is_read()
    {
        using var directory = new TempDirectory();
        using var sources = new StampSources(new DocumentOpener(), unbounded: false);
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, """{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "sideMargin": 1000000 }] }""");

        StampPlan.Read(plan, sources).Should().ContainSingle().Which.Mark.Should().BeOfType<PdfHeaderFooter>().Which.SideMargin.Should().Be(1_000_000);
    }

    [Fact]
    public void The_last_page_of_a_document_is_drawn_and_the_document_is_let_go()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "in.pdf");
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "in.pdf", "page": 3 }] }] }""");

        using (var sources = new StampSources(new DocumentOpener(), unbounded: false))
        {
            StampPlan.Read(plan, sources).Should().ContainSingle();
        }

        // Refused, here or on Windows, while something else reads the file.
        var alone = () => File.Open(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        alone.Should().NotThrow();
    }

    [Fact]
    public void An_exhibit_is_read_with_every_member_its_schema_names()
    {
        const string Text = """
            { "marks": [
              {
                "pieces": [{ "pages": "1-2", "title": "Contrat {1}", "number": "2.1" }, { "number": "3 bis", "pages": "3" }],
                "separators": "Exhibit {piece}", "extent": "everyPage", "pageNumbers": "{piece-page} of {piece-pages}",
                "frame": { "lines": 2 }, "place": "bottomLeft", "id": "ours", "under": true, "opacity": 0.5,
                "lines": [{ "text": "Exhibit {piece}" }, { "text": "b", "style": { "size": 8 } }], "style": { "size": 10 }, "kind": "exhibit"
              },
              { "kind": "exhibit", "french": { "date": "2026-12-29", "firm": "Cabinet Martin" }, "extent": "firstPage", "pieces": [{ "number": "1" }] },
              { "kind": "exhibit", "french": { "firm": "Cabinet Martin" }, "pageNumbers": "{piece-page}", "pieces": [{ "number": "1" }] }
            ] }
            """;
        using var directory = new TempDirectory();
        using var sources = new StampSources(new DocumentOpener(), unbounded: false);
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, Text);
        using var json = JsonDocument.Parse(Text);
        Schema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        var style = PdfTextStyle.Default with { Size = (PdfLength)10 };

        var marks = StampPlan.Read(plan, sources).Should().AllBeOfType<PlannedExhibit>().Subject.ToArray();

        marks[0].Exhibit.Should().Be(PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").Line("b", style with { Size = (PdfLength)8 }).NumberPages("{piece-page} of {piece-pages}")
            .OnEveryPage().InsertSeparators("Exhibit {piece}").StyledAs(style).Framed(PdfLineFrame.Default with { Lines = PdfFrameLines.Two }).AtBottomLeft().KnownAs("ours").Under().Faded(0.5).Build());
        marks[0].Pieces.Should().Equal(
            new PdfPiece(PdfExhibitNumber.Create("2.1"), PdfPageSelection.Parse("1-2")) { Title = "Contrat {1}" },
            new PdfPiece(PdfExhibitNumber.Create("3 bis"), PdfPageSelection.Parse("3")));
        marks[1].Exhibit.Should().Be(PdfExhibitStamp.French("Cabinet Martin", new DateOnly(2026, 12, 29)));
        marks[1].Pieces.Should().Equal(new PdfPiece(PdfExhibitNumber.Create("1")));
        marks[2].Exhibit.Should().Be(PdfExhibitStamp.French("Cabinet Martin").ToBuilder().NumberPages("{piece-page}").Build());
    }

    [Fact]
    public void Each_kind_of_mark_is_read_with_every_member_its_schema_names()
    {
        const string Text = """
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json",
              "marks": [
                {
                  "elements": [
                    { "text": "Page {page}", "kind": "text", "style": { "size": 20, "painting": "outlined" } },
                    { "kind": "text", "text": "as the stamp" },
                    { "kind": "rule", "thickness": 2, "color": "#336699" },
                    { "kind": "page", "file": "in.pdf", "page": 2, "size": { "width": 100 } },
                    { "kind": "page", "file": "in.pdf", "size": { "height": 50.5 } },
                    { "kind": "image", "file": "logo.png", "size": "fitPage" }
                  ],
                  "kind": "stamp",
                  "style": { "font": { "families": ["Inter", "serif"], "weight": 700, "slope": "italic" }, "color": 0.5, "characterSpacing": 1, "wordSpacing": -1, "horizontalScale": 90, "language": "fr-FR" },
                  "id": "received", "under": true, "opacity": 0.25, "pages": "2-z",
                  "place": { "verticalOffset": 10, "horizontalOffset": 30, "area": "trimBox", "anchor": "topRight" },
                  "angle": -90,
                  "frame": { "corners": "rounded", "lines": 2, "color": "#FF0000", "fill": 1, "padding": 3 }
                },
                {
                  "kind": "headerFooter",
                  "header": { "left": "a", "center": "b", "right": "c" },
                  "footer": { "center": "{page} / {pages}" },
                  "style": { "font": { "standard": "Times-Bold" } },
                  "sideMargin": 30, "edgeMargin": 12, "skipFirstPage": true, "pages": "1,3", "under": false, "opacity": 1, "id": "pagination", "layer": "Office use", "visibility": "onlyWhenPrinted"
                },
                { "kind": "stamp", "elements": [{ "kind": "rule" }, { "kind": "text", "text": "x" }], "frame": { "lines": 1, "corners": "squared" }, "place": "bottomLeft" }
              ]
            }
            """;
        using var directory = new TempDirectory();
        using var sources = new StampSources(new DocumentOpener(), unbounded: false);
        var style = new PdfTextStyle
        {
            Font = new PdfFamilyTextFont(PdfFontFamily.Create("Inter"), PdfFontFamily.Serif) { Weight = PdfFontWeight.Bold, Slope = PdfFontSlope.Italic },
            Color = new PdfGrayColor(0.5),
            CharacterSpacing = 1,
            WordSpacing = -1,
            HorizontalScale = 90,
            Language = (PdfLanguage)"fr-FR",
        };

        var marks = StampPlan.Read(WritePlan(directory, Text), sources);

        using var json = JsonDocument.Parse(Text);
        Schema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        marks.Should().HaveCount(3);
        var stamp = marks[0].Should().BeOfType<PlannedStamp>().Subject.Stamp;
        var document = stamp.Elements[3].Should().BeOfType<PdfStampPage>().Subject.Document;
        var image = stamp.Elements[5].Should().BeOfType<PdfStampImage>().Subject;
        image.Size.Should().Be(PdfStampSize.FitPage);
        stamp.Should().Be(new PdfStamp(
            [
                new PdfStampLine((PdfStampText)"Page {page}", style with { Size = (PdfLength)20, Painting = PdfTextPainting.Outlined }),
                new PdfStampLine((PdfStampText)"as the stamp"),
                new PdfStampRule(2, new PdfRgbColor(0x33 / 255d, 0x66 / 255d, 0x99 / 255d)),
                new PdfStampPage(document, (PdfPageIndex)1, PdfStampSize.Wide(100)),
                new PdfStampPage(document, default, PdfStampSize.High(50.5)),
                image,
            ])
        {
            Style = style,
            Id = (PdfMarkId)"received",
            Depth = PdfMarkDepth.Under,
            Opacity = (PdfOpacity)0.25,
            Pages = PdfPageSelection.Parse("2-z"),
            Place = new PdfMarkPlace { Anchor = PdfMarkAnchor.TopRight, HorizontalOffset = 30, VerticalOffset = 10, Area = PdfMarkArea.TrimBox },
            Angle = (PdfMarkAngle)270,
            Frame = new PdfLineFrame { Corners = PdfFrameCorners.Rounded, Lines = PdfFrameLines.Two, Color = new PdfRgbColor(1, 0, 0), Fill = PdfColor.White, Padding = 3 },
        });
        marks[1].Mark.Should().Be(new PdfHeaderFooter(
            new PdfHeaderFooterSlots { Left = (PdfStampText)"a", Center = (PdfStampText)"b", Right = (PdfStampText)"c" },
            new PdfHeaderFooterSlots { Center = (PdfStampText)"{page} / {pages}" })
        {
            Style = new PdfTextStyle { Font = PdfTextFont.Standard(PdfStandardFont.TimesBold) },
            SideMargin = 30,
            EdgeMargin = 12,
            SkipFirstPage = true,
            Pages = PdfPageSelection.Parse("1,3"),
            Id = (PdfMarkId)"pagination",
            Layer = (PdfLayerName)"Office use",
            Visibility = PdfVisibility.OnlyWhenPrinted,
        });
        marks[2].Mark.Should().Be(PdfStamp.CreateBuilder().Rule().Line("x").Framed(PdfLineFrame.Default).AtBottomLeft().Build());
        sources.Paths.Should().Equal(Path.Combine(directory.Path, "in.pdf"), Path.Combine(directory.Path, "logo.png"));
    }

    [Theory]
    [InlineData("{", "the plan is not JSON")]
    [InlineData("[]", "the plan is not an object.")]
    [InlineData("{}", "the plan names no marks: give its marks.")]
    [InlineData("""{ "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json", "marks": [] }""", "$schema names another schema than ")]
    [InlineData("""{ "marks": [], "marks": [] }""", "the plan is not JSON")]
    [InlineData("""{ "marks": {} }""", "marks is not an array.")]
    [InlineData("""{ "marks": [] }""", "marks is empty: give one at least.")]
    [InlineData("""{ "mark": [] }""", "the plan has a member 'mark' that adpdf-stamp-plan-1.json does not name.")]
    [InlineData("""{ "marks": [1] }""", "marks[0] is not an object.")]
    [InlineData("""{ "marks": [{}] }""", "marks[0] names no kind: give its kind, one of stamp, headerFooter, exhibit.")]
    [InlineData("""{ "marks": [{ "kind": "seal" }] }""", "marks[0].kind is 'seal', none of stamp, headerFooter, exhibit.")]
    [InlineData("""{ "marks": [{ "kind": "stamp" }] }""", "marks[0] draws nothing: give its elements.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule" }] }] }""", "marks[0].elements: A stamp of rules alone has no width")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "line" }] }] }""", "marks[0].elements[0].kind is 'line', none of text, rule, image, page, barcode.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text" }] }] }""", "marks[0].elements[0] names no text: give its text.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a", "file": "b" }] }] }""", "marks[0].elements[0] has a member 'file' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "{foo}" }] }] }""", "marks[0].elements[0].text: A mark's text is wrong at position 0: no such field")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "{piece}" }] }] }""", "marks[0].elements: The field at position 0 of the text is a piece's, which an exhibit stamp alone fills.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "thickness": 0 }] }] }""", "marks[0].elements[0].thickness: ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "style": {} }] }] }""", "marks[0].elements[0] has a member 'style' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "color": "red" }] }] }""", "marks[0].elements[0].color is not a color: \"#RRGGBB\", or a gray from 0, black, to 1, white.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "color": "#FFF" }] }] }""", "marks[0].elements[0].color is not a color")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "color": "#12345G" }] }] }""", "marks[0].elements[0].color is not a color")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "rule", "color": 2 }] }] }""", "marks[0].elements[0].color: ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode" }] }] }""", "marks[0].elements[0] names no barcode: give its barcode.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode", "barcode": 1 }] }] }""", "marks[0].elements[0].barcode is not a string")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode", "barcode": "qr" }] }] }""", "marks[0].elements[0].barcode: The barcode specification is wrong at position 2: ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode", "barcode": "qr?data=A", "size": "fitPage" }] }] }""", "marks[0].elements[0] has a member 'size' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image" }] }] }""", "marks[0].elements[0] names no file: give its file.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "" }] }] }""", "marks[0].elements[0].file is empty: it names a file.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "page": 1 }] }] }""", "marks[0].elements[0] has a member 'page' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": "large" }] }] }""", "marks[0].elements[0].size is 'large', none of trueSize, fitPage.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": 3 }] }] }""", "marks[0].elements[0].size is not trueSize, fitPage, or an object giving its width or its height.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": {} }] }] }""", "marks[0].elements[0].size is not trueSize, fitPage, or an object giving its width or its height.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": { "width": 1, "height": 1 } }] }] }""", "marks[0].elements[0].size gives a width and a height: proportions are kept, give one.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": { "width": 0 } }] }] }""", "marks[0].elements[0].size.width: A length is above 0")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a", "size": { "depth": 1 } }] }] }""", "marks[0].elements[0].size has a member 'depth' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page" }] }] }""", "marks[0].elements[0] names no file: give its file.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "pieces": [{ "number": "1" }] }] }""", "marks[0] says nothing: give its lines, or french.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "french": { "firm": "a" }, "pieces": [{ "number": "1" }] }] }""", "marks[0] gives its lines and french, which writes them: give one.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }] }] }""", "marks[0] names no pieces: give the pieces the document holds.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [] }] }""", "marks[0].pieces is empty")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [{ "title": "a" }] }] }""", "marks[0].pieces[0] has no number: give its number.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [{ "number": "one" }] }] }""", "marks[0].pieces[0].number: ")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [{ "number": "1", "title": " " }] }] }""", "marks[0].pieces[0].title: ")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pieces": [{ "number": "1", "name": "a" }] }] }""", "marks[0].pieces[0] has a member 'name'")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "kind": "text", "text": "a" }], "pieces": [{ "number": "1" }] }] }""", "marks[0].lines[0] has a member 'kind'")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "angle": 1, "pieces": [{ "number": "1" }] }] }""", "marks[0] has a member 'angle'")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "pages": "1", "pieces": [{ "number": "1" }] }] }""", "marks[0] has a member 'pages'")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "lines": [{ "text": "a" }], "separators": "{piece-page}", "pieces": [{ "number": "1" }] }] }""", "marks[0].separators: ")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "french": {}, "pieces": [{ "number": "1" }] }] }""", "marks[0].french names no firm: give its firm.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "french": { "firm": " " }, "pieces": [{ "number": "1" }] }] }""", "marks[0].french.firm: ")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "french": { "firm": "a", "date": "2026-02-30" }, "pieces": [{ "number": "1" }] }] }""", "marks[0].french.date is '2026-02-30', which is no date: 2026-12-29.")]
    [InlineData("""{ "marks": [{ "kind": "exhibit", "french": { "firm": "a", "city": "b" }, "pieces": [{ "number": "1" }] }] }""", "marks[0].french has a member 'city'")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "image", "file": "a\u0000b" }] }] }""", "marks[0].elements[0].file is 'a\\u0000b', which names no file.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "style": { "size": 3e38 } }] }""", "marks[0].style.size is past 1000000, the largest number a mark is measured with.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "place": { "anchor": "topLeft", "verticalOffset": -1000001 } }] }""", "marks[0].place.verticalOffset is past 1000000, ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "in.pdf", "page": 0 }] }] }""", "marks[0].elements[0].page is not a whole number from 1 to ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "in.pdf", "page": 4 }] }] }""", "marks[0].elements[0]: ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "in.pdf", "text": "a" }] }] }""", "marks[0].elements[0] has a member 'text' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "header": {} }] }""", "marks[0] has a member 'header' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "angle": "90" }] }""", "marks[0].angle is not a finite number.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "opacity": 1.5 }] }""", "marks[0].opacity: The value must be less than or equal to 1.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "under": 1 }] }""", "marks[0].under is not true or false.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "layer": "" }] }""", "marks[0].layer: ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "visibility": "printed" }] }""", "marks[0].visibility is 'printed', none of everywhereAlike, onlyWhenPrinted, onlyOnScreen.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "pages": "0" }] }""", "marks[0].pages: Invalid pages '0'")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "place": "top" }] }""", "marks[0].place is 'top', none of topLeft, ")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "place": 1 }] }""", "marks[0].place is not the name of a place, or an object giving its anchor.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "place": { "left": 1 } }] }""", "marks[0].place has a member 'left' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "frame": { "width": 1 } }] }""", "marks[0].frame has a member 'width' that")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "frame": { "lines": 3 } }] }""", "marks[0].frame.lines is not a whole number from 1 to 2.")]
    [InlineData("""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "frame": { "padding": -1 } }] }""", "marks[0].frame.padding: ")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter" }] }""", "marks[0] says nothing: give a text to its header or its footer.")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": {} }] }""", "marks[0] says nothing: give a text to its header or its footer.")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "middle": "a" } }] }""", "marks[0].header has a member 'middle' that")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "{piece}" } }] }""", "marks[0].header.left: The field at position 0 of the text is a piece's")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "place": "center" }] }""", "marks[0] has a member 'place' that")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "sideMargin": -1 }] }""", "marks[0].sideMargin: A margin is 0 points or more")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "edgeMargin": -1 }] }""", "marks[0].edgeMargin: A margin is 0 points or more")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "id": " " }] }""", "marks[0].id: The value must not be empty.")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "weight": 700 } }] }""", "marks[0].style has a member 'weight' that")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "size": 0 } }] }""", "marks[0].style.size: ")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "language": "?" } }] }""", "marks[0].style.language: ")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "font": { "standard": "Arial" } } }] }""", "marks[0].style.font.standard: The name is not one of the 14 standard fonts'.")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "font": { "weight": 700, "standard": "Courier" } } }] }""", "marks[0].style.font.weight does not go with a standard font, whose name says it all.")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "font": { "name": "Inter" } } }] }""", "marks[0].style.font has a member 'name' that")]
    [InlineData("""{ "marks": [{ "kind": "headerFooter", "header": { "left": "a" }, "style": { "font": { "families": [""] } } }] }""", "marks[0].style.font.families[0]: ")]
    public void A_plan_that_does_not_follow_its_schema_is_refused_naming_the_member_at_fault_and_nothing_is_written(string text, string problem)
    {
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, text);
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("stamp", Path.Combine(directory.Path, "in.pdf"), "-o", output, "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {plan}: {problem}").And.NotContain("Parameter").And.NotContain("Actual value");
        File.Exists(output).Should().BeFalse();

        if (!BeyondTheSchema.Contains(text))
        {
            using var json = JsonDocument.Parse(text);
            Schema.Value.Evaluate(json.RootElement).IsValid.Should().BeFalse("the schema refuses what the tool refuses, where it can tell");
        }
    }

    [Fact]
    public void A_file_a_plan_names_that_cannot_be_read_is_named_with_the_member_that_names_it()
    {
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "page", "file": "none.pdf" }] }] }""");

        var run = ToolRun.Of("stamp", Path.Combine(directory.Path, "in.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {plan}: marks[0].elements[0]: {Path.Combine(directory.Path, "none.pdf")}: ");
    }

    [Fact]
    public void Every_mark_of_a_plan_goes_into_one_save()
    {
        using var directory = new TempDirectory();
        var input = Path.Combine(directory.Path, "in.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");
        var plan = WritePlan(directory, """
            { "marks": [
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "COPY" }], "pages": "1" },
              { "kind": "headerFooter", "footer": { "center": "{page}" }, "skipFirstPage": true }
            ] }
            """);

        var run = ToolRun.Of("stamp", input, "-o", output, "--plan", plan, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        ToolRun.Compact(json.RootElement.GetProperty("marks")).Should().Be("[{\"kind\":\"stamp\",\"id\":\"stamp\",\"pages\":1},{\"kind\":\"headerFooter\",\"id\":\"header-footer\",\"pages\":2}]");
        json.RootElement.GetProperty("marked").GetInt32().Should().Be(3);
        ToolRun.Of("stamp", input, "-o", output, "--plan", plan, "--overwrite").Output.Should().StartWith($"Put 2 marks on 3 of 3 pages into {output}: full rewrite, ");
    }

    [Fact]
    public void Two_marks_of_one_name_on_a_page_are_refused_naming_the_second()
    {
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, """
            { "marks": [
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "pages": "1" },
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "b" }], "pages": "2" },
              { "kind": "stamp", "elements": [{ "kind": "text", "text": "c" }], "pages": "2,3" }
            ] }
            """);

        var run = ToolRun.Of("stamp", Path.Combine(directory.Path, "in.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {plan}: marks[2]: A page the mark goes on was given one known as \"stamp\" already").And.Contain("name one of the two with its id.");
    }

    [Fact]
    public void Pages_the_document_lacks_are_refused_naming_the_mark()
    {
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, """{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "text", "text": "a" }], "pages": "4" }] }""");

        var run = ToolRun.Of("stamp", Path.Combine(directory.Path, "in.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {plan}: marks[0].pages: Invalid pages '4': ");
    }

    [Fact]
    public void A_plan_past_a_mebibyte_is_refused()
    {
        using var directory = new TempDirectory();
        var plan = WritePlan(directory, "{" + new string(' ', PlanFile.MaxLength) + "}");

        var run = ToolRun.Of("stamp", Path.Combine(directory.Path, "in.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Contain("past the 1048576 it may take");
    }

    /// <summary>Writes the plan, beside the document of three pages, <c>in.pdf</c>, it is for.</summary>
    private static string WritePlan(TempDirectory directory, string text)
    {
        ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "in.pdf");
        var path = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(path, text);
        return path;
    }
}
