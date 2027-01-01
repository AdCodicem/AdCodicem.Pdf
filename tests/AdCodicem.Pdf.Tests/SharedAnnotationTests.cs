using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>Annotations, and what they are made of, that a file names again and again: read once where they can be, and within the reader's guard where not.</summary>
public sealed class SharedAnnotationTests
{
    private const string Drawn = "/F 4 /Rect [10 20 30 60] /AP << /N 1090 0 R >>";

    private static readonly PdfAnnotator Annotator = new();

    [Fact]
    public void An_annotation_a_page_lists_again_is_read_once()
    {
        using var document = Open(["/Annots [1040 0 R 1040 0 R 1040 0 R]"], file => file.WithObject(1040, "<< /Subtype /Text >>"));
        var read = 0;

        Annotator.Remove(document, filter => filter.Matching(_ => ++read < 0)).Should().Be(0);

        read.Should().Be(1);
    }

    /// <summary>An annotation of a thousand names in it, which fifty pages list, each in an array of its own or all in one; or a short one, a hundred times in the array they share.</summary>
    [Theory]
    [InlineData("[1040 0 R]", "flatten")]
    [InlineData("[1040 0 R]", "remove")]
    [InlineData("[1040 0 R]", "impose")]
    [InlineData("1041 0 R", "flatten")]
    [InlineData("1041 0 R", "remove")]
    [InlineData("1041 0 R", "impose")]
    [InlineData("1042 0 R", "flatten")]
    [InlineData("1042 0 R", "remove")]
    [InlineData("1042 0 R", "impose")]
    public void An_annotation_many_pages_list_is_read_within_the_reader_s_guard(string annotations, string operation)
    {
        var annotation = $"<< /Subtype /Square {Drawn} /OC << /Type /OCMD /OCGs [{string.Concat(Enumerable.Repeat("1080 0 R ", 1000))}] >> >>";
        byte[] file = ImposedDocument.Of([.. Enumerable.Repeat($"/Annots {annotations}", 50)], more: file => Layer(file).WithObject(1040, annotation).WithObject(1041, $"[{annotation}]")
            .WithObject(1042, $"[{string.Concat(Enumerable.Repeat("1043 0 R ", 100))}]").WithObject(1043, $"<< /Subtype /Square {Drawn} >>"));

        Act(5_000_000).Should().Be(50);
        FluentActions.Invoking(() => Act(400_000)).Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("MaxContentCheckLength");

        int Act(int limit)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);

            switch (operation)
            {
                case "flatten":
                    return Annotator.Flatten(document);
                case "remove":
                    return Annotator.Remove(document, PdfAnnotationFilter.Default);
                default:
                    var imposer = new PdfImposer(options => options.AsGrid(1, 1).FlattenAnnotations());
                    _ = imposer.Write(imposer.Analyze(document), Stream.Null);
                    return document.Pages.Count;
            }
        }
    }

    [Fact]
    public void The_layer_written_in_an_annotation_many_pages_list_is_written_once()
    {
        byte[] file = ImposedDocument.Of(
            ["/Annots [1040 0 R]", "/Annots [1040 0 R]"],
            more: file => Layer(file).WithObject(1040, $"<< /Subtype /Square {Drawn} /OC << /Type /OCMD /OCGs 1080 0 R >> >>"));
        using var document = (PdfDocument)new PdfReader().Open(file);
        Annotator.Flatten(document).Should().Be(2);
        using var flattened = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        using var source = new PdfReader().Open(file);
        using var output = new MemoryStream();
        var imposer = new PdfImposer(options => options.AsGrid(1, 1).FlattenAnnotations());
        _ = imposer.Write(imposer.Analyze(source), output);
        using var imposed = (PdfDocument)new PdfReader().Open(output.ToArray());

        foreach (var written in new[] { flattened, imposed })
        {
            written.Pages.Select(static page => page.Resources.GetDictionary(PdfName.Get("Properties"))!.Single().Value.Should().BeOfType<PdfReference>().Which.Id)
                .Distinct().Should().ContainSingle();
        }
    }

    /// <summary>Two hundred highlights of one list of two hundred areas: two hundred long drawings.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shapes_many_annotations_share_are_drawn_within_the_reader_s_guard(bool flattens)
    {
        var areas = string.Concat(Enumerable.Range(0, 200).Select(static at => string.Create(CultureInfo.InvariantCulture, $"0 {at + 1} 9 {at + 1} 0 {at} 9 {at} ")));
        byte[] file = ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Highlight /QuadPoints 1040 0 R >> ", 200))}]"],
            more: file => file.WithObject(1040, $"[{areas}]"));

        Act(PdfReaderLimits.Default.MaxContentCheckLength).Should().Be(200);
        FluentActions.Invoking(() => Act(30_000_000)).Should().Throw<PdfLimitExceededException>().WithMessage("The shapes and the texts the document's annotations share*");

        int Act(int limit)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);
            return flattens ? Annotator.Flatten(document) : Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default);
        }
    }

    /// <summary>Two hundred annotations drawn from one long list, or one long text, each time.</summary>
    [Theory]
    [InlineData("/Subtype /Polygon /Vertices 1040 0 R")]
    [InlineData("/Subtype /PolyLine /Vertices 1040 0 R")]
    [InlineData("/Subtype /Ink /InkList [1040 0 R]")]
    [InlineData("/Subtype /Ink /InkList 1041 0 R")]
    [InlineData("/Subtype /Ink /InkList 1043 0 R")]
    [InlineData("/Subtype /Square /BS << /S /D /D 1040 0 R >>")]
    [InlineData("/Subtype /Line /L [0 0 9 9] /Cap true /Contents 1042 0 R")]
    [InlineData("/Subtype /FreeText /Contents 1042 0 R")]
    public void What_annotations_of_every_kind_share_is_drawn_within_the_reader_s_guard(string said)
    {
        byte[] file = ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat($"<< {said} /Rect [0 0 100 100] >> ", 200))}]"],
            more: static file => file
                .WithObject(1040, $"[{string.Concat(Enumerable.Range(0, 400).Select(static at => string.Create(CultureInfo.InvariantCulture, $"{at % 9} ")))}]")
                .WithObject(1041, $"[{string.Concat(Enumerable.Repeat("[1 1 2 2] ", 400))}]")
                .WithObject(1042, $"({string.Concat(Enumerable.Repeat("word ", 80))})")
                .WithObject(1043, $"[{string.Concat(Enumerable.Repeat($"[{string.Concat(Enumerable.Repeat("1 1 2 2 ", 20))}] ", 20))}]"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 5_000_000 } }).Open(file);

        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default)).Should().Throw<PdfLimitExceededException>()
            .WithMessage("The shapes and the texts the document's annotations share*");

        document.Annotations.Should().NotContain(static annotation => annotation.HasAppearance);
    }

    /// <summary>What is shared is weighed from 128 characters, or 64 points, and what each annotation writes for itself is not.</summary>
    [Theory]
    [InlineData("/Subtype /FreeText /Contents 1040 0 R", 127, false)]
    [InlineData("/Subtype /FreeText /Contents 1040 0 R", 128, true)]
    [InlineData("/Subtype /Ink /InkList 1041 0 R", 63, false)]
    [InlineData("/Subtype /Ink /InkList 1041 0 R", 64, true)]
    [InlineData("/Subtype /Ink /InkList [[{0}]]", 100, false)]
    public void What_annotations_share_is_weighed_once_it_is_long(string said, int length, bool isWeighed)
    {
        var points = string.Concat(Enumerable.Range(0, length).Select(static at => string.Create(CultureInfo.InvariantCulture, $"{at} {at % 9} ")));
        byte[] file = ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat($"<< {said.Replace("{0}", points, StringComparison.Ordinal)} /Rect [0 0 100 100] >> ", 200))}]"],
            more: more => more.WithObject(1040, $"({new string('a', length)})").WithObject(1041, $"[[{points}]]"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 2_500_000 } }).Open(file);
        var draw = () => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default);

        if (isWeighed)
        {
            draw.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            draw().Should().Be(200);
        }
    }

    /// <summary>A quad thin enough has thousands of strokes, whether annotations share it or each writes its own.</summary>
    [Theory]
    [InlineData("1040 0 R")]
    [InlineData("[0 2 600 2 0 1 600 1]")]
    public void Zigzags_of_thousands_of_strokes_are_drawn_within_the_reader_s_guard(string quads)
    {
        byte[] file = ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat($"<< /Subtype /Squiggly /QuadPoints {quads} >> ", 20))}]"],
            more: static file => file.WithObject(1040, "[0 2 600 2 0 1 600 1]"));

        // Past the bound, each has 4,096 strokes of 128 bytes; an ordinary line of text is far from it.
        Act(20 * 4096 * 128 + 100_000).Should().Be(20);
        FluentActions.Invoking(() => Act(20 * 4096 * 128 - 1)).Should().Throw<PdfLimitExceededException>().WithMessage("The zigzags of the document's annotations*");

        int Act(int limit)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);
            return Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default);
        }
    }

    [Theory]
    [InlineData(127)]
    [InlineData(128)]
    public void Areas_that_cover_nothing_are_not_drawn_however_many_they_are(int count)
    {
        using var document = Open(
            ["/Annots [<< /Subtype /Highlight /QuadPoints 1040 0 R >> << /Subtype /Highlight /QuadPoints 1040 0 R >>]"],
            file => file.WithObject(1040, $"[{string.Concat(Enumerable.Repeat("0 0 0 0 0 0 0 0 ", count))}]"));

        Annotator.Flatten(document).Should().Be(0);
        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(0);
        document.Annotations.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("1E300 9 9 9 0 0 9 0", 0)]
    [InlineData("0 1E300 9 9 0 0 9 0", 0)]
    [InlineData("0 9 1E300 9 0 0 9 0", 0)]
    [InlineData("0 9 9 1E300 0 0 9 0", 0)]
    [InlineData("0 9 9 9 1E300 0 9 0", 0)]
    [InlineData("0 9 9 9 0 1E300 9 0", 0)]
    [InlineData("0 9 9 9 0 0 1E300 0", 0)]
    [InlineData("0 9 9 9 0 0 9 1E300", 0)]
    [InlineData("0 1E300 9 1E300 0 0 9 0 0 9 9 9 0 0 9 0", 1)]
    public void An_area_no_page_can_write_is_not_drawn(string areas, int drawn)
    {
        areas = areas.Replace("1E300", $"1{new string('0', 300)}", StringComparison.Ordinal);
        using var document = Open([$"/Annots [<< /Subtype /Highlight /QuadPoints [{areas}] >>]"]);

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(drawn);
    }

    /// <summary>A default style as long as the file is read once for the texts that name it: each reading makes a text of two megabytes.</summary>
    [Fact]
    public void A_default_style_many_texts_share_is_read_once()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /FreeText /Rect [0 0 90 20] /Contents (a) /DS 1040 0 R >>", 200))}]"],
            more: static file => file.WithObject(1040, $"({new string(';', 1_000_000)}font-size:12pt)")));
        var before = GC.GetAllocatedBytesForCurrentThread();

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(200);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000_000);
    }

    /// <summary>A shape drawn once is not weighed, however long: the file has it whole.</summary>
    [Fact]
    public void A_shape_one_annotation_names_is_drawn_whatever_the_guard()
    {
        byte[] file = ImposedDocument.Of(
            ["/Annots [<< /Subtype /Highlight /QuadPoints 1040 0 R >>]"],
            more: static file => file.WithObject(1040, $"[{string.Concat(Enumerable.Repeat("0 9 9 9 0 0 9 0 ", 100))}]"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } }).Open(file);

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
    }

    /// <summary>What costs the length of the file for each page, or for each annotation, would take minutes here.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_list_everything_shares_is_gone_through_once(bool isShape)
    {
        const int Many = 200_000;
        byte[] file = isShape
            ? ImposedDocument.Of(
                [$"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Highlight /QuadPoints 90000 0 R >>", Many / 4))}]"],
                more: static file => file.WithObject(90_000, $"[{string.Concat(Enumerable.Repeat("0 0 0 0 0 0 0 0 ", Many))}]"))
            : ImposedDocument.Of(
                ["/Annots [90001 0 R]", .. Enumerable.Repeat("/Annots 90000 0 R", 20_000)],
                more: static file => file.WithObject(90_000, $"[{string.Concat(Enumerable.Repeat("90002 0 R ", Many))}]")
                    .WithObject(90_001, "<< /Subtype /Square >>").WithObject(90_002, "<< /Subtype /Square >>"));
        using var document = new PdfReader().Open(file);
        var started = ThreadCpuTime.Used;

        (isShape ? Annotator.Flatten(document) : Annotator.Remove(document, static filter => filter.OnPages(0))).Should().Be(isShape ? 0 : 1);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(20));
    }

    /// <summary>One annotation a page lists fifty thousand times, which holds ten thousand actions, is cleaned once.</summary>
    [Fact]
    public void An_annotation_listed_many_times_is_cleaned_once()
    {
        byte[] file = ImposedDocument.Of(
            [$"/Annots [<< /Subtype /Text >> {string.Concat(Enumerable.Repeat("90000 0 R ", 50_000))}]"],
            more: static file => file.WithObject(90_000, $"<< /Subtype /Square /A << /S /Hide /Next [{string.Concat(Enumerable.Repeat("<< /S /Hide >> ", 10_000))}] >> >>"));
        using var document = new PdfReader().Open(file);
        var started = ThreadCpuTime.Used;

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Text)).Should().Be(1);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    /// <summary>A page the guard on the object streams decoded again reads as null has annotations the edit would not see, or would lose.</summary>
    [Theory]
    [InlineData("remove")]
    [InlineData("flatten")]
    [InlineData("draw")]
    [InlineData("nothing")]
    public void An_edit_whose_reads_the_walks_guard_cuts_is_refused_whole(string verb)
    {
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(
            HostileInputTests.AlternatingPages(8, 17 * 1024 * 1024, $"<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Highlight /Rect [0 0 9 9] /QuadPoints [0 9 9 9 0 0 9 0] >>] >>"));

        FluentActions.Invoking(() => verb switch
        {
            "remove" => Annotator.Remove(document, PdfAnnotationFilter.Default),
            "flatten" => Annotator.Flatten(document),
            "draw" => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default),
            _ => Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Stamp)),
        }).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);

        document.Diagnostics.Should().Contain(static entry => entry.Code == PdfDiagnosticCode.LimitObjectStreamDecodes && entry.Message.Contains("edit of the annotations", StringComparison.Ordinal));
        document.PendingReport.Entries.Should().BeEmpty();
        (document.Changes?.TryGet(20, out _) ?? false).Should().BeFalse("no page is written");
        document.Reader.WalkDepth.Should().Be(0);
    }

    [Theory]
    [InlineData(256, "")]
    [InlineData(257, "…")]
    public void The_name_of_a_file_is_told_whole_up_to_256_bytes(int length, string cut)
    {
        using var document = Open([$"/Annots [<< /Subtype /FileAttachment {Drawn} /FS << /Type /Filespec /F ({new string('a', length)}) /EF << /F 1061 0 R >> >> >>]"], static file => file
            .Stream(1061, "/Type /EmbeddedFile", "text"));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith($"The file {new string('a', 256)}{cut} is no more");
    }

    [Fact]
    public void A_file_pinned_twice_by_one_annotation_is_reported_once_and_its_name_cut_where_it_is_long()
    {
        using var document = Open(["/Annots [1040 0 R 1040 0 R]", "/Annots [1040 0 R]"], file => file
            .WithObject(1040, $"<< /Subtype /FileAttachment {Drawn} /FS << /Type /Filespec /F ({new string('a', 257)}) /EF << /F 61 0 R >> >> >>")
            .Stream(61, "/Type /EmbeddedFile", "text"));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith($"The file {new string('a', 256)}… is no more");
    }

    /// <summary>A file may write an annotation as a stream: it is read as one, and is treated as one.</summary>
    [Fact]
    public void An_annotation_written_as_a_stream_is_drawn_and_stays_a_stream_where_it_stays()
    {
        static void Write(TestPdfBuilder file) => file
            .Stream(1040, $"/Subtype /Square {Drawn} /Popup 1042 0 R", "x")
            .Stream(1041, "/Subtype /Highlight /QuadPoints [0 9 9 9 0 0 9 0]", "x")
            .WithObject(1042, "<< /Subtype /Popup >>");
        using var flattened = Open(["/Annots [1040 0 R 1041 0 R]"], Write);
        using var kept = Open(["/Annots [1040 0 R 1041 0 R 1042 0 R]"], Write);

        Annotator.Flatten(flattened).Should().Be(2);
        Annotator.DrawMissingAppearances(kept, PdfAnnotationFilter.Default).Should().Be(1);
        Annotator.Remove(kept, filter => filter.OfSubtype(PdfAnnotationSubtype.Popup)).Should().Be(1);

        flattened.Annotations.Should().BeEmpty();
        kept.GetObject(1040).Should().BeOfType<PdfStream>().Which.Dictionary.ContainsKey(PdfName.Get("Popup")).Should().BeFalse();
        kept.GetObject(1041).Should().BeOfType<PdfStream>().Which.Dictionary.ContainsKey(PdfName.Get("AP")).Should().BeTrue();
    }

    /// <summary>What another page lists too is rid of what names an annotation taken out once, and counted once.</summary>
    [Fact]
    public void An_annotation_two_pages_keep_loses_what_it_names_once()
    {
        using var document = Open(["/Annots [1040 0 R 1042 0 R]", "/Annots [1040 0 R 1042 0 R]"], file => file
            .WithObject(1040, "<< /Subtype /Square /Popup 1042 0 R >>")
            .WithObject(1042, "<< /Subtype /Popup >>"));

        Annotator.Remove(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Popup)).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateReferenceDropped);
    }

    /// <summary>A file pinned by an annotation another page still lists is still there, and is not told gone.</summary>
    [Fact]
    public void A_file_pinned_on_another_page_too_is_told_gone_with_the_last()
    {
        using var document = Open(["/Annots [1040 0 R]", "/Annots [1040 0 R]"], static file => file
            .WithObject(1040, $"<< /Subtype /FileAttachment {Drawn} /FS << /Type /Filespec /F (a.txt) /EF << /F 1061 0 R >> >> >>")
            .Stream(1061, "/Type /EmbeddedFile", "text"));

        Annotator.Remove(document, static filter => filter.OnPages(0)).Should().Be(1);
        document.PendingReport.Entries.Should().BeEmpty();

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);
        document.PendingReport.Entries.Should().ContainSingle();
    }

    /// <summary>A page may wrongly list what is no annotation: it is no longer listed, and what needs it still has it.</summary>
    [Theory]
    [InlineData("1 0 R")]
    [InlineData("2 0 R")]
    [InlineData("1040 0 R")]
    public void What_a_page_lists_that_is_no_annotation_stays_in_the_document(string listed)
    {
        using var document = Open([$"/Annots [{listed} << /Subtype /Square >>]", string.Empty], static file => file.WithObject(1040, "<< /Type /Font /Subtype /Type1 >>"));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.GetObject(int.Parse(listed.Split(' ')[0], CultureInfo.InvariantCulture)).Should().BeOfType<PdfDictionary>();
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        written.Pages.Should().HaveCount(2);
        written.Annotations.Should().BeEmpty();
    }

    /// <summary>An annotation that says little of itself, or says it wrong, goes whole, whatever else names it.</summary>
    [Theory]
    [InlineData("/Type /Annot")]
    [InlineData("/Rect [0 0 9 9]")]
    [InlineData("/Subtype /Unheard")]
    [InlineData("/Subtype /Text /Type /Annotation")]
    public void An_annotation_that_says_little_of_itself_goes_whole(string annotation)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(["/Annots [1040 0 R]"], "/Mine 1040 0 R", file => file.WithObject(1040, $"<< {annotation} >>")));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(1040).Should().BeOfType<PdfNull>();
    }

    /// <summary>Any number of elements may name one list of kids: the first alone is given its own.</summary>
    [Fact]
    public void A_list_of_kids_several_elements_share_is_copied_once()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(["/Annots [1040 0 R 1041 0 R]"], "/StructTreeRoot 1050 0 R", static file => file
            .Stream(1090, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
            .WithObject(1040, $"<< /Subtype /Stamp /StructParent 1 {Drawn} >>")
            .WithObject(1041, $"<< /Subtype /Stamp /StructParent 2 {Drawn} >>")
            .WithObject(1050, "<< /Type /StructTreeRoot /K [1052 0 R 1053 0 R] /ParentTree << /Nums [1 1052 0 R 2 1053 0 R] >> >>")
            .WithObject(1052, "<< /Type /StructElem /S /Annot /P 1050 0 R /K 1060 0 R >>")
            .WithObject(1053, "<< /Type /StructElem /S /Annot /P 1050 0 R /K 1060 0 R >>")
            .WithObject(1060, "[<< /Type /OBJR /Obj 1040 0 R >> << /Type /OBJR /Obj 1041 0 R >>]")));

        Annotator.Flatten(document).Should().Be(2);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var content = string.Concat(written.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Contents)!.Select(static piece => Encoding.Latin1.GetString(((PdfStream)piece.Resolve()).Decode().Span)));
        content.Split("/MCID").Should().HaveCount(2);
    }

    /// <summary>An edit refused half way leaves what the annotator added known as its own: taken out later, it is not written.</summary>
    [Fact]
    public void An_annotation_added_before_a_refused_edit_is_still_withdrawn_whole()
    {
        byte[] file = ImposedDocument.Of(["/Annots [1040 0 R << /Subtype /Highlight /QuadPoints [0 9 9 9 0 0 9 0] >>]"], "/StructTreeRoot 50 0 R", static file =>
        {
            _ = file.Stream(1090, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
                .WithObject(1040, $"<< /Subtype /Square /StructParent 0 {Drawn} >>")
                .WithObject(50, $"<< /Type /StructTreeRoot /K [{string.Concat(Enumerable.Range(300, 50).Select(static number => $"{number} 0 R "))}] /ParentTree << /Nums [0 300 0 R] >> >>")
                .WithObject(60, $"[{string.Concat(Enumerable.Repeat("1 ", 5000))}]");

            for (var number = 300; number < 350; number++)
            {
                _ = file.WithObject(number, "<< /S /P /P 50 0 R /K 60 0 R >>");
            }
        });
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1000 } }).Open(file);
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212)));
        var made = document.Annotations.Made.ToArray();

        FluentActions.Invoking(() => Annotator.Flatten(document)).Should().Throw<PdfLimitExceededException>();

        document.Annotations.Made.Should().BeEquivalentTo(made);
        document.SetObject(new PdfObjectId(60, 0), new PdfArray(0));
        Annotator.Remove(document, document.Annotations.Last(static annotation => annotation is PdfHighlightAnnotation)).Should().Be(1);
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        Encoding.Latin1.GetString(output.ToArray().AsSpan(file.Length)).Should().NotContain("/BBox");
    }

    private static TestPdfBuilder Layer(TestPdfBuilder file) => file
        .WithObject(1080, "<< /Type /OCG /Name (Layer) >>")
        .Stream(1090, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first");

    private static PdfDocument Open(string[] pages, Action<TestPdfBuilder>? more = null) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: file =>
    {
        _ = file.Stream(1090, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first");
        more?.Invoke(file);
    }));
}
