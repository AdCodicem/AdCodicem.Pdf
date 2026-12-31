using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfAnnotator.Remove(IPdfDocument, PdfAnnotationFilter)"/> takes out of a document, and what goes with it.</summary>
public sealed class AnnotationRemovalTests
{
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_annotation_leaves_its_page_with_its_popup_and_every_answer_to_it(PdfSaveMode mode)
    {
        using var document = Open(
            file => file
                .WithObject(40, "<< /Subtype /Text /T (A) /Contents (parent) /Popup 41 0 R >>")
                .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R >>")
                .WithObject(42, "<< /Subtype /Text /T (B) /Contents (answer) /IRT 40 0 R >>")
                .WithObject(43, "<< /Subtype /Text /T (C) /Contents (answer to it) /IRT 42 0 R /Popup 44 0 R >>")
                .WithObject(44, "<< /Subtype /Popup /Parent 43 0 R >>")
                .WithObject(45, "<< /Subtype /Text /T (B) /Contents (stays) >>")
                .WithObject(46, "<< /Subtype /Link >>"),
            "/Annots [46 0 R 43 0 R 44 0 R 42 0 R 41 0 R 40 0 R 45 0 R]", "/Annots [<< /Subtype /Square /T (A) >>]");

        Annotator.Remove(document, filter => filter.By("A").OnPages(0)).Should().Be(5);

        Said(document).Should().Equal(null, "stays", null);
        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            Said(written).Should().Equal(null, "stays", null);
            var entry = saved.Report.Entries.Should().ContainSingle().Subject;
            entry.Code.Should().Be(PdfOperationCode.AnnotateRepliesRemoved);
            entry.PageIndex.Should().Be((PdfPageIndex)0);
            entry.Message.Should().StartWith("2 annotation(s) that answered");
            Holds(written, "stays").Should().BeTrue();
            Holds(written, "answer to it").Should().Be(mode == PdfSaveMode.Incremental, "a full rewrite writes nothing of what was taken out, and an update leaves the bytes before it");
        }
    }

    [Fact]
    public void An_answer_the_filter_takes_goes_alone_and_what_it_answers_stays()
    {
        using var document = Open(
            file => file.WithObject(40, "<< /Subtype /Text /T (A) /Contents (parent) >>").WithObject(41, "<< /Subtype /Text /T (B) /Contents (answer) /IRT 40 0 R /RT /Group >>"),
            "/Annots [40 0 R 41 0 R]");

        Annotator.Remove(document, filter => filter.By("B")).Should().Be(1);

        Said(document).Should().Equal("parent");
        Report(document).Entries.Should().BeEmpty("nothing the caller did not choose went");
    }

    [Fact]
    public void Answers_tied_in_a_circle_or_to_themselves_are_taken_once()
    {
        using var document = Open(
            file => file
                .WithObject(40, "<< /Subtype /Text /T (A) /IRT 42 0 R /Popup 43 0 R >>")
                .WithObject(41, "<< /Subtype /Text /IRT 40 0 R >>")
                .WithObject(42, "<< /Subtype /Text /IRT 41 0 R >>")
                .WithObject(43, "<< /Subtype /Popup /Parent 43 0 R >>")
                .WithObject(44, "<< /Subtype /Text /IRT 44 0 R >>"),
            "/Annots [40 0 R 41 0 R 42 0 R 43 0 R 44 0 R]");

        Annotator.Remove(document, filter => filter.By("A")).Should().Be(3, "the window that says it shows itself is no window of the note's");
        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1, "a window goes with what it says it shows");
        Annotator.Remove(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Popup)).Should().Be(1);
        document.Annotations.Should().BeEmpty();
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Get("Annots")).Should().BeFalse();
    }

    [Fact]
    public void A_chain_of_answers_longer_than_a_stack_is_taken_whole()
    {
        const int Count = 200_000;
        using var document = Open(
            file =>
            {
                for (var i = 0; i < Count; i++)
                {
                    _ = file.WithObject(100 + i, i == 0 ? "<< /Subtype /Text /T (A) >>" : $"<< /Subtype /Text /IRT {99 + i} 0 R >>");
                }
            },
            $"/Annots [{string.Join(' ', Enumerable.Range(100, Count).Select(static number => $"{number} 0 R"))}]");

        Annotator.Remove(document, filter => filter.By("A")).Should().Be(Count);
    }

    [Fact]
    public void A_page_of_half_a_million_annotations_loses_those_asked_for()
    {
        const int Count = 500_000;
        var page = new StringBuilder("/Annots [", 32 * Count);

        for (var i = 0; i < Count; i++)
        {
            _ = page.Append(i % 2 == 0 ? "<</Subtype/Text/T(A)>>" : "<</Subtype/Text>>");
        }

        using var document = Open(page.Append(']').ToString());

        Annotator.Remove(document, filter => filter.By("A")).Should().Be(Count / 2);
        document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))!.Count.Should().Be(Count / 2);
    }

    [Theory]
    [InlineData(100_000, true)]
    [InlineData(1_000_000, false)]
    public void Pages_that_share_an_array_of_annotations_are_given_one_each_within_the_reader_s_guard(int limit, bool isRefused)
    {
        var file = ImposedDocument.Of(
            [.. Enumerable.Repeat("/Annots 90000 0 R", 50)],
            more: file => file.WithObject(90_000, $"[<< /Subtype /Text /T (A) >> {string.Concat(Enumerable.Repeat("<< /Subtype /Text >>", 99))}]"));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);
        var remove = () => Annotator.Remove(document, filter => filter.By("A"));

        if (isRefused)
        {
            remove.Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("annotations");
            document.Changes.Should().BeNull();
        }
        else
        {
            remove().Should().Be(50);
        }
    }

    [Theory]
    [InlineData("/Parent 40 0 R", 2)]
    [InlineData("", 2)]
    [InlineData("/Parent 99 0 R", 2)]
    [InlineData("/Parent 42 0 R", 1)]
    public void A_window_goes_with_the_annotation_that_names_it_unless_it_shows_another_that_stays(string parent, int count)
    {
        using var document = Open(
            file => file
                .WithObject(40, "<< /Subtype /Text /T (A) /Popup 41 0 R >>")
                .WithObject(41, $"<< /Subtype /Popup {parent} >>")
                .WithObject(42, "<< /Subtype /Text /T (B) >>"),
            "/Annots [40 0 R 41 0 R 42 0 R]");

        Annotator.Remove(document, filter => filter.By("A")).Should().Be(count);
    }

    [Fact]
    public void A_window_is_judged_by_the_filter_only_where_it_shows_nothing_of_the_page_or_is_asked_for()
    {
        static PdfDocument Windows() => Open(
            file => file.WithObject(40, "<< /Subtype /Text /M (D:2026) /Popup 41 0 R >>").WithObject(41, "<< /Subtype /Popup /M (D:2020) /Parent 40 0 R >>").WithObject(42, "<< /Subtype /Popup /M (D:2020) /Parent 99 0 R >>"),
            "/Annots [40 0 R 41 0 R 42 0 R]");

        using var document = Windows();
        Annotator.Remove(document, filter => filter.Before(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero))).Should().Be(1);
        document.Annotations.Select(annotation => annotation.Id!.Value.Number).Should().Equal(40, 41);

        using var asked = Windows();
        Annotator.Remove(asked, filter => filter.OfSubtype(PdfAnnotationSubtype.Popup)).Should().Be(2);
        ((PdfDictionary)asked.GetObject(40)).ContainsKey(PdfName.Get("Popup")).Should().BeFalse();
        Report(asked).Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateReferenceDropped);
    }

    [Fact]
    public void Every_condition_of_a_filter_is_met()
    {
        const string Page = "/Annots [<< /Subtype /Text /T (A) /M (D:20260101) >> << /Subtype /Text /T (A) /CreationDate (D:20260301) >> << /Subtype /Square /T (A) >> << /Subtype /Text /T (a) /M (D:20260201) >> << /Subtype /Widget >> << /Subtype /Link /M (D:20260201) >> << /Rect [0 0 1 1] >> 5]";

        static int Taken(Action<PdfAnnotationFilterBuilder> configure)
        {
            using var document = Open(Page, Page);
            return Annotator.Remove(document, configure);
        }

        static DateTimeOffset Of(int month, int day) => new(2026, month, day, 0, 0, 0, TimeSpan.Zero);

        Taken(_ => { }).Should().Be(10, "links and fields stay");
        Taken(filter => filter.OnPages(1)).Should().Be(5);
        Taken(filter => filter.By("A")).Should().Be(6);
        Taken(filter => filter.By("a", "A")).Should().Be(8);
        Taken(filter => filter.By("A").OfSubtype(PdfAnnotationSubtype.Text)).Should().Be(4);
        Taken(filter => filter.OfSubtype(PdfAnnotationSubtype.Link)).Should().Be(2);
        Taken(filter => filter.OfSubtype(PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Square)).Should().Be(4);
        Taken(filter => filter.After(Of(1, 15))).Should().Be(4);
        Taken(filter => filter.Before(Of(1, 15))).Should().Be(2);
        Taken(filter => filter.Before(Of(3, 1)).After(Of(1, 1))).Should().Be(2, "neither instant is taken");
        Taken(filter => filter.Matching(annotation => annotation.Page == (PdfPageIndex)0 && annotation is PdfNoteAnnotation)).Should().Be(3);
        Taken(filter => filter.Matching(_ => false)).Should().Be(0);
    }

    [Fact]
    public void One_annotation_is_taken_where_it_was_read_or_was_moved_since()
    {
        using var document = Open(
            file => file.WithObject(40, "<< /Subtype /Text /Contents (own) >>").WithObject(41, "<< /Subtype /Text /IRT 40 0 R >>"),
            "/Annots [<< /Subtype /Square >> << /Subtype /Link /Contents (a) >> 40 0 R << /Subtype /Link /Contents (b) >> 41 0 R]", "");
        var annotations = document.Annotations.ToArray();

        Annotator.Remove(document, annotations[0]).Should().Be(1);
        Annotator.Remove(document, annotations[3]).Should().Be(1, "it moved with the one before it");
        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        Annotator.Remove(document, annotations[2]).Should().Be(2);

        document.Annotations.Should().ContainSingle().Which.Contents.Should().Be("a");
        FluentActions.Invoking(() => Annotator.Remove(document, annotations[2])).Should().Throw<ArgumentException>().WithMessage("The document no longer has the annotation*");
        FluentActions.Invoking(() => Annotator.Remove(document, annotations[3])).Should().Throw<ArgumentException>();
        document.Pages.RemoveAt((PdfPageIndex)1);
        FluentActions.Invoking(() => Annotator.Remove(document, annotations[1])).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_annotation_a_page_lists_twice_is_one_and_one_another_page_lists_stays_there()
    {
        using var document = Open(
            file => file.WithObject(40, "<< /Subtype /Text >>").WithObject(41, "[40 0 R 40 0 R]"), "/Annots 41 0 R", "/Annots 41 0 R");

        Annotator.Remove(document, filter => filter.OnPages(0)).Should().Be(1);

        document.Annotations.OnPage((PdfPageIndex)0).Should().BeEmpty();
        document.Annotations.OnPage((PdfPageIndex)1).Should().ContainSingle();
    }

    [Fact]
    public void What_stays_names_no_annotation_taken_out_by_its_actions_and_shared_ones_are_changed_once()
    {
        using var document = Open(
            file => file
                .WithObject(40, "<< /Subtype /Screen >>")
                .WithObject(41, "<< /Subtype /Screen >>")
                .WithObject(42, "<< /Subtype /Link /A 43 0 R /AA << /E << /S /Movie /Annotation 40 0 R >> /X << /S /Hide /T [40 0 R 41 0 R (field)] >> >> >>")
                .WithObject(43, "<< /S /Rendition /AN 40 0 R /Next [44 0 R << /S /GoTo3DView /TA 40 0 R /Next 43 0 R >>] >>")
                .WithObject(44, "<< /S /Hide /T 45 0 R /Next 43 0 R >>")
                .WithObject(45, "[40 0 R]")
                .WithObject(46, "<< /Subtype /Link /A 43 0 R >>")
                .WithObject(47, "<< /Subtype /Link /A << /S /URI /URI (https://example.org) >> >>"),
            "/Annots [40 0 R 41 0 R 42 0 R 46 0 R 47 0 R << /Subtype /Link /A << /S /Rendition /AN 40 0 R >> >>]");

        Annotator.Remove(document, document.Annotations.First()).Should().Be(1);

        Named(document, 42).Should().Be("41 43");
        Named(document, 43).Should().Be("43 44");
        Named(document, 44).Should().Be("43 45");
        ((PdfArray)document.GetObject(45)).Count.Should().Be(0);
        document.Changes!.TryGet(47, out _).Should().BeFalse("it names nothing taken out");
        document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![4].AsDictionary().GetDictionary(PdfName.Get("A"))!.Keys.Should().ContainSingle();
        Report(document).Entries.Should().ContainSingle().Which.Message.Should().StartWith("4 annotation(s) or action(s)");
    }

    /// <summary>What another page, or the document, says of an annotation taken out keeps nothing of it in a full rewrite.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_annotation_taken_out_is_not_written_whatever_still_names_it(bool flattens)
    {
        using var document = Open(
            file => file
                .WithObject(40, "<< /Subtype /Text /Contents (confidential) /Rect [0 0 9 9] /AP << /N 90 0 R >> >>")
                .WithObject(41, "<< /Subtype /Link /A << /S /Hide /T 40 0 R >> >>")
                .Stream(90, "/Subtype /Form /BBox [0 0 9 9]", ""),
            "/Annots [40 0 R]",
            "/Annots [41 0 R]");

        (flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Holds(written, "confidential").Should().BeFalse();
        written.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_another_page_lists_stays_in_the_structure(bool flattens)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(["/Annots [40 0 R]", "/Annots [40 0 R]"], "/StructTreeRoot 50 0 R", file => file
            .WithObject(40, "<< /Subtype /Stamp /StructParent 0 /Rect [0 0 9 9] /AP << /N 90 0 R >> >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 51 0 R] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 40 0 R >> >>")
            .Stream(90, "/Subtype /Form /BBox [0 0 9 9]", "")));

        _ = flattens ? Annotator.Flatten(document, options => options.Only(filter => filter.OnPages(0))) : Annotator.Remove(document, filter => filter.OnPages(0));

        document.Annotations.Should().ContainSingle();
        document.Changes!.TryGet(50, out _).Should().BeFalse();
        document.Changes.TryGet(51, out _).Should().BeFalse();
    }

    /// <summary>Looked for from the root for each annotation, a key the parent tree lacks would go through all of it each time.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keys_a_wide_parent_tree_lacks_are_looked_for_together(bool flattens)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Range(1000, 1000).Select(static at => $"{at} 0 R "))}]"],
            "/StructTreeRoot 50 0 R",
            static file =>
            {
                _ = file.WithObject(50, $"<< /Type /StructTreeRoot /ParentTree << /Kids [{string.Concat(Enumerable.Repeat("51 0 R ", 65_000))}] >> >>").WithObject(51, "<< /Nums [] >>");

                for (var i = 0; i < 1000; i++)
                {
                    _ = file.WithObject(1000 + i, "<< /Subtype /Square /StructParent 9 /Rect [0 0 9 9] >>");
                }
            }));
        var before = GC.GetAllocatedBytesForCurrentThread();

        (flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Be(1000);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200_000_000);
    }

    /// <summary>The lists named for one key again and again, each read again once the cache let it go, stay within the reader's guard.</summary>
    [Fact]
    public void Lists_the_parent_tree_names_again_and_again_are_read_within_the_reader_s_guard()
    {
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(ImposedDocument.Of(
            ["/Annots [40 0 R]"],
            "/StructTreeRoot 50 0 R",
            static file =>
            {
                _ = file.WithObject(40, "<< /Subtype /Square /StructParent 9 /Rect [0 0 9 9] >>")
                    .WithObject(50, $"<< /Type /StructTreeRoot /ParentTree << /Nums [{string.Concat(Enumerable.Range(0, 5000).Select(static at => $"9 {1000 + (at % 100)} 0 R "))}] >> >>");

                for (var i = 0; i < 100; i++)
                {
                    _ = file.WithObject(1000 + i, $"[{string.Concat(Enumerable.Repeat("0 ", 2000))}]");
                }
            }));

        FluentActions.Invoking(() => Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Throw<PdfLimitExceededException>();
        document.Changes.Should().BeNull();
    }

    /// <summary>What a staying annotation names as its popup and is none leaves with its page.</summary>
    [Fact]
    public void An_annotation_named_as_the_popup_of_one_another_page_lists_is_not_written()
    {
        using var document = Open(
            static file => file
                .WithObject(40, "<< /Subtype /Stamp /Popup 41 0 R /Rect [0 0 9 9] >>")
                .WithObject(41, "<< /Subtype /Square /Contents (confidential) /Rect [0 0 9 9] >>"),
            "/Annots [40 0 R 41 0 R]",
            "/Annots [40 0 R]");

        Annotator.Remove(document, filter => filter.OnPages(0)).Should().Be(2);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Holds(written, "confidential").Should().BeFalse();
    }

    /// <summary>A popup no page lists is in the structure as long as the annotation it shows, which another page may list.</summary>
    [Theory]
    [InlineData("", "Popup", 0)]
    [InlineData("", "Text", 1)]
    [InlineData("/Annots [40 0 R]", "Popup", 2)]
    [InlineData("/Annots [41 0 R]", "Popup", 1)]
    public void A_popup_no_page_lists_leaves_the_structure_with_what_it_shows(string other, string subtype, int left)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(["/Annots [40 0 R]", other], "/StructTreeRoot 50 0 R", file => file
            .WithObject(40, "<< /Subtype /Stamp /Popup 41 0 R /Rect [0 0 9 9] >>")
            .WithObject(41, $"<< /Subtype /{subtype} /Parent 40 0 R /Rect [0 0 9 9] >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K [<< /Type /OBJR /Obj 40 0 R >> << /Type /OBJR /Obj 41 0 R >>] >>")));

        Annotator.Remove(document, filter => filter.OnPages(0)).Should().Be(1);

        (document.GetObject(new PdfObjectId(51, 0)).AsDictionary()?.GetArray(PdfName.Get("K"))?.Count ?? 0).Should().Be(left);
    }

    [Fact]
    public void A_file_two_annotations_pin_is_reported_once()
    {
        using var document = Open(
            file => file.WithObject(60, "<< /Type /Filespec /F (a.txt) /EF << /F 61 0 R >> >>").Stream(61, "/Type /EmbeddedFile", "text"),
            "/Annots [<< /Subtype /FileAttachment /FS 60 0 R >> << /Subtype /FileAttachment /FS 60 0 R >>]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(2);

        Report(document).Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateAttachmentRemoved);
    }

    [Fact]
    public void An_annotation_leaves_the_structure_with_the_elements_that_held_nothing_else()
    {
        using var document = OpenWith(
            file => file
                .WithObject(40, "<< /Subtype /Text /StructParent 1 >>")
                .WithObject(41, "<< /Subtype /Link /StructParent 2 >>")
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [51 0 R] 1 54 0 R 2 55 0 R] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [0 52 0 R 55 0 R] /Pg 10 0 R >>")
                .WithObject(52, "<< /Type /StructElem /S /Sect /P 51 0 R /K 53 0 R >>")
                .WithObject(53, "<< /Type /StructElem /S /P /P 52 0 R /K [54 0 R] >>")
                .WithObject(54, "<< /Type /StructElem /S /Annot /P 53 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
                .WithObject(55, "<< /Type /StructElem /S /Link /P 51 0 R /K << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >> >>"),
            "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >>",
            "/Annots [40 0 R 41 0 R]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        ((PdfDictionary)document.GetObject(51)).GetArray(PdfName.Get("K"))!.Select(kid => kid is PdfReference kept ? kept.Id.Number : 0).Should().Equal(0, 55);
        var keys = ((PdfDictionary)document.GetObject(50)).GetDictionary(PdfName.Get("ParentTree"))!.GetArray(PdfName.Get("Nums"))!;
        keys.Count.Should().Be(4);
        keys[2].AsInteger().Should().Be(2);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void What_the_annotator_added_and_took_out_again_is_not_written(PdfSaveMode mode)
    {
        using var document = Open("");
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(10, 10, 20, 20), highlight => highlight.Saying("confidential")));
        var appearance = ((PdfReference)((PdfDictionary)document.GetObject(added.Id!.Value)).GetDictionary(PdfName.Get("AP"))!.GetRaw(PdfName.Get("N"))!).Id;

        Annotator.Remove(document, added).Should().Be(1);

        document.GetObject(added.Id.Value).Should().BeOfType<PdfNull>();
        document.GetObject(appearance).Should().BeOfType<PdfNull>();
        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            Holds(written, "confidential").Should().BeFalse();
        }
    }

    [Fact]
    public void An_appearance_another_annotation_was_given_stays_with_it()
    {
        using var document = Open("");
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(10, 10, 20, 20)));
        var other = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(10, 10, 20, 20)));
        var given = ((PdfDictionary)document.GetObject(other.Id!.Value)).Clone();
        given.Set(PdfName.Get("AP"), ((PdfDictionary)document.GetObject(added.Id!.Value)).GetRaw(PdfName.Get("AP"))!);
        document.SetObject(other.Id.Value, given);

        _ = Annotator.Remove(document, added);

        document.Annotations.Should().ContainSingle().Which.HasAppearance.Should().BeTrue();
    }

    [Fact]
    public void A_file_an_annotation_pins_goes_with_it_unless_the_document_lists_it_elsewhere()
    {
        using var document = OpenWith(
            file => file
                .Stream(48, "/Type /EmbeddedFile", "one")
                .WithObject(40, "<< /Type /Filespec /UF (one.txt) /EF << /F 48 0 R >> >>")
                .WithObject(41, "<< /Type /Filespec /F (two.txt) /EF << /F 48 0 R >> >>")
                .WithObject(42, "<< /Subtype /FileAttachment /FS 40 0 R >>")
                .WithObject(43, "<< /Subtype /FileAttachment /FS 41 0 R >>"),
            "/Names << /EmbeddedFiles << /Names [(two) 41 0 R] >> >>",
            "/Annots [42 0 R 43 0 R << /Subtype /FileAttachment /FS << /Type /Filespec /EF << /F 48 0 R >> >> >> << /Subtype /FileAttachment >>]");
        document.Attachments.Should().HaveCount(4);

        Annotator.Remove(document, filter => filter.OfSubtype(PdfAnnotationSubtype.FileAttachment)).Should().Be(4);

        document.Attachments.Should().ContainSingle().Which.FileName.Should().Be("two.txt");
        Report(document).Entries.Select(entry => (entry.Code, entry.ObjectId?.Number, entry.Message)).Should().Equal(
            (PdfOperationCode.AnnotateAttachmentRemoved, 42, "The file one.txt is no more among the document's attachments: the annotation that held it was taken out."),
            (PdfOperationCode.AnnotateAttachmentRemoved, null, "The file without a name is no more among the document's attachments: the annotation that held it was taken out."));
    }

    [Fact]
    public void The_files_associated_with_an_annotation_go_with_it_unless_the_document_lists_them_elsewhere()
    {
        using var document = OpenWith(
            static file => file
                .WithObject(40, "<< /Type /Filespec /UF (one.txt) >>").WithObject(41, "<< /Type /Filespec /UF (two.txt) >>")
                .WithObject(42, "[40 0 R 41 0 R 40 0 R << /Type /Filespec /UF (three.txt) >> null]")
                .WithObject(43, "<< /Subtype /Highlight /AF 42 0 R >>").WithObject(44, "<< /Subtype /Square /AF 42 0 R >>").WithObject(45, "<< /Subtype /Square /AF 99 0 R >>"),
            "/Names << /EmbeddedFiles << /Names [(two) 41 0 R] >> >>",
            "/Annots [43 0 R 44 0 R 45 0 R]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(3);

        document.Attachments.Should().ContainSingle().Which.FileName.Should().Be("two.txt");
        Report(document).Entries.Select(entry => (entry.Code, entry.ObjectId?.Number, entry.Message)).Should().Equal(
            (PdfOperationCode.AnnotateAttachmentRemoved, 43, "The file one.txt is no more among the document's attachments: the annotation that held it was taken out."),
            (PdfOperationCode.AnnotateAttachmentRemoved, 43, "The file three.txt is no more among the document's attachments: the annotation that held it was taken out."));
    }

    /// <summary>Files written in one list, which each annotation reaches through a reference of its own.</summary>
    [Fact]
    public void The_files_of_a_list_annotations_share_are_reported_once_however_they_name_it()
    {
        using var document = Open(
            static file =>
            {
                _ = file.WithObject(40, $"[{string.Concat(Enumerable.Repeat("<< /F (a) >> ", 3))}]");

                for (var i = 0; i < 5; i++)
                {
                    _ = file.WithObject(41 + i, "40 0 R");
                }
            },
            $"/Annots [{string.Concat(Enumerable.Range(41, 5).Select(static at => $"<< /Subtype /Square /AF {at} 0 R >> "))}]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(5);

        document.PendingReport.Entries.Should().HaveCount(3);
    }

    /// <summary>With so many links, the array is read again for each page.</summary>
    [Fact]
    public void The_files_of_an_annotation_written_in_an_array_pages_share_are_reported_once()
    {
        using var document = SharedArray();

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(4);

        document.PendingReport.Entries.Should().ContainSingle();
    }

    /// <summary>The page left out of the filter, or changed for another annotation, goes on listing it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_of_an_annotation_written_in_an_array_another_page_keeps_is_not_told_gone(bool isOnly)
    {
        using var document = SharedArray();

        Annotator.Remove(document, filter => filter.Matching(annotation => annotation.Page == (PdfPageIndex)0 || (!isOnly && annotation is PdfStampAnnotation))).Should().Be(isOnly ? 2 : 3);

        document.Attachments.Should().ContainSingle();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    private static PdfDocument SharedArray() => (PdfDocument)new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(ImposedDocument.Of(
        ["/Annots 40 0 R", "/Annots 40 0 R"],
        more: static file =>
        {
            for (var i = 0; i < 100; i++)
            {
                _ = file.WithObject(41 + i, "<< /Subtype /Link >>");
            }

            _ = file.WithObject(40, $"[<< /Subtype /Square /AF [<< /F (a) >>] >> {string.Concat(Enumerable.Range(41, 100).Select(static at => $"{at} 0 R "))} << /Subtype /Stamp >>]");
        }));

    /// <summary>A file written in the list, which the page names as well.</summary>
    [Fact]
    public void A_file_in_a_list_something_else_still_names_is_not_told_gone()
    {
        using var document = Open(static file => file.WithObject(40, "[<< /Type /Filespec /F (a.txt) >>]"), "/AF 40 0 R /Annots [<< /Subtype /Square /AF 40 0 R >>]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.Attachments.Should().ContainSingle();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, false)]
    [InlineData(PdfSaveMode.Incremental, false)]
    [InlineData(PdfSaveMode.FullRewrite, true)]
    [InlineData(PdfSaveMode.Incremental, true)]
    public void A_file_associated_and_let_go_with_its_annotation_is_not_written(PdfSaveMode mode, bool flattens)
    {
        using var document = Open(static file => file.WithObject(40, "<< /Subtype /Square /Rect [1 1 9 9] /F 4 >>"), "/Annots [40 0 R]");
        _ = document.Attachments.Add(new PdfObjectId(40, 0), new PdfAttachmentSpec("secret.txt", new MemoryStream("confidential"u8.ToArray())) { Relationship = PdfAssociatedFileRelationship.Source });

        (flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Be(1);

        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            written.Attachments.Should().BeEmpty();
            Holds(written, "secret.txt").Should().BeFalse();
            saved.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateAttachmentRemoved);
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_file_pinned_and_taken_out_again_is_not_written(PdfSaveMode mode)
    {
        using var document = Open("");
        var spec = new PdfAttachmentSpec("secret.txt", new MemoryStream("confidential"u8.ToArray()));
        _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(0, 0, 10, 10), spec);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            written.Attachments.Should().BeEmpty();
            Holds(written, "secret.txt").Should().BeFalse();
            saved.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateAttachmentRemoved);
        }
    }

    /// <summary>Two annotations may name one window, which says neither.</summary>
    [Fact]
    public void A_window_two_annotations_share_goes_once()
    {
        using var document = Open(static file => file.WithObject(40, "<< /Subtype /Popup >>"), "/Annots [<< /Subtype /Text /Popup 40 0 R >> << /Subtype /Text /Popup 40 0 R >> 40 0 R]");

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Text)).Should().Be(3);

        document.Annotations.Should().BeEmpty();
    }

    [Fact]
    public void A_page_the_tree_lists_twice_has_its_annotations_once()
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 2 /Kids [3 0 R 3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Annots [<< /Subtype /Text >>] >>")
            .BuildClassic(1));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);
    }

    /// <summary>An action a caller made, which leads back to itself with no reference, is followed once.</summary>
    [Fact]
    public void An_action_that_holds_itself_ends()
    {
        using var document = Open("/Annots [40 0 R << /Subtype /Text >>]");
        var action = new PdfDictionary();
        action.Set(PdfName.Get("S"), PdfName.Get("Hide"));
        action.Set(PdfName.Get("Next"), action);
        var kept = new PdfDictionary();
        kept.Set(PdfName.Subtype, PdfName.Get("Square"));
        kept.Set(PdfName.Get("A"), action);
        document.SetObject(new PdfObjectId(40, 0), kept);

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Text)).Should().Be(1);
    }

    /// <summary>Two annotations a caller made may hold one action, the very object: both let go of what it names.</summary>
    [Fact]
    public void An_action_two_annotations_hold_names_none_taken_out_from_either()
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R]");
        var action = new PdfDictionary();
        action.Set(PdfName.Get("S"), PdfName.Get("Hide"));
        action.Set(PdfName.Get("T"), new PdfArray([new PdfReference(new PdfObjectId(42, 0))]));

        foreach (var number in new[] { 40, 41 })
        {
            var kept = new PdfDictionary();
            kept.Set(PdfName.Subtype, PdfName.Get("Square"));
            kept.Set(PdfName.Get("A"), action);
            document.SetObject(new PdfObjectId(number, 0), kept);
        }

        var text = new PdfDictionary();
        text.Set(PdfName.Subtype, PdfName.Get("Text"));
        document.SetObject(new PdfObjectId(42, 0), text);

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Text)).Should().Be(1);

        foreach (var number in new[] { 40, 41 })
        {
            document.GetObject(number).AsDictionary().GetDictionary(PdfName.Get("A")).GetArray(PdfName.Get("T")).Should().BeEmpty();
        }
    }

    [Fact]
    public void What_cannot_be_taken_out_is_refused_and_nothing_is_edited()
    {
        using var document = Open("/Annots [<< /Subtype /Widget >> << /Subtype /Text >>]");
        using var other = Open("/Annots [<< /Subtype /Text >>]");
        using var direct = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /MediaBox [0 0 200 300] /Annots [<< /Subtype /Text >> << /Subtype /Link >>] >>] >>")
            .BuildClassic(1));
        var annotations = document.Annotations.ToArray();

        FluentActions.Invoking(() => Annotator.Remove(document, annotations[0])).Should().Throw<ArgumentException>().WithParameterName("annotation").WithMessage("The annotation is the face of a form field*");
        FluentActions.Invoking(() => Annotator.Remove(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Text, PdfAnnotationSubtype.Widget))).Should().Throw<ArgumentException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.Remove(document, other.Annotations.Single())).Should().Throw<ArgumentException>().WithMessage("The annotation is not one this document gave*");
        FluentActions.Invoking(() => Annotator.Remove(document, filter => filter.OnPages(1))).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Annotator.Remove(direct, direct.Annotations.First())).Should().Throw<InvalidOperationException>().WithMessage("Page 0 is no page object*");
        FluentActions.Invoking(() => Annotator.Remove(direct, PdfAnnotationFilter.Default)).Should().Throw<InvalidOperationException>().WithMessage("Page 0 is no page object*");
        Annotator.Remove(direct, filter => filter.By("A")).Should().Be(0);
        FluentActions.Invoking(() => Annotator.Remove(null!, PdfAnnotationFilter.Default)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => Annotator.Remove(document, (PdfAnnotationFilter)null!)).Should().Throw<ArgumentNullException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.Remove(document, (PdfAnnotation)null!)).Should().Throw<ArgumentNullException>().WithParameterName("annotation");
        document.Changes.Should().BeNull();
        direct.Changes.Should().BeNull();
    }

    [Fact]
    public void A_condition_that_changes_the_document_is_refused()
    {
        using var document = Open("/Annots [<< /Subtype /Text >>]");

        FluentActions.Invoking(() => Annotator.Remove(document, filter => filter.Matching(_ => document.AddObject(PdfNull.Instance) is not null)))
            .Should().Throw<InvalidOperationException>().WithMessage("The filter's condition changed the document*");
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default)).Should().Throw<PdfEncryptedException>();
    }

    [Theory]
    [InlineData(2, false, false)]
    [InlineData(3, false, true)]
    [InlineData(2, true, false)]
    [InlineData(3, true, true)]
    public void A_certified_document_loses_an_annotation_where_it_permits_it(int permission, bool isTagged, bool allowed)
    {
        var file = SignedFiles.Builder($"/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >>{(isTagged ? " /StructTreeRoot 50 0 R /MarkInfo << /Marked true >>" : "")}")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Annots [4 0 R 9 0 R] >>")
            .WithObject(9, "<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] /P 3 0 R /StructParent 0 >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 51 0 R] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 9 0 R /Pg 3 0 R >> >>")
            .WithObject(5, SignedFiles.Dictionary(entries: $"/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P {permission} /V /1.2 >> >>]"))
            .BuildClassic(1);
        using var document = (PdfDocument)new PdfReader().Open(SignedFiles.Cover(file, file.Length));
        Annotator.Remove(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Square)).Should().Be(1);
        var save = () => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });

        if (allowed)
        {
            save.Should().NotThrow().Which.Report.Entries.Select(static entry => entry.Code).Should().Equal(
                isTagged ? [PdfOperationCode.AnnotateTagKept, PdfOperationCode.ChangedAfterSignature] : [PdfOperationCode.ChangedAfterSignature]);
        }
        else
        {
            save.Should().Throw<PdfSignatureInvalidationException>().WithMessage("*a change of class Annotation*");
        }
    }

    /// <summary>What the parent tree has for the key of an annotation taken out goes where it leads to its element alone: files merged give the same key to another's.</summary>
    [Theory]
    [InlineData("0 [51 0 R]", "0 [51 0 R]")]
    [InlineData("0 57 0 R", "0 57 0 R")]
    [InlineData("0 54 0 R", "")]
    [InlineData("0 55 0 R", "")]
    [InlineData("0 58 0 R", "")]
    [InlineData("0 59 0 R", "")]
    [InlineData("0 << /S /Annot >>", "")]
    [InlineData("0 (a)", "")]
    public void A_key_that_leads_to_another_element_stays(string entry, string left)
    {
        // 54 holds the annotation alone, 55 with another, 57 another, 59 the first; 58 is not in the structure.
        using var document = OpenWith(
            file => file
                .WithObject(40, "<< /Subtype /Text /StructParent 0 >>")
                .WithObject(41, "<< /Subtype /Link /StructParent 0 >>")
                .WithObject(50, $"<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [{entry}] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [0 59 0 R 55 0 R 57 0 R] /Pg 10 0 R >>")
                .WithObject(54, "<< /Type /StructElem /S /Annot /P 59 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
                .WithObject(59, "<< /Type /StructElem /S /Sect /P 51 0 R /K 54 0 R >>")
                .WithObject(55, "<< /Type /StructElem /S /Annot /P 51 0 R /K [<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >>] >>")
                .WithObject(57, "<< /Type /StructElem /S /Link /P 51 0 R /K << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >> >>")
                .WithObject(58, "<< /Type /StructElem /S /Annot /P 51 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>"),
            "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >>",
            "/Annots [40 0 R 41 0 R]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        var tree = ((PdfDictionary)document.GetObject(50)).GetDictionary(PdfName.Get("ParentTree"))!.GetArray(PdfName.Get("Nums"))!;
        tree.Count.Should().Be(left.Length == 0 ? 0 : 2);
        Named(document, 50).Should().Be(left.Length == 0 ? "51" : left.Contains("57", StringComparison.Ordinal) ? "51 57" : "51");
    }

    /// <summary>The structure of a certified document stays as signed: what it held of an annotation taken out leads to nothing, and no save writes the file it pinned.</summary>
    [Theory]
    [InlineData(PdfSaveMode.Incremental)]
    [InlineData(PdfSaveMode.FullRewrite)]
    public void A_certified_document_keeps_its_structure(PdfSaveMode mode)
    {
        using var document = OpenWith(
            file => file
                .WithObject(40, "<< /Subtype /FileAttachment /FS 60 0 R /StructParent 1 >>")
                .WithObject(41, "<< /Subtype /Text /IRT 40 0 R /StructParent 2 >>")
                .WithObject(42, "<< /Subtype /Text >>")
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [1 54 0 R 2 55 0 R] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [54 0 R 55 0 R] >>")
                .WithObject(54, "<< /Type /StructElem /S /Annot /P 51 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
                .WithObject(55, "<< /Type /StructElem /S /Annot /P 51 0 R /K << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >> >>")
                .WithObject(60, "<< /Type /Filespec /F (a.txt) /EF << /F 61 0 R >> >>").Stream(61, "/Type /EmbeddedFile", "confidential"),
            "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >> /Perms << /DocMDP << /Type /Sig >> >>",
            "/Annots [40 0 R 41 0 R 42 0 R]");
        document.Attachments.Remove(document.Attachments.Single());

        foreach (var number in (int[])[50, 51, 54, 55])
        {
            document.Changes!.TryGet(number, out _).Should().BeFalse();
        }

        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.AnnotateTagKept).Which.Message.Should().Contain("2 annotation(s)");
        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            written.Attachments.Should().BeEmpty();
            Said(written).Should().ContainSingle();

            // An update leaves it in the revision before, out of reach.
            Holds(written, "confidential").Should().Be(mode == PdfSaveMode.Incremental);
        }
    }

    [Fact]
    public void A_certified_document_whose_structure_names_nothing_taken_out_reports_nothing()
    {
        using var document = OpenWith(
            file => file.WithObject(40, "<< /Subtype /Text >>").WithObject(50, "<< /Type /StructTreeRoot >>"),
            "/StructTreeRoot 50 0 R /Perms << /DocMDP << /Type /Sig >> >>",
            "/Annots [40 0 R]");

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        Report(document).Entries.Should().BeEmpty();
    }

    /// <summary>The objects a value names, in order.</summary>
    private static string Named(PdfDocument document, int number)
    {
        var numbers = new SortedSet<int>();
        Add(document.GetObject(number));
        return string.Join(' ', numbers);

        void Add(PdfObject value)
        {
            switch (value)
            {
                case PdfReference reference:
                    _ = numbers.Add(reference.Id.Number);
                    break;
                case PdfArray array:
                    array.ToList().ForEach(Add);
                    break;
                case PdfDictionary dictionary:
                    dictionary.ToList().ForEach(entry => Add(entry.Value));
                    break;
            }
        }
    }

    private static bool Holds(PdfDocument document, string text)
    {
        using var bytes = new MemoryStream();
        document.Save(bytes, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return Encoding.Latin1.GetString(bytes.ToArray()).Contains(text, StringComparison.Ordinal);
    }

    private static PdfOperationReport Report(PdfDocument document) => document.Save(Stream.Null).Report;

    private static string?[] Said(PdfDocument document) => [.. document.Annotations.Select(annotation => annotation.Contents)];

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static PdfDocument Open(Action<TestPdfBuilder> more, params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: more));

    private static PdfDocument OpenWith(Action<TestPdfBuilder> more, string catalog, string page) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], catalog, more));
}
