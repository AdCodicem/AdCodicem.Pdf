using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What marks do to the PDF/A or PDF/UA claim of the document they are put on (<see cref="PdfStampOptions.Conformance"/>), and what their
/// content is marked as.
/// </summary>
public sealed class StampConformanceTests
{
    internal const string A1 = "pdfaid:part=\"1\" pdfaid:conformance=\"B\"";
    internal const string A2 = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"";
    private const string A2A = "pdfaid:part=\"2\" pdfaid:conformance=\"A\"";
    private const string A3 = "pdfaid:part=\"3\" pdfaid:conformance=\"B\"";
    private const string A3U = "pdfaid:part=\"3\" pdfaid:conformance=\"U\"";
    internal const string A4 = "pdfaid:part=\"4\" pdfaid:rev=\"2020\"";
    internal const string UA1 = "pdfuaid:part=\"1\"";
    internal const string UA2 = "pdfuaid:part=\"2\"";

    private static readonly PdfPageIndex First = (PdfPageIndex)0;
    private static readonly PdfFontRegistry Fonts = new();
    private static readonly PdfStamper Refusing = new(Fonts);
    private static readonly PdfStamper Removing = new(Fonts, options => options.RemoveBrokenClaims());

    /// <summary>Marks a claim forbids: the claim, the components of the output intent, the mark, what the refusal says.</summary>
    public static TheoryData<string, int, string, string> Broken => new()
    {
        { A1, 3, "standard", "*PDF/A-1b*Helvetica*ISO 19005-1, 6.3.4*RemoveBrokenClaims*" },
        { A2, 3, "standard", "*PDF/A-2b*ISO 19005-2, 6.2.11.4.1*" },
        { A3U, 3, "standard", "*PDF/A-3u*ISO 19005-3, 6.2.11.4.1*" },
        { A4, 3, "standard", "*PDF/A-4*ISO 19005-4, 6.2.10.4.1*" },
        { UA1, 0, "standard", "*PDF/UA-1*ISO 14289-1, 7.21.4.1*" },
        { UA2, 0, "standard", "*PDF/UA-2*ISO 14289-2, 8.4.5.5.1*" },
        { A1, 4, "red", "*device's RGB*output intent of CMYK*ISO 19005-1, 6.2.3.3*" },
        { A2, 1, "red", "*output intent of gray*ISO 19005-2, 6.2.4.3*" },
        { A3, 3, "cyan", "*device's CMYK*output intent of RGB*" },
        { A4, 0, "plain", "*device's gray*no output intent*ISO 19005-4, 6.2.4.3*" },
        { A2, 4, "red rule", "*a rule of the stamp*" },
        { A2, 4, "red frame", "*the stamp's frame*" },
        { A2, 4, "red fill", "*the inside of the stamp's frame*" },
        { A1, 3, "faded", "*the mark's opacity*PDF/A-1 forbids (ISO 19005-1, 6.4)*" },
        { A2, 0, "faded", "*the mark's opacity*no output intent*ISO 19005-2, 6.2.10*" },
        { A4, 0, "faded", "*ISO 19005-4, 6.2.9*" },
        { A1, 3, "faded image", "*the transparency of an image*6.4*" },
        { A2, 4, "RGB image", "*an image of the stamp is in the device's RGB*" },
        { A2, 0, "gray image", "*an image of the stamp is in the device's gray*" },
        { A2, 3, "CMYK image", "*an image of the stamp is in the device's CMYK*" },
    };

    /// <summary>Marks a claim allows.</summary>
    public static TheoryData<string, int, string> Kept => new()
    {
        { A1, 3, "plain" },
        { A1, 4, "cyan" },
        { A1, 3, "RGB image" },
        { A1, 4, "CMYK image" },
        { A2, 1, "plain" },
        { A2, 3, "red" },
        { A2, 3, "faded" },
        { A2, 3, "red fill" },
        { A3, 3, "faded image" },
        { A4, 4, "cyan" },
        { UA1, 0, "red" },
        { UA1, 0, "faded" },
        { UA1, 0, "RGB image" },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void A_mark_that_breaks_a_claim_is_refused_before_anything_changes(string claim, int components, string mark, string message)
    {
        using var document = Open(Claiming(claim, components));

        FluentActions.Invoking(() => Refusing.Stamp(document, Mark(mark))).Should().Throw<PdfConformanceException>().WithMessage(message);

        (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Broken))]
    public void A_mark_that_breaks_a_claim_is_put_and_the_claim_taken_out_where_the_caller_says_so(string claim, int components, string mark, string message)
    {
        _ = message;

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Claiming(claim, components));
            Removing.Stamp(document, Mark(mark));
            var (saved, result) = OverlaidDocument.Save(document, mode);

            using (saved)
            {
                saved.Claims.Read().Any.Should().BeFalse();
                PacketOf(saved).Should().Contain("kept", "the rest of the metadata stays");
            }

            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StampConformanceClaimRemoved)
                .Which.Message.Should().StartWith($"The PDF/{(claim.Contains("pdfua", StringComparison.Ordinal) ? "UA" : "A")}-").And.Contain("claim was removed: ");
        }
    }

    [Theory]
    [MemberData(nameof(Kept))]
    public void A_mark_that_holds_to_a_claim_leaves_it(string claim, int components, string mark)
    {
        foreach (var stamper in (PdfStamper[])[Refusing, Removing])
        {
            using var document = Open(Claiming(claim, components));
            var claimed = document.Claims.Read();
            stamper.Stamp(document, Mark(mark));
            var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

            using (saved)
            {
                saved.Claims.Read().Should().Be(claimed);
            }

            result.Report.Contains(PdfOperationCode.StampConformanceClaimRemoved).Should().BeFalse();
        }
    }

    [Fact]
    public void Only_the_claim_broken_is_taken_out()
    {
        using (var other = Open(Claiming($"{A1} {UA1}", 3, language: "")))
        {
            Removing.Stamp(other, Mark("plain"));
            other.Claims.Read().Claims.Should().Be(new ConformanceClaims(1, "B"));
        }

        using var document = Open(Claiming($"{A1} {UA1}", 3));
        Removing.Stamp(document, Mark("faded"));

        document.Claims.Read().Claims.Should().Be(new ConformanceClaims(PdfUAPart: 1));
        Removing.Stamp(document, Mark("standard"));

        document.Claims.Read().Any.Should().BeFalse();
        document.PendingReport.Entries.Select(entry => entry.Message[..18]).Should().Equal("The PDF/A-1b claim", "The PDF/UA-1 claim");
    }

    [Theory]
    [InlineData(UA1, "*language*ISO 14289-1, 7.2)*")]
    [InlineData(UA2, "*language*ISO 14289-2, 8.4.4)*")]
    public void A_text_whose_language_nothing_states_breaks_a_pdf_ua_claim(string claim, string message)
    {
        using var document = Open(Claiming(claim, 0, language: ""));
        var french = PdfStamp.CreateBuilder().Line("COPIE", PdfTextStyle.CreateBuilder().InLanguage((PdfLanguage)"fr").Build()).Build();

        FluentActions.Invoking(() => Refusing.Stamp(document, Mark("plain"))).Should().Throw<PdfConformanceException>().WithMessage(message);
        Refusing.Stamp(document, french);

        document.Claims.Read().Any.Should().BeTrue();
    }

    [Theory]
    [InlineData(A2, 3, A2, 3, null)]
    [InlineData(A2, 3, A3, 3, null)]
    [InlineData(A3, 3, A2A, 3, null)]
    [InlineData(A2A, 3, A3U, 3, null)]
    [InlineData(A4, 3, A4, 1, null)]
    [InlineData(A2, 3, A2, 0, null)]
    [InlineData(A2, 3, "", 0, "*claims no PDF/A*holds to PDF/A-2b*")]
    [InlineData(A2, 3, A1, 3, "*claims PDF/A-1b*")]
    [InlineData(A1, 3, A2, 3, "*claims PDF/A-2b*holds to PDF/A-1b*")]
    [InlineData(A4, 3, A2, 3, "*claims PDF/A-2b*holds to PDF/A-4*")]
    [InlineData(A2A, 3, A2, 3, "*claims PDF/A-2b*holds to PDF/A-2a*")]
    [InlineData(A2, 4, A2, 3, "*output intent of RGB*output intent of CMYK*6.2.4.3*")]
    [InlineData(A2, 0, A2, 3, "*output intent of RGB*no output intent*")]
    [InlineData(A2, 0, A2, 1, "*the page the stamp draws is in the device's gray*no output intent*")]
    [InlineData(UA1, 0, UA1, 0, null)]
    [InlineData(UA1, 0, A2, 3, null)]
    [InlineData(UA1, 0, A1, 3, "*neither PDF/UA nor PDF/A-2*ISO 14289-1, 7.21)*")]
    [InlineData(UA2, 0, "", 0, "*ISO 14289-2, 8.4.5)*")]
    public void A_page_drawn_is_held_to_what_its_own_document_claims(string claim, int components, string brought, int its, string? message)
    {
        using var document = Open(Claiming(claim, components));
        using var letterhead = Open(Claiming(brought, its));
        var stamp = PdfStamp.CreateBuilder().Page(letterhead).Under().Build();
        var stamping = FluentActions.Invoking(() => Refusing.Stamp(document, stamp));

        if (message is null)
        {
            stamping.Should().NotThrow();
        }
        else
        {
            stamping.Should().Throw<PdfConformanceException>().WithMessage(message);
            (document.Changes?.IsEmpty ?? true).Should().BeTrue();
            Removing.Stamp(document, stamp);
        }

        document.Claims.Read().Any.Should().Be(message is null);
    }

    [Fact]
    public void An_image_refused_after_a_page_was_brought_leaves_nothing_of_either()
    {
        using var document = Open(Claiming(A2, 4));
        using var letterhead = Open(Claiming(A2, 4));
        var stamp = PdfStamp.CreateBuilder().Page(letterhead).Image(Image(3)).Build();

        FluentActions.Invoking(() => Refusing.Stamp(document, stamp)).Should().Throw<PdfConformanceException>();

        (document.Changes?.IsEmpty ?? true).Should().BeTrue();
    }

    [Fact]
    public void An_image_brought_already_is_judged_again_under_the_claim_in_force()
    {
        using var document = Open(Claiming(A2, 4));
        var image = Image(3);
        Removing.Stamp(document, PdfStamp.CreateBuilder().Image(image).Build());
        document.SetObject(new PdfObjectId(4, 0), Open(Claiming(A2, 4)).GetObject(new PdfObjectId(4, 0)));

        FluentActions.Invoking(() => Refusing.Stamp(document, PdfStamp.CreateBuilder().Image(image).KnownAs("again").Build())).Should().Throw<PdfConformanceException>();
    }

    [Fact]
    public void An_image_a_later_version_reads_breaks_pdf_a_1()
    {
        using var document = Open(Claiming(A1, 1));
        var deep = PdfImageSource.FromStream(() => new MemoryStream(Png(2, 2, 16, 0, new byte[10])));

        FluentActions.Invoking(() => Refusing.Stamp(document, PdfStamp.CreateBuilder().Image(deep).Build()))
            .Should().Throw<PdfConformanceException>().WithMessage("*an image of the stamp needs PDF 1.5, and PDF/A-1 is PDF 1.4*");
    }

    /// <summary>What a caller draws that breaks PDF/A-1 with a CMYK output intent, or not.</summary>
    public static TheoryData<string, bool> Drawings => new()
    {
        { "nothing", false },
        { "gray", false },
        { "cyan", false },
        { "opaque", false },
        { "indexed", false },
        { "of no color space", false },
        { "of an array of nothing", false },
        { "red", true },
        { "red line", true },
        { "faded", true },
        { "faded line", true },
        { "blended", true },
        { "standard", true },
        { "red text", true },
        { "red block", true },
        { "inline", true },
        { "abbreviated", true },
        { "indexed red", true },
        { "interpolated", true },
        { "interpolated in short", true },
        { "not interpolated", false },
        { "Flate", false },
        { "LZW", true },
        { "LZWDecode after another", true },
        { "Crypt", true },
    };

    [Theory]
    [MemberData(nameof(Drawings))]
    public void What_a_caller_draws_is_judged_as_it_is_drawn(string drawing, bool breaks)
    {
        foreach (var inStamp in (bool[])[false, true])
        {
            using var refused = Open(Claiming(A1, 4));
            Put(Refusing, refused);
            var saving = FluentActions.Invoking(() => OverlaidDocument.Save(refused, PdfSaveMode.FullRewrite).Written.Dispose());

            if (breaks)
            {
                saving.Should().Throw<PdfConformanceException>().WithMessage("*PDF/A-1b*drawing*");
            }
            else
            {
                saving.Should().NotThrow();
            }

            foreach (var mode in Enum.GetValues<PdfSaveMode>())
            {
                using var document = Open(Claiming(A1, 4));
                Put(Removing, document);
                document.Claims.Read().Any.Should().BeTrue("nothing is known before the save");

                // Each save judges anew, and leaves the document as it was.
                for (var i = 0; i < 2; i++)
                {
                    var (saved, result) = OverlaidDocument.Save(document, mode);

                    using (saved)
                    {
                        saved.Claims.Read().Any.Should().Be(!breaks);
                        PacketOf(saved).Should().Contain("kept");
                    }

                    result.Report.Count(PdfOperationCode.StampConformanceClaimRemoved).Should().Be(breaks ? 1 : 0);
                }
            }

            void Put(PdfStamper stamper, PdfDocument document)
            {
                if (inStamp)
                {
                    stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(100, 100, canvas => Draw(canvas, drawing)).Build());
                }
                else
                {
                    stamper.Draw(document, First, canvas => Draw(canvas, drawing));
                }
            }
        }
    }

    /// <summary>The drawings that know their page: each is judged on each page, and one the pages before did not draw breaks the claim where it comes.</summary>
    [Theory]
    [InlineData("stamp")]
    [InlineData("exhibit")]
    [InlineData("bates")]
    public void What_a_drawing_draws_on_one_page_alone_is_judged(string mark)
    {
        var claiming = Claiming(A1, 4, pages: 3);

        foreach (var drawing in (string[])["gray", "red", "faded", "red text"])
        {
            using var refused = Open(claiming);
            Put(Refusing, refused, mark, drawing);
            var saving = FluentActions.Invoking(() => OverlaidDocument.Save(refused, PdfSaveMode.FullRewrite).Written.Dispose());

            if (drawing == "gray")
            {
                saving.Should().NotThrow();
            }
            else
            {
                saving.Should().Throw<PdfConformanceException>().WithMessage("*PDF/A-1b*drawing*");
            }

            using var removed = Open(claiming);
            Put(Removing, removed, mark, drawing);
            var (saved, result) = OverlaidDocument.Save(removed, PdfSaveMode.FullRewrite);

            using (saved)
            {
                saved.Claims.Read().Any.Should().Be(drawing == "gray");
                result.Report.Count(PdfOperationCode.StampConformanceClaimRemoved).Should().Be(drawing == "gray" ? 0 : 1);
            }
        }

        static void Put(PdfStamper stamper, PdfDocument document, string mark, string drawing)
        {
            switch (mark)
            {
                case "stamp":
                    stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(10, 10, (canvas, page) => DrawOn(canvas, page.Number, drawing)).Build());
                    break;
                case "exhibit":
                    var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit").OnEveryPage().Drawing(10, 10, (canvas, page) => DrawOn(canvas, page.Number, drawing)).Build();
                    stamper.Stamp(document, exhibit, [new(PdfExhibitNumber.Create("1"))]);
                    break;
                default:
                    stamper.Number(document, PdfBatesNumbering.CreateBuilder().Drawing(10, 10, (canvas, page) => DrawOn(canvas, page.Number, drawing)).Build(), PdfBatesNumber.Create(1));
                    break;
            }
        }

        static void DrawOn(IPdfCanvas canvas, int page, string drawing) => Draw(canvas, page == 2 ? drawing : "gray");
    }

    [Fact]
    public void One_stamp_put_under_two_policies_is_judged_by_each_on_its_pages()
    {
        // The page the refusing stamper marks is the second at the save, and the one stamp is laid once for both.
        Put(red: 1).Should().NotThrow();
        Put(red: 2).Should().Throw<PdfConformanceException>();

        static Action Put(int red) => () =>
        {
            var stamp = PdfStamp.CreateBuilder().Drawing(10, 10, (canvas, page) => Draw(canvas, page.Number == red ? "red" : "gray")).OnPages(0).Build();
            using var document = Open(Claiming(A1, 4, pages: 2));
            Refusing.Stamp(document, stamp);
            document.Pages.Move(First, (PdfPageIndex)1);
            Removing.Stamp(document, stamp);
            OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();
        };
    }

    [Fact]
    public void A_drawing_whose_content_is_the_caller_s_starts_in_a_gray_no_output_intent_shows()
    {
        using var document = Open(Claiming(A2, 0));
        Refusing.Draw(document, First, canvas => _ = canvas.Content);

        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<PdfConformanceException>().WithMessage("*device's gray*no output intent*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refusal_the_caller_s_drawing_catches_ends_the_save_all_the_same(bool inStamp)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        using var document = Open(Claiming(A1, 4));

        if (inStamp)
        {
            Refusing.Stamp(document, PdfStamp.CreateBuilder().Drawing(10, 10, Caught).Build());
        }
        else
        {
            Refusing.Draw(document, First, Caught);
        }

        FluentActions.Invoking(() => document.Save(path)).Should().Throw<PdfConformanceException>().WithMessage("*device's RGB*");
        File.Exists(path).Should().BeFalse("a save refused leaves no file");

        static void Caught(IPdfCanvas canvas)
        {
            FluentActions.Invoking(() => canvas.Content.SetFillColor(new PdfRgbColor(1, 0, 0))).Should().Throw<PdfConformanceException>();
            FluentActions.Invoking(() => canvas.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = PdfOpacity.Create(0.5) })).Should().Throw<PdfConformanceException>();
        }
    }

    [Fact]
    public void Glyphs_the_caller_shaped_are_held_to_their_color_and_not_to_the_font_of_the_style()
    {
        using var document = Open(Claiming(A1, 4));
        var standard = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).Build();
        var face = Fonts.Faces[0];
        var run = new PdfGlyphRun(face, "A", [new PdfGlyph(5, 0, 600)]);
        Refusing.Draw(document, First, canvas => canvas.DrawGlyphs(run, 0, 0, standard));

        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose()).Should().NotThrow();
    }

    [Theory]
    [InlineData($"{A2} {UA1}", false, false)]
    [InlineData($"{A2} {UA1}", true, true)]
    [InlineData(A2, true, true)]
    [InlineData(UA1, true, true)]
    public void A_claim_a_save_could_not_take_out_falls_as_a_drawing_is_put(string claim, bool parses, bool direct)
    {
        foreach (var stamper in (PdfStamper[])[Removing, Refusing])
        {
            using var document = Open(Claiming(claim, 3, parses: parses));

            if (direct)
            {
                var catalog = document.Catalog!.Clone();
                catalog.Set(PdfName.Metadata, document.Catalog!.Get(PdfName.Metadata)!);
                document.SetObject(new PdfObjectId(1, 0), catalog);
            }

            stamper.Draw(document, First, canvas => canvas.Content.Rectangle(0, 0, 1, 1).Fill());

            document.Claims.Read().Any.Should().Be(stamper == Refusing);
            document.PendingReport.Entries.Should().HaveCount(stamper == Refusing ? 0 : claim.Split(' ').Count(static said => said.Contains(":part=", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void A_mark_that_breaks_nothing_leaves_a_claim_a_save_could_not_take_out()
    {
        using var document = Open(Claiming(A2, 3, parses: false));

        Removing.Stamp(document, Mark("plain"));

        document.Claims.Read().Any.Should().BeTrue();
    }

    [Fact]
    public void A_packet_that_does_not_decode_whole_is_one_that_does_not_parse()
    {
        using var document = Open(Claiming(A2, 4));
        using var compressed = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(Encoding.UTF8.GetBytes(PacketOf(document) + new string(' ', 40)));
        }

        // The packet is whole; the spaces after it are not.
        using var cut = Open(ImposedDocument.Of([""], "/Metadata 4 0 R /OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>] /Lang (en)", file => file
            .Stream(4, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", compressed.ToArray()[..^20])
            .Stream(5, "/N 4", "profile")));
        cut.Claims.Read().Any.Should().BeTrue();

        cut.Claims.Late().Should().BeNull();
    }

    [Fact]
    public void A_claim_only_a_comment_of_the_packet_makes_is_none_a_save_takes_out()
    {
        using var document = Open(Claiming("", 3, comment: "<!-- <x xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='2' pdfaid:conformance='B'/> -->"));

        document.Claims.Read().Any.Should().BeFalse();
        document.Claims.Late().Should().BeNull();
    }

    [Fact]
    public void The_claim_is_read_again_where_the_catalog_names_other_metadata()
    {
        using var document = Open(Claiming(A2, 3));
        document.Claims.Read().Any.Should().BeTrue();
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Metadata, ((PdfDictionary)catalog.GetArray(PdfName.Get("OutputIntents"))![0]).GetRaw(PdfName.Get("DestOutputProfile"))!);
        catalog.Get(PdfName.Metadata).Should().BeOfType<PdfStream>();
        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.Claims.Read().Any.Should().BeFalse();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(A1, false)]
    [InlineData(A2, true)]
    [InlineData(UA1, true)]
    public void A_character_no_font_has_is_drawn_as_a_box_where_the_claim_forbids_the_glyph_of_a_missing_one(string claim, bool drawsBox)
    {
        Drawn(claim).Contains(" re\n", StringComparison.Ordinal).Should().Be(drawsBox);

        static string Drawn(string claim)
        {
            using var document = Open(Claiming(claim, 3));
            Refusing.Draw(document, First, canvas => canvas.DrawText("a\uE123", 0, 0, PdfTextStyle.Default));
            using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
            return StampedPage.Of(saved).Suffix;
        }
    }

    [Fact]
    public void Metadata_that_does_not_parse_is_left_out_with_the_claim_a_mark_breaks()
    {
        using var document = Open(Claiming(A1, 3, parses: false));
        Removing.Stamp(document, Mark("faded"));

        document.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith("The PDF/A-1 claim no longer holds: ").And.EndWith("the metadata was left out.");
    }

    [Fact]
    public void A_drawing_is_refused_where_metadata_changed_since_no_longer_lets_the_save_take_the_claim_out()
    {
        using var document = Open(Claiming(A1, 4));
        Removing.Draw(document, First, canvas => Draw(canvas, "red"));
        document.SetObject(new PdfObjectId(4, 0), Open(Claiming(A1, 4, parses: false)).GetObject(new PdfObjectId(4, 0)));

        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<PdfConformanceException>();
    }

    [Fact]
    public void The_claim_falls_in_metadata_the_caller_changed_too()
    {
        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Claiming(A1, 4));
            document.SetObject(new PdfObjectId(4, 0), Open(Claiming($"{A1} xmp:Nickname=\"changed\"", 4)).GetObject(new PdfObjectId(4, 0)));
            Removing.Draw(document, First, canvas => Draw(canvas, "red"));

            using var saved = OverlaidDocument.Save(document, mode).Written;

            saved.Claims.Read().Any.Should().BeFalse();
            PacketOf(saved).Should().Contain("changed");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_claim_only_the_catalog_could_lose_refuses_the_mark_where_no_object_is_the_catalog(bool parses)
    {
        // The trailer holds the catalog itself, which no object can then be written again for.
        var claiming = Encoding.UTF8.GetString(((PdfStream)Open(Claiming(A1, 4, parses: parses)).GetObject(new PdfObjectId(4, 0))).Decode().Span);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Pages /Count 1 /MediaBox [0 0 200 300] /Kids [2 0 R] >>")
            .WithObject(2, "<< /Type /Page /Parent 1 0 R >>")
            .Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(claiming))
            .Stream(5, "/N 4", "profile");
        var direct = Encoding.Latin1.GetString(file.BuildClassic(1))
            .Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 1 0 R /Metadata 4 0 R /OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>] >>", StringComparison.Ordinal);

        foreach (var put in (Action<PdfDocument>[])[document => Removing.Stamp(document, Mark("faded")), document => Removing.Draw(document, First, canvas => Draw(canvas, "red"))])
        {
            using var document = Open(Encoding.Latin1.GetBytes(direct));
            var saving = FluentActions.Invoking(() =>
            {
                put(document);
                using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
                saved.Claims.Read().Any.Should().BeFalse();
            });

            if (parses)
            {
                saving.Should().NotThrow();
            }
            else
            {
                saving.Should().Throw<PdfConformanceException>().WithMessage("*cannot be taken out of this document as it is*full save*");
            }
        }
    }

    [Theory]
    [InlineData("cyan", true)]
    [InlineData("red", false)]
    public void A_repaired_file_keeps_its_metadata_in_an_update_whatever_a_drawing_draws(string drawing, bool keeps)
    {
        using var document = Open(Claiming(A1, 4)[..^60]);
        document.WasRepaired.Should().BeTrue();
        Removing.Draw(document, First, canvas => Draw(canvas, drawing));

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;

        saved.Claims.Read().Any.Should().Be(keeps);
        PacketOf(saved).Should().Contain("kept");
    }

    [Theory]
    [InlineData("cyan", true)]
    [InlineData("red", false)]
    public void A_repaired_file_keeps_the_metadata_an_edit_gave_it_whatever_a_drawing_draws(string drawing, bool keeps)
    {
        using var document = Open(Claiming(A1, 4)[..^60]);
        document.SetObject(new PdfObjectId(4, 0), Open(Claiming($"{A1} xmp:Nickname=\"changed\"", 4)).GetObject(new PdfObjectId(4, 0)));
        Removing.Draw(document, First, canvas => Draw(canvas, drawing));

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;

        saved.Claims.Read().Any.Should().Be(keeps);
        PacketOf(saved).Should().Contain("changed");
    }

    [Theory]
    [InlineData("undrawn")]
    [InlineData("nothing")]
    [InlineData("standard")]
    public void Metadata_the_trailer_names_as_the_information_too_is_written_once(string drawing)
    {
        var file = Encoding.UTF8.GetString(Claiming($"{A1} {UA1} xmp:CreatorTool=\"tool\"", 3)).Replace("trailer\n<<", "trailer\n<< /Info 4 0 R", StringComparison.Ordinal);

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Encoding.UTF8.GetBytes(file));
            document.Trailer.ContainsKey(PdfName.Info).Should().BeTrue();
            Removing.Stamp(document, Mark("faded"));

            if (drawing != "undrawn")
            {
                Removing.Draw(document, First, canvas => Draw(canvas, drawing));
            }

            using var saved = OverlaidDocument.Save(document, mode).Written;

            saved.Claims.Read().Claims.Should().Be(new ConformanceClaims(PdfUAPart: drawing == "standard" ? 0 : 1));
        }
    }

    [Fact]
    public void The_claim_falls_in_metadata_named_through_another_reference()
    {
        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(ImposedDocument.Of([""], "/Metadata 7 0 R", file => file
                .Stream(4, "/Type /Metadata /Subtype /XML", ((PdfStream)Open(Claiming(A1, 4)).GetObject(new PdfObjectId(4, 0))).Decode().ToArray())
                .WithObject(7, "4 0 R")));
            var info = new PdfDictionary();
            info.Set(PdfName.Get("Title"), PdfString.FromText("In step"));
            document.SetInfo(info);
            Removing.Draw(document, First, canvas => Draw(canvas, "red"));

            var (saved, result) = OverlaidDocument.Save(document, mode);

            using (saved)
            {
                saved.Claims.Read().Any.Should().BeFalse();
                PacketOf(saved).Should().Contain("In step");
            }

            result.Report.Contains(PdfOperationCode.StampConformanceClaimRemoved).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData("cyan", false)]
    [InlineData("red", true)]
    public void An_update_writes_the_metadata_again_where_the_claim_falls_alone(string drawing, bool written)
    {
        using var document = Open(Claiming(A1, 4));
        Removing.Draw(document, First, canvas => Draw(canvas, drawing));

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });

        var update = Encoding.Latin1.GetString(output.ToArray()[Claiming(A1, 4).Length..]);
        update.Contains("\n4 0 obj", StringComparison.Ordinal).Should().Be(written);
    }

    [Fact]
    public void The_opacity_a_jpeg_2000_file_holds_is_transparency()
    {
        using var document = Open(Claiming(A2, 0));
        var image = PdfImageSource.FromFile(Corpus.PathOf("documents/scan/openjpeg-drawing-alpha.jp2"));

        Removing.Stamp(document, PdfStamp.CreateBuilder().Image(image).Build());

        document.Claims.Read().Any.Should().BeFalse();
        using var mask = Open(Claiming(A2, 0));
        FluentActions.Invoking(() => Refusing.Stamp(mask, PdfStamp.CreateBuilder().Image(image).Build())).Should().Throw<PdfConformanceException>().WithMessage("*transparency*6.2.10*");

        // An entry of 0 says that the file holds none.
        using var source = Open(ImposedDocument.Of(["/Resources << /XObject << /I 4 0 R >> >>"], more: file => file.Stream(4, "/Subtype /Image /SMaskInData 0", "a")));
        var judge = new ClaimJudge(mask.Claims.Read(), PdfConformancePolicy.RemoveBrokenClaims);
        judge.Image(source);
        judge.HasBroken.Should().BeFalse();
    }

    [Fact]
    public void A_document_without_a_catalog_claims_nothing()
    {
        using var document = Open(new TestPdfBuilder().WithObject(1, "(alone)").BuildClassic(1));

        document.Claims.Read().Any.Should().BeFalse();
    }

    [Fact]
    public void The_claim_falls_in_metadata_the_save_brings_in_step_too()
    {
        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Claiming(A1, 4));
            var info = new PdfDictionary();
            info.Set(PdfName.Get("Title"), PdfString.FromText("In step"));
            document.SetInfo(info);
            Removing.Draw(document, First, canvas => Draw(canvas, "red"));

            using var saved = OverlaidDocument.Save(document, mode).Written;

            saved.Claims.Read().Any.Should().BeFalse();
            PacketOf(saved).Should().Contain("In step").And.Contain("kept");
        }
    }

    [Theory]
    [InlineData(A1, true)]
    [InlineData(A2, false)]
    [InlineData("", false)]
    public void Fonts_are_embedded_as_the_claim_asks(string claim, bool lists)
    {
        using var document = Open(Claiming(claim, 3));
        Refusing.Stamp(document, Mark("plain"));

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Enumerable.Range(1, 60).Select(number => saved.GetObject(new PdfObjectId(number, 0))).OfType<PdfDictionary>()
            .Where(dictionary => dictionary.ContainsKey(PdfName.Get("FontFile2")) || dictionary.ContainsKey(PdfName.Get("FontFile3")))
            .Should().ContainSingle().Which.ContainsKey(PdfName.Get("CIDSet")).Should().Be(lists);
    }

    [Theory]
    [InlineData(PdfMarkAnchor.TopLeft, "Header", "/Top /Left")]
    [InlineData(PdfMarkAnchor.TopCenter, "Header", "/Top")]
    [InlineData(PdfMarkAnchor.TopRight, "Header", "/Top /Right")]
    [InlineData(PdfMarkAnchor.MiddleLeft, null, "/Left")]
    [InlineData(PdfMarkAnchor.Center, "Watermark", null)]
    [InlineData(PdfMarkAnchor.MiddleRight, null, "/Right")]
    [InlineData(PdfMarkAnchor.BottomLeft, "Footer", "/Bottom /Left")]
    [InlineData(PdfMarkAnchor.BottomCenter, "Footer", "/Bottom")]
    [InlineData(PdfMarkAnchor.BottomRight, "Footer", "/Bottom /Right")]
    public void A_mark_says_what_it_is_by_where_it_stands(PdfMarkAnchor anchor, string? subtype, string? attached)
    {
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Build() with { Place = PdfMarkPlace.Center with { Anchor = anchor } };

        foreach (var version in (int[])[16, 17, 20])
        {
            var properties = MarkArtifact.Of(StampLook.Of(stamp), isFitted: false, version);

            properties.Get(PdfName.Type).Should().Be(PdfName.Get("Pagination"));
            (properties.Get(PdfName.Subtype) as PdfName)?.Value.Should().Be(version < 17 ? null : subtype);
            (properties.GetArray(PdfName.Get("Attached")) is { } edges ? string.Join(' ', edges.Select(edge => $"/{((PdfName)edge).Value}")) : null).Should().Be(attached);
        }

        MarkArtifact.Of(StampLook.Of(stamp), isFitted: true, 17).Should().ContainSingle("a letterhead is as large as the page, and none of the subtypes");
    }

    [Theory]
    [InlineData(A1, 3, "faded", "*the mark's opacity*6.4*")]
    [InlineData(A2, 4, "red", "*the header or the footer is in the device's RGB*6.2.4.3*")]
    [InlineData(A2, 3, "standard", "*the header or the footer is in Helvetica*")]
    [InlineData(A2, 3, "plain", null)]
    public void A_header_and_a_footer_are_held_to_a_claim_as_a_stamp_is(string claim, int components, string kind, string? message)
    {
        using var document = Open(Claiming(claim, components));
        var lines = PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("Page {page}")).Build() with
        {
            Opacity = PdfOpacity.Create(kind == "faded" ? 0.5 : 1),
            Style = kind switch
            {
                "red" => PdfTextStyle.CreateBuilder().Colored(new PdfRgbColor(1, 0, 0)).Build(),
                "standard" => PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).Build(),
                _ => PdfTextStyle.Default,
            },
        };
        var stamping = FluentActions.Invoking(() => Refusing.Stamp(document, lines));

        if (message is null)
        {
            stamping.Should().NotThrow();
        }
        else
        {
            stamping.Should().Throw<PdfConformanceException>().WithMessage(message);
            Removing.Stamp(document, lines);
        }

        document.Claims.Read().Any.Should().Be(message is null);
    }

    /// <summary>
    /// Bates numbers, mirrored in the page labels, are refused with nothing changed, or put and the claim taken out: the labels and the claim may
    /// both be the catalog's, which holds its metadata itself or loses one that does not parse.
    /// </summary>
    [Theory]
    [InlineData(A1, 3, "faded", "*the mark's opacity*6.4*")]
    [InlineData(A2, 4, "red", "*the Bates number is in the device's RGB*6.2.4.3*")]
    [InlineData(A2, 3, "standard", "*the Bates number is in Helvetica*")]
    [InlineData(UA1, 0, "standard", "*the Bates number is in Helvetica*7.21.4.1*")]
    [InlineData(A2, 3, "plain", null)]
    public void Bates_numbers_are_held_to_a_claim_as_a_stamp_is(string claim, int components, string kind, string? message)
    {
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build() with
        {
            Opacity = PdfOpacity.Create(kind == "faded" ? 0.5 : 1),
            Style = kind switch
            {
                "red" => PdfTextStyle.CreateBuilder().Colored(new PdfRgbColor(1, 0, 0)).Build(),
                "standard" => PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).Build(),
                _ => PdfTextStyle.Default,
            },
        };

        foreach (var (mode, parses, direct) in from mode in Enum.GetValues<PdfSaveMode>() from held in new[] { (true, false), (true, true), (false, false) } select (mode, held.Item1, held.Item2))
        {
            using var document = Open(Claiming(claim, components, parses: parses));

            if (direct)
            {
                var catalog = document.Catalog!.Clone();
                catalog.Set(PdfName.Metadata, document.Catalog!.Get(PdfName.Metadata)!);
                document.SetObject(new PdfObjectId(1, 0), catalog);
            }

            var refusing = FluentActions.Invoking(() => Refusing.Number(document, numbering, PdfBatesNumber.First));

            if (message is null)
            {
                refusing.Should().NotThrow();
            }
            else
            {
                refusing.Should().Throw<PdfConformanceException>().WithMessage(message);
                document.Pages.Labels.GetLabel(First).Should().Be("1");
                (document.Changes?.PageEdits.Count ?? 0).Should().Be(0);
                document.PendingReport.Entries.Should().BeEmpty();
                _ = Removing.Number(document, numbering, PdfBatesNumber.First);
            }

            var (saved, result) = OverlaidDocument.Save(document, mode);

            using (saved)
            {
                saved.Claims.Read().Any.Should().Be(message is null);
                saved.Pages.Labels.GetLabel(First).Should().Be("ABC000001");
                result.Report.Entries.Count(entry => entry.Code == PdfOperationCode.StampConformanceClaimRemoved).Should().Be(message is null ? 0 : 1);
            }
        }
    }

    /// <summary>A mark is judged as it is put: kept from the file, it is what the document holds, and its removal gives no claim back.</summary>
    [Fact]
    public void A_mark_kept_from_the_file_is_not_judged_again_nor_its_removal_a_claim_given_back()
    {
        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var document = Open(Claiming(A2, 4));
            Removing.Stamp(document, Mark("red") with { Id = PdfMarkId.Create("red") });
            using var marked = OverlaidDocument.Save(document, mode).Written;

            // The caller claims it again, whatever the mark.
            marked.SetObject(((PdfReference)marked.Catalog!.GetRaw(PdfName.Metadata)!).Target(), Open(Claiming(A2, 4)).GetObject(new PdfObjectId(4, 0)));
            Refusing.Stamp(marked, Mark("plain"));
            using var both = OverlaidDocument.Save(marked, mode).Written;
            both.Claims.Read().Any.Should().BeTrue();
            Refusing.Find(both).Should().HaveCount(2);

            _ = Refusing.Number(document, PdfBatesNumbering.CreateBuilder().Build(), PdfBatesNumber.First);
            Refusing.Remove(document, PdfMarkId.Create("red")).Should().Be(1);
            using var removed = OverlaidDocument.Save(document, mode).Written;
            removed.Claims.Read().Any.Should().BeFalse();
        }
    }

    [Theory]
    [InlineData(PdfMarkAnchor.TopLeft, "Header", "/Top /Left")]
    [InlineData(PdfMarkAnchor.MiddleLeft, null, "/Left")]
    [InlineData(PdfMarkAnchor.Center, null, null)]
    [InlineData(PdfMarkAnchor.BottomRight, "Footer", "/Bottom /Right")]
    public void A_bates_number_says_that_it_is_one_from_pdf_2_on(PdfMarkAnchor anchor, string? before, string? attached)
    {
        var numbering = PdfBatesNumbering.CreateBuilder().Build() with { Place = PdfMarkPlace.Center with { Anchor = anchor } };

        foreach (var (version, subtype) in new[] { (16, null), (17, before), (20, "Bates") })
        {
            var properties = MarkArtifact.Of(numbering, version);

            (properties.Get(PdfName.Subtype) as PdfName)?.Value.Should().Be(subtype);
            properties.ContainsKey(PdfName.Subtype).Should().Be(subtype is not null);
            (properties.GetArray(PdfName.Get("Attached")) is { } edges ? string.Join(' ', edges.Select(edge => $"/{((PdfName)edge).Value}")) : null).Should().Be(attached);
        }
    }

    /// <summary>In the corner a header, and in the middle, as a separator's text is, no watermark.</summary>
    [Fact]
    public void An_exhibit_stamp_says_what_it_is_by_where_it_stands()
    {
        using var document = Open(ImposedDocument.Of(1));
        _ = Refusing.Stamp(document, PdfExhibitStamp.French("Martin").ToBuilder().InsertSeparators().Build(), [new PdfPiece(PdfExhibitNumber.Create("1"))]);

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        StampedPage.Of(saved, 0).Suffix.Should().Contain("/Artifact").And.NotContain("/Subtype").And.NotContain("/Attached");
        StampedPage.Of(saved, 1).Suffix.Should().Contain("/Subtype /Header /Attached [/Top /Right]");
    }

    [Theory]
    [InlineData(A1, 3, "plain", null)]
    [InlineData(UA1, 0, "plain", null)]
    [InlineData(A2, 0, "plain", "*a line of the stamp*gray*")]
    [InlineData(A2, 3, "faded", null)]
    [InlineData(A1, 3, "faded", "*the mark's opacity*")]
    [InlineData(A2, 4, "red frame", "*the stamp's frame*")]
    [InlineData(A2, 4, "red line", "*a line of the stamp*")]
    [InlineData(A2, 4, "red number", "*the page number of the exhibit stamp*")]
    [InlineData(A2, 4, "red separator", "*the separator page*")]
    [InlineData(A2, 4, "red unused", null)]
    public void An_exhibit_stamp_is_held_to_a_claim_with_its_numbers_and_its_separators(string claim, int components, string kind, string? message)
    {
        var red = PdfTextStyle.CreateBuilder().Colored(new PdfRgbColor(1, 0, 0)).Build();
        var plain = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").Build();
        var stamp = kind switch
        {
            "plain" => plain.ToBuilder().NumberPages("{piece-page}").InsertSeparators().Build(),
            "faded" => plain with { Opacity = PdfOpacity.Create(0.5) },
            "red frame" => plain with { Frame = new PdfLineFrame { Color = new PdfRgbColor(1, 0, 0) } },
            "red line" => plain with { Style = red },
            _ => plain with
            {
                Lines = [new PdfStampLine(plain.Lines[0].Text, plain.Style)],
                Style = red,
                PageNumbers = kind == "red number" ? PdfStampText.Create("{piece-page}") : null,
                Separators = kind == "red separator" ? PdfStampText.Create("{piece}") : null,
            },
        };
        PdfPiece[] pieces = [new(PdfExhibitNumber.Create("1"))];

        using (var document = Open(Claiming(claim, components)))
        {
            var stamping = FluentActions.Invoking(() => Refusing.Stamp(document, stamp, pieces));

            if (message is null)
            {
                _ = stamping.Should().NotThrow();
                using var kept = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
                kept.Claims.Read().Any.Should().BeTrue();
                return;
            }

            _ = stamping.Should().Throw<PdfConformanceException>().WithMessage(message);
            (document.Changes?.IsEmpty ?? true).Should().BeTrue();
            document.Pages.Count.Should().Be(1);
        }

        using var removed = Open(Claiming(claim, components));
        _ = Removing.Stamp(removed, stamp, pieces);
        var (saved, result) = OverlaidDocument.Save(removed, PdfSaveMode.Incremental);

        using (saved)
        {
            saved.Claims.Read().Any.Should().BeFalse();
        }

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StampConformanceClaimRemoved);
    }

    [Fact]
    public void A_header_and_a_footer_each_say_what_they_are()
    {
        using var document = Open(ImposedDocument.Of(1));
        Refusing.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("above")).Footer(footer => footer.Right("below")).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        StampedPage.Of(saved).Suffix.Should().Contain("/Subtype /Header /Attached [/Top]").And.Contain("/Subtype /Footer /Attached [/Bottom]");
    }

    [Theory]
    [InlineData("1.4", false)]
    [InlineData("1.7", true)]
    public void A_mark_has_a_subtype_in_the_versions_that_define_one(string version, bool has)
    {
        using var document = Open(Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(ImposedDocument.Of(1)).Replace("%PDF-1.7", $"%PDF-{version}", StringComparison.Ordinal)));
        Refusing.Stamp(document, Mark("plain"));

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        StampedPage.Of(saved).Suffix.Contains("/Subtype /Watermark", StringComparison.Ordinal).Should().Be(has);
    }

    [Fact]
    public void The_options_refuse_a_value_that_is_no_policy_and_start_by_refusing()
    {
        PdfStampOptions.Default.Conformance.Should().Be(PdfConformancePolicy.RefuseConformanceLoss);
        PdfStampOptions.CreateBuilder().RemoveBrokenClaims().Build().ToBuilder().RefuseConformanceLoss().Build().Should().Be(PdfStampOptions.Default);
        Removing.Options.Conformance.Should().Be(PdfConformancePolicy.RemoveBrokenClaims);
        FluentActions.Invoking(() => PdfStampOptions.Default with { Conformance = (PdfConformancePolicy)9 }).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("[null 7 << /S /GTS_PDFX /DestOutputProfile 7 0 R >> << /S /GTS_PDFA1 >> << /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", 4)]
    [InlineData("[<< /S /GTS_PDFA1 /DestOutputProfile 6 0 R >>]", 0)]
    [InlineData("7", 0)]
    public void The_output_intent_is_the_first_of_pdf_a_whose_profile_says_its_colors(string intents, int components)
    {
        using var document = Open(Claiming(A2, 4, intents: intents));

        document.Claims.Read().IntentComponents.Should().Be(components);
    }

    private static PdfStamp Mark(string mark) => mark switch
    {
        "plain" => PdfStamp.CreateBuilder().Line("COPY").Build(),
        "standard" => PdfStamp.CreateBuilder().Line("COPY", PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).Build()).KnownAs("standard").Build(),
        "red" => PdfStamp.CreateBuilder().Line("COPY", PdfTextStyle.CreateBuilder().Colored(new PdfRgbColor(1, 0, 0)).Build()).Build(),
        "cyan" => PdfStamp.CreateBuilder().Line("COPY", PdfTextStyle.CreateBuilder().Colored(new PdfCmykColor(1, 0, 0, 0)).Build()).Build(),
        "red rule" => PdfStamp.CreateBuilder().Line("COPY").Rule(1, new PdfRgbColor(1, 0, 0)).Build(),
        "red frame" => PdfStamp.CreateBuilder().Line("COPY").Build() with { Frame = PdfLineFrame.Default with { Color = new PdfRgbColor(1, 0, 0) } },
        "red fill" => PdfStamp.CreateBuilder().Line("COPY").Build() with { Frame = PdfLineFrame.Default with { Fill = new PdfRgbColor(1, 0, 0) } },
        "faded" => PdfStamp.CreateBuilder().Line("COPY").Faded(0.5).KnownAs("faded").Build(),
        "faded image" => PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => new MemoryStream(Png(1, 1, 8, 6, [0, 255, 0, 0, 128])))).Build(),
        "CMYK image" => PdfStamp.CreateBuilder().Image(Image(4)).Build(),
        "RGB image" => PdfStamp.CreateBuilder().Image(Image(3)).Build(),
        _ => PdfStamp.CreateBuilder().Image(Image(1)).Build(),
    };

    private static PdfImageSource Image(int components) => PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(10, 10, components)));

    private static void Draw(IPdfCanvas canvas, string drawing)
    {
        var red = new PdfRgbColor(1, 0, 0);
        var text = PdfTextStyle.Default;

        switch (drawing)
        {
            case "interpolated" or "interpolated in short" or "not interpolated":
                _ = canvas.Content.DrawInlineImage(Inline((drawing == "interpolated" ? "Interpolate" : "I", PdfBoolean.Get(drawing != "not interpolated"))), "a"u8);
                break;
            case "Flate" or "LZW" or "Crypt":
                _ = canvas.Content.DrawInlineImage(Inline(("F", PdfName.Get(drawing == "Flate" ? "Fl" : drawing))), "a"u8);
                break;
            case "LZWDecode after another":
                _ = canvas.Content.DrawInlineImage(Inline(("Filter", new PdfArray([PdfName.Get("AHx"), PdfName.Get("LZWDecode")]))), "61>"u8);
                break;
            case "gray":
                _ = canvas.Content.SetFillColor(new PdfGrayColor(0.5)).Rectangle(0, 0, 9, 9).Fill();
                canvas.DrawText("gray", 0, 0, text);
                break;
            case "cyan":
                _ = canvas.Content.SetStrokeColor(new PdfCmykColor(1, 0, 0, 0));
                break;
            case "opaque":
                _ = canvas.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = PdfOpacity.Opaque, StrokeOpacity = PdfOpacity.Opaque, BlendMode = PdfBlendMode.Normal })
                    .UseGraphicsState(new PdfGraphicsState { LineWidth = 2 });
                break;
            case "red":
                _ = canvas.Content.SetFillColor(red);
                break;
            case "red line":
                _ = canvas.Content.SetStrokeColor(red);
                break;
            case "faded":
                _ = canvas.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = PdfOpacity.Create(0.5) });
                break;
            case "faded line":
                _ = canvas.Content.UseGraphicsState(new PdfGraphicsState { StrokeOpacity = PdfOpacity.Create(0.5) });
                break;
            case "blended":
                _ = canvas.Content.UseGraphicsState(new PdfGraphicsState { BlendMode = PdfBlendMode.Multiply });
                break;
            case "standard":
                canvas.DrawText("text", 0, 0, text with { Font = PdfTextFont.Standard(PdfStandardFont.Helvetica) });
                break;
            case "red text":
                canvas.DrawText("text", 0, 0, text with { Color = red });
                break;
            case "red block":
                _ = canvas.DrawText("text", new PdfRectangle(0, 0, 90, 90), text with { Color = red });
                break;
            case "inline" or "abbreviated" or "indexed" or "indexed red" or "of no color space" or "of an array of nothing":
                var parameters = new PdfDictionary();
                parameters.Set(PdfName.Get("W"), PdfInteger.Create(1));
                parameters.Set(PdfName.Get("H"), PdfInteger.Create(1));
                parameters.Set(PdfName.Get("BPC"), PdfInteger.Create(8));
                parameters.Set(PdfName.Get(drawing == "inline" ? "ColorSpace" : "CS"), drawing switch
                {
                    "inline" => PdfName.Get("DeviceRGB"),
                    "abbreviated" => PdfName.Get("RGB"),
                    "of no color space" => new PdfArray([PdfInteger.Create(1), PdfName.Get("RGB")]),
                    "of an array of nothing" => new PdfArray([]),
                    "indexed" => new PdfArray([PdfName.Get("I"), PdfName.Get("G"), PdfInteger.Create(0), new PdfString("a"u8.ToArray())]),
                    _ => new PdfArray([PdfName.Get("Indexed"), PdfName.Get("DeviceRGB"), PdfInteger.Create(0), new PdfString("abc"u8.ToArray())]),
                });
                _ = canvas.Content.DrawInlineImage(parameters, "abc"u8);
                break;
        }
    }

    private static byte[] Png(uint width, uint height, byte depth, byte kind, byte[] rows) =>
        PngFiles.Of(PngFiles.Header(width, height, depth, kind), PngFiles.Chunk("IDAT", PngFiles.Compressed(rows)));

    private static PdfDictionary Inline(params (string Key, PdfObject Value)[] entries)
    {
        var parameters = new PdfDictionary();

        foreach (var (key, value) in ((string, PdfObject)[])[("W", PdfInteger.Create(1)), ("H", PdfInteger.Create(1)), ("BPC", PdfInteger.Create(8)), ("CS", PdfName.Get("G")), .. entries])
        {
            parameters.Set(PdfName.Get(key), value);
        }

        return parameters;
    }

    private static string PacketOf(PdfDocument document) => Encoding.UTF8.GetString(((PdfStream)document.Catalog!.Get(PdfName.Metadata)!).Decode().Span);

    [Fact]
    public void A_mark_of_a_document_whose_PDF_A_intent_comes_after_hundreds_of_others_is_judged_by_it()
    {
        using var document = Open(Claiming(A2, 3, intents: Intents(300, times: 1).Replace("[", "[null 1 ", StringComparison.Ordinal), others: 300));

        document.Claims.Read().IntentComponents.Should().Be(3);
        FluentActions.Invoking(() => Refusing.Stamp(document, PdfStamp.Watermark("DRAFT"))).Should().NotThrow();
    }

    [Theory]
    [InlineData(200_000, true)]
    [InlineData(20_000_000, false)]
    public void Output_intents_that_name_the_same_objects_again_and_again_are_weighed(int bound, bool isRefused)
    {
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = new PdfReaderLimits { MaxContentCheckLength = bound } };
        using var document = new PdfReader(options).Open(Claiming(A2, 3, intents: Intents(300, times: 4), others: 300));
        var stamping = FluentActions.Invoking(() => Refusing.Stamp(document, PdfStamp.Watermark("DRAFT")));

        if (isRefused)
        {
            stamping.Should().Throw<PdfLimitExceededException>().WithMessage("*output intents*MaxContentCheckLength*");
        }
        else
        {
            stamping.Should().NotThrow();
        }

        document.Reader.CountsReloads.Should().BeFalse();
    }

    /// <summary>Each one passed over weighs 128, and what 5 readings weigh is the most the bound lets.</summary>
    [Theory]
    [InlineData(5 * 300 * 128, 5)]
    [InlineData((5 * 300 * 128) - 1, 4)]
    public void Output_intents_passed_over_are_weighed_for_all_the_marks_of_the_document(int bound, int readings)
    {
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = bound } };
        using var document = new PdfReader(options).Open(Claiming(A2, 3, intents: Intents(300, times: 1), others: 300));

        for (var i = 0; i < readings; i++)
        {
            document.Claims.Read().IntentComponents.Should().Be(3);
        }

        FluentActions.Invoking(() => Refusing.Draw(document, First, static _ => { })).Should().Throw<PdfLimitExceededException>();
    }

    /// <summary>The first reading loads each once, which follows the file; the next loads them all again, the cache holding 64.</summary>
    [Fact]
    public void Output_intents_the_reader_let_go_are_weighed_when_a_mark_has_them_loaded_again()
    {
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = new PdfReaderLimits { MaxContentCheckLength = 100_000 } };
        using var document = new PdfReader(options).Open(Claiming(A2, 3, intents: Intents(300, times: 1), others: 300));

        document.Claims.Read().IntentComponents.Should().Be(3);

        FluentActions.Invoking(document.Claims.Read).Should().Throw<PdfLimitExceededException>();
    }

    /// <summary>It is as heavy whatever comes first in it, and where it is no array.</summary>
    [Theory]
    [InlineData("[<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >> ", "]", 3)]
    [InlineData("<< /A [", "] >>", 0)]
    public void What_holds_the_output_intents_is_weighed_when_a_mark_has_it_loaded_again(string before, string after, int components)
    {
        var array = $"{before}{string.Concat(Enumerable.Repeat("0 ", 20_000))}{after}";
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = new PdfReaderLimits { MaxContentCheckLength = 100_000 } };
        using var document = new PdfReader(options).Open(Claiming(A2, 3, intents: "99 0 R", others: 300, array: array));

        document.Claims.Read().IntentComponents.Should().Be(components);
        document.Claims.Read().IntentComponents.Should().Be(components, "it is still in the cache");

        for (var number = 100; number < 400; number++)
        {
            _ = document.GetObject(new PdfObjectId(number, 0));
        }

        FluentActions.Invoking(document.Claims.Read).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void What_a_save_can_write_late_is_told_without_the_output_intents()
    {
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 1 } };
        using var document = new PdfReader(options).Open(Claiming(A2, 3, intents: Intents(300, times: 1), others: 300));

        document.Claims.Late().Should().Be(new PdfObjectId(4, 0));
    }

    [Fact]
    public void An_output_intent_that_comes_first_weighs_nothing_while_the_reader_holds_it()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 1 } }).Open(Claiming(A2, 3));

        for (var i = 0; i < 5; i++)
        {
            document.Claims.Read().IntentComponents.Should().Be(3);
        }
    }

    /// <summary>
    /// A search of the marks that a caller's source calls a stamp from weighs what is loaded again from where it started: what the
    /// intents loaded, which the document weighs on its own, is none of it.
    /// </summary>
    [Fact]
    public void Output_intents_read_again_are_not_counted_among_what_others_have_loaded_again()
    {
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(Claiming(A2, 3, intents: Intents(300, times: 4), others: 300));
        document.Claims.Read().IntentComponents.Should().Be(3);
        var (counted, loaded) = (document.Reader.ReloadingCost, document.Reader.LoadingCost);

        document.Claims.Read().IntentComponents.Should().Be(3);

        document.Reader.LoadingCost.Should().BeGreaterThan(loaded, "the cache let them go");
        document.Reader.ReloadingCost.Should().Be(counted);
    }

    [Fact]
    public void A_count_of_what_is_loaded_again_another_reading_started_goes_on()
    {
        using var document = Open(Claiming(A2, 3));
        document.Reader.CountReloads();

        _ = document.Claims.Read();

        document.Reader.CountsReloads.Should().BeTrue();
    }

    /// <summary>An array of output intents that names <paramref name="count"/> of another standard, each an object, <paramref name="times"/> times over, then PDF/A's.</summary>
    private static string Intents(int count, int times) =>
        $"[{string.Join(' ', Enumerable.Repeat(string.Join(' ', Enumerable.Range(100, count).Select(static number => $"{number} 0 R")), times))} << /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]";

    [Fact]
    public void What_judges_the_marks_of_a_document_that_claims_nothing_finds_nothing_broken()
    {
        using var claiming = Open(Claiming(A2, 3));
        using var plain = Open(Claiming("", 0));
        var judge = plain.Claims.JudgeOf(PdfConformancePolicy.RefuseConformanceLoss);

        judge.Should().BeSameAs(ClaimJudge.None);
        FluentActions.Invoking(() =>
        {
            judge.Judge(PdfStamp.Watermark("DRAFT"));
            judge.Page(claiming);
            ((IContentJudge)judge).InlineImage(new PdfDictionary(0));
            judge.Unforeseen();
        }).Should().NotThrow();
        judge.HasBroken.Should().BeFalse();
        judge.Removes.Should().BeFalse();
    }

    [Theory]
    [InlineData(A1, "PDF/A-1b")]
    [InlineData(UA1, "PDF/UA-1")]
    public void An_annotation_that_breaks_a_claim_is_refused_or_takes_the_claim_out(string claim, string named)
    {
        var highlight = PdfHighlight.Over(new PdfRectangle(20, 30, 100, 42));
        using var document = Open(Claiming(claim, 3));

        var refusal = FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, highlight)).Should().Throw<PdfConformanceException>().Which;

        refusal.Message.Should().Contain("the annotation").And.Contain("the annotator").And.NotContain("mark").And.NotContain("stamper");
        document.Changes.Should().BeNull();
        document.Annotations.Should().BeEmpty();

        _ = new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, highlight);

        using var output = new MemoryStream();
        document.Save(output).Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.AnnotateConformanceClaimRemoved && entry.Message.Contains(named, StringComparison.Ordinal));
    }

    /// <summary>What the save draws of a captioned line is judged as the line is added, its language and the color inside its endings included.</summary>
    [Fact]
    public void A_captioned_line_is_judged_before_it_is_drawn()
    {
        var line = PdfLine.Between(new(20, 50), new(180, 50), line => line.EndingIn(PdfLineEnding.ClosedArrow).Captioned("Width"));
        using var archived = Open(Claiming(A2, 3));
        FluentActions.Invoking(() => new PdfAnnotator().Add(archived, (PdfPageIndex)0, line with { Fill = new PdfCmykColor(0, 1, 0, 0) }))
            .Should().Throw<PdfConformanceException>().WithMessage("*CMYK*");
        archived.Changes.Should().BeNull();

        using var accessible = (PdfDocument)Open(Claiming(UA1, 3, language: ""));
        var figure = new ShapeFigure.Line(line.Start, line.End, line.StartEnding, line.EndEnding);
        var pen = new ShapePen(1, line.Color, null, []);
        var captioned = ShapeDrafts.Captioned(figure, "Width", line.Color, pen, new AnnotationFonts(new Lazy<PdfFontRegistry>(Fonts)), PdfPageRotation.None, isBeside: false);
        FluentActions.Invoking(() => ShapeDrafts.AppearanceOf(
                captioned, pen, new PdfRectangle(0, 0, 200, 100), PdfOpacity.Opaque, accessible.Claims.JudgeOf(PdfConformancePolicy.RefuseConformanceLoss, ClaimSubject.Annotation)))
            .Should().Throw<PdfConformanceException>().WithMessage("*caption*language*");
    }

    [Theory]
    [InlineData(A1, true)]
    [InlineData(A2, false)]
    public void A_polygon_and_a_polyline_are_no_annotations_of_pdfa1(string claim, bool isRefused)
    {
        PdfPoint[] points = [new(20, 30), new(100, 30), new(60, 80)];

        foreach (var shape in (PdfShape[])[PdfPolygon.Through(points), PdfPolyline.Through(points)])
        {
            using var document = Open(Claiming(claim, 3));
            var add = FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, shape));

            if (isRefused)
            {
                add.Should().Throw<PdfConformanceException>().WithMessage("*polygon or a polyline*ISO 19005-1, 6.5.2*");
            }
            else
            {
                add.Should().NotThrow();
            }
        }
    }

    [Theory]
    [InlineData(A2, 3, true)]
    [InlineData(A2, 0, false)]
    public void A_highlight_keeps_a_claim_whose_output_intent_covers_its_color(string claim, int components, bool kept)
    {
        using var document = Open(Claiming(claim, components));
        var add = FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 30, 100, 42))));

        if (kept)
        {
            add.Should().NotThrow();
            document.Changes.Should().NotBeNull();
        }
        else
        {
            add.Should().Throw<PdfConformanceException>();
        }
    }

    [Theory]
    [InlineData(PdfVisibility.OnlyOnScreen)]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    public void An_annotation_of_a_pdfa_document_is_shown_everywhere_alike(PdfVisibility visibility)
    {
        using var document = Open(Claiming(A2, 3));

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 30, 100, 42)) with { Visibility = visibility }))
            .Should().Throw<PdfConformanceException>().WithMessage("*on the screen and on paper alike*");
    }

    [Fact]
    public void A_line_under_text_is_kept_by_pdfa_1_where_nothing_shows_through_it()
    {
        using var document = Open(Claiming(A1, 3));
        var line = new PdfRectangle(20, 30, 100, 42);

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfUnderline.Over(line, underline => underline.Faded(0.5))))
            .Should().Throw<PdfConformanceException>().WithMessage("*the annotation's opacity*");
        document.Changes.Should().BeNull();

        new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfUnderline.Over(line)).Should().BeOfType<PdfUnderlineAnnotation>();
    }

    [Theory]
    [InlineData(true, "*in a layer*")]
    [InlineData(false, "*put it on a document whose output intent is of RGB*")]
    public void What_breaks_pdfa_1_of_an_annotation_is_said(bool isInLayer, string broken)
    {
        using var document = Open(Claiming(A1, 4));
        var highlight = PdfHighlight.Over(new PdfRectangle(20, 30, 100, 42)) with { Layer = isInLayer ? (PdfLayerName)"Review" : null, Color = new PdfCmykColor(0, 0, 1, 0) };

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, highlight)).Should().Throw<PdfConformanceException>().WithMessage(broken);
    }

    [Fact]
    public void A_caret_is_no_annotation_of_pdfa_1_and_a_note_is_one()
    {
        using var document = Open(Claiming(A1, 3));

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfCaret.At(50, 50))).Should().Throw<PdfConformanceException>().WithMessage("*caret*6.5.2*");
        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfNote.At(50, 50))).Should().NotThrow();

        using var later = Open(Claiming(A2, 3));
        FluentActions.Invoking(() => new PdfAnnotator().Add(later, (PdfPageIndex)0, PdfCaret.At(50, 50))).Should().NotThrow();
    }

    [Fact]
    public void An_answer_that_breaks_a_claim_is_refused_or_takes_the_claim_out()
    {
        using var document = Open(Claiming(UA1, 0));
        var answered = Noted(document);
        var changes = document.ChangeVersion;

        FluentActions.Invoking(() => new PdfAnnotator().Reply(document, answered, new PdfReply { Contents = "Agreed" })).Should().Throw<PdfConformanceException>();
        FluentActions.Invoking(() => new PdfAnnotator().Review(document, answered, PdfReviewState.Accepted)).Should().Throw<PdfConformanceException>();
        document.ChangeVersion.Should().Be(changes);

        _ = new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Reply(document, answered, new PdfReply { Contents = "Agreed" });

        using var output = new MemoryStream();
        document.Save(output).Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.AnnotateConformanceClaimRemoved);
    }

    [Theory]
    [InlineData(A1, 4)]
    [InlineData(A2, 0)]
    public void An_answer_keeps_the_claim_of_a_document_that_no_color_could_be_added_to(string claim, int components)
    {
        using var document = Open(Claiming(claim, components));

        FluentActions.Invoking(() => new PdfAnnotator().Reply(document, Noted(document), new PdfReply { Contents = "Agreed" })).Should().NotThrow();
    }

    /// <summary>Gives the document a note, written in its page.</summary>
    private static PdfAnnotation Noted(PdfDocument document)
    {
        var page = document.Pages[(PdfPageIndex)0];
        var note = new PdfDictionary(1);
        note.Set(PdfName.Subtype, PdfName.Get("Text"));
        var held = page.Dictionary.Clone();
        held.Set(PdfName.Annots, new PdfArray([note]));
        document.SetObject(page.Id!.Value, held);
        return document.Annotations.Single();
    }

    /// <summary>A document of one page that claims <paramref name="claim"/>, whose output intent has as many components as said, none for 0.</summary>
    internal static byte[] Claiming(string claim, int components, string language = "/Lang (en)", bool parses = true, string? intents = null, string comment = "", int others = 0, string array = "null", int pages = 1)
    {
        var packet = $"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            {comment}<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" xmp:Label="kept" {claim}/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;
        intents ??= components == 0 ? "[]" : "[<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]";
        return ImposedDocument.Of([.. Enumerable.Repeat("", pages)], $"/Metadata 4 0 R /OutputIntents {intents} {language}", file => Enumerable.Range(100, others).Aggregate(file.WithObject(99, array), static (held, number) => held.WithObject(number, "<< /Type /OutputIntent /S /GTS_PDFX >>"))
            .Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(parses ? packet : packet.Replace("</rdf:RDF>", "", StringComparison.Ordinal)))
            .Stream(5, $"/N {components}", "profile")
            .Stream(6, "/N 2", "profile")
            .Stream(7, "/N 1", "profile"));
    }

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);
}
