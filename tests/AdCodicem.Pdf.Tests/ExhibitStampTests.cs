using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>The pieces of a case file stamped (M09, slice 7): what each page says, where each piece is, and the separators.</summary>
public sealed class ExhibitStampTests
{
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfExhibitStamp Plain = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").Build();
    private static readonly PdfExhibitStamp Numbered = Plain.ToBuilder().NumberPages("{piece-page}/{piece-pages}").Build();
    private static readonly PdfExhibitStamp Separated = Numbered.ToBuilder().InsertSeparators().Build();

    [Theory]
    [InlineData(PdfExhibitExtent.FirstPage, false, "Exhibit 2.1", null, null)]
    [InlineData(PdfExhibitExtent.EveryPage, false, "Exhibit 2.1", "Exhibit 2.1", "Exhibit 2.1")]
    [InlineData(PdfExhibitExtent.FirstPage, true, "Exhibit 2.1|1/3", "2/3", "3/3")]
    [InlineData(PdfExhibitExtent.EveryPage, true, "Exhibit 2.1|1/3", "Exhibit 2.1|2/3", "Exhibit 2.1|3/3")]
    public void A_document_is_a_piece(PdfExhibitExtent extent, bool isNumbered, params string?[] expected)
    {
        using var document = Open(File(3));
        var piece = Piece("2.1");
        var stamped = Stamper.Stamp(document, (isNumbered ? Numbered : Plain) with { Extent = extent }, [piece]);

        stamped.Should().Equal(new PdfStampedPiece(piece, [(PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)2], null));
        using var saved = Saved(document);
        Texts(saved).Should().Equal(expected);
    }

    /// <summary>Given out of order, in scattered pages, with a page of none.</summary>
    [Fact]
    public void The_pages_of_each_piece_of_a_volume_are_numbered_from_one()
    {
        using var document = Open(File(6));
        var stamped = Stamper.Stamp(document, Numbered, [Piece("3", 5), Piece("1", 2, 0, 0), Piece("2 bis", 3..5)]);

        stamped.Select(piece => (piece.Piece.Number.Value, string.Join(' ', piece.Pages), piece.Separator)).Should().Equal(("3", "5", null), ("1", "0 2", null), ("2 bis", "3 4", null));
        using var saved = Saved(document);
        Texts(saved).Should().Equal("Exhibit 1|1/2", null, "2/2", "Exhibit 2 bis|1/2", "2/2", "Exhibit 3|1/1");
    }

    [Fact]
    public void A_separator_comes_before_each_piece_and_moves_the_pages_after_it()
    {
        using var document = Open(File(5));
        var stamped = Stamper.Stamp(document, Separated, [Piece("2", 4), Piece("1", 1..3) with { Title = "The {contract}" }]);

        stamped.Select(piece => (piece.Piece.Number.Value, string.Join(' ', piece.Pages), piece.Separator)).Should().Equal(("2", "6", (PdfPageIndex?)5), ("1", "2 3", (PdfPageIndex?)1));
        document.Pages.Count.Should().Be(7);
        using var saved = Saved(document);
        Texts(saved).Should().Equal(null, "1|The {contract}", "Exhibit 1|1/2", "2/2", null, "2", "Exhibit 2|1/1");
    }

    [Theory]
    [InlineData("", 400, 300, 1)]
    [InlineData("/Rotate 90", 300, 400, 1)]
    [InlineData("/CropBox [10 20 110 70]", 100, 50, 1)]
    [InlineData("/Rotate 270 /UserUnit 2", 300, 400, 2)]
    [InlineData("/CropBox [10.1 20.2 395.3 280.9] /Rotate 90 /UserUnit 1.5", 260.7, 385.2, 1.5)]
    public void A_separator_is_what_the_reader_sees_of_the_first_page_blank(string page, double width, double height, double unit)
    {
        using var document = Open(File(1, page));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var saved = Saved(document);

        var separator = saved.Pages[(PdfPageIndex)0];
        (separator.MediaBox, separator.CropBox, separator.Rotate, separator.UserUnit).Should().Be((new PdfRectangle(0, 0, width, height), new PdfRectangle(0, 0, width, height), PdfPageRotation.None, unit));
        var line = Lines(saved, 0).Should().ContainSingle().Subject;
        ((line.X + line.End) / 2).Should().BeApproximately(width / 2, 0.01);
        line.Y.Should().BeInRange(height * 0.2, height * 0.6);
    }

    /// <summary>Nothing a node gives its pages reaches a separator.</summary>
    [Fact]
    public void A_separator_does_not_inherit_a_crop_or_a_rotation()
    {
        using var document = Open(File(1, tree: "/CropBox [0 0 200 100] /Rotate 90"));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var saved = Saved(document);
        var separator = saved.Pages[(PdfPageIndex)0];
        (separator.CropBox, separator.Rotate).Should().Be((new PdfRectangle(0, 0, 100, 200), PdfPageRotation.None));
    }

    [Fact]
    public void A_long_title_is_broken_at_its_spaces()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1") with { Title = "A  contract for the supply of services between two companies of some renown" }]);
        using var saved = Saved(document);

        var lines = Lines(saved, 0);
        lines.Should().HaveCountGreaterThan(2);
        string.Join(' ', lines.Skip(1).Select(line => line.Text)).Should().Be("A contract for the supply of services between two companies of some renown");
        lines.Skip(1).Should().OnlyContain(line => line.End - line.X <= 400 * 0.8 + 0.01).And.OnlyContain(line => line.X > 0 && line.Y > 0);

        // Broken no earlier than it must be: the next word would not have fitted.
        (lines[1].End - lines[1].X).Should().BeGreaterThan(400 * 0.8 / 2);
        lines.Select(line => line.Y).Should().BeInDescendingOrder();
    }

    [Fact]
    public void A_title_of_one_word_too_wide_is_scaled_with_its_separator()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1") with { Title = new string('W', 100) }]);
        using var saved = Saved(document);
        var line = Lines(saved, 0)[1];
        line.X.Should().BeGreaterThanOrEqualTo(-0.01);
        line.End.Should().BeLessThanOrEqualTo(400.01);
    }

    /// <summary>The space between two words counts: on pages a point apart in width, across those where the title comes to fit.</summary>
    [Fact]
    public void No_line_of_a_title_is_wider_than_four_fifths_of_its_page()
    {
        var fits = new HashSet<int>();

        for (var width = 150; width < 260; width++)
        {
            using var document = Open(File(1, $"/MediaBox [0 0 {width} 300]"));
            _ = Stamper.Stamp(document, Separated, [Piece("1") with { Title = "Agreement of lease" }]);
            using var saved = Saved(document);
            var title = Lines(saved, 0).Skip(1).ToList();
            title.Where(line => line.Text.Contains(' ', StringComparison.Ordinal)).Should().OnlyContain(line => line.End - line.X <= (width * 0.8) + 0.001);
            _ = fits.Add(title.Count);
        }

        fits.Should().HaveCountGreaterThan(1);
    }

    /// <summary>Courier's widths add up to exactly four fifths of the page: 12 glyphs of 10.8 points on 162.</summary>
    [Fact]
    public void A_line_of_a_title_as_wide_as_its_room_is_not_cut()
    {
        using var document = Open(File(1, "/MediaBox [0 0 162 300]"));
        var courier = Separated with { Style = Separated.Style with { Font = PdfTextFont.Standard(PdfStandardFont.Courier) } };
        _ = Stamper.Stamp(document, courier, [Piece("1") with { Title = "agreement of" }]);

        using var saved = Saved(document);
        var page = StampedPage.Of(saved, 0);
        var forms = page.Resources.GetDictionary(PdfName.Get("XObject")) is { } named ? named.Keys.Select(name => Encoding.Latin1.GetString(((PdfStream)named.Get(name)!).Decode().Span)) : [];
        string.Concat([page.Prefix, page.Suffix, .. forms]).Split([' ', '\n', '\r', ')', '>', ']']).Count(word => word is "Tj" or "TJ").Should().Be(2, "the piece's number is one line, and its title another");
    }

    /// <summary>A tree whose repeats the library cuts, which each walk of it reports: the call leaves the list as walked.</summary>
    [Fact]
    public void Stamping_walks_no_tree_again()
    {
        using var document = Open(File([.. Enumerable.Repeat(10, 40)]));
        _ = document.Pages.Count;
        int Cuts() => document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.PagesRepeatsCut);
        var before = Cuts();

        _ = Stamper.Stamp(document, Plain, [Piece("1")]);

        before.Should().BePositive();
        Cuts().Should().Be(before);
    }

    /// <summary>A space of another kind, which no line can be, where a line would start with it alone.</summary>
    [Theory]
    [InlineData("\u00A0 ")]
    [InlineData("A \u2003 ")]
    public void A_title_with_other_spaces_is_written_without_them(string before)
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1") with { Title = before + new string('W', 60) }]);
        using var saved = Saved(document);
        Lines(saved, 0).Skip(1).Select(line => line.Text).Should().Equal([.. before[0] == 'A' ? (string[])["A"] : [], new string('W', 60)]);
    }

    /// <summary>What every page of a call shows alike is one form, and each call's pieces have their own numbers though both put one stamp.</summary>
    [Theory]
    [InlineData(PdfExhibitExtent.FirstPage)]
    [InlineData(PdfExhibitExtent.EveryPage)]
    public void The_lines_that_say_the_same_are_written_once_a_call(PdfExhibitExtent extent)
    {
        using var document = Open(File(6));
        var stamp = PdfExhibitStamp.French("Martin").ToBuilder().NumberPages("{piece-page}/{piece-pages}").Build() with { Extent = extent };
        _ = Stamper.Stamp(document, stamp, [Piece("1", 0..3)]);
        _ = Stamper.Stamp(document, stamp, [Piece("2", 3..5), Piece("3", 5)]);
        var file = Bytes(document);
        using var saved = Open(file);

        Enumerable.Range(1, saved.ObjectCount - 1).Count(number => saved.GetObject(new PdfObjectId(number)) is PdfStream form && form.Dictionary.Get(PdfName.Subtype) is PdfName { Value: "Form" }).Should().Be(2);
        Lines(saved, 3).Select(line => line.Text).Should().Equal("Martin", "Pièce n°\u00A02", "1/2");
        Lines(saved, 1).Select(line => line.Text).Should().EndWith("2/3");
    }

    [Fact]
    public void A_page_keeps_its_label_and_a_separators_goes_on_from_the_page_before_it()
    {
        using var document = Open(File(4, catalog: "/PageLabels << /Nums [0 << /S /r >> 2 << /S /D /P (A-) >>] >>"));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0..2), Piece("2", 2), Piece("3", 3)]);
        using var saved = Saved(document);
        Enumerable.Range(0, 7).Select(page => saved.Pages.Labels.GetLabel((PdfPageIndex)page)).Should().Equal("", "i", "ii", "iii", "A-1", "A-2", "A-2");
    }

    /// <summary>A page the tree lists twice is where it lists it first, whichever place the piece names: its separator is the page before that.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_separator_of_a_page_listed_twice_is_found(bool isSeparated)
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 1)]);
        using var stamped = Saved(document);
        var tree = (PdfReference)stamped.Catalog!.GetRaw(PdfName.Pages)!;
        var root = ((PdfDictionary)tree.Resolve()).Clone();
        root.Set(PdfName.Kids, new PdfArray([.. root.GetArray(PdfName.Kids)!, new PdfReference(stamped.Pages[(PdfPageIndex)2].Id!.Value, null)]));
        root.Set(PdfName.Count, PdfInteger.Create(5));
        stamped.SetObject(tree.Id, root);
        stamped.Pages.Count.Should().Be(5);

        var piece = Stamper.Stamp(stamped, isSeparated ? Separated : Numbered, [Piece("2", 4)]).Should().ContainSingle().Subject;

        piece.Pages.Should().Equal((PdfPageIndex)2);
        piece.Separator.Should().Be((PdfPageIndex)1);
    }

    /// <summary>A separator written in the page tree is no object of its own: no mark is put on it, and it is none of the piece's.</summary>
    [Fact]
    public void A_separator_written_in_the_page_tree_is_not_found()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 1)]);
        using var stamped = Saved(document);
        var tree = (PdfReference)stamped.Catalog!.GetRaw(PdfName.Pages)!;
        var root = ((PdfDictionary)tree.Resolve()).Clone();
        var kids = root.GetArray(PdfName.Kids)!;
        root.Set(PdfName.Kids, new PdfArray([kids[0], stamped.Pages[(PdfPageIndex)1].Dictionary.Clone(), kids[2], kids[3]]));
        stamped.SetObject(tree.Id, root);

        var piece = Stamper.Stamp(stamped, Numbered, [Piece("2", 2)]).Should().ContainSingle().Subject;

        piece.Pages.Should().Equal((PdfPageIndex)2);
        piece.Separator.Should().BeNull();
    }

    [Fact]
    public void A_place_in_a_piece_follows_its_page()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        document.Pages.Move((PdfPageIndex)3, (PdfPageIndex)0);
        document.Pages.RemoveAt((PdfPageIndex)2);
        using var saved = Saved(document);
        Texts(saved).Should().Equal("3/3", "1", "2/3");
    }

    [Fact]
    public void Pieces_that_share_a_page_are_refused_before_anything_changes()
    {
        using var document = Open(File(4));
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0..2), Piece("2.1", 3), Piece("2", 1..3)])).Should()
            .Throw<ArgumentException>().WithMessage("Pieces 1 and 2 share the page at index 1*").WithParameterName("pieces");
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1"), Piece("2")])).Should().Throw<ArgumentException>().WithMessage("Pieces 1 and 2 share the page at index 0*");
        ShouldBeUntouched(document, 4);
    }

    [Fact]
    public void A_piece_whose_selection_names_a_page_the_document_lacks_is_refused_before_anything_changes()
    {
        using var document = Open(File(2));
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0), new PdfPiece(PdfExhibitNumber.Create("2"), PdfPageSelection.Parse("label:iv"))])).Should()
            .Throw<ArgumentException>().WithParameterName("pieces");
        ShouldBeUntouched(document, 2);
    }

    [Fact]
    public void A_piece_without_a_page_is_refused_before_anything_changes()
    {
        using var document = Open(File(2));
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0), new PdfPiece(PdfExhibitNumber.Create("2"), PdfPageSelection.Parse("1:even"))])).Should()
            .Throw<ArgumentException>().WithMessage("Piece 2 has no page*");
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0), Piece("2", 5)])).Should().Throw<ArgumentOutOfRangeException>();
        ShouldBeUntouched(document, 2);
    }

    [Fact]
    public void No_piece_leaves_the_document_as_it_is()
    {
        using var document = Open(File(2));
        Stamper.Stamp(document, Separated, []).Should().BeEmpty();
        ShouldBeUntouched(document, 2);
    }

    [Fact]
    public void A_name_taken_is_refused_before_a_separator_is_inserted()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Plain, [Piece("1", 0)]);

        // Page 0 has the stamp alone, and the others nothing: another call takes them.
        _ = Stamper.Stamp(document, Plain, [Piece("2", 1..3)]);
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("3", 2), Piece("4", 1)])).Should().Throw<InvalidOperationException>().WithMessage("*\"exhibit\"*");
        document.Pages.Count.Should().Be(3);
    }

    /// <summary>Two pages below the same node, one of them twice: the tree cannot be edited, which stamps without separators do not need.</summary>
    [Fact]
    public void A_page_the_tree_lists_twice_is_one_page_and_takes_no_separator()
    {
        using var document = Open(File([10, 11, 10]));
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1")])).Should().Throw<InvalidOperationException>().WithMessage("*PdfRepairer*");
        document.Changes.Should().BeNull();
        Stamper.Stamp(document, Numbered, [Piece("1")])[0].Pages.Should().Equal((PdfPageIndex)0, (PdfPageIndex)1);
        using var saved = Saved(document);
        Texts(saved).Should().Equal("Exhibit 1|1/2", "2/2", "Exhibit 1|1/2");
    }

    [Fact]
    public void Separators_no_object_number_is_left_for_are_refused_before_a_page_is_marked()
    {
        using var document = Open(File(2));
        document.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);
        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0), Piece("2", 1)])).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
        document.Changes!.PageEdits.Should().BeEmpty();
        document.Pages.Count.Should().Be(2);
    }

    /// <summary>The number alone is where the stamp is, without its frame; both are artifacts, drawn as any mark.</summary>
    [Fact]
    public void The_number_alone_stands_where_the_stamp_does()
    {
        using var document = Open(File(2));
        _ = Stamper.Stamp(document, Numbered.ToBuilder().Framed(frame => frame.Padded(4)).StyledAs(style => style.Colored(new PdfRgbColor(1, 0, 0))).Faded(0.5).Build(), [Piece("1")]);
        using var saved = Saved(document);

        var first = StampedPage.Of(saved, 0);
        var second = StampedPage.Of(saved, 1);
        first.Suffix.Should().Contain("/Type /Pagination").And.Contain(" gs");
        second.Suffix.Should().Contain("/Type /Pagination").And.Contain(" gs");
        StampedPage.OperatorsOf(second.Suffix).Should().NotContain(" re").And.NotContain(" S");
        var number = Lines(saved, 1).Should().ContainSingle().Subject;
        number.End.Should().BeApproximately(400 - 24, 0.05);
        number.Y.Should().BeInRange(300 - 24 - 20, 300 - 24);

        // Within the frame's line and its padding.
        Lines(saved, 0).Max(line => line.End).Should().BeApproximately(400 - 24 - 5, 0.05);
    }

    /// <summary>In a document of version 1.3, which has no transparency.</summary>
    [Theory]
    [InlineData(1, "1.3")]
    [InlineData(0.5, "1.4")]
    public void A_stamp_under_the_page_is_under_it_and_a_faded_one_raises_the_version(double opacity, string version)
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R] /Count 1 /MediaBox [0 0 400 300] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 90 0 R >>")
            .Stream(90, "", "0 0 10 10 re f")
            .BuildClassic(1);
        "%PDF-1.3"u8.CopyTo(file);
        using var document = Open(file);
        _ = Stamper.Stamp(document, Separated.ToBuilder().Faded(opacity).Under().Build(), [Piece("1")]);
        var output = new MemoryStream();
        document.Save(output).Version.ToString().Should().Be(version);
        using var saved = Open(output.ToArray());
        StampedPage.Of(saved, 1).Prefix.Should().Contain("/Artifact");
        StampedPage.Of(saved, 1).Suffix.Should().NotContain("/Artifact");
        Texts(saved).Should().Equal("1", "Exhibit 1|1/1");
    }

    [Fact]
    public void Two_saves_write_the_same_bytes()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0..2) with { Title = "A title" }, Piece("2", 2)]);
        Bytes(document).Should().Equal(Bytes(document));
    }

    [Fact]
    public void A_piece_refuses_what_it_cannot_be()
    {
        var number = PdfExhibitNumber.Create("1");
        FluentActions.Invoking(() => new PdfPiece(default)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfPiece(number, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfPiece(number, PdfPageSelection.Create())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfPiece(number) { Title = " " }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfPiece(number) { Title = "A\nB" }).Should().Throw<ArgumentException>().WithMessage("*U+000A*");
        FluentActions.Invoking(() => new PdfPiece(number) { Title = "\uD800" }).Should().Throw<ArgumentException>().WithMessage("*surrogate*");
        new PdfPiece(number) { Title = null }.Should().Be(new PdfPiece(number, PdfPageSelection.EveryPage));
    }

    [Fact]
    public void Where_a_piece_is_is_compared_by_what_it_holds()
    {
        PdfPageIndex[] pages = [(PdfPageIndex)1, (PdfPageIndex)2];
        var stamped = new PdfStampedPiece(Piece("1"), pages, (PdfPageIndex)0);
        var same = new PdfStampedPiece(Piece("1"), [.. pages], (PdfPageIndex)0);
        stamped.Should().Be(same).And.Be(stamped);
        stamped.GetHashCode().Should().Be(same.GetHashCode());
        stamped.Equals(null).Should().BeFalse();
        stamped.Should().NotBe(new PdfStampedPiece(Piece("2"), pages, (PdfPageIndex)0));
        stamped.Should().NotBe(new PdfStampedPiece(Piece("1"), pages));
        stamped.Should().NotBe(new PdfStampedPiece(Piece("1"), [(PdfPageIndex)1], (PdfPageIndex)0));
    }

    /// <summary>A caller's test builds one, and what it holds can be no other than what a stamping gives.</summary>
    [Fact]
    public void Where_a_piece_is_is_checked_and_copied()
    {
        PdfPageIndex[] pages = [(PdfPageIndex)1, (PdfPageIndex)2];
        var stamped = new PdfStampedPiece(Piece("1"), pages);
        pages[0] = (PdfPageIndex)9;
        stamped.Pages.Should().Equal((PdfPageIndex)1, (PdfPageIndex)2);
        stamped.Separator.Should().BeNull();

        FluentActions.Invoking(() => new PdfStampedPiece(null!, pages)).Should().Throw<ArgumentNullException>().WithParameterName("piece");
        FluentActions.Invoking(() => new PdfStampedPiece(Piece("1"), null!)).Should().Throw<ArgumentNullException>().WithParameterName("pages");
        FluentActions.Invoking(() => new PdfStampedPiece(Piece("1"), [])).Should().Throw<ArgumentException>().WithParameterName("pages").WithMessage("A piece is on one page at least.*");
        FluentActions.Invoking(() => new PdfStampedPiece(Piece("1"), pages)).Should().Throw<ArgumentException>().WithParameterName("pages").WithMessage("*in the document's order.*");
        FluentActions.Invoking(() => new PdfStampedPiece(Piece("1"), [(PdfPageIndex)2, (PdfPageIndex)2])).Should().Throw<ArgumentException>().WithParameterName("pages");
        FluentActions.Invoking(() => new PdfStampedPiece(Piece("1"), [(PdfPageIndex)1, (PdfPageIndex)2], (PdfPageIndex)2)).Should().Throw<ArgumentException>().WithParameterName("separator").WithMessage("*not one of its pages.*");
    }

    /// <summary>The volume's separators are found again, whether the pieces' pages name them or not, and only a piece without one is given one.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Stamping_a_file_again_updates_its_separators_and_inserts_none_twice(PdfSaveMode mode)
    {
        using var document = Open(File(5));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0..2), Piece("2", 2..4)]);
        using var again = Open(Bytes(document, mode));
        Texts(again).Should().Equal("1", "Exhibit 1|1/2", "2/2", "2", "Exhibit 2|1/2", "2/2", null);

        var stamped = Stamper.Stamp(again, Separated, [Piece("9", 6), Piece("8", 0..3) with { Title = "Lease" }, Piece("7", 4..6)]);

        stamped.Select(piece => (piece.Piece.Number.Value, string.Join(' ', piece.Pages), piece.Separator)).Should().Equal(("9", "7", (PdfPageIndex?)6), ("8", "1 2", (PdfPageIndex?)0), ("7", "4 5", (PdfPageIndex?)3));
        using var last = Open(Bytes(again, mode));
        Texts(last).Should().Equal("8|Lease", "Exhibit 8|1/2", "2/2", "7", "Exhibit 7|1/2", "2/2", "9", "Exhibit 9|1/1");
    }

    [Fact]
    public void A_document_that_is_a_piece_is_stamped_again_whole()
    {
        using var document = Open(File(2));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);

        var stamped = Stamper.Stamp(again, Separated, [Piece("2")]);

        stamped.Should().Equal(new PdfStampedPiece(Piece("2"), [(PdfPageIndex)1, (PdfPageIndex)2], (PdfPageIndex)0));
        using var last = Saved(again);
        Texts(last).Should().Equal("2", "Exhibit 2|1/2", "2/2");
    }

    /// <summary>Another mark on a separator leaves it one, written again with it.</summary>
    [Fact]
    public void A_separator_is_known_after_another_mark_was_put_on_it()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var numbered = Saved(document);
        _ = Stamper.Number(numbered, PdfBatesNumbering.CreateBuilder().Build(), PdfBatesNumber.First);
        using var again = Saved(numbered);

        Stamper.Stamp(again, Separated, [Piece("2")]).Should().ContainSingle().Which.Separator.Should().Be((PdfPageIndex)0);
        again.Pages.Count.Should().Be(2);
    }

    /// <summary>One of a stamp known by another name is a page like any other.</summary>
    [Fact]
    public void A_separator_of_another_stamp_is_a_page_of_the_piece()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);

        Stamper.Stamp(again, Separated.ToBuilder().KnownAs("other").Build(), [Piece("2")]).Should().Equal(new PdfStampedPiece(Piece("2"), [(PdfPageIndex)1, (PdfPageIndex)2], (PdfPageIndex)0));
    }

    [Fact]
    public void Pages_the_new_stamp_says_nothing_on_lose_the_old_one_and_the_separators_stay()
    {
        using var document = Open(File(4));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0..3), Piece("2", 3)]);
        using var again = Saved(document);

        var stamped = Stamper.Stamp(again, Plain, [Piece("5", 1..4)]);

        stamped.Should().Equal(new PdfStampedPiece(Piece("5", 1..4), [(PdfPageIndex)1, (PdfPageIndex)2, (PdfPageIndex)3], (PdfPageIndex)0));
        using var last = Saved(again);
        Texts(last).Should().Equal("1", "Exhibit 5", null, null, "2", "Exhibit 2|1/1");
    }

    /// <summary>A page its node lists through another object, before which nothing can be inserted, after one before which a page can.</summary>
    [Fact]
    public void A_page_no_separator_can_go_before_is_refused_before_anything_changes()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [20 0 R 11 0 R] /Count 2 /MediaBox [0 0 400 300] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(11, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(20, "10 0 R")
            .BuildClassic(1));

        FluentActions.Invoking(() => Stamper.Stamp(document, Separated, [Piece("1", 0), Piece("2", 1)])).Should().Throw<InvalidOperationException>().WithMessage("*through another object*");
        ShouldBeUntouched(document, 2);
    }

    /// <summary>The pieces divided otherwise: a separator within one says no number any more.</summary>
    [Theory]
    [InlineData(true, "9|", "Exhibit 9|1/4", "2/4", "", "3/4", "4/4")]
    [InlineData(false, "1", "Exhibit 9|1/4", "2/4", "", "3/4", "4/4")]
    public void A_separator_left_within_a_piece_is_cleared(bool isSeparated, params string[] expected)
    {
        using var document = Open(File(4));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0..2), Piece("2", 2..4)]);
        using var again = Saved(document);

        Stamper.Stamp(again, isSeparated ? Separated : Numbered, [Piece("9")]).Should().ContainSingle().Which.Pages.Should().Equal((PdfPageIndex)1, (PdfPageIndex)2, (PdfPageIndex)4, (PdfPageIndex)5);

        using var last = Saved(again);
        Texts(last).Select(text => text ?? "").Should().Equal(expected.Select(text => text.TrimEnd('|')));
    }

    /// <summary>The separator before it is no page it changes.</summary>
    [Fact]
    public void A_stamper_that_replaces_nothing_stamps_a_new_page_after_a_separator_it_leaves()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);
        again.Pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
        var keeping = new PdfStamper(options => options.RefuseReplacement());

        FluentActions.Invoking(() => keeping.Stamp(again, Separated, [Piece("2", 1)])).Should().Throw<InvalidOperationException>().WithMessage("The page at index 0 has a mark*");
        keeping.Stamp(again, Numbered, [Piece("2", 1)]).Should().ContainSingle().Which.Separator.Should().Be((PdfPageIndex)0);

        using var last = Saved(again);
        Texts(last).Should().Equal("1", "Exhibit 2|1/1", "Exhibit 1|1/1");
    }

    /// <summary>A tree that lists the separator twice, before two pieces, which no separator can be inserted in.</summary>
    [Fact]
    public void A_separator_listed_before_two_pieces_is_that_of_the_first()
    {
        using var document = Open(File(2));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 0), Piece("2", 1)]);
        using var saved = Saved(document);
        var kids = Enumerable.Range(0, 4).Select(page => saved.ReferenceTo(saved.Pages[(PdfPageIndex)page].Id!.Value)).ToArray();
        var tree = saved.Catalog!.GetDictionary(PdfName.Pages)!.Clone();
        tree.Set(PdfName.Kids, new PdfArray([kids[0], kids[1], kids[0], kids[3]]));
        saved.SetObject(((PdfReference)saved.Catalog!.GetRaw(PdfName.Pages)!).Id, tree);

        Stamper.Stamp(saved, Numbered, [Piece("1", 1), Piece("2", 3)]).Should().HaveCount(2);
    }

    [Fact]
    public void A_separator_says_how_many_pages_its_piece_has()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Plain.ToBuilder().InsertSeparators("{piece}: {piece-pages} pages").Build(), [Piece("1")]);

        using var saved = Saved(document);
        Texts(saved).First().Should().Be("1: 3 pages");
    }

    /// <summary>A kid that is no object of the file bears no mark, and stops no stamp on another.</summary>
    [Fact]
    public void A_page_the_file_does_not_hold_elsewhere_in_the_tree_stops_nothing()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R << /Type /Page /Parent 2 0 R >> 99 0 R] /Count 3 /MediaBox [0 0 400 300] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));

        Stamper.Stamp(document, Plain, [Piece("1", 0)]).Should().ContainSingle().Which.Pages.Should().Equal((PdfPageIndex)0);
    }

    /// <summary>A separator within a piece whose other page has no mark: clearing it would replace what the file has.</summary>
    [Fact]
    public void A_stamper_that_replaces_nothing_clears_no_separator()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);
        again.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);

        FluentActions.Invoking(() => new PdfStamper(options => options.RefuseReplacement()).Stamp(again, Numbered, [Piece("2", 0..2)])).Should().Throw<InvalidOperationException>().WithMessage("The page at index 1 has a mark*");
        Stamper.Stamp(again, Numbered, [Piece("2", 0..2)]).Should().ContainSingle().Which.Pages.Should().Equal((PdfPageIndex)0);

        using var last = Saved(again);
        Texts(last).Select(text => text ?? "").Should().Equal("Exhibit 2|1/1", "", "Exhibit 1|1/1");
    }

    /// <summary>A mark drawn over the exhibit's still is once the exhibit's is replaced.</summary>
    [Fact]
    public void An_exhibit_stamp_put_again_keeps_its_place_among_the_marks()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Plain, [Piece("1")]);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").KnownAs("copy").Build());
        using var again = Saved(document);
        _ = Stamper.Stamp(again, Plain, [Piece("2")]);

        using var last = Saved(again);
        MarksOf(last, 0).Select(mark => mark.Id).Should().Equal(Plain.Id, (PdfMarkId)"copy");
    }

    [Fact]
    public void A_page_the_stamp_says_nothing_on_is_not_changed()
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Plain, [Piece("1")]);

        document.Changes!.PageEdits.Keys.Should().Equal(10);
    }

    /// <summary>A separator whose object comes before its piece's, as where the piece's page was added after it.</summary>
    [Fact]
    public void A_separator_before_a_later_page_is_known_again()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);
        again.Pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
        _ = Stamper.Stamp(again, Separated, [Piece("2", 1)]);

        again.Pages[(PdfPageIndex)0].Id!.Value.Number.Should().BeLessThan(again.Pages[(PdfPageIndex)1].Id!.Value.Number);
        using var last = Saved(again);
        MarksOf(last, 0).Should().ContainSingle().Which.IsSeparator.Should().BeTrue();
    }

    [Fact]
    public void A_piece_of_separators_alone_has_no_page()
    {
        using var document = Open(File(1));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);

        FluentActions.Invoking(() => Stamper.Stamp(again, Separated, [Piece("1", 0)])).Should().Throw<ArgumentException>().WithMessage("Piece 1 has no page*");
        ShouldBeUntouched(again, 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_exhibit_stamp_is_found_and_removed_with_the_text_of_its_separators_whose_pages_stay(bool isSaved)
    {
        using var document = Open(File(3));
        _ = Stamper.Stamp(document, Separated, [Piece("1", 1..3)]);
        using var again = isSaved ? Saved(document) : null;
        var marked = again ?? document;

        var found = Stamper.Find(marked).Should().ContainSingle().Subject;
        (found.Id, string.Join(' ', found.Pages)).Should().Be((Separated.Id, "1 2 3"));
        Stamper.Remove(marked, Separated.Id).Should().Be(3);
        Stamper.Find(marked).Should().BeEmpty();

        using var last = Saved(marked);
        Texts(last).Should().Equal(null, null, null, null);

        // A blank page like another now.
        Stamper.Stamp(last, Separated, [Piece("1", 2..4)]).Should().ContainSingle().Which.Separator.Should().Be((PdfPageIndex)2);
        last.Pages.Count.Should().Be(5);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_stamper_that_replaces_nothing_refuses_a_piece_stamped_in_the_file(int page)
    {
        using var document = Open(File(2));
        _ = Stamper.Stamp(document, Separated, [Piece("1")]);
        using var again = Saved(document);

        FluentActions.Invoking(() => new PdfStamper(options => options.RefuseReplacement()).Stamp(again, Plain, [Piece("2", page)])).Should().Throw<InvalidOperationException>().WithMessage($"*known as*");
        ShouldBeUntouched(again, 3);
    }

    [Fact]
    public void Nothing_is_stamped_where_an_argument_is_missing()
    {
        using var document = Open(File(1));
        FluentActions.Invoking(() => Stamper.Stamp(null!, Plain, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Stamp(document, null!, [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Stamp(document, Plain, null!)).Should().Throw<ArgumentNullException>().WithParameterName("pieces");
        FluentActions.Invoking(() => Stamper.Stamp(document, Plain, [null!])).Should().Throw<ArgumentException>().WithParameterName("pieces");
        ShouldBeUntouched(document, 1);
    }

    private static void ShouldBeUntouched(PdfDocument document, int pages)
    {
        document.Changes.Should().BeNull();
        document.Pages.Count.Should().Be(pages);
    }

    private static PdfPiece Piece(string number) => new(PdfExhibitNumber.Create(number));

    private static PdfPiece Piece(string number, params PdfPageSelection pages) => new(PdfExhibitNumber.Create(number), pages);

    private static IEnumerable<string?> Texts(PdfDocument saved) => Enumerable.Range(0, saved.Pages.Count).Select(page =>
        saved.Pages[(PdfPageIndex)page].Dictionary.ContainsKey(PdfName.Contents) ? string.Join('|', Lines(saved, page).Select(line => line.Text)) : null);

    /// <summary>The lines of a page, from its top.</summary>
    private static List<ShownText> Lines(PdfDocument saved, int index)
    {
        var page = StampedPage.Of(saved, index);
        return [.. ShownText.Of(page.Suffix.Contains("/Artifact", StringComparison.Ordinal) ? page.Suffix : page.Prefix, page.Resources).OrderByDescending(line => line.Y)];
    }

    private static PageMarks.Mark[] MarksOf(PdfDocument saved, int index) =>
        new PageMarkReader(saved.Reader, _ => { }).Of(saved.Pages[(PdfPageIndex)index].Dictionary.GetRaw(PdfName.Contents))
            .Should().BeOfType<PageMarkReader.Ours>().Which.Marks.Marks;

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        var output = new MemoryStream();
        document.Save(output, new PdfSaveOptions { Mode = mode }).Report.IsEmpty.Should().BeTrue();
        return output.ToArray();
    }

    private static PdfDocument Saved(PdfDocument document) => Open(Bytes(document));

    private static byte[] File(int pages, string page = "", string catalog = "", string tree = "") => File([.. Enumerable.Range(10, pages)], page, catalog, tree);

    private static byte[] File(int[] kids, string page = "", string catalog = "", string tree = "")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(number => $"{number} 0 R"))}] /Count {kids.Length} /MediaBox [0 0 400 300] {tree} >>");

        foreach (var number in kids.Distinct())
        {
            _ = builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R {page} >>");
        }

        return builder.BuildClassic(1);
    }
}
