using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Marks found again in a file saved, replaced and removed: what the page is given back, what its other marks and its geometry keep, and what
/// is not taken for ours.
/// </summary>
public sealed class StampUpdateTests
{
    private const string Rectangle = "0 0 10 10 re f";
    private static readonly PdfName Marks = PdfName.Get("ADCP_Marks");
    private static readonly PdfMarkId First = (PdfMarkId)"first";
    private static readonly PdfMarkId Second = (PdfMarkId)"second";
    private static readonly PdfStamper Stamper = new();

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    /// <summary>What a page has beside its parent, and the objects it names.</summary>
    public static TheoryData<string> Pages =>
    [
        "/Contents 4 0 R",
        "/Contents [4 0 R]",
        "/Contents [4 0 R 5 0 R]",
        "/Contents 6 0 R",
        "/Contents 4 0 R /Resources 7 0 R",
        "/Contents 4 0 R /Resources << /Font 7 0 R /ProcSet [/PDF] >>",
        "/Contents [] /Resources << >>",
        "",
    ];

    [Theory]
    [MemberData(nameof(Pages))]
    public void Stamping_again_gives_the_bytes_of_stamping_once(string entries)
    {
        using var document = Open(entries);
        Stamp(document, First, "ONE {page}");
        Stamp(document, Second, "TWO {page}", under: true);
        var once = Bytes(document);

        using var again = new PdfReader().Open(once);
        Stamp(again, First, "ONE {page}");
        Stamp(again, Second, "TWO {page}", under: true);
        var twice = Bytes(again);

        twice.Should().Equal(once);
        using var third = new PdfReader().Open(twice);
        Stamp(third, Second, "TWO {page}", under: true);
        var thrice = Bytes(third);
        using var fourth = new PdfReader().Open(thrice);
        Stamp(fourth, Second, "TWO {page}", under: true);
        Bytes(fourth).Length.Should().Be(thrice.Length, "one mark takes the place of the other of its name, and what drew that is gone");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Removing_every_mark_gives_the_page_back(string entries)
    {
        foreach (var stamped in Modes.Select(mode => mode.Data))
        {
            foreach (var mode in Modes.Select(mode => mode.Data))
            {
                using var document = Open(entries);
                Stamp(document, First, "ONE");
                Stamp(document, Second, "TWO {page}", under: true);
                using var marked = Reopened(document, stamped);

                Stamper.Remove(marked, First).Should().Be(1);
                Stamper.Remove(marked, Second).Should().Be(1);
                using var saved = Reopened(marked, mode);

                Stamper.Find(saved).Should().BeEmpty();
                using var plain = Open(entries);
                using var rewritten = Reopened(plain);
                using var given = Reopened(saved);
                PdfGraphComparer.Compare(rewritten, given).Should().BeNull($"{stamped}, then {mode}");

                if (stamped == PdfSaveMode.Incremental && mode == PdfSaveMode.Incremental)
                {
                    // The very values, not others that lead to the same.
                    saved.GetObject(new PdfObjectId(3))!.ToString().Should().Be(plain.GetObject(new PdfObjectId(3))!.ToString());
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_mark_is_replaced_added_beside_and_removed_alone(PdfSaveMode mode)
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        using var one = Reopened(document, mode);
        Stamp(one, Second, "TWO {page}");
        using var two = Reopened(one, mode);
        Found(two).Should().Be("first 0; second 0");
        Texts(two).Should().Be("ONE|TWO 1");
        StampedPage.Of(two).Between.Should().ContainSingle("one pair of streams, whatever the number of marks");

        Stamp(two, First, "THREE {page}");
        using var three = Reopened(two, mode);
        Texts(three).Should().Be("THREE 1|TWO 1", "a mark takes the place of the one of its name");

        Stamper.Remove(three, First).Should().Be(1);
        Stamper.Remove(three, First).Should().Be(0);
        using var four = Reopened(three, mode);
        Texts(four).Should().Be("TWO 1");
        Found(four).Should().Be("second 0");
        StampedPage.Of(four).Resources.Get(PdfName.Font).AsDictionary()!.Should().ContainSingle("the font of the mark removed goes with it");
    }

    [Fact]
    public void What_is_found_is_the_document_as_it_would_be_saved()
    {
        using var document = Open("/Contents 4 0 R");
        Stamper.Find(document).Should().BeEmpty();
        Stamp(document, First, "ONE");
        Found(document).Should().Be("first 0");
        using var marked = Reopened(document);

        Stamp(marked, First, "OTHER");
        Found(marked).Should().Be("first 0");
        Stamper.Remove(marked, First).Should().Be(1);
        Stamper.Find(marked).Should().BeEmpty();
        Stamp(marked, First, "AGAIN");
        Stamp(marked, Second, "TWO");
        Found(marked).Should().Be("first 0; second 0");
        Stamper.Remove(marked, First).Should().Be(1);
        using var saved = Reopened(marked);
        Texts(saved).Should().Be("TWO");

        // One never saved leaves nothing to write.
        using var plain = Open("/Contents 4 0 R");
        Stamp(plain, First, "ONE");
        Stamper.Remove(plain, First).Should().Be(1);
        plain.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void A_replacement_is_refused_where_the_options_say_so()
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        using var marked = Reopened(document);
        var strict = new PdfStamper(options => options.RefuseReplacement());

        FluentActions.Invoking(() => strict.Stamp(marked, Line(First, "TWO"))).Should().Throw<InvalidOperationException>().WithMessage("The page at index 0 has a mark known as \"first\" already*");
        strict.Stamp(marked, Line(Second, "TWO"));
        Stamper.Remove(marked, First).Should().Be(1);
        strict.Stamp(marked, Line(First, "THREE"));
        using var saved = Reopened(marked);
        Texts(saved).Should().Be("TWO|THREE");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_whose_geometry_changed_keeps_the_change_when_its_marks_go(PdfSaveMode mode)
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        document.Pages.FitTo(new PdfPageSize(400, 400));
        using var marked = Reopened(document, mode);
        Stamper.Remove(marked, First).Should().Be(1);
        using var saved = Reopened(marked, mode);
        var page = StampedPage.Of(saved);
        (page.Prefix, page.Suffix).Should().Be(("q\n2 0 0 2 0 0 cm\n", "\nQ\n"));

        // Changed again, it goes through one matrix, not through two.
        saved.Pages.FitTo(new PdfPageSize(100, 100));
        using var smaller = Reopened(saved, mode);
        StampedPage.Of(smaller).Prefix.Should().Be("q\n0.5 0 0 0.5 0 0 cm\n");
        StampedPage.Of(smaller).Between.Should().ContainSingle();

        smaller.Pages.FitTo(new PdfPageSize(200, 200));
        using var back = Reopened(smaller, mode);
        back.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!.Resolve().Should().BeOfType<PdfStream>("the content is where it was: nothing is left to add");
    }

    [Fact]
    public void The_marks_a_page_has_move_with_it_and_can_still_be_replaced()
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE {page}");
        Stamp(document, Second, "TWO", under: true);
        using var marked = Reopened(document);
        marked.Pages.FitTo(new PdfPageSize(400, 400));
        using var moved = Reopened(marked);

        var page = StampedPage.Of(moved);
        page.Prefix.Should().StartWith("q\nq\n2 0 0 2 0 0 cm\n").And.EndWith("Q\n2 0 0 2 0 0 cm\n");
        page.Suffix.Should().StartWith("\nQ\nq\n2 0 0 2 0 0 cm\n").And.EndWith("Q\n");
        Found(moved).Should().Be("first 0; second 0");
        Stamper.Remove(moved, Second).Should().Be(1);
        using var saved = Reopened(moved);
        StampedPage.Of(saved).Suffix.Should().Be(page.Suffix, "the mark kept is as it was");
        StampedPage.Of(saved).Prefix.Should().Be("q\n2 0 0 2 0 0 cm\n");
    }

    [Fact]
    public void A_page_without_content_moves_the_marks_it_has()
    {
        using var document = Open("");
        Stamp(document, First, "ONE");
        using var marked = Reopened(document);
        marked.Pages.FitTo(new PdfPageSize(400, 400));
        using var moved = Reopened(marked);
        StampedPage.Of(moved).Suffix.Should().StartWith("q\n2 0 0 2 0 0 cm\n");
        Stamper.Remove(moved, First).Should().Be(1);
        using var saved = Reopened(moved);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents).Should().BeNull("there is nothing to move");
    }

    [Fact]
    public void Marks_drawn_under_a_damaged_page_are_still_the_marks_over_it()
    {
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R", content: null).Stream(4, "/Filter /ASCIIHexDecode", "71 20 51 zz 20>").BuildClassic(1));
        Stamp(document, First, "ONE");
        using var marked = Reopened(document);
        StampedPage.Of(marked).Prefix.Should().Contain("/Artifact");
        Stamp(marked, Second, "TWO");
        using var two = Reopened(marked);
        Found(two).Should().Be("first 0; second 0");
        StampedPage.Of(two).Suffix.Should().NotContain("/Artifact");
        Stamper.Remove(two, First).Should().Be(1);
        Stamper.Remove(two, Second).Should().Be(1);
        using var saved = Reopened(two);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!.Resolve().Should().BeOfType<PdfStream>();
    }

    [Fact]
    public void Marks_go_with_the_pages_a_merge_and_a_split_copy()
    {
        using var source = Open("/Contents 4 0 R /Resources << /XObject << /X1 8 0 R /X2 9 0 R >> >>", "/X1 Do");
        Stamp(source, First, "ONE {page}");
        using var marked = Reopened(source);
        using var merged = new MemoryStream();
        Assemble(merged, marked, marked);
        using var document = new PdfReader().Open(merged.ToArray());
        Found(document).Should().Be("first 0,1");

        using var part = new MemoryStream();
        document.Pages.Extract(part, [(PdfPageIndex)1], cancellationToken: TestContext.Current.CancellationToken);
        using var split = new PdfReader().Open(part.ToArray());
        Found(split).Should().Be("first 0");
        Stamper.Remove(split, First).Should().Be(1);
        using var saved = Reopened(split);
        var page = saved.Pages[(PdfPageIndex)0];
        page.Dictionary.GetRaw(PdfName.Contents)!.Resolve().Should().BeOfType<PdfStream>();
        page.Dictionary.Get(PdfName.Resources).AsDictionary()!.Get(PdfName.XObject).AsDictionary()!.ContainsKey(PdfName.Get("X1")).Should().BeTrue();
    }

    [Fact]
    public void A_split_leaves_out_what_the_page_does_not_use_though_its_record_named_it()
    {
        using var source = Open("/Contents 4 0 R /Resources << /XObject << /X1 8 0 R /X2 9 0 R >> >>", "/X1 Do");
        Stamp(source, First, "ONE {page}");
        using var marked = Reopened(source);
        using var output = new MemoryStream();
        using var two = new MemoryStream();
        Assemble(two, marked, marked);
        using var document = new PdfReader().Open(two.ToArray());
        document.Pages.Extract(output, [(PdfPageIndex)1], cancellationToken: TestContext.Current.CancellationToken);

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("/Used").And.NotContain("/Unused");
        using var pruned = new PdfReader().Open(output.ToArray());
        Stamper.Remove(pruned, First).Should().Be(1);
        using var saved = Reopened(pruned);
        saved.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Resources).AsDictionary()!.Get(PdfName.XObject).AsDictionary()!.Select(entry => entry.Key.Value).Should().Equal("X1");
        saved.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Resources).AsDictionary()!.ContainsKey(PdfName.Font).Should().BeFalse();
    }

    [Theory]
    [InlineData("<< /ProcSet [/PDF /Text] >>", false)]
    [InlineData("<< /ProcSet [/PDF] >>", true)]
    [InlineData("null", true)]
    public void Resources_inherited_are_the_pages_own_again_only_where_the_node_gives_others(string above, bool own)
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        using var marked = Reopened(document, PdfSaveMode.Incremental);
        var node = ((PdfDictionary)marked.GetObject(new PdfObjectId(2))!).Clone();
        using var other = new PdfReader().Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").WithObject(3, above).BuildClassic(1));
        node.Set(PdfName.Resources, other.GetObject(new PdfObjectId(3)) ?? PdfNull.Instance);
        marked.SetObject(new PdfObjectId(2), node);
        using var changed = Reopened(marked, PdfSaveMode.Incremental);
        Stamper.Remove(changed, First).Should().Be(1);

        using var saved = Reopened(changed, PdfSaveMode.Incremental);
        var page = (PdfDictionary)saved.GetObject(new PdfObjectId(3))!;
        page.ContainsKey(PdfName.Resources).Should().Be(own);
        saved.Pages[(PdfPageIndex)0].Values.Resources!.Resolve().Should().BeOfType<PdfDictionary>().Subject.Get(PdfName.Get("ProcSet")).Should().BeOfType<PdfArray>().Subject.Count.Should().Be(2);
    }

    [Fact]
    public void Pages_that_inherit_one_object_are_given_back_to_it()
    {
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 10 0 R] /Count 2 /MediaBox [0 0 200 200] /Resources 7 0 R >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .BuildClassic(1));
        Stamp(document, First, "ONE {page}");
        using var marked = Reopened(document);
        Found(marked).Should().Be("first 0,1");
        Stamper.Remove(marked, First).Should().Be(2);
        using var saved = Reopened(marked);
        saved.Pages.Select(page => page.Dictionary.ContainsKey(PdfName.Resources)).Should().Equal(false, false);
    }

    /// <summary>The nodes give other resources since the first page was marked: it alone needs its own.</summary>
    [Fact]
    public void Each_page_is_given_back_what_it_inherited_when_it_was_marked()
    {
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 10 0 R] /Count 2 /MediaBox [0 0 200 200] /Resources << /ProcSet [/PDF] >> >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .WithObject(11, "<< /ProcSet [/PDF /Text] >>")
            .BuildClassic(1));
        Stamper.Stamp(document, Line(First, "ONE") with { Pages = PdfPageSelection.Create(0) });
        using var first = Reopened(document, PdfSaveMode.Incremental);
        var node = ((PdfDictionary)first.GetObject(new PdfObjectId(2))!).Clone();
        node.Set(PdfName.Resources, first.GetObject(new PdfObjectId(11))!);
        first.SetObject(new PdfObjectId(2), node);
        using var changed = Reopened(first, PdfSaveMode.Incremental);
        Stamper.Stamp(changed, Line(First, "TWO") with { Pages = PdfPageSelection.Create(1) });
        using var both = Reopened(changed, PdfSaveMode.Incremental);
        Stamper.Remove(both, First).Should().Be(2);

        using var saved = Reopened(both, PdfSaveMode.Incremental);
        saved.Pages.Select(page => page.Dictionary.ContainsKey(PdfName.Resources)).Should().Equal(true, false);
        saved.Pages.Select(page => ((PdfDictionary)page.Values.Resources!.Resolve()).GetArray(PdfName.Get("ProcSet"))!.Count).Should().Equal(1, 2);
    }

    /// <summary>What the nodes give is compared once for the pages that share it, and weighs then.</summary>
    [Fact]
    public void Comparing_what_a_page_inherited_weighs()
    {
        var large = $"<< /ProcSet [{string.Concat(Enumerable.Repeat("/PDF ", 20_000))}] >>";
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R").WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] /Resources {large} >>").BuildClassic(1));
        Stamp(document, First, "ONE");
        var bytes = Bytes(document);

        // The page's own are compared with the record's, and the record's with the node's: the second is past the first limit.
        Refuses(500_000).Should().BeTrue();
        Refuses(1_000_000).Should().BeFalse();

        bool Refuses(int limit)
        {
            using var marked = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(bytes);
            Stamper.Remove(marked, First);

            try
            {
                _ = Bytes(marked);
                return false;
            }
            catch (PdfLimitExceededException)
            {
                return true;
            }
        }
    }

    /// <summary>The nodes a save writes for pages moved give no resources: a page unmarked under them keeps those it inherited.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_page_moved_as_its_marks_go_keeps_what_it_inherited(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 10 0 R] /Count 2 /MediaBox [0 0 200 200] /Resources << /ProcSet [/PDF] >> >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .BuildClassic(1));
        Stamp(document, First, "ONE");
        using var marked = Reopened(document);
        marked.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        Stamper.Remove(marked, First).Should().Be(2);

        using var saved = Reopened(marked, mode);
        saved.Pages.Select(page => ((PdfDictionary)page.Values.Resources!.Resolve()).GetArray(PdfName.Get("ProcSet"))!.Count).Should().Equal(1, 1);
        Stamper.Find(saved).Should().BeEmpty();
    }

    /// <summary>A stream only a caller builds, written in the page.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, 0)]
    [InlineData(PdfSaveMode.FullRewrite, 200)]
    [InlineData(PdfSaveMode.Incremental, 0)]
    [InlineData(PdfSaveMode.Incremental, 200)]
    public void Content_a_caller_wrote_in_the_page_is_written_once(PdfSaveMode mode, int others)
    {
        using var document = Open("/Contents 4 0 R");
        var page = document.Pages[(PdfPageIndex)0].Dictionary.Clone();
        page.Set(PdfName.Contents, new PdfArray([new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("7 7 7 7 re f"u8.ToArray())), .. Enumerable.Repeat(document.ReferenceTo(new PdfObjectId(4)), others)]));
        document.SetObject(new PdfObjectId(3), page);
        Stamp(document, First, "ONE");

        var bytes = Bytes(document, mode);
        Encoding.Latin1.GetString(bytes).Split("7 7 7 7 re f").Length.Should().Be(2);
        using var saved = new PdfReader().Open(bytes);
        Found(saved).Should().Be("first 0");
        Stamper.Remove(saved, First).Should().Be(1);
        using var given = Reopened(saved, mode);
        given.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents).Should().BeOfType<PdfArray>().Which.Count.Should().Be(others + 1);
    }

    [Fact]
    public void What_a_document_refuses_changes_nothing()
    {
        using var document = Open("/Contents 4 0 R");
        FluentActions.Invoking(() => Stamper.Find(null!)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => Stamper.Remove(null!, First)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        Stamper.Remove(document, First).Should().Be(0);
        document.Changes.Should().BeNull();
        document.Dispose();
        FluentActions.Invoking(() => Stamper.Find(document)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => Stamper.Remove(document, First)).Should().Throw<ObjectDisposedException>();
    }

    /// <summary>Each call reads the pages it marks and not the others: twice the pages take twice the reads.</summary>
    [Theory]
    [InlineData("stamp")]
    [InlineData("refusing")]
    [InlineData("replacing")]
    [InlineData("replacing backward")]
    [InlineData("numbers")]
    [InlineData("exhibit")]
    public void Pages_marked_by_a_call_each_are_read_a_number_of_times_that_does_not_grow_with_them(string kind)
    {
        var refusing = new PdfStamper(options => options.RefuseReplacement());

        // Four times as many, had each call read them all.
        ReadFor(200).Should().BeLessThan(3 * ReadFor(100));

        long ReadFor(int pages)
        {
            const string Layers = "/OCProperties << /OCGs [5 0 R] /D << >> >>";
            var file = ImposedDocument.Of([.. Enumerable.Repeat("", pages)], Layers, more => more.WithObject(5, "<< /Type /OCG /Name (Own) >>"));

            if (kind.StartsWith("replacing", StringComparison.Ordinal))
            {
                // Each page has a letterhead in the file, whose layer stays until the last is replaced.
                using var plain = new PdfReader().Open(file);
                using var letterhead = new PdfReader().Open(ImposedDocument.Of([""], Layers, more => more.WithObject(5, "<< /Type /OCG /Name (Brought) >>")));
                Stamper.Stamp(plain, PdfStamp.CreateBuilder().Page(letterhead).Build());
                file = Bytes(plain, PdfSaveMode.FullRewrite);
            }

            var source = new CountingSource(file);

            // Nothing read is kept, so that each page read again is read from the source.
            using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 0 }).Open(source, ownsSource: true);

            for (var page = 0; page < pages; page++)
            {
                var index = (PdfPageIndex)(kind == "replacing backward" ? pages - 1 - page : page);

                switch (kind)
                {
                    case "numbers":
                        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().OnPages(index).Build(), PdfBatesNumber.Create(page + 1));
                        break;
                    case "exhibit":
                        _ = Stamper.Stamp(document, PdfExhibitStamp.French("Firm"), [new PdfPiece(PdfExhibitNumber.Create($"{page + 1}"), PdfPageSelection.Create([(PdfPageSelectionItem)index]))]);
                        break;
                    default:
                        (kind == "refusing" ? refusing : Stamper).Stamp(document, PdfStamp.CreateBuilder().Line($"{page}").OnPages(index).Build());
                        break;
                }
            }

            return source.BytesRead;
        }
    }

    [Fact]
    public void No_mark_is_found_on_pages_lost_as_they_are_read()
    {
        using var document = new PdfReader().Open(ImposedDocument.LostOnceRebuilt());

        Stamper.Find(document).Should().BeEmpty();

        document.Pages.Count.Should().Be(0);
        using var counted = new PdfReader().Open(ImposedDocument.LostOnceRebuilt());
        counted.Pages.Count.Should().Be(0, "the walk that has the index rebuilt is made again: no page is counted that cannot be read");
    }

    [Fact]
    public void No_page_lost_as_it_is_read_is_drawn()
    {
        using var document = Open("/Contents 4 0 R");
        using var lost = new PdfReader().Open(ImposedDocument.LostOnceRebuilt());

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(lost).Build()))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("stamp").WithMessage("*index 0 of a document of 0*");
    }

    [Fact]
    public void A_mark_is_removed_from_the_pages_that_have_it_and_from_no_other()
    {
        using var document = new PdfReader().Open(Builder("/Contents 4 0 R")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 10 0 R << /Type /Page /Contents 4 0 R >>] /Count 3 /MediaBox [0 0 200 200] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .BuildClassic(1));
        Stamper.Stamp(document, Line(First, "ONE") with { Pages = PdfPageSelection.Create([(PdfPageSelectionItem)1]) });
        Found(document).Should().Be("first 1");
        using var marked = Reopened(document);
        Stamper.Stamp(marked, Line(First, "TWO") with { Pages = PdfPageSelection.Create([(PdfPageSelectionItem)0]) });
        Found(marked).Should().Be("first 0,1");
        Stamper.Remove(marked, First).Should().Be(2);
        using var saved = Reopened(marked);
        Stamper.Find(saved).Should().BeEmpty();
        saved.Pages.Select(page => page.Dictionary.GetRaw(PdfName.Contents)!.Resolve()).Should().AllBeOfType<PdfStream>();
    }

    /// <summary>The marks a page keeps are named as the file numbers them, and the new ones as the save does: the two may be the same number.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_page_never_shows_the_mark_of_another_that_shares_its_resources(bool keptFirst)
    {
        var names = string.Concat(Enumerable.Range(0, 100).Select(name => $"/X{name} 8 0 R "));

        for (var others = 0; others < 60; others++)
        {
            var builder = Builder("/Contents 4 0 R /Resources 11 0 R")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R 10 0 R] /Count 2 /MediaBox [0 0 200 200] >>")
                .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources 11 0 R >>")
                .WithObject(11, $"<< /XObject << {names}>> >>")
                .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Others [{string.Concat(Enumerable.Range(12, others).Select(number => $"{number} 0 R "))}] >>");

            for (var number = 12; number < 12 + others; number++)
            {
                _ = builder.WithObject(number, "<< /Other 1 >>");
            }

            using var document = new PdfReader().Open(builder.BuildClassic(1));
            var (kept, added) = keptFirst ? (0, 1) : (1, 0);
            On(document, kept, First, "KEPT");
            On(document, kept, Second, "GONE {page}");
            using var marked = Reopened(document, PdfSaveMode.Incremental);
            Stamper.Remove(marked, Second).Should().Be(1);
            On(marked, added, Second, "NEW");
            using var saved = Reopened(marked);

            TextsOn(saved, kept).Should().Be("KEPT", $"with {others} objects more");
            TextsOn(saved, added).Should().Be("NEW", $"with {others} objects more");
        }

        static void On(PdfDocument document, int page, PdfMarkId id, string text) =>
            Stamper.Stamp(document, Line(id, text) with { Pages = PdfPageSelection.Create([(PdfPageSelectionItem)page]) });
    }

    /// <summary>What another program, or the caller, gave the page since it was marked is the page's.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void Resources_changed_since_the_page_was_marked_are_kept(PdfSaveMode mode)
    {
        foreach (var remove in new[] { false, true })
        {
            using var document = Open("/Contents 4 0 R /Resources << /ProcSet [/PDF] /XObject << /X1 8 0 R /X2 9 0 R >> /ExtGState << /G1 << /ca 1 >> >> >>");
            Stamper.Stamp(document, Line(First, "ONE {page}") with { Opacity = PdfOpacity.Create(0.5) });
            using var marked = Reopened(document, mode);
            var id = marked.Pages[(PdfPageIndex)0].Id!.Value;
            var page = marked.Pages[(PdfPageIndex)0].Dictionary.Clone();
            var resources = page.Get(PdfName.Resources).AsDictionary()!.Clone();
            var forms = resources.Get(PdfName.XObject).AsDictionary()!.Clone();
            var had = forms.GetRaw(PdfName.Get("X2"))!;
            _ = forms.Remove(PdfName.Get("X2"));
            forms.Set(PdfName.Get("X3"), had);
            resources.Set(PdfName.XObject, forms);
            resources.Set(PdfName.Get("ColorSpace"), new PdfReader().Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").WithObject(3, "<< /DefaultRGB [/CalRGB << /WhitePoint [1 1 1] >>] >>").BuildClassic(1)).GetObject(new PdfObjectId(3))!);
            _ = resources.Remove(PdfName.Get("ProcSet"));
            page.Set(PdfName.Resources, resources);
            marked.SetObject(id, page);
            using var changed = Reopened(marked, mode);

            if (remove)
            {
                Stamper.Remove(changed, First).Should().Be(1);
            }
            else
            {
                Stamp(changed, Second, "TWO");
            }

            using var saved = Reopened(changed, mode);
            var given = saved.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Resources).AsDictionary()!;
            given.ContainsKey(PdfName.Get("ProcSet")).Should().BeFalse();
            given.Get(PdfName.Get("ColorSpace")).AsDictionary()!.ContainsKey(PdfName.Get("DefaultRGB")).Should().BeTrue();
            NamesOf(PdfName.XObject).Where(name => !name.StartsWith("Adc", StringComparison.Ordinal)).Should().Equal("X1", "X3");
            NamesOf(PdfName.Get("ExtGState")).Where(name => !name.StartsWith("Adc", StringComparison.Ordinal)).Should().Equal("G1");

            if (remove)
            {
                given.Keys.Select(key => key.Value).Should().BeEquivalentTo("XObject", "ExtGState", "ColorSpace");
                NamesOf(PdfName.XObject).Concat(NamesOf(PdfName.Get("ExtGState"))).Should().HaveCount(3, "none of the mark's is left");
            }
            else
            {
                Texts(saved).Should().Be("ONE 1|TWO");
                Stamper.Remove(saved, First).Should().Be(1);
                Stamper.Remove(saved, Second).Should().Be(1);
                using var plain = Reopened(saved, mode);
                plain.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Resources).AsDictionary()!.Get(PdfName.XObject).AsDictionary()!.Keys.Select(key => key.Value).Should().Equal("X1", "X3");
            }

            IEnumerable<string> NamesOf(PdfName category) => given.Get(category).AsDictionary()!.Keys.Select(name => name.Value);
        }
    }

    /// <summary>A category pages share, which another program changed, is written once without the marks' names as it was with them.</summary>
    [Fact]
    public void Large_resources_changed_since_stay_shared()
    {
        const int Pages = 20;
        var names = string.Concat(Enumerable.Range(0, 100).Select(name => $"/X{name} 8 0 R "));
        var builder = Builder("/Contents 4 0 R /Resources 30 0 R").WithObject(30, $"<< /XObject << {names}>> >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R {string.Concat(Enumerable.Range(40, Pages - 1).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] >>");

        for (var page = 40; page < 40 + Pages - 1; page++)
        {
            _ = builder.WithObject(page, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources 30 0 R >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1));
        Stamp(document, First, "ONE");
        using var marked = Reopened(document);
        var shared = (PdfReference)marked.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Resources).AsDictionary()!.GetRaw(PdfName.XObject)!;
        var category = ((PdfDictionary)shared.Resolve()).Clone();
        _ = category.Remove(PdfName.Get("X0"));
        marked.SetObject(shared.Id, category);
        using var changed = Reopened(marked);
        Stamp(changed, Second, "TWO");
        using var saved = Reopened(changed);

        var categories = saved.Pages.Select(page => page.Dictionary.Get(PdfName.Resources).AsDictionary()!.GetRaw(PdfName.XObject)).ToList();
        categories.Should().AllBeOfType<PdfReference>().And.OnlyContain(value => ((PdfReference)value!).Id == ((PdfReference)categories[0]!).Id);
        categories[0].AsDictionary()!.Keys.Select(name => name.Value).Should().Contain("X1").And.NotContain("X0");
        Texts(saved).Should().Be("ONE|TWO");
    }

    /// <summary>What no page is written with, a page marked may have had: it is ours to change all the same.</summary>
    [Theory]
    [InlineData("/Contents 1 0 R")]
    [InlineData("/Contents 12")]
    [InlineData("/Contents [4 0 R [4 0 R]]")]
    [InlineData("/Contents 4 0 R /Resources 4 0 R")]
    [InlineData("/Contents 4 0 R /Resources [1]")]
    public void Marks_on_a_malformed_page_are_found_and_removed(string entries)
    {
        foreach (var mode in Modes.Select(mode => mode.Data))
        {
            using var document = Open(entries);
            Stamp(document, First, "ONE");
            using var marked = Reopened(document, mode);
            Found(marked).Should().Be("first 0");
            Stamper.Remove(marked, First).Should().Be(1);
            using var saved = Reopened(marked, mode);
            Found(saved).Should().BeEmpty();
            using var plain = Open(entries);
            using var rewritten = Reopened(plain);
            using var given = Reopened(saved);
            PdfGraphComparer.Compare(rewritten, given).Should().BeNull();
        }
    }

    [Fact]
    public void Marks_taken_back_before_a_save_are_no_change_of_the_pages()
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        Stamp(document, Second, "TWO");
        Stamper.Remove(document, First).Should().Be(1);
        document.Changes!.PageChanges.Should().Be(PageChanges.Marks);
        Stamper.Remove(document, Second).Should().Be(1);
        document.Changes.PageChanges.Should().Be(PageChanges.None);

        // What else was done to the pages is no mark.
        Stamp(document, First, "ONE");
        document.Pages.FitTo(PdfPageSize.A4);
        var changed = document.Changes.PageChanges;
        Stamper.Remove(document, First).Should().Be(1);
        document.Changes.PageChanges.Should().Be(changed & ~PageChanges.Marks).And.NotBe(PageChanges.None);
    }

    /// <summary>A title a document lacks draws nothing, where the mark after it starts.</summary>
    [Fact]
    public void Marks_that_draw_nothing_on_a_page_hide_no_other()
    {
        var silent = Enumerable.Range(0, 24).Select(mark => (PdfMark)PdfHeaderFooter.CreateBuilder().Header(header => header.Left("{title}")).KnownAs($"silent{mark}").Build()).ToList();
        List<PdfMark> three = [silent[0], Line(First, "ONE"), Line(Second, "TWO", under: true)];
        int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        PdfMark[] many = [.. silent.Take(12), Line(First, "ONE"), .. silent.Skip(12), Line(Second, "TWO", under: true)];

        foreach (var marks in orders.Select(order => order.Select(mark => three[mark]).ToArray()).Append(many))
        {
            using var document = Open("/Contents 4 0 R");

            foreach (var mark in marks)
            {
                if (mark is PdfStamp stamp)
                {
                    Stamper.Stamp(document, stamp);
                }
                else
                {
                    Stamper.Stamp(document, (PdfHeaderFooter)mark);
                }
            }

            using var saved = Reopened(document);
            Stamper.Find(saved).Select(mark => mark.Id).Should().Equal(marks.Select(mark => mark.Id));
            Stamp(saved, First, "AGAIN");
            using var again = Reopened(saved);
            Texts(again).Should().Be("AGAIN");
        }
    }

    /// <summary>The wrong letterhead, taken back, is nowhere in the file saved.</summary>
    [Fact]
    public void What_a_stamp_taken_back_brought_is_not_written()
    {
        using var letterhead = Open("/Contents 4 0 R");
        using var other = Open("/Contents 5 0 R");
        using var document = Open("/Contents 4 0 R");
        var plain = Bytes(document, PdfSaveMode.Incremental);
        var drawn = PdfStamp.CreateBuilder().Page(letterhead, (PdfPageIndex)0).KnownAs(First.Value).Build();
        Stamper.Stamp(document, drawn);
        Stamper.Remove(document, First).Should().Be(1);
        Bytes(document, PdfSaveMode.Incremental).Should().Equal(plain);

        // One another mark still draws stays, and one brought again is whole.
        Stamper.Stamp(document, drawn);
        Stamper.Stamp(document, drawn with { Id = Second });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(other, (PdfPageIndex)0).KnownAs("third").Build());
        Stamper.Remove(document, First).Should().Be(1);
        Stamper.Remove(document, (PdfMarkId)"third").Should().Be(1);
        using var saved = Reopened(document);
        var forms = StampedPage.Of(saved).Resources.Get(PdfName.XObject).AsDictionary()!;
        forms.Should().ContainSingle().Which.Value.Resolve().Should().BeOfType<PdfStream>();
        Encoding.Latin1.GetString(Bytes(document, PdfSaveMode.Incremental)[plain.Length..]).Split("/Form").Length.Should().Be(3, "the page brought, and the form that places it");
    }

    /// <summary>What a stamp taken back brought beside its forms goes with it: what was said of it, the version it needs, and its document, which may be closed.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void A_stamp_taken_back_leaves_nothing_said_nor_asked_of_it(PdfSaveMode mode)
    {
        using var document = Open("/Contents 4 0 R");
        var letterhead = new PdfReader().Open(Letterhead);
        var image = PdfImageSource.FromStream(static () => new MemoryStream(ImageFiles.Jpeg(10, 10, 1)));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Image(image).KnownAs(First.Value).Build() with { Opacity = PdfOpacity.Create(0.5) });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image, PdfStampSize.Wide(5)).KnownAs(Second.Value).Build());
        Said(document, mode).Should().Be(("geometry.annotations-dropped image.resolution-assumed", "2.0"));

        Stamper.Remove(document, First);
        letterhead.Dispose();

        Said(document, mode).Should().Be((string.Empty, "1.7"), "the image left is drawn at a size of the caller's");

        // An image drawn twice is said once, for as long as one that says it is left.
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).KnownAs(First.Value).Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).KnownAs("third").Build());
        Said(document, mode).Said.Should().Be("image.resolution-assumed");
        Stamper.Remove(document, First);
        Said(document, mode).Said.Should().Be("image.resolution-assumed");
        Stamper.Remove(document, (PdfMarkId)"third");
        Said(document, mode).Said.Should().BeEmpty();
    }

    /// <summary>A page removed keeps nothing of a stamp taken back since from the others.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void A_stamp_taken_back_once_a_page_is_removed_leaves_nothing_said_nor_asked_of_it(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(2));
        var letterhead = new PdfReader().Open(Letterhead);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).KnownAs(First.Value).Build());
        document.Pages.RemoveAt((PdfPageIndex)0);
        Stamper.Remove(document, First).Should().Be(1);
        letterhead.Dispose();

        Said(document, mode).Should().Be((string.Empty, "1.7"));
    }

    /// <summary>What the document itself lost is written as such beside what its marks brought.</summary>
    [Fact]
    public void An_object_removed_beside_a_letterhead_put_is_removed_in_the_file()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of([""], "", more => more.WithObject(80, "(mine)")));
        using var letterhead = new PdfReader().Open(Letterhead);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Build());
        document.RemoveObject(new PdfObjectId(80, 0));
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });

        using var saved = new PdfReader().Open(output.ToArray());

        saved.GetObject(new PdfObjectId(80, 0)).Should().Be(PdfNull.Instance);
    }

    [Fact]
    public void Numbers_taken_back_are_no_longer_said_to_be_wider()
    {
        using var document = Open("/Contents 4 0 R");
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(1).WidenOnOverflow().Build();
        _ = Stamper.Number(document, numbering, PdfBatesNumber.Create(10));
        Said(document, PdfSaveMode.Incremental).Said.Should().Be("stamp.bates-widened");

        Stamper.Remove(document, numbering.Id);

        Said(document, PdfSaveMode.Incremental).Said.Should().BeEmpty();
    }

    /// <summary>The letterhead of pages removed since is in none of the file saved.</summary>
    [Fact]
    public void An_update_leaves_out_what_only_the_pages_removed_draw()
    {
        using var letterhead = Open("/Contents 4 0 R", "% letterhead");
        using var other = Open("/Contents 4 0 R", "% other");
        using var document = new PdfReader().Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).OnPages(0).KnownAs(First.Value).Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(other).KnownAs(Second.Value).Build());
        Encoding.Latin1.GetString(Bytes(document, PdfSaveMode.Incremental)).Should().Contain("% letterhead").And.Contain("% other");

        document.Pages.RemoveAt((PdfPageIndex)0);

        var update = Bytes(document, PdfSaveMode.Incremental);
        Encoding.Latin1.GetString(update).Should().NotContain("% letterhead").And.Contain("% other");
        using var saved = new PdfReader().Open(update);
        saved.WasRepaired.Should().BeFalse();
        saved.Diagnostics.Should().BeEmpty();
        Found(saved).Should().Be("second 0");
    }

    /// <summary>What a stamp has brought so far is in no mark yet: taking another back meanwhile would let go of it.</summary>
    [Fact]
    public void A_stamp_whose_image_takes_another_back_is_refused_whole()
    {
        using var letterhead = Open("/Contents 4 0 R");
        using var document = Open("/Contents 4 0 R");
        var plain = Bytes(document, PdfSaveMode.Incremental);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(static () => new MemoryStream(ImageFiles.Jpeg(10, 10, 1)))).KnownAs(First.Value).Build());
        var stamped = Bytes(document, PdfSaveMode.Incremental);
        var image = PdfImageSource.FromStream(() =>
        {
            _ = Stamper.Remove(document, First);
            return new MemoryStream(ImageFiles.Jpeg(20, 20, 1));
        });

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Image(image).KnownAs(Second.Value).Build()))
            .Should().Throw<InvalidOperationException>().WithMessage("*let go of*Nothing was stamped.");

        Bytes(document, PdfSaveMode.Incremental).Should().Equal(stamped).And.NotEqual(plain);
    }

    /// <summary>The action of an outline read, which the caller took out for a time, is no part of a stamp.</summary>
    [Fact]
    public void Taking_a_stamp_back_leaves_what_another_edit_added()
    {
        using var letterhead = Open("/Contents 4 0 R");
        using var document = Open("/Contents 4 0 R");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).KnownAs(First.Value).Build());
        var held = document.AddObject(new PdfDictionary());
        document.Changes!.Copied(held.Id.Number);
        var count = document.Changes.Count;

        Stamper.Remove(document, First);

        document.Changes.Count.Should().BeLessThan(count);
        document.GetObject(held.Id.Number).Should().BeOfType<PdfDictionary>();
    }

    /// <summary>Pages may share resources changed since they were marked: comparing them again for each weighs, and so does what is above the page.</summary>
    [Fact]
    public void Comparing_the_resources_of_many_pages_weighs()
    {
        var weighed = 0L;
        var resources = new MarkedResources(size => weighed += size);
        var names = new PdfDictionary();
        var had = new PdfDictionary();
        had.Set(PdfName.XObject, new PdfDictionary());

        for (var name = 0; name < 100; name++)
        {
            names.Set(PdfName.Get($"X{name}"), PdfInteger.Create(name));
        }

        var now = new PdfDictionary();
        now.Set(PdfName.XObject, names);
        var mark = new PdfDictionary();
        var own = new PdfDictionary();
        own.Set(PdfName.Get("AdcX1"), PdfInteger.Create(1));
        mark.Set(PdfName.XObject, own);
        names.Set(PdfName.Get("AdcX1"), PdfInteger.Create(1));
        var record = new PageMarks(null, had, false, PageTransform.None, [new PageMarks.Mark(First, PdfMarkDepth.Over, default, mark, IsSeparator: false, new PdfArray())]);

        var first = resources.Of(now, record);
        weighed.Should().Be(16 + (101 * 16), "the keys of the resources, and the entries of the category");
        var second = resources.Of(now, record);
        weighed.Should().Be(16 + (101 * 16) + 16, "what the pages share is gone through once");
        ((PdfDictionary)second.Resources!).GetRaw(PdfName.XObject).Should().BeSameAs(((PdfDictionary)first.Resources!).GetRaw(PdfName.XObject));

        weighed = 0;
        var before = Resources(names);
        _ = resources.Of(now, record with { Resources = before });
        weighed.Should().Be(16 + PageResources.WeightOf(before.GetRaw(PdfName.XObject)!), "what the page had is compared where it may be the same");

        static PdfDictionary Resources(PdfDictionary names)
        {
            var before = names.Clone();
            _ = before.Remove(PdfName.Get("AdcX1"));
            var held = new PdfDictionary();
            held.Set(PdfName.XObject, before);
            return held;
        }
    }

    /// <summary>Nothing names what a caller drew: it stays, whatever is done to the marks beside it.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void What_a_caller_drew_stays_on_a_page_whose_marks_change(PdfSaveMode mode)
    {
        using var document = Open("/Contents 4 0 R");
        Stamp(document, First, "ONE");
        Stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.DrawText("DRAWN", 10, 10, PdfTextStyle.Default));
        Stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.Content.Rectangle(0, 0, 7, 7).Fill(), PdfMarkDepth.Under);
        Found(document).Should().Be("first 0");
        using var marked = Reopened(document, mode);
        Found(marked).Should().Be("first 0");

        Stamp(marked, First, "ONE AGAIN");
        Stamp(marked, Second, "TWO");
        using var again = Reopened(marked, mode);
        Texts(again).Should().Be("ONE AGAIN|DRAWN|TWO");
        StampedPage.Of(again).Prefix.Should().Contain("0 0 7 7 re");

        Stamper.Draw(again, (PdfPageIndex)0, canvas => canvas.DrawText("MORE", 10, 10, PdfTextStyle.Default));
        Stamper.Remove(again, First).Should().Be(1);
        Stamper.Remove(again, Second).Should().Be(1);
        using var left = Reopened(again, mode);
        Stamper.Find(left).Should().BeEmpty();
        Texts(left).Should().Be("DRAWN|MORE");
    }

    private static void Assemble(Stream output, params PdfDocument[] documents)
    {
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([.. documents.Select(document => PdfAssemblyPart.FromDocument(document))], cancellationToken: TestContext.Current.CancellationToken);
        _ = assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>A page of a PDF 2.0 file, with a link.</summary>
    private static byte[] Letterhead
    {
        get
        {
            var file = Builder("/Contents 4 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>]").BuildClassic(1);
            "%PDF-2.0"u8.CopyTo(file);
            return file;
        }
    }

    /// <summary>What a save reports, and the version it writes.</summary>
    private static (string Said, string Version) Said(PdfDocument document, PdfSaveMode mode)
    {
        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode });
        return (string.Join(' ', result.Report.Entries.Select(entry => entry.Code.Value)), result.Version.ToString());
    }

    private static string Found(PdfDocument document) =>
        string.Join("; ", Stamper.Find(document).Select(mark => $"{mark.Id.Value} {string.Join(',', mark.Pages.Select(page => page.Value))}"));

    /// <summary>The texts the marks over the page show, those of the forms they draw included.</summary>
    private static string Texts(PdfDocument document) => TextsOn(document, 0);

    private static string TextsOn(PdfDocument document, int index)
    {
        var page = StampedPage.Of(document, index);
        return string.Join('|', ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text));
    }

    private static PdfStamp Line(PdfMarkId id, string text, bool under = false)
    {
        var builder = PdfStamp.CreateBuilder().Line(text).KnownAs(id.Value);
        return (under ? builder.Under() : builder).Build();
    }

    private static void Stamp(PdfDocument document, PdfMarkId id, string text, bool under = false) => Stamper.Stamp(document, Line(id, text, under));

    private static TestPdfBuilder Builder(string entries, string? content = Rectangle)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] /Resources << /ProcSet [/PDF /Text] >> >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R {entries} >>")
            .Stream(5, "", "0 0 1 1 re f")
            .WithObject(6, "[4 0 R 5 0 R]")
            .WithObject(7, "<< /ExtGState << /G1 << /ca 1 >> >> >>")
            .Stream(8, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Used 1", "")
            .Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Unused 1", "");
        return content is null ? builder : builder.Stream(4, "", content);
    }

    private static PdfDocument Open(string entries, string content = Rectangle) => new PdfReader().Open(Builder(entries, content).BuildClassic(1));

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        var saved = new PdfReader().Open(Bytes(document, mode));
        saved.WasRepaired.Should().BeFalse();
        return saved;
    }
}
