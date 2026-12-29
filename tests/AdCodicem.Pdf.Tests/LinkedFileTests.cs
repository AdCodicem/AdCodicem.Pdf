using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's matching of the file a link opens to the piece that answers to it (#1116).</summary>
public sealed class LinkedFileTests
{
    [Theory]
    [InlineData("piece.pdf", "piece.pdf")]
    [InlineData("Piece.PDF", "Piece.PDF")]
    [InlineData("../set/./a//piece.pdf", "../set/a/piece.pdf")]
    [InlineData("a/../../b/piece.pdf", "../b/piece.pdf")]
    [InlineData("../../piece.pdf", "../../piece.pdf")]
    [InlineData("C:\\set\\piece.pdf", "C:/set/piece.pdf")]
    [InlineData("/C/set/piece.pdf", "C/set/piece.pdf")]
    [InlineData("100%25.pdf", "100%25.pdf")]
    [InlineData("a#b.pdf", "a#b.pdf")]
    public void A_file_specification_names_a_path(string written, string path) =>
        string.Join('/', Specified(written)!.Path).Should().Be(path);

    [Theory]
    [InlineData("piece.docx")]
    [InlineData("piece.docx#page=2")]
    [InlineData("piece.pdf/")]
    [InlineData("piece.pdf/..")]
    [InlineData("")]
    public void A_file_that_is_no_pdf_is_no_piece(string written)
    {
        Specified(written).Should().BeNull();
        LinkedFile.OfUri(PdfString.FromText(written)).Should().BeNull();
    }

    [Theory]
    [InlineData("piece%20de%20proc%C3%A9dure.pdf", "piece de procédure.pdf")]
    [InlineData("./set/piece.pdf", "set/piece.pdf")]
    [InlineData("file:///set/piece.pdf", "set/piece.pdf")]
    [InlineData("FILE:/set/piece.pdf", "set/piece.pdf")]
    [InlineData("file://server/set/piece.pdf", "set/piece.pdf")]
    [InlineData("file:///C:/set/piece.pdf", "C:/set/piece.pdf")]
    [InlineData("C:\\set\\piece.pdf", "C:/set/piece.pdf")]
    [InlineData("set/a%2Fb.pdf", "set/a/b.pdf")]
    [InlineData("a b:c.pdf", "a b:c.pdf")]
    public void A_uri_of_a_file_names_its_path_unescaped(string uri, string path) =>
        string.Join('/', LinkedFile.OfUri(PdfString.FromText(uri))!.Path).Should().Be(path);

    [Theory]
    [InlineData("https://example.org/piece.pdf")]
    [InlineData("//example.org/piece.pdf")]
    [InlineData("piece.pdf?version=2")]
    [InlineData("mailto:piece.pdf")]
    [InlineData("print?file=piece.pdf")]
    public void A_uri_of_a_server_names_no_piece(string uri) => LinkedFile.OfUri(PdfString.FromText(uri)).Should().BeNull();

    [Fact]
    public void A_relative_uri_is_the_server_s_where_the_document_s_base_is()
    {
        LinkedFile.OfUri(PdfString.FromText("piece.pdf"), onServer: true).Should().BeNull();
        LinkedFile.OfUri(PdfString.FromText("file:///piece.pdf"), onServer: true).Should().NotBeNull();
    }

    [Theory]
    [InlineData("page=3", 3, null)]
    [InlineData("nameddest=article-7", null, "article-7")]
    [InlineData("NamedDest=l%27article&PAGE=2", 2, "l'article")]
    [InlineData("page=2&page=5", 5, null)]
    [InlineData("page=2&page=x", 2, null)]
    [InlineData("page=0", null, null)]
    [InlineData("page=-1", null, null)]
    [InlineData("page=99999999999", null, null)]
    [InlineData("nameddest=", null, null)]
    [InlineData("zoom=50&toolbar=0", null, null)]
    [InlineData("article-7", null, "article-7")]
    [InlineData("", null, null)]
    public void Open_parameters_name_a_page_and_a_destination(string parameters, int? page, string? name)
    {
        var expected = (page, name);

        foreach (var file in new[] { LinkedFile.OfUri(PdfString.FromText($"piece.pdf#{parameters}"))!, Specified($"piece.pdf#{parameters}")! })
        {
            file.Path.Should().Equal("piece.pdf");
            (file.Opens.Page?.Value + 1, file.Opens.NamedDestination).Should().Be(expected);
        }
    }

    [Theory]
    [InlineData("<< /UF (u.pdf) /F (f.pdf) >>", "u.pdf")]
    [InlineData("<< /UF () /F (f.pdf) /DOS (d.pdf) >>", "f.pdf")]
    [InlineData("<< /Unix (x.pdf) /Mac (m.pdf) /DOS (d.pdf) >>", "d.pdf")]
    [InlineData("<< /Unix (x.pdf) /Mac (m.pdf) >>", "m.pdf")]
    [InlineData("<< /Unix (x.pdf) >>", "x.pdf")]
    [InlineData("<< /FS null /F (f.pdf) >>", "f.pdf")]
    [InlineData("<< /FS /URL /F (a%20b.pdf) >>", "a b.pdf")]
    [InlineData("<< /FS /URL /F (https://example.org/a.pdf) >>", null)]
    [InlineData("<< /FS /URL >>", null)]
    [InlineData("<< /FS /Other /F (f.pdf) >>", null)]
    [InlineData("<< /UF 3 >>", null)]
    [InlineData("[(f.pdf)]", null)]
    public void A_specification_names_its_file_by_the_first_key_it_holds(string specification, string? name)
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Held {specification} >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1));

        var file = LinkedFile.OfSpecification(document.Catalog!.Get(PdfName.Get("Held")));

        (file is null ? null : string.Join('/', file.Path)).Should().Be(name);
    }

    [Fact]
    public void A_name_no_system_has_is_no_part_s_and_is_told_cut()
    {
        var longest = new string('a', LinkedFile.MaxSegment - 4) + ".pdf";

        Specified("x/" + longest)!.Should().Match<LinkedFile>(file => file.Name == longest && !file.IsTooLong);
        Specified("x/a" + longest)!.Should().Match<LinkedFile>(file => file.Name!.Length == LinkedFile.MaxSegment && file.IsTooLong);
        LinkedFile.OfEmbedded(PdfString.FromText("a" + longest)).IsTooLong.Should().BeTrue();
        LinkedFile.OfEmbedded(PdfString.FromText("")).Name.Should().BeNull();
        LinkedFile.OfEmbedded(PdfString.FromText("//")).Name.Should().BeNull();

        foreach (var relativePaths in new[] { false, true })
        {
            var names = new PieceNames(relativePaths);
            names.Add(longest, 0);

            names.Find(Specified(longest)!, names.FoldersOf([])).Should().Be(0);
            names.Find(Specified("a" + longest)!, names.FoldersOf([])).Should().BeNull();
            names.Find(LinkedFile.Unnamed, names.FoldersOf([])).Should().BeNull();

            names.Add(("a" + longest)[..LinkedFile.MaxSegment], 1);
            names.Find(Specified("a" + longest)!, names.FoldersOf([])).Should().BeNull("a name is cut to be told, not to be compared");
        }

        LinkedFile.Segments($"x/{longest}/b.pdf").Should().HaveCount(3);
        LinkedFile.Segments($"x/a{longest}/b.pdf").Should().BeEmpty();
    }

    [Theory]
    [InlineData("a", "a")]
    [InlineData("a/b\\c", "a_b_c")]
    [InlineData(".", "_")]
    [InlineData("..", "_")]
    public void A_portfolio_s_folder_is_one_segment(string title, string folder) => new OutlineGroup(title, null).Folder.Should().Be(folder);

    [Fact]
    public void A_name_longer_than_any_file_s_is_not_copied()
    {
        var longest = new string('a', LinkedFile.MaxSegment);

        new OutlineGroup(longest, null).Folder.Should().Be(longest);
        new OutlineGroup("/" + longest, null).Folder.Should().BeNull();
        LinkedFile.FileNameOf("x/" + longest).Should().Be(longest);
        LinkedFile.FileNameOf("x/a" + longest).Should().BeNull();
    }

    [Fact]
    public void Names_above_the_first_folder_are_told_from_those_in_it()
    {
        var names = new PieceNames(relativePaths: true);
        names.Add("../../a.pdf", 0);
        names.Add("a.pdf", 1);

        names.Find(Specified("../../a.pdf")!, names.FoldersOf([])).Should().Be(0);
        names.Find(Specified("a.pdf")!, names.FoldersOf([])).Should().Be(1);
    }

    [Fact]
    public void A_path_no_system_opens_is_compared_by_its_name_alone()
    {
        var path = string.Concat(Enumerable.Repeat("a/", (LinkedFile.MaxPath - 9) / 2)) + "piece.pdf";
        path = path.PadLeft(LinkedFile.MaxPath, 'b');

        LinkedFile.Segments(path).Should().NotBeEmpty();
        LinkedFile.Segments("b" + path).Should().BeEmpty();
        Found(false, "b" + path).Should().Be(0);
        Found(true, "b" + path).Should().BeNull();
    }

    [Theory]
    [InlineData("b.pdf#search=a/b&nameddest=a%2Fb", "a%2Fb")]
    [InlineData("b.pdf#nameddest=a/b&NAMEDDEST=a%2Fb&nameddest=", "a%2Fb")]
    [InlineData("b.pdf#nameddest=a%2Fb&ef=c.pdf&nameddest=c", "a%2Fb")]
    [InlineData("b.pdf#a%2Fb", "a%2Fb")]
    [InlineData("b.pdf#page=2", null)]
    [InlineData("b.pdf", null)]
    public void The_name_of_a_destination_is_kept_as_written(string address, string? name) =>
        LinkedFile.OfUri(PdfString.FromText(address))!.WrittenName.Should().Be(name);

    [Theory]
    [InlineData("\uFFFE.pdf")]
    [InlineData("a\uD800.pdf")]
    public void A_name_unicode_has_no_composed_form_of_stays_as_it_is(string name) => LinkedFile.Segments(name).Should().Equal(name);

    [Fact]
    public void Marks_are_composed_up_to_the_longest_run_a_text_has()
    {
        var most = "e" + new string('\u0301', 15) + new string('\u0323', 15);
        var more = most + "\u0323";

        LinkedFile.Segments(most).Should().Equal(most.Normalize());
        LinkedFile.Segments(most + "e" + most).Should().Equal((most + "e" + most).Normalize());
        LinkedFile.Segments(more).Should().Equal(more);
    }

    [Theory]
    [InlineData("PIECE.pdf", 0)]
    [InlineData("elsewhere/piece.PDF", 0)]
    [InlineData("proce\u0301dure.pdf", 1)]
    [InlineData("given.pdf", 1)]
    [InlineData("twice.pdf", PieceNames.Ambiguous)]
    [InlineData("lacking.pdf", null)]
    public void A_file_is_the_part_that_answers_to_its_name(string file, int? part)
    {
        var names = Names(relativePaths: false);

        names.Find(Specified(file)!, names.FoldersOf([])).Should().Be(part);
    }

    [Theory]
    [InlineData("set/Piece.pdf", 0)]
    [InlineData("./set/x/../piece.pdf", 0)]
    [InlineData("piece.pdf", 9)]
    [InlineData("elsewhere/piece.pdf", null)]
    [InlineData("../set/piece.pdf", null)]
    public void Compared_by_path_a_file_is_the_part_whose_path_is_the_same(string file, int? part) =>
        Found(true, file).Should().Be(part);

    [Theory]
    [InlineData("../set/piece.pdf", 0, "other/a.pdf")]
    [InlineData("piece.pdf", 0, "set/a.pdf")]
    [InlineData("piece.pdf", 9, "a.pdf")]
    [InlineData("piece.pdf", 0, "C:\\elsewhere\\a.pdf", "set/a.pdf")]
    [InlineData("piece.pdf", PieceNames.Ambiguous, "set/a.pdf", "a.pdf")]
    [InlineData("piece.pdf", null, "other/a.pdf")]
    [InlineData("piece.pdf", null, "/scans/1.pdf", "other/a.pdf")]
    [InlineData("set/piece.pdf", 0, "/scans/1.pdf", "a.pdf")]
    [InlineData("/set/piece.pdf", 0, "other/a.pdf")]
    public void Compared_by_path_a_relative_one_is_followed_from_the_folder_of_the_part_that_holds_it(string file, int? part, params string[] holder) =>
        Found(true, file, holder).Should().Be(part);

    [Theory]
    [InlineData("file:///x/pi%C3%A8ce.pdf#page=2", "pièce.pdf")]
    [InlineData("file://piece.pdf", "piece.pdf")]
    [InlineData("file:///x/pi\u00E8ce.pdf", "pi\u00E8ce.pdf")]
    [InlineData("Disk:Folder/piece.pdf", "piece.pdf")]
    [InlineData("a%20b.pdf", "a%20b.pdf")]
    public void An_address_written_for_a_path_is_read_as_one(string file, string name) =>
        Specified(file)!.Path[^1].Should().Be(name);

    [Fact]
    public void An_address_of_a_server_written_for_a_path_names_no_piece() => Specified("http://example.org/piece.pdf").Should().BeNull();

    [Fact]
    public void A_name_that_holds_half_a_character_is_compared_as_it_is()
    {
        var names = new PieceNames(relativePaths: false);

        names.Add("\uD800.pdf", 3);

        names.Find(new LinkedFile("\uD800.pdf", PdfOpenParameters.None), names.FoldersOf([])).Should().Be(3);
    }

    /// <summary>A portfolio gives its members' names: what they weigh is not paid again for each link.</summary>
    [Fact]
    public void A_relative_path_costs_its_own_length_whatever_the_names_it_is_followed_from()
    {
        var folder = string.Concat(Enumerable.Repeat("a/", 2_000));

        // Each measure has names and a file of its own: what a first search would keep for the next is counted.
        var allocated = Allocations.Least(
            () =>
            {
                var names = new PieceNames(relativePaths: true);
                names.Add(folder + "one.pdf", 0);
                names.Add(folder + "x.pdf", 1);
                return (Names: names, Holder: names.FoldersOf([folder + "one.pdf"]), File: Specified("../a/x.pdf")!);
            },
            static given => given.Names.Find(given.File, given.Holder),
            out _,
            out var found);

        allocated.Should().BeLessThan(2_000);
        found.Should().Be(1);
    }

    [Theory]
    [InlineData("only.pdf", 1)]
    [InlineData("a.pdf", PieceNames.Ambiguous)]
    public void The_name_a_file_is_embedded_under_is_compared_without_its_folder(string name, int part)
    {
        var names = new PieceNames(relativePaths: true);
        names.Add("one/a.pdf", 0);
        names.Add("two/a.pdf", 1);
        names.Add("two/only.pdf", 1);

        names.Find(LinkedFile.OfEmbedded(PdfString.FromText(name)), names.FoldersOf(["one/a.pdf"])).Should().Be(part);
    }

    [Fact]
    public void A_file_left_outside_takes_its_name_from_no_part_but_in_its_folder()
    {
        var beta = new OutlineGroup("Be/ta", new OutlineGroup("..", null));
        var deep = new OutlineGroup("x", new OutlineGroup(new string('n', LinkedFile.MaxSegment + 1), null));
        var names = new PieceNames(relativePaths: true);
        names.Add("one/a.pdf", 0);
        names.Add("_/Be_ta/b.pdf", 1);
        names.AddOutside("a.pdf", beta);
        names.AddOutside("b.pdf", beta);
        names.AddOutside("c.pdf", deep);
        names.AddOutside("d.pdf", null);
        names.AddOutside("", beta);
        names.AddOutside(new string('n', LinkedFile.MaxSegment + 1), beta);

        Found("one/a.pdf").Should().Be(0);
        Found("_/Be_ta/a.pdf").Should().BeNull();
        Found("_/Be_ta/b.pdf").Should().Be(PieceNames.Ambiguous);
        Found("x/c.pdf").Should().BeNull();
        Found("d.pdf").Should().BeNull();
        names.Find(LinkedFile.OfEmbedded(PdfString.FromText("a.pdf")), []).Should().Be(PieceNames.Ambiguous);
        names.Find(LinkedFile.OfEmbedded(PdfString.FromText("c.pdf")), []).Should().BeNull();

        int? Found(string file) => names.Find(Specified(file)!, names.FoldersOf([]));
    }

    [Theory]
    [InlineData("a/b\\c.pdf", "c.pdf")]
    [InlineData("c.pdf/", "c.pdf")]
    [InlineData(" ", null)]
    [InlineData("a/", "a")]
    [InlineData("/", null)]
    public void The_name_of_a_file_is_the_last_segment_of_its_path(string path, string? name) => LinkedFile.FileNameOf(path).Should().Be(name);

    /// <summary>The part <paramref name="file"/> is, linked to from one that answers to <paramref name="holder"/>.</summary>
    private static int? Found(bool relativePaths, string file, params string[] holder)
    {
        var names = Names(relativePaths);

        foreach (var name in holder)
        {
            names.Add(name, 7);
        }

        return names.Find(Specified(file)!, names.FoldersOf(holder));
    }

    private static PieceNames Names(bool relativePaths)
    {
        var names = new PieceNames(relativePaths);
        names.Add("set/piece.pdf", 0);
        names.Add("piece.pdf", relativePaths ? 9 : 0);
        names.Add("set/piece.pdf", 0);
        names.Add("proc\u00E9dure.pdf", 1);
        names.Add("given.pdf", 1);
        names.Add("twice.pdf", 0);
        names.Add("twice.pdf", 1);
        names.Add("twice.pdf", 0);
        names.Add("", 2);
        return names;
    }

    private static LinkedFile? Specified(string path) => LinkedFile.OfSpecification(PdfString.FromText(path));
}
