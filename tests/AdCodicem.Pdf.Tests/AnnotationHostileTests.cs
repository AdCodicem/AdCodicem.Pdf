using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>Annotations written to cost more than they weigh: each ends, in time and memory that follow the file's length.</summary>
public sealed class AnnotationHostileTests
{
    /// <summary>What no test here comes near, on the slowest machine: what each would take without its defense is hours.</summary>
    private static readonly TimeSpan Ample = TimeSpan.FromMinutes(1);

    [Theory]
    [InlineData("/Subtype /Text /Contents 41 0 R /T 41 0 R /NM 41 0 R")]
    [InlineData("/Subtype /Highlight /QuadPoints 42 0 R")]
    [InlineData("/Subtype /Ink /InkList [42 0 R 42 0 R]")]
    [InlineData("/Subtype /Polygon /Vertices 42 0 R")]
    [InlineData("/Subtype /Text /RC 43 0 R")]
    [InlineData("/Subtype /Text /OC 44 0 R")]
    [InlineData("/Subtype /Text /OC << /OCGs [44 0 R] >>")]
    [InlineData("/Subtype /FileAttachment /FS 45 0 R")]
    [InlineData("/Subtype /Text /M 41 0 R")]
    [InlineData("/Subtype /Square /Rect 42 0 R")]
    [InlineData("/Subtype /Text /Rect 42 0 R")]
    [InlineData("/Subtype /Ink /InkList 46 0 R")]
    public void A_long_value_many_annotations_share_is_read_once(string entries)
    {
        const int Count = 20_000;
        var text = new string('a', 2_000_000);
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat($"<< {entries} >>", Count))}]", file => file
            .WithObject(41, $"({text})")
            .WithObject(42, $"[{string.Concat(Enumerable.Repeat("1 ", 800_000))}]")
            .Stream(43, "", $"<p>{text}</p>")
            .WithObject(44, $"<< /Type /OCG /Name ({text}) >>")
            .WithObject(45, $"<< /F ({text}) >>")
            .WithObject(46, $"[{string.Concat(Enumerable.Repeat("47 0 R ", 1000))}]")
            .WithObject(47, $"[{string.Concat(Enumerable.Repeat("1 ", 1022))}]"));
        var clock = Stopwatch.StartNew();

        document.Annotations.Count().Should().Be(Count);

        clock.Elapsed.Should().BeLessThan(Ample);
    }

    [Theory]
    [InlineData("<< /Type /OCMD /OCGs 41 0 R >>")]
    [InlineData("<< /Type /OCMD /OCGs [41 0 R] >>")]
    public void A_layer_that_names_itself_has_no_name(string layer)
    {
        using var document = Open("/Annots [<< /Subtype /Text /OC 41 0 R >>]", file => file.WithObject(41, layer));

        document.Annotations.Single().Layer.Should().BeNull();
    }

    [Theory]
    [InlineData("[1041 0 R]", "/Subtype /Text /RC 1043 0 R")]
    [InlineData("[1041 0 R]", "/Subtype /Text /Contents 1042 0 R")]
    [InlineData("[<< /Subtype /Text /Contents 1042 0 R >>]", "")]
    public void What_many_pages_name_is_read_up_to_the_guard(string annotations, string entries)
    {
        const int Count = 200;
        var text = new string('a', 100_000);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } };
        using var document = OpenPages(Count, _ => $"/Annots {annotations}", options, file => file
            .WithObject(1041, $"<< {entries} >>").WithObject(1042, $"({text})").Stream(1043, "", $"<p>{text}</p>"));

        var read = document.Annotations.Cast<PdfMarkupAnnotation>().Count(annotation => (annotation.Contents ?? annotation.RichText)?.Length == text.Length);

        read.Should().BeInRange(5, 11, "a text of 100,000 is read nine times or so");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
        document.Annotations.OnPage((PdfPageIndex)(Count - 1)).Should().ContainSingle("a page read on its own reads nothing again");
    }

    [Fact]
    public void Annotations_every_page_lists_are_listed_up_to_the_guard()
    {
        const int Count = 100;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } };
        var direct = $"[{string.Concat(Enumerable.Repeat("<<>>", Count))}]";
        var named = $"[{string.Concat(Enumerable.Range(1100, Count).Select(number => $"{number} 0 R "))}]";

        foreach (var (held, page) in new[] { (direct, "/Annots 1040 0 R"), (named, "/Annots 1040 0 R"), (named, $"/Annots {named}") })
        {
            using var document = OpenPages(Count, _ => page, options, file =>
            {
                _ = file.WithObject(1040, held);

                for (var i = 0; i < Count; i++)
                {
                    _ = file.WithObject(1100 + i, "<< /Subtype /Text >>");
                }
            });

            document.Annotations.Count().Should().BeInRange(500, 1000);
            document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
        }
    }

    [Theory]
    [InlineData("/Subtype /FileAttachment /FS << /UF ({0}) >>")]
    [InlineData("/Subtype /Text /OC << /Name ({0}) >>")]
    [InlineData("/Subtype /Ink /InkList [[{1}] [{1}]]")]
    [InlineData("/Subtype /Text /RC 1042 0 R")]
    [InlineData("/Subtype /Text /Unread ({0})")]
    public void What_an_annotation_many_pages_list_holds_is_weighed_wherever_it_is(string entries)
    {
        const int Count = 200;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } };
        using var document = OpenPages(Count, _ => "/Annots [1041 0 R]", options, file => file
            .WithObject(1041, $"<< {string.Format(CultureInfo.InvariantCulture, entries, new string('a', 100_000), string.Concat(Enumerable.Repeat("1 ", 10_000)))} >>")

            // Decodes to spaces, then to nothing.
            .Stream(1042, "/Filter [/ASCIIHexDecode /ASCIIHexDecode]", string.Concat(Enumerable.Repeat("20", 100_000)) + ">"));

        // What is not read weighs as it is loaded, which one the reader keeps is once.
        document.Annotations.Count().Should().BeInRange(2, entries.Contains("Unread", StringComparison.Ordinal) ? Count : 11);
    }

    [Fact]
    public void A_drawing_whose_strokes_are_one_is_written_up_to_the_guard()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } };
        using var document = OpenPages(1, _ => "/Annots [<< /Subtype /Text >> 40 0 R << /Subtype /Text >>]", options, file => file
            .WithObject(40, "<< /Subtype /Ink /InkList 41 0 R >>")
            .WithObject(41, $"[{string.Concat(Enumerable.Repeat("42 0 R ", 1_000_000))}]")
            .WithObject(42, $"[{string.Concat(Enumerable.Repeat("0.123456789012345678 ", 62))}]"));

        using var parsed = JsonDocument.Parse(document.Annotations.ToJson());

        parsed.RootElement.GetProperty("annotations").GetArrayLength().Should().Be(1);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void A_text_many_names_lead_to_is_read_once()
    {
        const int Count = 100;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } };
        using var document = OpenPages(1, _ => $"/Annots [{string.Concat(Enumerable.Range(0, Count).Select(i => $"<< /Subtype /Text /Contents {100 + i} 0 R >>"))}]", options, file =>
        {
            _ = file.WithObject(40, $"({new string('a', 100_000)})");

            for (var i = 0; i < Count; i++)
            {
                _ = file.WithObject(100 + i, "40 0 R");
            }
        });

        document.Annotations.Should().HaveCount(Count);
        document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>What the annotation below weighs: 64 twice, for the entry and for itself, and one for each of the entries read that it does not have.</summary>
    [Theory]
    [InlineData(135, 1)]
    [InlineData(134, 0)]
    public void The_guard_lets_through_as_much_as_it_says(int length, int count)
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = length } };
        using var document = OpenPages(1, _ => "/Annots [<< /Subtype /Text >>]", options, static _ => { });

        document.Annotations.Should().HaveCount(count);
    }

    [Theory]
    [InlineData("[42 0 R {0}]")]
    [InlineData("41 0 R")]
    public void A_value_there_is_no_room_for_is_not_read(string points)
    {
        var numbers = string.Concat(Enumerable.Repeat("1 ", 1000));
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 4000 } };
        using var document = OpenPages(1, _ => $"/Annots [<< /Subtype /Highlight /QuadPoints {string.Format(CultureInfo.InvariantCulture, points, numbers)} >>]", options, file => file
            .WithObject(41, $"[42 0 R {numbers}]").WithObject(42, "<< /A ) >>"));

        document.Annotations.Should().BeEmpty();
        document.Diagnostics.Should().ContainSingle("the malformed object the value names is never loaded").Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void What_the_annotations_of_a_page_share_is_read_once_though_it_changes_meanwhile()
    {
        using var document = Open("/Annots [<< /Subtype /Text /Contents 41 0 R >> << /Subtype /Text /Contents 41 0 R >>]", file => file.WithObject(41, $"({new string('a', 100)})"));
        var read = new List<string?>();

        foreach (var annotation in document.Annotations)
        {
            read.Add(annotation.Contents);
            document.SetObject(new PdfObjectId(41), PdfString.FromText("short"));
        }

        read.Should().HaveCount(2).And.AllBe(new string('a', 100));
        document.Annotations.Select(annotation => annotation.Contents).Should().AllBe("short");
    }

    [Fact]
    public void A_text_that_is_a_number_is_absent()
    {
        using var document = Open("/Annots [<< /Subtype /Text /Contents 41 0 R >>]", file => file.WithObject(41, "7"));

        document.Annotations.Single().Contents.Should().BeNull();
    }

    [Fact]
    public void A_stroke_weighs_though_it_has_no_point()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 40_000 } };
        using var document = OpenPages(1, _ => $"/Annots [<< /Subtype /Ink /InkList [{string.Concat(Enumerable.Repeat("[]", 1000))}] >>]", options, static _ => { });

        document.Annotations.Should().BeEmpty();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void An_annotation_is_added_among_more_than_would_be_listed()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10 } };
        using var document = OpenPages(1, _ => "/Annots [<< /Subtype /Text /NM (mine) >>]", options, static _ => { });
        var annotator = new PdfAnnotator();

        _ = annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5))).Should().BeOfType<PdfHighlightAnnotation>();
        var again = () => annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), highlight => highlight.KnownAs("mine")));

        again.Should().Throw<InvalidOperationException>("its name is read whatever the rest weighs");
    }

    [Fact]
    public void A_membership_named_as_a_layer_is_read_as_each()
    {
        using var document = Open("/Annots [<< /Subtype /Text /OC 41 0 R >> << /Subtype /Text /OC 42 0 R >>]", file => file
            .WithObject(41, "<< /Type /OCMD /Name (Odd) /OCGs [40 0 R] /VE [/Not 40 0 R] >>")
            .WithObject(42, "<< /Type /OCMD /OCGs 41 0 R >>"));

        document.Annotations.Select(annotation => annotation.Layer).Should().Equal(null, "Odd");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_guard_leaves_out_of_the_json_is_said_after_the_list(bool weighed)
    {
        const int Count = 50;
        var limits = weighed ? PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } : PdfReaderLimits.Default with { MaxObjectLength = 300 };
        using var document = OpenPages(3, page => page == 2 ? "" : $"/Annots {40 + page} 0 R", PdfReaderOptions.Default with { Limits = limits }, file =>
        {
            _ = file.WithObject(40, "[<< /Subtype /Text /NM (First) >>]").WithObject(41, $"[{string.Concat(Enumerable.Range(100, Count).Select(number => $"{number} 0 R "))}]");

            for (var i = 0; i < Count; i++)
            {
                _ = file.WithObject(100 + i, $"<< /Subtype /Text {(i % 3 == 0 ? "" : $"/IRT {100 + (i / 3 * 3)} 0 R ")}/Contents ({new string('a', 200)}) >>");
            }
        });

        var json = document.Annotations.ToJson();
        AnnotationJsonTests.Follows(json);
        using var parsed = JsonDocument.Parse(json);
        parsed.RootElement.EnumerateObject().Select(member => member.Name).Should().Equal("$schema", "version", "annotations", "isComplete");
        parsed.RootElement.GetProperty("isComplete").GetBoolean().Should().BeFalse();
        json.Split("\"type\": \"Text\"").Length.Should().BeInRange(5, Count);
    }

    [Theory]
    [InlineData("tree", PdfDiagnosticCodes.LimitObject)]
    [InlineData("annotation", PdfDiagnosticCodes.LimitObject)]
    [InlineData("depth", PdfDiagnosticCodes.LimitNestingDepth)]
    [InlineData("index", PdfDiagnosticCodes.LimitIndexEntries)]
    public void A_guard_that_keeps_annotations_from_the_reader_is_said_in_the_json(string kept, string code)
    {
        string Page(int page) => kept switch
        {
            "depth" => $"/Annots {new string('[', 40)}{new string(']', 40)}",
            _ => "/Annots [4000 0 R]",
        };
        void More(TestPdfBuilder file) => file.WithObject(4000, kept switch
        {
            "annotation" => $"{new string(' ', 600)}<< /Subtype /Text >>",
            _ => "<< /Subtype /Text >>",
        });
        var limits = kept switch
        {
            "depth" => PdfReaderLimits.Default with { MaxNestingDepth = 20 },
            "index" => PdfReaderLimits.Default with { MaxIndexEntries = 100 },
            _ => PdfReaderLimits.Default with { MaxObjectLength = 400 },
        };
        var pages = kept == "tree" ? 100 : 1;

        using var whole = OpenPages(pages, Page, PdfReaderOptions.Default, More);
        using var cut = OpenPages(pages, Page, PdfReaderOptions.Default with { Limits = limits }, More);

        whole.Annotations.ToJson().Should().NotContain("isComplete");
        var json = cut.Annotations.ToJson();
        AnnotationJsonTests.Follows(json);
        json.Should().EndWith("\"isComplete\": false\n}");
        cut.Diagnostics.Should().Contain(entry => entry.Code.Value == code);
    }

    [Fact]
    public void An_annotation_listed_that_a_guard_cut_is_said_by_the_diagnostics_alone()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 400 } };
        using var document = OpenPages(1, _ => "/Annots [40 0 R]", options, file => file.WithObject(40, $"<< /Subtype /Text /Contents ({new string('a', 600)}) >>"));

        document.Annotations.ToJson().Should().Contain("\"Text\"").And.NotContain("isComplete");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData("/A 40 0 R", "<< /S /URI /URI 41 0 R >>")]
    [InlineData("/A 40 0 R", "<< /S /GoToR /F 41 0 R >>")]
    [InlineData("/A 40 0 R", "<< /S /GoTo /D 41 0 R >>")]
    [InlineData("/Dest 41 0 R", "null")]
    [InlineData("/A 40 0 R", "<< /S /GoToR /F (a.pdf) /D 41 0 R >>")]
    [InlineData("/A 40 0 R", "<< /S /GoToE /T << /R /C /N 41 0 R >> >>")]
    [InlineData("/A 40 0 R", "<< /S 42 0 R >>")]
    public void A_text_many_links_lead_by_is_written_for_each_within_the_limit(string leads, string shared)
    {
        const int Length = 100_000;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 4_000_000 } };
        using var document = OpenPages(1, _ => $"/Annots [{string.Concat(Enumerable.Repeat($"<< /Subtype /Link {leads} >>", 200))}]", options, file => file
            .WithObject(40, shared)
            .WithObject(41, $"({new string('a', Length)})")
            .WithObject(42, $"/{new string('a', Length)}"));

        var json = document.Annotations.ToJson();

        AnnotationJsonTests.Follows(json);
        json.Should().Contain("\"isComplete\": false");
        json.Length.Should().BeInRange(Length, 6 * Length);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
        document.Annotations.OfType<PdfLinkAnnotation>().Count(link => link.Target is not null).Should().Be(200, "each is let go once read");
    }

    [Fact]
    public void A_list_the_file_leaves_open_is_not_said_to_be_cut_by_a_guard()
    {
        using var document = OpenPages(1, _ => "/Annots 41 0 R", PdfReaderOptions.Default, file => file.WithObject(40, "<< /Subtype /Text >>").WithObject(41, "[40 0 R"));

        document.Annotations.ToJson().Should().Contain("\"Text\"").And.NotContain("isComplete");
        document.Diagnostics.Should().NotBeEmpty();
    }

    [Fact]
    public void A_thread_the_guard_ends_is_closed()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } };
        using var document = OpenPages(2, _ => $"/Annots [{string.Concat(Enumerable.Range(1040, 10).Select(number => $"{number} 0 R "))}]", options, file =>
        {
            for (var i = 0; i < 10; i++)
            {
                _ = file.WithObject(1040 + i, i == 0 ? "<< /Subtype /Text >>" : $"<< /Subtype /Text /IRT {1039 + i} 0 R /Contents ({new string('a', 200)}) >>");
            }
        });

        using var parsed = JsonDocument.Parse(document.Annotations.ToJson());

        var level = 0;

        for (var at = parsed.RootElement.GetProperty("annotations")[0]; at.TryGetProperty("replies", out var replies) && replies.GetArrayLength() > 0; at = replies[0])
        {
            level++;
        }

        level.Should().BeInRange(1, 8);
    }

    [Fact]
    public void What_an_annotation_a_layer_or_a_configuration_listed_many_times_holds_is_read_once_when_one_is_added()
    {
        const int Count = 100_000;
        var name = new string('a', 1_000_000);
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat("30 0 R ", Count))}]"],
            $"/OCProperties << /OCGs [{string.Concat(Enumerable.Repeat("32 0 R ", Count))}] /D << >> /Configs [{string.Concat(Enumerable.Repeat("31 0 R ", Count))}] >>",
            more: file => file.WithObject(30, $"<< /NM ({name}) >>").WithObject(32, $"<< /Name ({name}) >>")
                .WithObject(31, $"<< /Name ({name}) /Order [{string.Concat(Enumerable.Repeat("32 0 R ", 10_000))}] >>")));
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), highlight => highlight.InLayer("Review")));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1L << 30, "a copy of the name for each is two hundred gigabytes");
    }

    [Fact]
    public void Pages_that_share_annotations_each_list_them()
    {
        using var document = OpenPages(3, _ => "/Annots 40 0 R", PdfReaderOptions.Default, file => file
            .WithObject(40, "[41 0 R << /Subtype /Text >>]").WithObject(41, "<< /Subtype /Text /Contents 42 0 R >>").WithObject(42, $"({new string('a', 100)})"));

        document.Annotations.Select(annotation => ((int)annotation.Page, annotation.Contents?.Length)).Should().Equal((0, 100), (0, null), (1, 100), (1, null), (2, 100), (2, null));
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Subtype /Text /T 41 0 R", "by")]
    [InlineData("/Subtype /Polygon /Vertices 42 0 R", "points")]
    [InlineData("/Subtype /Highlight /QuadPoints 42 0 R", "quads")]
    [InlineData("/Subtype /Ink /InkList 43 0 R", "strokes")]
    public void What_many_annotations_name_is_written_up_to_the_guard(string entries, string member)
    {
        const int Count = 500;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } };
        using var document = OpenPages(1, _ => $"/Annots [{string.Concat(Enumerable.Repeat($"<< {entries} >>", Count))}]", options, file => file
            .WithObject(41, $"({new string('a', 10_000)})")
            .WithObject(42, $"[{string.Concat(Enumerable.Repeat("1 ", 2000))}]")
            .WithObject(43, $"[{string.Concat(Enumerable.Repeat("44 0 R ", 100))}]")
            .WithObject(44, $"[{string.Concat(Enumerable.Repeat("1 ", 64))}]"));

        using var parsed = JsonDocument.Parse(document.Annotations.ToJson());

        var written = parsed.RootElement.GetProperty("annotations").EnumerateArray().ToList();
        written.Should().HaveCountGreaterThan(0).And.HaveCountLessThan(50);
        written.Should().OnlyContain(annotation => annotation.GetProperty(member).ValueKind == JsonValueKind.String || annotation.GetProperty(member).GetArrayLength() > 0, "each is whole");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void A_text_longer_than_the_writer_takes_at_once_is_written_whole()
    {
        const int Length = 170_000_000;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = int.MaxValue } };
        using var document = OpenPages(1, _ => "/Annots [<< /Subtype /Text /RC 41 0 R >>]", options, file => file.Stream(41, "", new string('a', Length)));
        using var written = new CountingStream();

        using (var writer = new Utf8JsonWriter(written))
        {
            document.Annotations.WriteJson(writer);
        }

        written.Length.Should().BeGreaterThan(Length);
    }

    [Fact]
    public void A_guard_rich_text_reaches_is_reported()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1000 } };
        using var document = OpenPages(1, _ => "/Annots [<< /Subtype /Text /RC 41 0 R >>]", options, file => file
            .Stream(41, "/Filter /ASCIIHexDecode", Convert.ToHexString(Encoding.ASCII.GetBytes($"<p>{new string('a', 2000)}</p>"))));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().BeNull();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void A_page_whose_annotations_a_guard_cut_is_given_none()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = OpenPages(1, _ => "/Annots 40 0 R", options, file => file
            .WithObject(40, $"[{string.Concat(Enumerable.Repeat("41 0 R ", 2000))}]").WithObject(41, "<< /Subtype /Text >>"));

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5))))
            .Should().Throw<PdfLimitExceededException>().WithMessage("*MaxObjectLength*");
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void A_page_a_guard_cut_is_given_none()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = OpenPages(1, _ => $"/Annots [40 0 R] /ZZ ({new string('a', 8000)})", options, file => file.WithObject(40, "<< /Subtype /Text >>"));

        FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5))))
            .Should().Throw<PdfLimitExceededException>().WithMessage("*MaxObjectLength*");
    }

    [Fact]
    public void Nothing_is_looked_at_once_the_guard_is_reached()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 2000 } };

        foreach (var second in (string[])["7", ""])
        {
            // An entry, and a page, that would be reported.
            using var document = OpenPages(2, page => page == 1 ? "/Annots 7" : $"/Annots [<< /Subtype /Text /Contents ({new string('a', 3000)}) >> {second}]", options, static _ => { });

            document.Annotations.Should().BeEmpty();
            document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        }

        using var written = OpenPages(2, page => page == 1 ? "/Annots 7" : $"/Annots [<< /Subtype /Text /Contents ({new string('a', 3000)}) >>]", options, static _ => { });

        _ = written.Annotations.ToJson();

        written.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Theory]
    [InlineData("/Subtype /Ink /InkList [{0}]", "[1 1 2 2]")]
    [InlineData("/Subtype /Ink /InkList [{0}]", "[] [] [] []")]
    [InlineData("/Subtype /Line /L [1 1 2 2] /QuadPoints [{0}]", "1 2 3 4 5 6 7 8")]
    [InlineData("/Subtype /Highlight /QuadPoints [{0}]", "1 2 3 4 5 6 7 8")]
    [InlineData("/Subtype /Polygon /Vertices [{0}]", "1 2")]
    public void A_drawing_of_many_points_is_not_held_as_it_is_written(string entries, string point)
    {
        using var document = Open($"/Annots [<< {string.Format(CultureInfo.InvariantCulture, entries, string.Join(' ', Enumerable.Repeat(point, 50_000)))} >>]", static _ => { });
        using var written = new CountingStream();

        using (var writer = new Utf8JsonWriter(written))
        {
            document.Annotations.WriteJson(writer);
        }

        written.Largest.Should().BeLessThan(200_000);
    }

    [Fact]
    public void A_layer_is_looked_for_once_in_each_group_and_each_name()
    {
        const int Count = 100_000;
        var long1 = new string('a', 2_000_000);
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [""],
            $"/OCProperties << /OCGs [{string.Concat(Enumerable.Repeat("30 0 R 31 0 R ", Count))}] /D << >> /Configs [{string.Concat(Enumerable.Repeat("33 0 R 34 0 R ", Count))}] >>",
            more: file => file
                .WithObject(30, "<< /Type /OCG /Name 32 0 R >>").WithObject(31, "<< /Type /OCG /Name 32 0 R >>").WithObject(32, $"({long1})")
                .WithObject(33, "<< /Name 32 0 R /Order 35 0 R >>").WithObject(34, "<< /Name (Two) /Order 35 0 R >>").WithObject(35, $"[{string.Concat(Enumerable.Repeat("30 0 R ", Count))}]")));
        var clock = Stopwatch.StartNew();

        _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), highlight => highlight.InLayer("Review")));

        clock.Elapsed.Should().BeLessThan(Ample);
        int[] configurations = [33, 34];
        configurations.Select(number => ((PdfDictionary)document.GetObject(number)).GetRaw(PdfName.Get("Order"))!.ToString()).Distinct().Should().ContainSingle("the list both name is written once");
        ((PdfDictionary)document.GetObject(33)).GetArray(PdfName.Get("Order"))!.Count.Should().Be(Count + 1);
    }

    [Fact]
    public void A_long_name_many_configurations_share_is_not_looked_at_when_a_layer_is_added()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(
            [""], $"/OCProperties << /OCGs [] /D << >> /Configs [{string.Concat(Enumerable.Repeat("<< /Name 31 0 R >>", 50_000))}] >>", more: file => file.WithObject(31, $"({new string('a', 2_000_000)})")));
        var clock = Stopwatch.StartNew();

        _ = document.Layers.Add("New");

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "going over the name for each is over half a minute");
    }

    [Fact]
    public void A_layer_many_annotations_are_put_in_is_looked_for_once()
    {
        const int Layers = 50_000;
        var groups = Enumerable.Range(30, Layers).ToArray();
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [""],
            $"/OCProperties << /OCGs [{string.Join(' ', groups.Select(static group => $"{group} 0 R"))}] /D << >> >>",
            more: file => _ = groups.Aggregate(file, static (builder, group) => builder.WithObject(group, $"<< /Type /OCG /Name (Layer {group}) >>"))));
        var annotator = new PdfAnnotator();
        var clock = Stopwatch.StartNew();

        for (var i = 0; i < 4_000; i++)
        {
            var layer = i % 2 == 0 ? "Review" : $"Layer {29 + Layers}";
            _ = annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), highlight => highlight.InLayer(layer)));
        }

        clock.Elapsed.Should().BeLessThan(Ample);
        document.Layers.Count.Should().Be(Layers + 1);
        document.Annotations.Select(static annotation => annotation.Layer).Distinct().Should().Equal("Review", $"Layer {29 + Layers}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_layer_removed_since_an_annotation_was_put_in_it_is_made_again(bool isAnotherFirst)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""]));
        var annotator = new PdfAnnotator();
        var highlight = PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), static highlight => highlight.InLayer("Review"));
        _ = annotator.Add(document, (PdfPageIndex)0, highlight);
        document.Layers.Remove(document.Layers.Single());
        document.Annotations.Should().BeEmpty();

        if (isAnotherFirst)
        {
            _ = annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), static highlight => highlight.InLayer("Other")));
        }

        _ = annotator.Add(document, (PdfPageIndex)0, highlight);

        string[] layers = isAnotherFirst ? ["Other", "Review"] : ["Review"];
        document.Layers.Select(static layer => layer.Name).Should().Equal(layers);
        document.Annotations.Select(static annotation => annotation.Layer).Should().Equal(layers);
    }

    [Fact]
    public void A_layer_brought_by_an_annotation_that_cannot_be_added_goes_with_it()
    {
        // One number is left, which the layer takes.
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""]));
        document.SetObject(new PdfObjectId(int.MaxValue - 1, 0), new PdfDictionary());
        var add = () => new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), static highlight => highlight.InLayer("Review")));

        add.Should().Throw<InvalidOperationException>().WithMessage("No object number is left*");

        document.Layers.Should().BeEmpty();
        document.Annotations.Should().BeEmpty();
    }

    [Fact]
    public void A_corner_too_near_zero_to_be_seen_is_written_as_zero()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""]));
        var quad = new PdfQuad(new(1e-320, 12.34567), new(5, 1e-320), new(1, 1), new(5, 1));

        var added = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over([quad]));

        var points = ((PdfDictionary)document.GetObject(added.Id!.Value)).GetArray(PdfName.Get("QuadPoints"))!;
        points.Select(static point => point.AsNumber()).Should().StartWith([0, 12.3457, 5, 0]);
    }

    [Fact]
    public void A_long_name_many_annotations_share_is_looked_at_once_when_one_is_added()
    {
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat("<< /NM 41 0 R >>", 100_000))}]", file => file.WithObject(41, $"({new string('a', 2_000_000)})"));
        var clock = Stopwatch.StartNew();

        _ = new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5)));

        clock.Elapsed.Should().BeLessThan(Ample);
    }

    /// <summary>One byte of each changed, the first walk of the page tree rebuilds the index, which has fewer pages.</summary>
    [Theory]
    [InlineData("documents/contract/pypdf-contract-fr-annotated-without-appearances.pdf", 281, '1')]
    [InlineData("vendor/verapdf/pdfa1b-annotations-pass.pdf", 3840, '\0')]
    [InlineData("vendor/pdfjs/acrobat24-image-stamp-locked.pdf", 4015, '\0')]
    public void Annotations_are_listed_where_walking_the_pages_rebuilds_the_index(string file, int offset, char damage)
    {
        var bytes = Corpus.Read(file);
        bytes[offset] = (byte)damage;

        using (var document = new PdfReader().Open(bytes))
        {
            FluentActions.Invoking(() => document.Annotations.Count()).Should().NotThrow();
        }

        using (var document = new PdfReader().Open(bytes))
        {
            FluentActions.Invoking(() => JsonDocument.Parse(document.Annotations.ToJson()).Dispose()).Should().NotThrow();
        }

        using (var document = new PdfReader().Open(bytes))
        {
            for (var i = 0; i < document.Pages.Count; i++)
            {
                var page = (PdfPageIndex)i;
                FluentActions.Invoking(() => document.Annotations.OnPage(page).Count()).Should().NotThrow("the count is of the pages the index rebuilt has");
            }
        }

        using (var document = new PdfReader().Open(bytes))
        {
            FluentActions.Invoking(() => new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default)).Should().NotThrow();
        }
    }

    [Theory]
    [InlineData("<!DOCTYPE p [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]><p>&c;</p>")]
    [InlineData("<!DOCTYPE p SYSTEM \"file:///etc/hostname\"><p>a</p>")]
    [InlineData("<!DOCTYPE p [<!ENTITY a SYSTEM \"file:///etc/hostname\">]><p>&a;</p>")]
    [InlineData("<p>&a;</p>")]
    [InlineData("<p>")]
    [InlineData("")]
    public void Rich_text_that_declares_an_entity_or_is_no_xml_is_absent(string markup)
    {
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file.Stream(41, "", markup));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().BeNull();
    }

    [Theory]
    [InlineData("<p>A <b>b</b> <i>c</i></p>\n<p>D<br/>e</p>", "A b c\nD\ne")]
    [InlineData("<?xml version=\"1.0\"?><body><!-- no --><p>A &amp; b<![CDATA[ <c>]]></p></body>", "A & b <c>")]
    [InlineData("<p></p>", "")]
    [InlineData("<p>\n  <span>Bonjour</span>\n  <span>monde</span>\n</p>\n<p>!</p>", "Bonjour monde\n!")]
    [InlineData("<p>a</p><p/><p>b</p>", "a\n\nb")]
    [InlineData("a", "a")]
    public void Rich_text_reads_as_its_text(string markup, string text)
    {
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file.Stream(41, "", markup));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().Be(text);
    }

    [Fact]
    public void Rich_text_of_elements_a_million_deep_ends()
    {
        const int Depth = 1_000_000;
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file
            .Stream(41, "", string.Concat(string.Concat(Enumerable.Repeat("<b>", Depth)), "a", string.Concat(Enumerable.Repeat("</b>", Depth)))));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().Be("a");
    }

    [Theory]
    [InlineData("/Subtype /Popup /Parent {0} 0 R /Popup {0} 0 R")]
    [InlineData("/Subtype /Text /IRT {0} 0 R")]
    public void A_chain_of_annotations_that_name_one_another_is_followed_once(string entries)
    {
        const int Count = 100_000;
        using var document = Open("/Annots 40 0 R", file =>
        {
            var annotations = new StringBuilder("[");

            for (var i = 0; i < Count; i++)
            {
                _ = annotations.Append(CultureInfo.InvariantCulture, $"{100 + i} 0 R ");
                _ = file.WithObject(100 + i, string.Format(CultureInfo.InvariantCulture, $"<< {entries} >>", 100 + ((i + 1) % Count)));
            }

            _ = file.WithObject(40, annotations.Append(']').ToString());
        });
        var clock = Stopwatch.StartNew();
        using var output = new MemoryStream();

        document.Annotations.Count().Should().Be(Count);
        using (var writer = new Utf8JsonWriter(output))
        {
            document.Annotations.WriteJson(writer);
        }

        output.Position = 0;
        using var parsed = JsonDocument.Parse(output);
        parsed.RootElement.GetProperty("annotations").GetArrayLength().Should().BePositive();
        new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false }).Validate(document).Findings
            .Should().Contain(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle || finding.RuleId == PdfValidationRuleId.AnnotationPopupParentMismatch);
        clock.Elapsed.Should().BeLessThan(Ample);
    }

    private static PdfDocument OpenPages(int count, Func<int, string> page, PdfReaderOptions options, Action<TestPdfBuilder> more) =>
        (PdfDocument)new PdfReader(options).Open(ImposedDocument.Of([.. Enumerable.Range(0, count).Select(page)], more: more));

    /// <summary>Counts what is written, and keeps none of it.</summary>
    private sealed class CountingStream : Stream
    {
        private long _length;

        /// <summary>Gets how long the longest write was.</summary>
        public int Largest { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get => _length; set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            _length += count;
            Largest = Math.Max(Largest, count);
        }
    }

    /// <summary>What reads the memory of the whole process, which no other test may allocate in meanwhile.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_drawing_whose_million_strokes_are_one_holds_it_once()
        {
            const int Count = 1_000_000;
            using var document = Open("/Annots [<< /Subtype /Ink /InkList 40 0 R >>]", file => file
                .WithObject(40, $"[{string.Concat(Enumerable.Repeat("41 0 R ", Count))}]")
                .WithObject(41, $"[{string.Concat(Enumerable.Repeat("1 ", 1022))}]"));
            var before = GC.GetTotalAllocatedBytes();

            document.Annotations.Single().Should().BeOfType<PdfInkAnnotation>().Which.Strokes.Should().HaveCount(Count);

            (GC.GetTotalAllocatedBytes() - before).Should().BeLessThan(1L << 30, "a copy of the stroke for each is eight gigabytes");
        }

        [Fact]
        public void A_page_of_a_million_annotations_is_listed_without_keeping_them()
        {
            const int Count = 1_000_000;
            var annotations = new StringBuilder("[", Count * 9);

            for (var i = 0; i < Count; i++)
            {
                _ = annotations.Append("<</F 4>>");
            }

            using var document = Open("/Annots 40 0 R", file => file.WithObject(40, annotations.Append(']').ToString()));
            _ = document.Annotations.OnPage((PdfPageIndex)0).First();
            var before = GC.GetTotalMemory(forceFullCollection: true);
            var count = 0;

            foreach (var annotation in document.Annotations)
            {
                count++;

                if (count == Count / 2)
                {
                    (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(16L << 20, "the annotations given are not kept");
                }
            }

            count.Should().Be(Count);
        }
    }

    private static PdfDocument Open(string page, Action<TestPdfBuilder> more) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], more: more));
}
