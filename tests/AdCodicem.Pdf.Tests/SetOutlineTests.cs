using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's outline put back (#1115): the edits that give another outline, <see cref="PdfDocument.SetOutline"/> in both save
/// modes (<c>OutlineEditor</c>), and the outline an assembly is given (<see cref="PdfAssemblyOptions.Outline"/>).
/// </summary>
public class SetOutlineTests
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName Next = PdfName.Get("Next");

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    // ---- The edits ----

    [Fact]
    public void An_edit_gives_another_outline_and_leaves_the_first()
    {
        PdfOutlineItem a = new("A"), b = new("B"), c = new("C"), d = new("D");
        var outline = new PdfOutline([a, b, c]);
        var item = new PdfOutlineItem("Top") { Children = [a, b, c], IsOpen = true };

        Titles(outline.Add(d).Items).Should().Be("ABCD");
        Titles(outline.Insert(0, d).Items).Should().Be("DABC");
        Titles(outline.Insert(3, d).Items).Should().Be("ABCD");
        Titles(outline.Replace(1, d).Items).Should().Be("ADC");
        Titles(outline.Move(0, 2).Items).Should().Be("BCA");
        Titles(outline.Move(2, 0).Items).Should().Be("CAB");
        Titles(outline.Move(1, 1).Items).Should().Be("ABC");
        Titles(outline.RemoveAt(1).Items).Should().Be("AC");
        Titles(outline.Items).Should().Be("ABC");

        Titles(item.Add(d).Children).Should().Be("ABCD");
        Titles(item.Insert(1, d).Children).Should().Be("ADBC");
        Titles(item.Replace(2, d).Children).Should().Be("ABD");
        Titles(item.Move(0, 1).Children).Should().Be("BAC");
        Titles(item.RemoveAt(0).Children).Should().Be("BC");
        Titles(item.Children).Should().Be("ABC");
        item.Add(d).Should().Match<PdfOutlineItem>(edited => edited.Title == "Top" && edited.IsOpen && edited.Count == 4);
        outline.Replace(0, item).Count.Should().Be(6);

        static string Titles(IEnumerable<PdfOutlineItem> items) => string.Concat(items.Select(item => item.Title));
    }

    [Fact]
    public void An_edit_refuses_a_place_that_is_none_and_no_item()
    {
        PdfOutlineItem a = new("A"), top = new("Top") { Children = [a] };
        var outline = new PdfOutline([a]);

        foreach (var edit in (Func<object>[])
            [
                () => outline.Insert(-1, a), () => outline.Insert(2, a), () => outline.Replace(1, a), () => outline.Replace(-1, a),
                () => outline.Move(1, 0), () => outline.Move(0, 1), () => outline.RemoveAt(1), () => outline.RemoveAt(-1),
                () => top.Insert(2, a), () => top.Replace(1, a), () => top.Move(0, 1), () => top.RemoveAt(1),
            ])
        {
            edit.Should().Throw<ArgumentOutOfRangeException>();
        }

        foreach (var edit in (Func<object>[])[() => outline.Add(null!), () => outline.Insert(0, null!), () => outline.Replace(0, null!), () => top.Add(null!)])
        {
            edit.Should().Throw<ArgumentNullException>().WithParameterName("item");
        }
    }

    // ---- Into a document ----

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_outline_is_written_in_a_document_without_one_and_read_back(PdfSaveMode mode)
    {
        using var document = Bare();
        var outline = Every();

        document.SetOutline(outline);

        document.Outline.Should().Be(outline, "it is read at once");
        using var saved = Reopen(document, mode, out var result);
        saved.Outline.Should().Be(outline);
        result.Report.IsEmpty.Should().BeTrue();
        saved.Diagnostics.Should().BeEmpty();

        // The links ISO 32000-1 requires (Tables 152 and 153), which the reading does not follow.
        var root = saved.Catalog!.GetDictionary(PdfName.Outlines)!;
        root.GetName(PdfName.Type).Should().Be(PdfName.Outlines);
        root.GetInteger(PdfName.Count).Should().Be(9, "eight items at the top, and the one below the open one");
        var first = root.GetDictionary(PdfName.First)!;
        first.GetInteger(PdfName.Count).Should().Be(1);
        first.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Should().Be(((PdfReference)saved.Catalog!.GetRaw(PdfName.Outlines)!).Id);
        first.ContainsKey(PdfName.Get("Prev")).Should().BeFalse();
        var second = first.GetDictionary(Next)!;
        ((PdfReference)second.GetRaw(PdfName.Get("Prev"))!).Id.Should().Be(((PdfReference)root.GetRaw(PdfName.First)!).Id);
        second.GetInteger(PdfName.Count).Should().Be(-1, "it is closed");
        ((PdfReference)first.GetRaw(PdfName.First)!).Id.Should().Be(((PdfReference)first.GetRaw(PdfName.Get("Last"))!).Id);
        root.GetDictionary(PdfName.Get("Last"))!.ContainsKey(Next).Should().BeFalse();
    }

    [Fact]
    public void An_item_that_opens_another_file_is_written_with_the_page_iso_32000_requires()
    {
        using var document = Bare();

        document.SetOutline(new PdfOutline([new PdfOutlineItem("File", PdfOutlineTarget.ToRemote("é.pdf"))]));

        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToRemote("é.pdf", new PdfDestination((PdfPageIndex)0)));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_empty_outline_leaves_the_document_with_none(PdfSaveMode mode)
    {
        using var document = Document("<< /Title (One) /Parent 6 0 R >>");

        document.SetOutline(PdfOutline.Empty);

        document.Outline.Should().Be(PdfOutline.Empty);
        using var saved = Reopen(document, mode, out _);
        saved.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse();

        saved.SetOutline(PdfOutline.Empty);
        saved.Changes!.Count.Should().Be(0, "a document without one keeps none");
    }

    [Fact]
    public void An_outline_put_back_as_it_was_read_changes_nothing()
    {
        using var document = Document(
            "<< /Title (One) /Parent 6 0 R /Next 9 0 R /First 8 0 R /Last 8 0 R /Count -1 /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>",
            "<< /Title (Below) /Parent 7 0 R /Count 0 /Dest /nowhere >>",
            "<< /Title <FEFF0041> /Parent 6 0 R /Prev 7 0 R /C [2 0 0] /F 7 /A << /S /JavaScript /JS (1) >> >>");

        document.SetOutline(document.Outline);

        document.Changes!.Count.Should().Be(0);
        document.PendingReport.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_edited_item_keeps_what_an_item_does_not_say(PdfSaveMode mode)
    {
        using var document = Document(
            "<< /Title (One) /Parent 6 0 R /Next 8 0 R /SE 4 0 R /F 5 /Private (kept) /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>",
            "<< /Title (Two) /Parent 6 0 R /Prev 7 0 R /Dest [5 0 R /Fit] >>");
        var outline = document.Outline;

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Title = "Uné", IsBold = true, Color = new PdfRgbColor(0, 0, 1) }));

        document.Changes!.Changes().Select(change => change.Id.Number).Should().Equal([7], "the item edited is the one written");
        using var saved = Reopen(document, mode, out var result);
        var item = saved.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!;
        item.GetText(PdfName.Get("Title")).Should().Be("Uné");
        item.GetInteger(PdfName.Get("F")).Should().Be(7, "the bit no item says is kept");
        item.GetText(PdfName.Get("Private")).Should().Be("kept");
        item.ContainsKey(PdfName.Get("SE")).Should().BeTrue();
        item.GetDictionary(A)!.GetDictionary(Next)!.GetName(PdfName.Get("N")).Should().Be(PdfName.Get("Print"));
        saved.Outline.Items[0].Color.Should().Be(new PdfRgbColor(0, 0, 1));
        result.Report.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData("/Next << /S /Named /N /Print >>", true)]
    [InlineData("/NewWindow true", true)]
    [InlineData("/Next null", false)]
    [InlineData("", false)]
    public void Another_target_takes_the_action_s_place_and_what_it_held_more_is_reported(string more, bool reported)
    {
        using var document = Document($"<< /Title (One) /Parent 6 0 R /A << /S /GoToR /F (b.pdf) /D [0 /Fit] {more} >> >>");
        var outline = document.Outline;

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)2) }));

        var item = (PdfDictionary)document.GetObject(7);
        item.ContainsKey(A).Should().BeFalse();
        item.GetArray(Dest)![0].Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(5);
        document.PendingReport.Entries.Select(entry => (entry.Code, entry.ObjectId)).Should().Equal(
            reported ? [(PdfOperationCode.OutlineActionShortened, new PdfObjectId(7, 0))] : []);
    }

    [Fact]
    public void An_item_can_lose_its_target_its_color_and_its_style()
    {
        using var document = Document("<< /Title (One) /Parent 6 0 R /Dest [4 0 R /Fit] /C [1 0 0] /F 3 >>");
        var outline = document.Outline;

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Target = null, Color = null, IsBold = false, IsItalic = false }));

        ((PdfDictionary)document.GetObject(7)).Select(entry => entry.Key.Value).Should().BeEquivalentTo("Title", "Parent");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_action_no_target_says_stays_the_document_s_own(PdfSaveMode mode)
    {
        using var document = Document(
            "<< /Title (Direct) /Parent 6 0 R /Next 8 0 R /A << /S /JavaScript /JS (1) >> >>",
            "<< /Title (Apart) /Parent 6 0 R /Prev 7 0 R /A 9 0 R >>",
            "<< /S /Launch /F (a.exe) >>");
        var outline = document.Outline;

        // The two swapped, and each action given to an item a caller made.
        document.SetOutline(outline.Move(0, 1)
            .Add(new PdfOutlineItem("Direct again", outline.Items[0].Target))
            .Add(new PdfOutlineItem("Apart again", outline.Items[1].Target)));

        using var saved = Reopen(document, mode, out var result);
        saved.Outline.Items.Select(item => ((PdfOtherTarget)item.Target!).Action.GetName(PdfName.Get("S"))!.Value).Should().Equal("Launch", "JavaScript", "JavaScript", "Launch");
        ReferenceEquals(((PdfOtherTarget)saved.Outline.Items[0].Target!).Action, ((PdfOtherTarget)saved.Outline.Items[3].Target!).Action).Should().BeTrue("one action stays one object");
        result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void What_another_document_holds_of_an_item_is_reported_where_it_goes()
    {
        using var source = Document(
            "<< /Title (Script) /Parent 6 0 R /Next 8 0 R /A << /S /JavaScript /JS (1) >> >>",
            "<< /Title (Then) /Parent 6 0 R /Prev 7 0 R /Next 9 0 R /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>",
            "<< /Title (Plain) /Parent 6 0 R /Prev 8 0 R /Dest [5 0 R /Fit] >>");
        using var document = Document("<< /Title (Untouched) /Parent 6 0 R /Private 1 >>");

        document.SetOutline(source.Outline);

        document.Outline.Items.Select(item => (item.Title, item.Target)).Should().Equal(
            ("Script", null), ("Then", PdfOutlineTarget.ToPage((PdfPageIndex)1)), ("Plain", PdfOutlineTarget.ToPage((PdfPageIndex)2)));
        document.PendingReport.Entries.Select(entry => (entry.Code, entry.ObjectId)).Should().Equal(
            (PdfOperationCode.OutlineActionDropped, null), (PdfOperationCode.OutlineActionShortened, null));
        ((PdfDictionary)document.GetObject(7)).ContainsKey(PdfName.Get("Private")).Should().BeTrue("an item of another document is written over none of this one's");
    }

    [Fact]
    public void An_item_given_twice_is_written_as_two()
    {
        using var document = Document("<< /Title (One) /Parent 6 0 R /Private (kept) /Dest [4 0 R /Fit] >>");
        var outline = document.Outline;

        document.SetOutline(outline.Add(outline.Items[0]));

        document.Outline.Should().Be(outline.Add(outline.Items[0]));
        document.Outline.Items.Select(item => ((PdfDictionary)document.GetObject(item.Origin!.Id)).GetText(PdfName.Get("Private"))).Should().Equal("kept", "kept");
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_outline_taken_back_is_the_one_there_was()
    {
        using var document = Document(
            "<< /Title (One) /Parent 6 0 R /Next 8 0 R /Last 9 0 R /First 9 0 R /Count 1 /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>",
            "<< /Title (Two) /Parent 6 0 R /Prev 7 0 R >>",
            "<< /Title (Below) /Parent 7 0 R >>");
        var outline = document.Outline;

        document.SetOutline(outline.RemoveAt(0));
        document.SetOutline(outline);

        document.Outline.Should().Be(outline);
        document.PendingReport.IsEmpty.Should().BeTrue();
        ((PdfDictionary)document.GetObject(7)).GetDictionary(A)!.ContainsKey(Next).Should().BeTrue();
    }

    [Fact]
    public void Outlines_set_one_after_another_leave_no_object_behind()
    {
        using var document = Bare();
        document.SetOutline(Every());
        var changes = document.Changes!.Count;

        for (var time = 0; time < 5; time++)
        {
            document.SetOutline(Every());
        }

        document.Changes!.Count.Should().Be(changes);
        document.Outline.Should().Be(Every());
    }

    [Fact]
    public void A_page_is_the_one_at_its_index_as_the_outline_is_set()
    {
        using var document = Document("<< /Title (Third) /Parent 6 0 R /Dest [5 0 R /Fit] >>");
        var outline = document.Outline;
        document.Pages.RemoveAt((PdfPageIndex)0);

        var stale = () => document.SetOutline(outline);

        stale.Should().Throw<ArgumentException>().WithParameterName("outline").WithMessage("Item 1 of the outline*page 2, counted from 0, of a document of 2 page(s)*");
        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)1));

        document.Pages.RemoveAt((PdfPageIndex)0);
        document.SetOutline(new PdfOutline([outline.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)0) }]));
        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)0));
    }

    [Theory]
    [InlineData(null, 1d, 1d, 1d)]
    [InlineData(1d, null, 1d, 1d)]
    [InlineData(1d, 1d, null, 1d)]
    [InlineData(1d, 1d, 1d, null)]
    public void A_rectangle_that_lacks_a_side_is_refused_and_nothing_changed(double? left, double? bottom, double? right, double? top)
    {
        using var document = Document("<< /Title (One) /Parent 6 0 R >>");
        var rectangle = new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR, Left = left, Bottom = bottom, Right = right, Top = top };

        foreach (var target in (PdfOutlineTarget[])[PdfOutlineTarget.ToPage(rectangle), PdfOutlineTarget.ToRemote("b.pdf", rectangle), PdfOutlineTarget.ToEmbedded("b.pdf", rectangle)])
        {
            var outline = new PdfOutline([new PdfOutlineItem("Fine") { Children = [new PdfOutlineItem("Not", target)] }]);

            ((Action)(() => document.SetOutline(outline))).Should().Throw<ArgumentException>().WithMessage("Item 2 of the outline*FitR*");
            ((Action)(() => _ = new PdfAssemblyOptions { Outline = outline })).Should().Throw<ArgumentException>().WithParameterName("Outline");
        }

        document.Changes!.Count.Should().Be(0);
        ((Action)(() => document.SetOutline(null!))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("/Dests << /chapter [4 0 R /Fit] >>", "/chapter")]
    [InlineData("/Names << /Dests << /Names [(chapter) [4 0 R /Fit]] >> >>", "(chapter)")]
    [InlineData("/Names << /Dests << /Names [<FEFF0063006800610070007400650072> [4 0 R /Fit]] >> >>", "<FEFF0063006800610070007400650072>")]
    [InlineData("", "(chapter)")]
    public void A_named_destination_is_named_as_the_document_names_it(string catalog, string written)
    {
        using var document = Open(PdfReaderOptions.Default, catalog, []);

        document.SetOutline(new PdfOutline([new PdfOutlineItem("One", PdfOutlineTarget.ToNamedDestination("chapter"))]));

        var item = (PdfDictionary)document.GetObject(document.Outline.Items[0].Origin!.Id);
        var expected = (PdfDictionary)Parsed(written);
        var given = item.GetRaw(Dest)!;
        given.GetType().Should().Be(expected.GetRaw(Dest)!.GetType());
        DestinationReader.KeyOf(given).Should().Be(DestinationReader.KeyOf(expected.GetRaw(Dest)!));

        static PdfObject Parsed(string value)
        {
            using var parsed = Document($"<< /Dest {value} >>");
            return parsed.GetObject(7);
        }
    }

    [Theory]
    [InlineData("1 0 R")]
    [InlineData("4 0 R")]
    [InlineData("2 0 R")]
    public void An_outline_whose_item_is_an_object_of_the_document_leaves_it_as_it_is(string item)
    {
        using var document = Open(PdfReaderOptions.Default, $"/Outlines << /First {item} >>", []);

        document.SetOutline(document.Outline.Replace(0, document.Outline.Items[0] with { Title = "Taken" }));

        using var saved = Reopen(document, PdfSaveMode.Incremental, out _);
        saved.Pages.Count.Should().Be(3);
        saved.Outline.Items.Should().ContainSingle().Which.Title.Should().Be("Taken");
    }

    [Fact]
    public void An_outline_read_in_part_is_reported_where_it_is_written()
    {
        using var document = Open(
            PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 700 } },
            "/Outlines 6 0 R",
            "<< /First 7 0 R >>",
            "<< /Title (One) /Parent 6 0 R /Next 8 0 R >>",
            $"<< /Title ({new string('t', 700)}) /Parent 6 0 R >>");
        using var other = Bare();
        var outline = document.Outline;
        outline.Count.Should().Be(1);

        document.SetOutline(outline.Add(new PdfOutlineItem("Two")));
        other.SetOutline(outline);
        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = outline }, other);

        using (merged)
        {
            foreach (var written in (PdfOperationReport[])[document.PendingReport, other.PendingReport, report])
            {
                written.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineCut);
            }
        }
    }

    [Fact]
    public void A_page_of_an_assembly_s_outline_is_one_of_the_document_written_whatever_its_order()
    {
        using var first = Bare();
        using var second = Bare();
        var outline = new PdfOutline([.. Enumerable.Range(0, 6).Select(page => new PdfOutlineItem("Page", PdfOutlineTarget.ToPage((PdfPageIndex)page)))]);

        foreach (var order in (PdfPageOrder[])[PdfPageOrder.Sequential, PdfPageOrder.Collate(), PdfPageOrder.Collate(2)])
        {
            var (_, merged) = Assemble(new PdfAssemblyOptions { Outline = outline, PageOrder = order }, first, second);

            using (merged)
            {
                merged.Outline.Should().Be(outline);
            }
        }
    }

    [Theory]
    [InlineData(true, 16)]
    [InlineData(false, 14)]
    public void The_version_written_is_one_that_has_what_the_outline_holds(bool attachment, int version)
    {
        var item = attachment ? new PdfOutlineItem("One", PdfOutlineTarget.ToEmbedded("a.pdf")) : new PdfOutlineItem("One") { IsItalic = true };
        var outline = new PdfOutline([new PdfOutlineItem("Top") { Children = [item] }]);
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Bytes(string.Empty)).Replace("%PDF-1.7", "%PDF-1.3", StringComparison.Ordinal));
        using var document = new PdfReader().Open(bytes);
        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = outline }, document);

        document.SetOutline(outline);

        using (merged)
        {
            report.Diagnostics.Should().ContainSingle(entry => entry.Diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised)
                .Which.Diagnostic.Message.Should().Contain("an outline item");
            using var saved = Reopen(document, PdfSaveMode.FullRewrite, out var result);
            result.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.WriteVersionRaised && entry.Message.Contains($"1.{version % 10}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void An_outline_a_hundred_thousand_levels_deep_is_written_and_read_back()
    {
        var item = new PdfOutlineItem("Deepest");

        for (var level = 1; level < 100_000; level++)
        {
            item = new PdfOutlineItem("Level") { Children = [item], IsOpen = true };
        }

        using var document = Bare();
        document.SetOutline(new PdfOutline([item]));

        using var saved = Reopen(document, PdfSaveMode.FullRewrite, out _);
        saved.Outline.Should().Be(new PdfOutline([item]));
    }

    [Fact]
    public void Every_corpus_outline_is_put_back_as_it_was_and_edited()
    {
        foreach (var file in Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted))
        {
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var outline = document.Outline;

            if (outline.Count == 0)
            {
                continue;
            }

            document.SetOutline(outline);
            document.Outline.ToJson().Should().Be(outline.ToJson(), file);
            document.PendingReport.IsEmpty.Should().BeTrue(file);

            var edited = outline.Insert(0, new PdfOutlineItem("Cover", document.Pages.Count > 0 ? PdfOutlineTarget.ToPage((PdfPageIndex)0) : null));
            document.SetOutline(edited);
            document.Outline.ToJson().Should().Be(edited.ToJson(), file);
        }
    }

    // ---- In an assembly ----

    [Fact]
    public void An_assembly_is_written_with_the_outline_it_is_given_in_place_of_the_parts()
    {
        using var first = Document("<< /Title (Part's) /Parent 6 0 R /Dest [4 0 R /Fit] >>");
        using var second = Bare();
        var outline = Every().Add(new PdfOutlineItem("Second part", PdfOutlineTarget.ToPage((PdfPageIndex)5)));

        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = outline }, first, second);

        using (merged)
        {
            merged.Outline.Should().Be(outline);
            merged.Diagnostics.Should().BeEmpty();
            report.Entries.Should().BeEmpty("the caller replaced every part's outline");
        }

        var (_, none) = Assemble(new PdfAssemblyOptions { Outline = PdfOutline.Empty }, first, second);

        using (none)
        {
            none.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse();
        }
    }

    [Fact]
    public void An_assembly_names_a_destination_as_the_document_written_does()
    {
        const string Names = "/Names << /Dests << /Names [<FEFF0061> [4 0 R /Fit]] >> >>";
        using var first = Open(PdfReaderOptions.Default, Names, []);
        using var second = Open(PdfReaderOptions.Default, Names, []);
        var outline = new PdfOutline([new PdfOutlineItem("First", PdfOutlineTarget.ToNamedDestination("a")), new PdfOutlineItem("Second", PdfOutlineTarget.ToNamedDestination("a~2")), new PdfOutlineItem("None", PdfOutlineTarget.ToNamedDestination("b"))]);

        var (_, merged) = Assemble(new PdfAssemblyOptions { Outline = outline }, first, second);

        using (merged)
        {
            merged.Outline.Items.Select(item => ((PdfNamedDestinationTarget)item.Target!).Destination?.Page.Value).Should().Equal(1, 4, null);
            var held = (PdfDictionary)merged.GetObject(merged.Outline.Items[0].Origin!.Id);
            ((PdfString)held.GetRaw(Dest)!).Bytes.ToArray().Should().Equal([0xFE, 0xFF, 0, 0x61], "a viewer compares the bytes");
        }
    }

    [Fact]
    public void An_assembly_reports_what_it_cannot_write_of_a_part_s_items()
    {
        using var part = Document(
            "<< /Title (Script) /Parent 6 0 R /Next 8 0 R /A << /S /JavaScript /JS (1) >> >>",
            "<< /Title (Then) /Parent 6 0 R /Prev 7 0 R /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>");

        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = part.Outline }, part);

        using (merged)
        {
            merged.Outline.Items.Select(item => item.Target).Should().Equal(null, PdfOutlineTarget.ToPage((PdfPageIndex)1));
            report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.OutlineActionDropped, PdfOperationCode.OutlineActionShortened);
        }
    }

    [Fact]
    public async Task An_assembly_refuses_an_outline_past_its_last_page_before_anything_is_written()
    {
        using var part = Bare();
        var assembler = new PdfAssembler(new PdfAssemblyOptions { Outline = new PdfOutline([new PdfOutlineItem("Past", PdfOutlineTarget.ToPage((PdfPageIndex)3))]) });
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(part)]);
        using var output = new MemoryStream();

        ((Action)(() => assembler.Write(plan, output))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("plan").WithMessage("PdfAssemblyOptions.Outline*page 3*3 page(s)*");
        await ((Func<Task>)(() => assembler.WriteAsync(plan, output, cancellationToken: TestContext.Current.CancellationToken).AsTask())).Should().ThrowAsync<ArgumentOutOfRangeException>();
        output.Length.Should().Be(0);
    }

    // ---- What an edit may not lose in silence ----

    [Fact]
    public void A_destination_not_read_and_replaced_since_is_not_told_of_again()
    {
        using var document = PdfSplitterTests.Document(1, "/Outlines 90 0 R",
            (90, "<< /Type /Outlines /First 91 0 R /Last 91 0 R /Count 1 >>"), (91, "<< /Title (A) /Parent 90 0 R /Dest [99 0 R /Fit] >>"));
        var read = document.Outline;
        read.Items[0].Origin!.IsUnread.Should().BeTrue();
        document.SetOutline(new PdfOutline([read.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)0) }]));
        var told = document.PendingReport.Entries.Count;

        document.SetOutline(read);

        document.Outline.Items[0].Target.Should().BeNull();
        document.PendingReport.Entries.Skip(told).Should().BeEmpty("the page the item led to since is what the edit takes out");
    }

    [Fact]
    public void A_destination_that_is_not_read_stays_in_its_document_and_is_reported_where_it_goes()
    {
        const string One = "<< /Title (No view) /Parent 6 0 R /Next 8 0 R /Dest [4 0 R] >>";
        using var document = Document(One, "<< /Title (Heading) /Parent 6 0 R /Prev 7 0 R >>");
        using var other = Bare();

        other.SetOutline(document.Outline);
        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = document.Outline }, document);
        document.SetOutline(document.Outline.Move(0, 1));

        using (merged)
        {
            foreach (var entries in new[] { other.PendingReport.Entries, report.Entries })
            {
                entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
                    entry.Code == PdfOperationCode.OutlineActionDropped && entry.Message.StartsWith("An outline item's destination could not be read"));
            }

            merged.Outline.Items.Should().OnlyContain(item => item.Target == null && !item.Origin!.IsUnread);
        }

        document.PendingReport.Entries.Should().BeEmpty();
        ((PdfDictionary)document.GetObject(7)).GetArray(PdfName.Get("Dest"))!.Count.Should().Be(1);
        document.SetOutline(new PdfOutline([document.Outline.Items[1] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)0) }]));
        document.PendingReport.Entries.Should().BeEmpty("the caller gave the item another place");
        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)0));
    }

    [Fact]
    public void Items_that_named_a_structure_element_are_counted_where_they_go()
    {
        const string One = "<< /Title (A) /Parent 6 0 R /Next 8 0 R /SE 3 0 R >>";
        using var tagged = Document(One, "<< /Title (B) /Parent 6 0 R /Prev 7 0 R /SE 3 0 R >>");
        using var other = Bare();

        other.SetOutline(tagged.Outline);
        var (report, merged) = Assemble(new PdfAssemblyOptions { Outline = tagged.Outline }, tagged);
        tagged.SetOutline(tagged.Outline.Move(0, 1));

        using (merged)
        {
            foreach (var entries in new[] { other.PendingReport.Entries, report.Entries })
            {
                entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineStructureDropped).Which.Message.Should().StartWith("The outline holds 2 items that");
            }
        }

        tagged.PendingReport.Entries.Should().BeEmpty();
        tagged.Outline.Items.Should().OnlyContain(item => item.Origin!.HasStructure);
    }

    [Theory]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", "(code)")]
    [InlineData("/A 8 0 R", "<< /S /JavaScript /JS (code) >>")]
    public void An_outline_put_back_after_pages_were_inserted_has_its_actions(string action, string held)
    {
        using var source = Document($"<< /Title (Script) /Parent 6 0 R {action} >>", held);
        using var document = Document("<< /Title (One) /Parent 6 0 R >>");
        document.Pages.Insert((PdfPageIndex)0, source);
        var outline = document.Outline;

        document.SetOutline(outline.RemoveAt(outline.Items.Count - 1));
        document.SetOutline(outline);

        document.PendingReport.Entries.Should().BeEmpty();
        using var back = Reopen(document, PdfSaveMode.Incremental, out _);
        back.Outline.Items[^1].Target.Should().BeOfType<PdfOtherTarget>().Which.Action.GetRaw(PdfName.Get("JS"))!.Resolve().Should().BeOfType<PdfString>();
    }

    [Fact]
    public void A_copy_of_the_change_set_knows_which_objects_an_edit_of_the_outline_added()
    {
        var changes = new PdfChangeSet();
        changes.Record(new PdfChange(new PdfObjectId(7, 0), PdfChangeKind.Added, PdfNull.Instance));
        changes.Copied(7);
        changes.AddedItem(7);
        var copy = changes.Clone();

        copy.ForgetUnreached(itemsOnly: true);

        copy.Count.Should().Be(0);
        copy.FirstCopied.Should().Be(7);
        changes.Count.Should().Be(1);
    }

    [Fact]
    public void An_undo_gives_an_item_its_structure_element_back()
    {
        using var tagged = Document("<< /Title (A) /Parent 6 0 R /SE 3 0 R >>");
        tagged.SetOutline(tagged.Outline.Add(tagged.Outline.Items[0]));
        var two = tagged.Outline;

        tagged.SetOutline(two.RemoveAt(1));
        tagged.SetOutline(two);

        tagged.PendingReport.Entries.Should().BeEmpty();
        tagged.Outline.Items.Should().HaveCount(2).And.OnlyContain(item => item.Origin!.Structure == new PdfObjectId(3, 0));
    }

    [Theory]
    [InlineData("/A 8 0 R", false)]
    [InlineData("/A 8 0 R", true)]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", false)]
    [InlineData("/A << /S /Named /N /Print /Next [8 0 R] >>", true)]
    [InlineData("/SE 8 0 R", false)]
    [InlineData("/SE 8 0 R", true)]
    public void What_a_caller_took_out_is_reported_when_an_item_that_names_it_is_put_back(string names, bool madeNull)
    {
        using var document = Document($"<< /Title (S) /Parent 6 0 R {names} >>", "<< /S /JavaScript /JS (code) >>");
        var outline = document.Outline;

        foreach (var number in (int[])[7, 8])
        {
            if (madeNull)
            {
                document.SetObject(new PdfObjectId(number, 0), PdfNull.Instance);
            }
            else
            {
                document.RemoveObject(new PdfObjectId(number, 0));
            }
        }

        document.SetOutline(outline);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code
            .Should().Be(names[1] == 'A' ? PdfOperationCode.OutlineActionDropped : PdfOperationCode.OutlineStructureDropped);
        document.Outline.Items.Should().ContainSingle().Which.Should().Match<PdfOutlineItem>(item => item.Target == null && !item.Origin!.HasStructure);
    }

    [Theory]
    [InlineData("<< /Title (T) /Next 8 0 R >>")]
    [InlineData("<< /Parent 6 0 R /Next 8 0 R >>")]
    [InlineData("<< /Type /Annot /Title (T) /Parent 6 0 R /Next 8 0 R >>")]
    public void An_object_that_does_not_read_as_an_item_is_not_written_over(string item)
    {
        using var document = Document(item, "<< /Title (B) /Parent 6 0 R >>");

        document.SetOutline(document.Outline.Move(0, 1));

        var held = (PdfDictionary)document.GetObject(7);
        held.GetRaw(PdfName.Get("Prev")).Should().BeNull();
        held.GetRaw(Next).Should().BeOfType<PdfReference>("the object is left as it was").Which.Id.Number.Should().Be(8);
        document.Outline.Items.Should().HaveCount(2).And.NotContain(kept => kept.Origin!.Id.Number == 7);
    }

    [Fact]
    public void The_catalog_an_item_was_read_from_is_not_written_over()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Pages 2 0 R /Outlines << /First 1 0 R >> /Title (T) /Parent 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));

        document.SetOutline(document.Outline.Add(new PdfOutlineItem("Second")));

        document.Outline.Items.Should().HaveCount(2).And.NotContain(kept => kept.Origin!.Id.Number == 1);
        document.Pages.Count.Should().Be(1);
    }

    [Theory]
    [InlineData("<< /Type /Annot /First 7 0 R >>")]
    [InlineData("<< /Title (T) /First 7 0 R >>")]
    public void A_root_that_is_another_object_is_not_written_over(string root)
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 6 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(6, root)
            .WithObject(7, "<< /Title (A) /Parent 6 0 R >>")
            .BuildClassic(1));

        document.SetOutline(document.Outline.Add(new PdfOutlineItem("Second")));

        ((PdfDictionary)document.GetObject(6)).ContainsKey(PdfName.Count).Should().BeFalse();
        ((PdfReference)document.Catalog.GetRaw(PdfName.Outlines)!).Id.Number.Should().NotBe(6);
        document.Outline.Count.Should().Be(2);
    }

    [Fact]
    public void A_page_that_is_no_object_is_named_by_its_index()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page >>] /Count 1 /MediaBox [0 0 10 10] >>")
            .BuildClassic(1));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("T", PdfOutlineTarget.ToPage((PdfPageIndex)0))]));

        ((PdfArray)((PdfDictionary)document.GetObject(document.Outline.Items[0].Origin!.Id)).GetRaw(Dest)!)[0].Should().BeOfType<PdfInteger>().Which.Value.Should().Be(0);
    }

    [Theory]
    [InlineData("/A << /S /Named /N /Print /Next [6 0 R 100 0 R] >>")]
    [InlineData("/A << /S /JavaScript /JS 100 0 R >>")]
    [InlineData("/A 101 0 R")]
    [InlineData("/SE 100 0 R")]
    public void An_unchanged_item_keeps_what_it_names_whatever_was_taken_out_and_the_cache_let_go(string names)
    {
        // More items than the smallest cache keeps, 64: the first is read again as another instance.
        string[] items = [.. Enumerable.Range(7, 93).Select(number => $"<< /Title (S) /Parent 6 0 R {(number < 99 ? $"/Next {number + 1} 0 R" : "")} {(number == 7 ? names : "")} >>")];
        using var document = Open(
            new PdfReaderOptions { ObjectCacheCapacity = 64 },
            "/Outlines 6 0 R",
            ["<< /Type /Outlines /First 7 0 R /Last 99 0 R /Count 93 >>", .. items, "(code)", "<< /S /JavaScript /JS 100 0 R >>"]);
        var outline = document.Outline;
        document.RemoveObject(new PdfObjectId(100, 0));

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Title = "Other" }));

        document.PendingReport.Entries.Should().BeEmpty();
        var written = (PdfDictionary)document.GetObject(new PdfObjectId(7, 0));
        document.Outline.Items[0].Title.Should().Be("Other");
        written.ContainsKey(names[1] == 'A' ? A : PdfName.Get("SE")).Should().BeTrue();
    }

    [Fact]
    public void An_action_an_edit_put_in_place_of_an_item_s_own_gives_way_to_it_when_the_outline_is_put_back()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /Named /N /Print >> >>");
        var outline = document.Outline;
        var hide = new PdfDictionary();
        hide.Set(PdfName.Get("S"), PdfName.Get("Hide"));
        var item = new PdfDictionary();
        item.Set(PdfName.Get("Title"), PdfString.FromText("S"));
        item.Set(PdfName.Parent, document.ReferenceTo(new PdfObjectId(6, 0)));
        item.Set(A, hide);
        document.SetObject(new PdfObjectId(7, 0), item);

        document.SetOutline(outline);

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>().Which.Action.GetName(PdfName.Get("S"))!.Value.Should().Be("Named");
    }

    [Theory]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", "9 0 R", true)]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", "8 0 R", false)]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", "(code)", false)]
    public void An_object_taken_out_is_found_through_the_references_that_lead_to_it(string names, string link, bool dropped)
    {
        using var document = Document($"<< /Title (S) /Parent 6 0 R {names} >>", link, "(code)");
        var target = document.Outline.Items[0].Target;
        document.RemoveObject(new PdfObjectId(9, 0));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        (document.Outline.Items[0].Target is null).Should().Be(dropped);
        document.PendingReport.Entries.Should().HaveCount(dropped ? 1 : 0);
    }

    [Fact]
    public void Removing_an_object_the_file_lacks_takes_nothing_out()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS (code) /Win 99 0 R /Mac 8 0 R >> >>", "null");
        var target = document.Outline.Items[0].Target;
        var added = document.AddObject(new PdfDictionary()).Id;

        foreach (var id in (PdfObjectId[])[new(99, 0), new(99, 0), new(8, 0), added])
        {
            document.RemoveObject(id);
        }

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>();
        document.PendingReport.Entries.Should().BeEmpty();
        document.IsTakenOut(added).Should().BeTrue("an edit made it, and another took it out");
        Bare().IsTakenOut(added).Should().BeFalse();
    }

    [Fact]
    public void An_object_an_edit_gave_and_took_back_is_taken_out_though_the_file_lacks_it()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS 99 0 R >> >>");
        document.SetObject(new PdfObjectId(99, 0), PdfString.FromText("code"));
        var target = document.Outline.Items[0].Target;
        document.RemoveObject(new PdfObjectId(99, 0));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        document.Outline.Items[0].Target.Should().BeNull();
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionDropped);
    }

    [Fact]
    public void An_edit_undone_leaves_an_item_the_action_it_kept_until_another_edit_writes_the_item()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /Named /N /Print /Next 8 0 R >> >>", "<< /S /Named /N /NextPage >>");
        var outline = document.Outline;
        document.RemoveObject(new PdfObjectId(8, 0));

        document.SetOutline(outline.Add(new PdfOutlineItem("Last")));
        document.SetOutline(outline.Replace(0, outline.Items[0] with { Title = "Other" }));
        document.SetOutline(outline);

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>().Which.Action.ContainsKey(PdfName.Get("Next")).Should().BeTrue();
        document.PendingReport.Entries.Should().BeEmpty();

        document.SetObject(new PdfObjectId(7, 0), ((PdfDictionary)document.GetObject(new PdfObjectId(7, 0))).Clone());
        document.SetOutline(outline);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionDropped, "the edit may have given the item another action");
    }

    [Fact]
    public void What_was_taken_out_is_told_without_a_scan_of_the_file()
    {
        // Two object streams of 17 MB whose members take turns: a scan of the numbers the file names is cut, and refused.
        using var document = Heavy("/JS 7 0 R");
        var items = document.Outline.Items;
        document.RemoveObject(new PdfObjectId(7, 0));

        document.SetOutline(new PdfOutline([items[0] with { Target = null }, items[1] with { Target = items[0].Target }]));

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionDropped);
        FluentActions.Invoking(() => document.AddObject(new PdfDictionary())).Should().Throw<PdfLimitExceededException>("the scan is cut");
    }

    [Fact]
    public void Where_nothing_was_edited_what_an_action_names_is_not_read()
    {
        // The objects named take turns between two streams of 17 MB: reading them all is refused.
        using var document = Heavy($"/Held [{Named(Enumerable.Range(20, 28))}]");
        var items = document.Outline.Items;

        document.SetOutline(new PdfOutline([items[0] with { Target = null }, items[1] with { Target = items[0].Target }]));

        document.Outline.Items[1].Target.Should().BeOfType<PdfOtherTarget>();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_an_action_names_is_not_read_past_the_first_object_taken_out(bool array)
    {
        using var document = Heavy(array
            ? $"/Held [7 0 R {Named(Enumerable.Range(20, 28))}]"
            : $"/Gone 7 0 R {string.Join(' ', Enumerable.Range(20, 28).Select(number => $"/K{number} {number} 0 R"))}");
        var items = document.Outline.Items;
        document.RemoveObject(new PdfObjectId(7, 0));

        document.SetOutline(new PdfOutline([items[0] with { Target = null }, items[1] with { Target = items[0].Target }]));

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionDropped);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void An_object_let_go_then_removed_is_taken_out(bool changed, bool nulled)
    {
        using var source = Document("<< /Title (T) /Parent 6 0 R /A << /S /JavaScript /JS 8 0 R >> >>", "(code)");
        using var document = Document("<< /Title (S) /Parent 6 0 R >>");
        document.Pages.Insert((PdfPageIndex)0, source);
        var target = (PdfOtherTarget)document.Outline.Items.Single(item => item.Target is PdfOtherTarget).Target!;
        var code = ((PdfReference)target.Action.GetRaw(PdfName.Get("JS"))!).Id;

        if (changed)
        {
            document.SetObject(code, PdfString.FromText("other code"));
        }

        document.SetOutline(new PdfOutline([]));
        document.Pages.Insert((PdfPageIndex)0, source);
        document.GetObject(code).Should().BeOfType<PdfNull>("the second insertion let go of what the first copied");

        if (nulled)
        {
            document.SetObject(code, PdfNull.Instance);
        }
        else
        {
            document.RemoveObject(code);
        }

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        document.Outline.Items[0].Target.Should().BeNull();
        document.PendingReport.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.OutlineActionDropped);
    }

    [Fact]
    public void A_null_an_insertion_copied_is_not_an_object_taken_out()
    {
        using var source = Document("<< /Title (T) /Parent 6 0 R /A << /S /Named /N /Print /Next [8 0 R 99 0 R] >> >>", "<< /S /Named /N /NextPage >>");
        using var document = Document("<< /Title (S) /Parent 6 0 R >>");
        document.Pages.Insert((PdfPageIndex)0, source);
        var target = document.Outline.Items.Single(item => item.Target is PdfOtherTarget).Target;
        var before = document.PendingReport.Entries.Count;

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>();
        document.PendingReport.Entries.Should().HaveCount(before);
    }

    [Fact]
    public void Removing_an_object_again_does_not_read_it()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R >>", "<< /Broken (");
        var before = document.Diagnostics.Count;

        document.RemoveObject(new PdfObjectId(8, 0));
        document.RemoveObject(new PdfObjectId(8, 0));

        document.Diagnostics.Count.Should().Be(before);
        using var read = Document("<< /Title (S) /Parent 6 0 R >>", "<< /Broken (");
        _ = read.GetObject(new PdfObjectId(8, 0));
        read.Diagnostics.Count.Should().BeGreaterThan(before, "reading it says what is wrong with it");
    }

    [Fact]
    public void An_object_taken_out_that_many_items_name_is_looked_up_once()
    {
        // Objects of two streams of 17 MB, more than the cache keeps, each named again and again: read each time, the edit is refused.
        const int Members = 100;
        const int First = 1000;
        const int Count = 10 * 2 * Members;
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>"),
            [4] = file.Object(4, $"<< /Type /Outlines /First {First} 0 R /Last {First + Count - 1} 0 R /Count {Count} >>"),
        };

        for (var item = 0; item < Count; item++)
        {
            var next = item < Count - 1 ? $"/Next {First + item + 1} 0 R" : "";
            at[First + item] = file.Object(First + item, $"<< /Title (I) /Parent 4 0 R {next} /A << /S /JavaScript /JS {20 + (item % (2 * Members))} 0 R >> >>");
        }

        at[10] = file.PaddedObjectStream(10, [.. Enumerable.Range(20, Members).Select(number => (number, "(m)"))], 17 * 1024 * 1024);
        at[11] = file.PaddedObjectStream(11, [.. Enumerable.Range(20 + Members, Members).Select(number => (number, "(m)"))], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(12, First + Count, number => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : number is >= 20 and < 20 + (2 * Members) ? (2, 10 + ((number - 20) / Members), (number - 20) % Members) : (0, 0, 0), "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file.Bytes);
        var items = document.Outline.Items;

        foreach (var number in Enumerable.Range(20, 2 * Members))
        {
            document.RemoveObject(new PdfObjectId(number, 0));
        }

        document.SetOutline(new PdfOutline(items.Select(item => new PdfOutlineItem("New", item.Target))));

        document.PendingReport.Entries.Should().HaveCount(Count).And.OnlyContain(entry => entry.Code == PdfOperationCode.OutlineActionDropped);
    }

    [Fact]
    public void An_operand_many_destinations_share_is_read_once()
    {
        // Operands of two streams of 17 MB, more than the cache keeps, each shared by ten items: read each time, they come to nothing.
        const int Members = 100;
        const int First = 1000;
        const int Count = 10 * 2 * Members;
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>"),
            [4] = file.Object(4, $"<< /Type /Outlines /First {First} 0 R /Last {First + Count - 1} 0 R /Count {Count} >>"),
        };

        for (var item = 0; item < Count; item++)
        {
            var next = item < Count - 1 ? $"/Next {First + item + 1} 0 R" : "";
            at[First + item] = file.Object(First + item, $"<< /Title (I) /Parent 4 0 R {next} /Dest [3 0 R /FitH {20 + (item % (2 * Members))} 0 R] >>");
        }

        at[10] = file.PaddedObjectStream(10, [.. Enumerable.Range(20, Members).Select(number => (number, "7"))], 17 * 1024 * 1024);
        at[11] = file.PaddedObjectStream(11, [.. Enumerable.Range(20 + Members, Members).Select(number => (number, "7"))], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(12, First + Count, number => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : number is >= 20 and < 20 + (2 * Members) ? (2, 10 + ((number - 20) / Members), (number - 20) % Members) : (0, 0, 0), "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file.Bytes);

        document.Outline.Items.Should().HaveCount(Count).And.OnlyContain(item => ((PdfPageTarget)item.Target!).Destination.Top == 7);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_catalog_is_not_read_for_each_item_of_a_document_that_claims_nothing()
    {
        // The catalog in one stream of 17 MB and the items in another, more than the cache keeps: read by turns, the edit is refused.
        const int First = 1000;
        const int Count = 2_000;
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>"),
            [4] = file.Object(4, $"<< /Type /Outlines /First {First} 0 R /Last {First + Count - 1} 0 R /Count {Count} >>"),
            [10] = file.PaddedObjectStream(10, [(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>")], 17 * 1024 * 1024),
            [11] = file.PaddedObjectStream(
                11,
                [.. Enumerable.Range(0, Count).Select(item => (First + item, $"<< /Title (I) /Parent 4 0 R {(item < Count - 1 ? $"/Next {First + item + 1} 0 R" : "")} >>"))],
                17 * 1024 * 1024),
        };
        file.CompressedCrossReferenceStream(12, First + Count, number => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : number == 1 ? (2, 10, 0) : number >= First && number < First + Count ? (2, 11, number - First) : (0, 0, 0), "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file.Bytes);
        var page = PdfOutlineTarget.ToPage((PdfPageIndex)0);

        document.SetOutline(new PdfOutline(document.Outline.Items.Select(item => item with { Target = page })));

        document.Outline.Items.Should().HaveCount(Count).And.OnlyContain(item => item.Target == page);
    }

    [Fact]
    public void An_object_changed_is_not_one_taken_out()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS 8 0 R >> >>", "(code)");
        var target = document.Outline.Items[0].Target;
        document.SetObject(new PdfObjectId(8, 0), PdfString.FromText("other code"));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", target)]));

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void What_edits_left_is_known_once_later_ones_are_undone()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS 8 0 R >> >>", "(code)");
        var outline = document.Outline;
        document.SetObject(new PdfObjectId(99, 0), PdfString.FromText("given"));
        document.RemoveObject(new PdfObjectId(99, 0));
        document.SetOutline(outline.Replace(0, outline.Items[0] with { Title = "Other" }));

        document.RestoreChanges(document.MarkChanges());

        document.IsTakenOut(new PdfObjectId(99, 0)).Should().BeTrue();
        document.HoldsItsAction(new PdfObjectId(7, 0)).Should().BeTrue();
    }

    [Fact]
    public void An_action_of_another_document_is_not_the_item_s_own_though_its_numbers_are()
    {
        using var other = Document("<< /Title (S) /Parent 6 0 R /A 8 0 R >>", "<< /S /Named /N /NextPage >>");
        using var document = Document("<< /Title (S) /Parent 6 0 R /A 8 0 R >>", "<< /S /Named /N /Print >>");
        var outline = document.Outline;

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Target = other.Outline.Items[0].Target }));

        document.Outline.Items[0].Target.Should().BeNull();
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionDropped);
    }

    [Theory]
    [InlineData("<< /S /Named /N /Print >>")]
    [InlineData("9 0 R")]
    public void Items_that_trade_their_actions_run_each_other_s(string first)
    {
        using var document = Document(
            $"<< /Title (A) /Parent 6 0 R /Next 8 0 R /A {first} >>",
            "<< /Title (B) /Parent 6 0 R /Prev 7 0 R /A << /S /Named /N /NextPage >> >>",
            "<< /S /Named /N /Print >>");
        var items = document.Outline.Items;

        document.SetOutline(new PdfOutline([items[0] with { Target = items[1].Target }, items[1] with { Target = items[0].Target }]));

        document.Outline.Items.Select(item => ((PdfOtherTarget)item.Target!).Action.GetName(PdfName.Get("N"))!.Value).Should().Equal("NextPage", "Print");
    }

    [Fact]
    public void An_action_an_edit_put_in_place_gives_way_to_the_first_though_a_later_edit_kept_it()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /Named /N /Print >> >>");
        var outline = document.Outline;
        var hide = new PdfDictionary();
        hide.Set(PdfName.Get("S"), PdfName.Get("Hide"));
        var item = ((PdfDictionary)document.GetObject(new PdfObjectId(7, 0))).Clone();
        item.Set(A, hide);
        document.SetObject(new PdfObjectId(7, 0), item);
        var changed = document.Outline;
        document.SetOutline(changed.Replace(0, changed.Items[0] with { Title = "Other" }));

        document.SetOutline(outline);

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>().Which.Action.GetName(PdfName.Get("S"))!.Value.Should().Be("Named");
    }

    [Fact]
    public void An_item_placed_twice_keeps_its_action_in_both_places_whatever_was_taken_out_since()
    {
        using var document = Document("<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS 8 0 R >> >>", "(code)");
        var item = document.Outline.Items[0];
        document.SetOutline(new PdfOutline([item, item]));
        var outline = document.Outline;
        document.RemoveObject(new PdfObjectId(8, 0));

        document.SetOutline(outline.Replace(0, outline.Items[0] with { Title = "Other" }));
        document.SetOutline(outline.Replace(1, outline.Items[1] with { Title = "Another" }));

        document.Outline.Items.Should().OnlyContain(placed => placed.Target is PdfOtherTarget);
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void An_action_found_wanting_says_nothing_of_the_next()
    {
        using var document = Document(
            "<< /Title (A) /Parent 6 0 R /Next 8 0 R /A << /S /JavaScript /JS 9 0 R /Next << /S /JavaScript /JS 9 0 R >> >> >>",
            "<< /Title (B) /Parent 6 0 R /Prev 7 0 R /A << /S /Named /N /Print >> >>",
            "(code)");
        var targets = document.Outline.Items.Select(item => item.Target).ToArray();
        document.RemoveObject(new PdfObjectId(9, 0));

        document.SetOutline(new PdfOutline(targets.Select(target => new PdfOutlineItem("New", target))));

        document.Outline.Items.Select(item => item.Target is null).Should().Equal(true, false);
        document.PendingReport.Entries.Should().ContainSingle();
    }

    [Fact]
    public void The_first_object_an_edit_added_is_known_as_taken_out_once_it_is_forgotten()
    {
        using var document = Bare();
        var ids = document.NumberObjects(2);

        foreach (var id in ids)
        {
            document.RecordWritten(id, new PdfDictionary(), added: true);
        }

        document.IsTakenOut(ids[0]).Should().BeFalse();
        document.ForgetItems(ids);

        ids.Should().OnlyContain(id => document.IsTakenOut(id));
        document.IsTakenOut(new PdfObjectId(ids[0].Number - 1, 0)).Should().BeFalse();
    }

    [Theory]
    [InlineData(107, false)]
    [InlineData(106, true)]
    public void What_names_the_destinations_is_let_through_at_the_guard_s_very_length(int bound, bool refused)
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = bound };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Names << /Dests << /Names [(d) [3 0 R /Fit]] >> >>");

        var set = () => document.SetOutline(new PdfOutline([new PdfOutlineItem("T", new PdfNamedDestinationTarget("d"))]));

        if (refused)
        {
            set.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            set.Should().NotThrow();
        }

        document.Reader.WalkDepth.Should().Be(0, "the edit ends the walk it began");
    }

    [Fact]
    public void An_edit_a_guard_cut_a_read_of_is_refused_and_leaves_the_document_as_it_was()
    {
        // The items take turns between two object streams the reader cannot keep together.
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var root = file.Object(4, "<< /Type /Outlines /First 21 0 R >>");
        var fillers = Enumerable.Range(30, 70).ToDictionary(number => number, number => file.Object(number, "(f)"));
        var ten = file.PaddedObjectStream(10, [(23, "<< /Title (2) /Parent 4 0 R /Next 22 0 R >>"), (25, "<< /Title (4) /Parent 4 0 R /Next 24 0 R >>")], Decoded);
        var eleven = file.PaddedObjectStream(11, [(21, "<< /Title (1) /Parent 4 0 R /Next 23 0 R >>"), (22, "<< /Title (3) /Parent 4 0 R /Next 25 0 R >>"), (24, "<< /Title (5) /Parent 4 0 R >>")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, pages, 0),
                3 => (1, page, 0),
                4 => (1, root, 0),
                >= 30 => (1, fillers[number], 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 };
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 1, Limits = limits }).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        var items = ((int[])[21, 23, 22, 25, 24]).Select(number => new PdfOutlineItem("T") { Origin = new PdfOutlineOrigin(document.Identity, new PdfObjectId(number, 0)) });

        var version = document.ChangeVersion;

        var set = () => document.SetOutline(new PdfOutline(items));

        set.Should().Throw<PdfLimitExceededException>();
        document.ChangeVersion.Should().Be(version);
        document.Reader.WalkDepth.Should().Be(0);
    }

    [Fact]
    public async Task An_assembly_writes_a_large_outline_of_the_caller_s_a_few_items_at_a_time()
    {
        using var document = Bare();
        var assembler = new PdfAssembler(new PdfAssemblyOptions { Outline = new PdfOutline(Enumerable.Repeat(new PdfOutlineItem(new string('t', 1000)), 5_000)) });
        await using var output = new LargestWrite();

        _ = await assembler.WriteAsync(assembler.Analyze([PdfAssemblyPart.FromDocument(document)]), output, cancellationToken: TestContext.Current.CancellationToken);

        output.Length.Should().BeGreaterThan(5_000_000);
        output.Largest.Should().BeLessThan(1_000_000, "what waits for the output is a few items, not the outline");
    }

    /// <summary>Keeps the length of the largest write asked of it.</summary>
    private sealed class LargestWrite : MemoryStream
    {
        public int Largest { get; private set; }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Largest = Math.Max(Largest, buffer.Length);
            return base.WriteAsync(buffer, cancellationToken);
        }
    }

    /// <summary>A share of actions, in the timing collection: a test beside it would count in its time.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class SharedActions
    {
        [Fact]
        public void An_action_many_items_share_is_looked_through_once()
        {
            var references = string.Join(' ', Enumerable.Repeat("3 0 R", 200_000));
            using var document = Document("<< /Title (A) /Parent 6 0 R /A 8 0 R >>", $"<< /S /JavaScript /JS (code) /Held [{references}] >>");
            var item = new PdfOutlineItem("New", document.Outline.Items[0].Target);
            var started = ThreadCpuTime.Used;

            document.SetOutline(new PdfOutline(Enumerable.Repeat(item, 5_000)));

            (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(1), "looked through at each item, it would take a billion steps");
        }
    }

    [Theory]
    [InlineData(1, 7, false)]
    [InlineData(1, 8, true)]
    [InlineData(0, 3, false)]
    [InlineData(0, 4, true)]
    public void A_key_is_padded_past_what_any_encoding_of_its_text_takes(int text, int key, bool padded)
    {
        OutlineLayout.IsPadded(new PdfString(new byte[key]), new string('x', text)).Should().Be(padded);
        OutlineLayout.IsPadded(PdfName.Get(new string('x', key)), new string('x', text)).Should().Be(padded);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(2_000_000_000)]
    public void An_action_that_names_an_object_the_file_lacks_is_kept(int number)
    {
        using var document = Document($"<< /Title (S) /Parent 6 0 R /A << /S /JavaScript /JS (code) /Win {number} 0 R >> >>");
        document.SetOutline(document.Outline.Add(new PdfOutlineItem("First")));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("New", document.Outline.Items[0].Target)]));

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>();
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_key_that_outweighs_its_text_is_written_once_however_many_items_name_it(bool nameObject)
    {
        // Language codes a text string may hold, which its text leaves out (ISO 32000-1, 7.9.2.2).
        const int Escapes = 20_000;
        var escapes = string.Concat(Enumerable.Repeat(nameObject ? "#00#1B#00a#00#1B" : "001B0061001B", Escapes));
        var dests = nameObject ? $"/Dests << /#FE#FF{escapes}#00x [3 0 R /Fit] >>" : $"/Names << /Dests << /Names [<FEFF{escapes}0078> [3 0 R /Fit]] >> >>";
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {dests} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));
        var outline = new PdfOutline(Enumerable.Repeat(new PdfOutlineItem("T", new PdfNamedDestinationTarget("x")), 100));

        document.SetOutline(outline);
        document.SetOutline(document.Outline.Add(new PdfOutlineItem("Last", new PdfNamedDestinationTarget("x"))));

        using var saved = new MemoryStream();
        _ = document.Save(saved, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        saved.Length.Should().BeLessThan(20L * 6 * Escapes);
        using var back = new PdfReader().Open(saved.ToArray());
        back.Outline.Items.Should().HaveCount(101).And.OnlyContain(item => ((PdfNamedDestinationTarget)item.Target!).Destination != null);

        var (_, merged) = Assemble(new PdfAssemblyOptions { Outline = outline }, document);

        using (merged)
        {
            merged.Outline.Items.Should().HaveCount(100).And.OnlyContain(item => ((PdfNamedDestinationTarget)item.Target!).Destination != null);
            merged.Outline.Items.Select(item => item.Origin!.Id).Select(id => ((PdfDictionary)merged.GetObject(id)).GetRaw(PdfName.Get("Dest")))
                .Should().AllBeOfType<PdfReference>().Which.Select(reference => reference.Id).Distinct().Should().ContainSingle();
        }
    }

    [Theory]
    [InlineData("/A << /S /JavaScript /JS 8 0 R >>", "(code)")]
    [InlineData("/A << /S /Named /N /Print /Next [8 0 R] >>", "<< /S /JavaScript /JS (code) >>")]
    [InlineData("/A << /S /Launch /F << /Type /Filespec /F 8 0 R >> >>", "(run.exe)")]
    [InlineData("/A 8 0 R", "<< /S /JavaScript /JS (code) >>")]
    public void An_action_an_insertion_let_go_is_reported(string action, string held)
    {
        using var source = Document($"<< /Title (Script) /Parent 6 0 R {action} >>", held);
        using var second = Bare();
        using var document = Document("<< /Title (One) /Parent 6 0 R >>");
        document.Pages.Insert((PdfPageIndex)0, source);
        var outline = document.Outline;
        document.SetOutline(PdfOutline.Empty);
        document.Pages.Insert((PdfPageIndex)0, second);

        document.SetOutline(outline);

        document.Outline.Items[^1].Target.Should().BeNull();
        document.PendingReport.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineActionDropped);
    }

    [Fact]
    public void What_names_the_destinations_is_weighed_by_an_edit_that_names_one()
    {
        var names = string.Concat(Enumerable.Range(0, 20).Select(at => $"({at:D2}{new string('k', 1000)}) [3 0 R /Fit] "));
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 10_000 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, $"/Names << /Dests << /Names [{names}] >> >>", []);
        var page = new PdfOutlineItem("Page", PdfOutlineTarget.ToPage((PdfPageIndex)0));

        document.SetOutline(new PdfOutline([page]));
        var named = new PdfOutline([new PdfOutlineItem("Named", PdfOutlineTarget.ToNamedDestination("q"))]);

        ((Action)(() => document.SetOutline(named))).Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxOutlineLength));
        document.Outline.Items.Should().Equal(page);
    }

    [Fact]
    public void An_edit_that_names_a_destination_does_not_weigh_the_operands_of_those_it_reads_again()
    {
        // The operand weighs some 6,000 and the names 4,500: under the bound where the outline is read, past it together.
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 9_000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            $"/Outlines 6 0 R /Names << /Dests << /Names [({new string('k', 1500)}) [3 0 R /Fit]] >> >>",
            "<< /Type /Outlines /First 7 0 R /Last 7 0 R /Count 1 >>",
            "<< /Title (A) /Parent 6 0 R /Dest [3 0 R 8 0 R] >>",
            $"({new string('d', 2000)})");
        document.Outline.Count.Should().Be(1);

        document.SetOutline(document.Outline.Add(new PdfOutlineItem("Named", PdfOutlineTarget.ToNamedDestination("q"))));

        // Read back under the default bound: the names the new item has the outline read weigh with it from here on.
        var output = new MemoryStream();
        document.Save(output);
        using var saved = new PdfReader().Open(output.ToArray());
        saved.Outline.Items.Select(item => item.Title).Should().Equal("A", "Named");
    }

    [Fact]
    public void A_file_of_another_file_system_is_an_action_kept_whole()
    {
        using var document = Document("<< /Title (Url) /Parent 6 0 R /A << /S /GoToR /F << /FS /URL /F (http://example.org/a.pdf) >> /D [0 /Fit] >> >>");
        using var other = Bare();

        other.SetOutline(document.Outline);

        document.Outline.Items[0].Target.Should().BeOfType<PdfOtherTarget>();
        other.PendingReport.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineActionDropped);
    }

    // ---- Helpers ----

    /// <summary>An outline with an item of every kind a caller makes.</summary>
    private static PdfOutline Every() => new(
    [
        new PdfOutlineItem("Open") { IsOpen = true, Children = [new PdfOutlineItem("Below", PdfOutlineTarget.ToPage((PdfPageIndex)1))] },
        new PdfOutlineItem("Closed (é)") { Children = [new PdfOutlineItem("Hidden") { IsBold = true, IsItalic = true }] },
        new PdfOutlineItem("Смета", PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)2) { Fit = PdfDestinationFit.XYZ, Left = 10.5, Top = 20, Zoom = 0 })) { Color = new PdfRgbColor(1, 0.25, 0) },
        new PdfOutlineItem("Rectangle", PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR, Left = 1, Bottom = 2, Right = 3, Top = 4 })) { IsItalic = true },
        new PdfOutlineItem("Named", PdfOutlineTarget.ToNamedDestination("nowhere")),
        new PdfOutlineItem("File", PdfOutlineTarget.ToRemote("pièce.pdf", new PdfDestination((PdfPageIndex)7) { Fit = PdfDestinationFit.FitH, Top = 5 })),
        new PdfOutlineItem("Attachment", PdfOutlineTarget.ToEmbedded("Смета.pdf", "fin")),
        new PdfOutlineItem("Site", PdfOutlineTarget.ToUri("https://example.org/(a)")),
    ]);

    private static PdfDocument Bare() => Open(PdfReaderOptions.Default, string.Empty, []);

    /// <summary>A document of three pages, objects 3 to 5, whose outline is object 6 and its items the objects from 7.</summary>
    internal static PdfDocument Document(params string[] items)
    {
        var last = Enumerable.Range(0, items.Length).Last(at => items[at].Contains("/Parent 6 0 R", StringComparison.Ordinal) || at == 0);
        var top = items.Count(item => item.Contains("/Parent 6 0 R", StringComparison.Ordinal));
        return Open(
            PdfReaderOptions.Default,
            "/Outlines 6 0 R",
            [string.Create(CultureInfo.InvariantCulture, $"<< /Type /Outlines /First 7 0 R /Last {7 + last} 0 R /Count {top} >>"), .. items]);
    }

    private static string Named(IEnumerable<int> numbers) => string.Join(' ', numbers.Select(number => $"{number} 0 R"));

    /// <summary>
    /// Opens a document of two items, the first running an action that holds <paramref name="action"/>, with object 7 and, from
    /// 20 to 47, objects that take turns between two object streams of 17 MB, each decoded again whenever the other was.
    /// </summary>
    private static PdfDocument Heavy(string action)
    {
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>"),
            [4] = file.Object(4, "<< /Type /Outlines /First 5 0 R /Last 6 0 R /Count 2 >>"),
            [5] = file.Object(5, $"<< /Title (A) /Parent 4 0 R /Next 6 0 R /A << /S /JavaScript {action} >> >>"),
            [6] = file.Object(6, "<< /Title (B) /Parent 4 0 R /Prev 5 0 R >>"),
            [7] = file.Object(7, "(code)"),
            [10] = file.PaddedObjectStream(10, [.. Enumerable.Range(0, 14).Select(member => (20 + (2 * member), "(m)"))], 17 * 1024 * 1024),
            [11] = file.PaddedObjectStream(11, [.. Enumerable.Range(0, 14).Select(member => (21 + (2 * member), "(m)"))], 17 * 1024 * 1024),
        };
        file.CompressedCrossReferenceStream(12, 48, number => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : number is >= 20 ? (2, 10 + (number % 2), (number - 20) / 2) : (0, 0, 0), "/Root 1 0 R");
        return new PdfReader().Open(file.Bytes);
    }

    private static PdfDocument Open(PdfReaderOptions options, string entries, params string[] objects) => new PdfReader(options).Open(Bytes(entries, objects));

    private static byte[] Bytes(string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>");

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(6 + i, objects[i]);
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    private static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode, out PdfSaveResult result)
    {
        var output = new MemoryStream();
        result = document.Save(output, new PdfSaveOptions { Mode = mode });
        return new PdfReader().Open(output.ToArray());
    }

    private static (PdfOperationReport Report, PdfDocument Merged) Assemble(PdfAssemblyOptions options, params PdfDocument[] documents)
    {
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([.. documents.Select(document => PdfAssemblyPart.FromDocument(document))]);
        var output = new MemoryStream();
        var report = assembler.Write(plan, output);
        return (report, new PdfReader().Open(output.ToArray()));
    }
}
