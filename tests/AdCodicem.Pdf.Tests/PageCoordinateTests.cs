using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M09's slice 10, what lies on a page whose geometry changed: each key of an annotation, each kind of destination and each owner of one,
/// an article's beads and the logical structure's bounding boxes move with it.
/// </summary>
public class PageCoordinateTests
{
    /// <summary>Twice as large, and 10 to the right.</summary>
    private static readonly PageMatrix Larger = new(2, 0, 0, 2, 10, 0);

    /// <summary>A quarter clockwise, as a page 100 wide is turned: (x, y) goes to (y, 100 - x).</summary>
    private static readonly PageMatrix Turned = new(0, -1, 1, 0, 0, 100);

    // ---- Annotations ----

    [Theory]
    [InlineData("/Rect [10 20 30 40]", "/Rect [30 40 70 80]", "/Rect [20 70 40 90]")]
    [InlineData("/Rect [30 40 10 20]", "/Rect [30 40 70 80]", "/Rect [20 70 40 90]")]
    [InlineData("/QuadPoints [1 2 3 4 5 6 7 8]", "/QuadPoints [12 4 16 8 20 12 24 16]", "/QuadPoints [2 99 4 97 6 95 8 93]")]
    [InlineData("/Vertices [1 2 3 4]", "/Vertices [12 4 16 8]", "/Vertices [2 99 4 97]")]
    [InlineData("/L [1 2 3 4]", "/L [12 4 16 8]", "/L [2 99 4 97]")]
    [InlineData("/CL [1 2 3 4 5 6]", "/CL [12 4 16 8 20 12]", "/CL [2 99 4 97 6 95]")]
    [InlineData("/InkList [[1 2] [3 4]]", "/InkList [[12 4] [16 8]]", "/InkList [[2 99] [4 97]]")]
    [InlineData("/Path [[1 2] [1 2 3 4 5 6]]", "/Path [[12 4] [12 4 16 8 20 12]]", "/Path [[2 99] [2 99 4 97 6 95]]")]
    [InlineData("/RD [1 2 3 4]", "/RD [2 4 6 8]", "/RD [4 1 2 3]")]
    [InlineData("/Border [1 2 3 [4 5]]", "/Border [2 4 6 [8 10]]", "/Border [1 2 3 [4 5]]")]
    [InlineData("/BS << /W 2 /S /D /D [3 1] >>", "/BS << /W 4 /S /D /D [6 2] >>", "/BS << /W 2 /S /D /D [3 1] >>")]
    [InlineData("/BS << /S /S >>", "/BS << /S /S /W 2 >>", "/BS << /S /S >>")]
    [InlineData("/LL 5 /LLE 6 /LLO 7", "/LL 10 /LLE 12 /LLO 14", "/LL 5 /LLE 6 /LLO 7")]
    [InlineData("/CO [1 2]", "/CO [2 4]", "/CO [1 2]")]
    public void Each_key_of_an_annotation_moves_with_its_page(string entries, string larger, string turned)
    {
        Annotation(entries, Larger).Should().Be(larger);
        Annotation(entries, Turned).Should().Be(turned);
    }

    [Theory]
    [InlineData("/Rect [1 2 3]")]
    [InlineData("/Rect [1 2 3 /A]")]
    [InlineData("/Rect 5")]
    [InlineData("/QuadPoints [1 2 3]")]
    [InlineData("/QuadPoints []")]
    [InlineData("/InkList 5")]
    [InlineData("/RD [1]")]
    [InlineData("/RD [1 2 3 /A]")]
    [InlineData("/Border /None")]
    [InlineData("/BS 5")]
    [InlineData("/Subtype /Link /Rect 5")]
    public void What_is_no_coordinate_stays_as_it_is(string entries) => Annotation(entries, Larger).Should().Be(entries);

    [Fact]
    public void A_list_keeps_what_of_it_is_no_coordinate()
    {
        Annotation("/InkList [[1 2] [3] 4]", Larger).Should().Be("/InkList [[12 4] [3] 4]");
        Annotation("/Border [1 /A 3 [/B]]", Larger).Should().Be("/Border [2 /A 6 [/B]]");
    }

    [Theory]
    [InlineData(-1, 0, 0, -1, "/RD [3 4 1 2]")]
    [InlineData(0, 1, -1, 0, "/RD [2 3 4 1]")]
    public void The_distances_to_a_rectangles_sides_follow_the_sides(double a, double b, double c, double d, string expected) =>
        Annotation("/RD [1 2 3 4]", new PageMatrix(a, b, c, d, 0, 0)).Should().Be(expected);

    [Fact]
    public void A_coordinate_no_reader_holds_is_written_as_the_largest_one_does()
    {
        var far = "1" + new string('0', 300);

        Annotation($"/Rect [0 0 {far} 1]", Larger).Should().Be($"/Rect [10 0 {((double)float.MaxValue).ToString(System.Globalization.CultureInfo.InvariantCulture)} 2]");
    }

    [Fact]
    public void An_annotation_two_pages_list_moves_once_and_with_the_page_that_moves()
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 6 0 R] >>",
            "[6 0 R]",
            "<< /Subtype /Square /Rect [1 1 2 2] >>");

        Move(document, Larger, page: 4);

        Text(document, 6).Should().Contain("/Rect [12 2 14 4]");
    }

    [Theory]
    [InlineData("/Subtype /Line /Measure << /Subtype /RL >>", 1, 1)]
    [InlineData("/Subtype /3D", 1, 0)]
    [InlineData("/Subtype /Widget", 1, 0)]
    [InlineData("/Subtype /Square", 0, 0)]
    public void What_is_not_moved_is_reported_with_its_annotation(string entries, int whenLarger, int whenTurned)
    {
        foreach (var (matrix, count) in new[] { (Larger, whenLarger), (Turned, whenTurned) })
        {
            using var document = Open(
                Catalog("/AcroForm << /NeedAppearances true >>"),
                Node,
                "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
                $"<< {entries} /Rect [1 1 2 2] >>");

            Move(document, matrix);

            Report(document).Should().HaveCount(count).And.OnlyContain(entry =>
                entry.Code == PdfOperationCode.AnnotationNotTransformed && entry.PageIndex == PdfPageIndex.Create(0) && entry.ObjectId == new PdfObjectId(4));
        }
    }

    [Theory]
    [InlineData("/Subtype /FreeText /Contents (x)", true)]
    [InlineData("/Subtype /FreeText /RC (x)", true)]
    [InlineData("/Subtype /FreeText /Contents (x) /AP << /D 5 0 R >>", true)]
    [InlineData("/Subtype /FreeText /Contents (x) /AP << /N 9 0 R >>", true)]
    [InlineData("/Subtype /FreeText /Contents (x) /AP << /N 5 0 R >>", false)]
    [InlineData("/Subtype /FreeText /Contents ()", false)]
    [InlineData("/Subtype /FreeText /Contents (x) /F 4", true)]
    [InlineData("/Subtype /FreeText /Contents (x) /F 6", false)]
    [InlineData("/Subtype /FreeText /Contents (x) /F 32", false)]
    [InlineData("/Subtype /Square /Contents (x)", false)]
    [InlineData("/Subtype /Widget /FT /Tx /V (x)", true)]
    [InlineData("/Subtype /Widget /FT /Tx /V (x) /AP << /N 5 0 R >>", false)]
    [InlineData("/Subtype /Widget /FT /Btn /V /On /AP << /N << /On 5 0 R >> >>", false)]
    [InlineData("/Subtype /Widget /FT /Btn /Ff 65536 /MK << /CA (x) >>", true)]
    [InlineData("/Subtype /Widget /FT /Btn /Ff 65536 /MK << /CA (x) >> /AP << /N << /On 5 0 R >> >>", false)]
    [InlineData("/Subtype /Widget /FT /Tx", false)]
    public void Text_a_viewer_draws_for_want_of_an_appearance_is_reported_where_the_page_is_scaled(string entries, bool expected)
    {
        foreach (var (matrix, reported) in new[] { (Larger, expected), (Turned, false) })
        {
            using var document = Appearing($"{entries} /DA (/F 9 Tf) /Rect [1 1 2 2]");

            Move(document, matrix);

            Report(document).Should().HaveCount(reported ? 1 : 0).And.OnlyContain(entry =>
                entry.Code == PdfOperationCode.AnnotationNotTransformed && entry.PageIndex == PdfPageIndex.Create(0) && entry.ObjectId == new PdfObjectId(4) &&
                entry.Message.Contains("no appearance", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("[7 0 R 6 0 R 6 0 R]", "[6 0 R 7 0 R]", "this annotation", 7)]
    [InlineData("[6 0 R]", "[6 0 R]", "this annotation", 6)]
    [InlineData("5 0 R", "[6 0 R]", "this annotation", 6)]
    [InlineData("5 0 R", "5 0 R", "list of annotations", null)]
    [InlineData("8 0 R", "8 0 R", null, null)]
    [InlineData("[9 0 R]", "[9 0 R]", null, null)]
    [InlineData("[9 0 R 6 0 R]", "[9 0 R 6 0 R]", "this annotation", 6)]
    [InlineData("[6 0 R]", "[7 0 R]", null, null)]
    [InlineData("[<< /Rect [1 1 2 2] >>]", "[<< /Rect [1 1 2 2] >>]", null, null)]
    public void What_pages_that_do_not_move_alike_share_is_reported_for_the_one_it_does_not_follow(string first, string second, string? told, int? annotation)
    {
        // The second page moves, or both do; what they share goes with the last of those that move.
        foreach (var (matrix, other) in new (PageMatrix, PageMatrix?)[] { (Larger, null), (Larger, Turned) })
        {
            using var document = Sharing(first, second);
            Move(document, matrix, other);
            var report = Report(document);

            if (told is null)
            {
                report.Should().BeEmpty();
                continue;
            }

            var entry = report.Should().ContainSingle().Which;
            (entry.Code, entry.PageIndex, entry.ObjectId).Should().Be(
                (PdfOperationCode.AnnotationNotTransformed, PdfPageIndex.Create(0), annotation is { } number ? new PdfObjectId(number) : default(PdfObjectId?)));
            entry.Message.Should().Contain(told);
        }

        using var alike = Sharing(first, second);
        Move(alike, Larger, Larger);
        Report(alike).Should().BeEmpty("what moves alike lies where each page puts it");

        static PdfDocument Sharing(string first, string second) => Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots {first} >>",
            $"<< /Type /Page /Parent 2 0 R /Annots {second} >>",
            "[6 0 R]",
            "<< /Subtype /Square /Rect [1 1 2 2] >>",
            "<< /Subtype /Square /Rect [3 3 4 4] >>",
            "[]");

        static void Move(PdfDocument document, PageMatrix second, PageMatrix? first)
        {
            var moves = new Dictionary<PdfObjectId, PageMove>();

            if (first is { } matrix)
            {
                moves.Add(new PdfObjectId(3), new(0, matrix));
            }

            moves.Add(new PdfObjectId(4), new(1, second));
            new PageCoordinateMover(document, document.Pages.Listed(), moves).Move();
        }
    }

    [Theory]
    [InlineData("[1 1 1 2]")]
    [InlineData("[1 1 2 1]")]
    [InlineData("5")]
    public void Text_with_no_room_to_be_drawn_in_is_not_reported(string rectangle)
    {
        using var document = Appearing($"/Subtype /FreeText /Contents (x) /Rect {rectangle}");

        Move(document, Larger);

        Report(document).Should().BeEmpty();
    }

    [Fact]
    public void What_is_left_on_a_page_is_reported_once_however_many_changes_leave_it()
    {
        const int Pages = 6;
        var kids = string.Join(' ', Enumerable.Range(4, Pages).Select(id => $"{id} 0 R"));
        using var document = Open([
            Catalog(),
            $"<< /Type /Pages /Kids [{kids}] /Count {Pages} /MediaBox [0 0 100 100] >>",
            "<< /Subtype /Square /Rect [1 1 2 2] >>",
            .. Enumerable.Repeat("<< /Type /Page /Parent 2 0 R /Annots [3 0 R] >>", Pages)]);

        for (var index = 0; index < Pages; index++)
        {
            var before = document.MarkChanges();
            Change(index);
            document.RestoreChanges(before);
            Change(index);
        }

        Report(document).Should().OnlyHaveUniqueItems().And.HaveCount(Pages, "an edit taken back takes what it reported with it");

        void Change(int index) => new PageCoordinateMover(
            document,
            document.Pages.Listed(),
            new() { [new PdfObjectId(index + 4)] = new(index, Larger) }).Move();
    }

    [Fact]
    public void Several_pages_that_stay_may_share_what_no_page_moves()
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /Subtype /Square /Rect [1 1 2 2] >>");

        Move(document, Larger);

        Report(document).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /CTM [1 0 0 1 0 0] >>")]
    [InlineData("[<< /CTM [1 0 0 1 0 0] >>]")]
    public void A_pages_geographic_registration_is_reported(string registration)
    {
        using var document = Open(Catalog(), Node, $"<< /Type /Page /Parent 2 0 R /LGIDict {registration} >>");

        Move(document, Larger);

        Report(document).Should().ContainSingle().Which.Message.Should().Contain("registration");
    }

    [Fact]
    public void A_pages_viewports_are_reported()
    {
        using var document = Open(Catalog(), Node, "<< /Type /Page /Parent 2 0 R /VP [<< /BBox [0 0 10 10] >>] >>");

        Move(document, Larger);

        Report(document).Should().ContainSingle().Which.Message.Should().Contain("viewports");
    }

    // ---- Annotations on a page that turns ----

    [Theory]
    [InlineData("", "/Matrix [0 -1 1 0 0 0]")]
    [InlineData("/Matrix [0 1 -1 0 10 0]", "/Matrix [1 0 0 1 0 -10]")]
    [InlineData("/Matrix [1 0 0]", "/Matrix [0 -1 1 0 0 0]")]
    public void An_appearance_turns_with_its_annotation_in_a_copy(string entries, string expected)
    {
        using var document = Appearing("/AP << /N 5 0 R >>", entries);

        Move(document, Turned);

        var copy = Of(document, 4).GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N"))!;
        Text(copy.Dictionary).Should().Contain(expected).And.Contain("/BBox [0 0 10 10]");
        copy.GetRawBytes().ToArray().Should().Equal("0 g"u8.ToArray());
        document.Changes!.TryGet(5, out _).Should().BeFalse("the one it was is another annotation's, perhaps");
        Report(document).Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1, 0, 0, -1, "/Matrix [-1 0 0 -1 0 0]")]
    [InlineData(0, 1, -1, 0, "/Matrix [0 1 -1 0 0 0]")]
    public void Each_state_of_each_appearance_turns(double a, double b, double c, double d, string expected)
    {
        using var document = Appearing("/AP << /N << /On 5 0 R /Off 6 0 R /Bad 3 >> /D 5 0 R /R 7 >>");

        Move(document, new PageMatrix(a, b, c, d, 0, 0));

        var appearances = Of(document, 4).GetDictionary(PdfName.Get("AP"));
        var states = appearances.GetDictionary(PdfName.Get("N"));
        Text(states.GetStream(PdfName.Get("On"))!.Dictionary).Should().Contain(expected);
        states.GetRaw(PdfName.Get("On")).AsStream().Should().BeSameAs(appearances.GetStream(PdfName.Get("D")), "one copy serves both");
        ((PdfReference)states.GetRaw(PdfName.Get("Off"))!).Id.Number.Should().Be(6, "object 6 is no appearance");
        states.GetInteger(PdfName.Get("Bad")).Should().Be(3);
        appearances.GetInteger(PdfName.Get("R")).Should().Be(7);
    }

    [Theory]
    [InlineData("/Subtype /Widget /MK << /R 90 /CA (x) >>", "/MK << /R 0 /CA (x) >>")]
    [InlineData("/Subtype /Widget /MK << /R 0 >>", "/MK << /R 270 >>")]
    [InlineData("/Subtype /Widget /MK << /R -90 >>", "/MK << /R 180 >>")]
    [InlineData("/Subtype /Widget", "/MK << /R 270 >>")]
    [InlineData("/Subtype /Screen /MK << /CA (x) >>", "/MK << /CA (x) /R 270 >>")]
    [InlineData("/Subtype /Square", "/Square /Rect")]
    [InlineData("/Subtype /Square /AP 5", "/Square /AP 5")]
    public void A_field_says_how_it_is_turned(string entries, string expected)
    {
        Annotation($"{entries} /Rect [1 1 2 2]", Turned).Should().Contain(expected);
        Annotation($"{entries} /Rect [1 1 2 2]", Larger).Should().StartWith(entries, "a page that does not turn leaves it");
    }

    [Theory]
    [InlineData("/F 16")]
    [InlineData("/Subtype /Text")]
    [InlineData("/Subtype /Text /F 28")]
    public void An_annotation_that_stays_upright_hangs_from_its_upper_left_corner(string entries)
    {
        using var document = Appearing($"{entries} /Rect [10 20 30 50] /QuadPoints [10 20 30 50] /AP << /N 5 0 R >>");

        Move(document, Turned);

        // The upper left corner, (10, 50), goes to (50, 90): 20 wide and 30 high from there.
        Text(document, 4).Should().Contain("/Rect [50 60 70 90]").And.Contain("/QuadPoints [50 60 70 90]").And.Contain("/N 5 0 R");
    }

    [Theory]
    [InlineData("/F 16")]
    [InlineData("/F 28")]
    [InlineData("")]
    public void A_link_turns_with_its_text_whatever_its_flags(string flags)
    {
        using var document = Appearing($"/Subtype /Link {flags} /Rect [10 20 30 50] /QuadPoints [10 20 30 50] /AP << /N 5 0 R >>");

        Move(document, Turned);

        Text(document, 4).Should().Contain("/Rect [20 70 50 90]").And.Contain("/QuadPoints [20 90 50 70]").And.NotContain("/N 5 0 R");
    }

    [Fact]
    public void An_appearance_shared_with_an_annotation_that_does_not_turn_is_reported()
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /AP << /N 5 0 R >> >> << /AP << /N 5 0 R >> >>] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /AP << /N 5 0 R >> >>] >>",
            Appearance());

        Move(document, Turned);

        Report(document).Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.AppearanceCopied && entry.PageIndex == PdfPageIndex.Create(0) && entry.ObjectId == new PdfObjectId(5));
    }

    // ---- What is shared ----

    [Fact]
    public void What_annotations_share_stays_shared()
    {
        using var document = Open(
            Catalog(),
            Node,
            "<< /Type /Page /Parent 2 0 R /Annots [<< /QuadPoints 4 0 R /InkList [4 0 R 4 0 R] /BS 5 0 R /AP 6 0 R /MK 7 0 R >> << /QuadPoints 4 0 R /BS 5 0 R /AP 6 0 R /MK 7 0 R >>] >>",
            "[1 2 3 4]",
            "<< /W 1 /D 8 0 R >>",
            "<< /N 9 0 R >>",
            "<< /R 0 >>",
            "[3 1]",
            "<< /On 10 0 R /Off 10 0 R >>",
            Appearance());

        Move(document, Turned.Then(PageMatrix.Scaling(2)));

        var annotations = Of(document, 3).GetArray(PdfName.Annots)!;
        var (first, second) = ((PdfDictionary)annotations[0], (PdfDictionary)annotations[1]);

        foreach (var key in (string[])["QuadPoints", "BS", "AP", "MK"])
        {
            var shared = first.GetRaw(PdfName.Get(key)).Should().BeOfType<PdfReference>().Subject;
            ((PdfReference)second.GetRaw(PdfName.Get(key))!).Id.Should().Be(shared.Id, "{0} is written once", key);
        }

        // The page, the points, the style, its dashes, the appearances, those of the states, the one they share and the characteristics.
        document.Changes!.Count.Should().Be(8);
    }

    [Fact]
    public void What_owners_that_move_apart_share_is_written_again_up_to_a_limit()
    {
        using var document = Apart(limit: 24);
        Move(document, Turned);
        Text(Of(document, 3)).Should().NotContain("/QuadPoints 4 0 R");

        // The first annotation writes the four numbers for the first time; the next two, which stay upright, once each, in an object that counts for eight.
        using var refused = Apart(limit: 23);
        var move = () => Move(refused, Turned);

        var thrown = move.Should().Throw<PdfLimitExceededException>().Which;
        thrown.Code.Should().Be(PdfDiagnosticCode.LimitGeometryCopies);
        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxGeometryCopies));
        thrown.Message.Should().Be(
            "The pages' new geometry writes again more than 23 values that annotations or pages share without moving alike. Raise PdfReaderLimits.MaxGeometryCopies to read past it.");

        using var unbounded = Apart(limit: int.MaxValue);
        Move(unbounded, Turned);
        unbounded.Changes.Should().NotBeNull();
    }

    [Theory]
    [InlineData("/Annots [<< /QuadPoints 5 0 R >>]", "[1 2 3 4]", 12)]
    [InlineData("/Annots [<< /InkList 5 0 R >>]", "[[1 2] [3 4]]", 32)]
    [InlineData("/Annots [<< /Border 5 0 R >>]", "[1 2 3 [4 5]]", 23)]
    [InlineData("/Annots [<< /BS 5 0 R >>]", "<< /W 1 /D [3 1] >>", 21)]
    [InlineData("/Annots [<< /MK 5 0 R >>]", "<< /R 0 /CA (x) >>", 10)]
    [InlineData("/Annots [<< /MK 5 0 R >>]", "<< /R 0 /CA (LONG) >>", 12)]
    [InlineData("/Annots [<< /AP 5 0 R >>]", "<< /N << /On 6 0 R /Off 6 0 R >> /D 6 0 R >>", 58)]
    [InlineData("/Resources 5 0 R", "<< /Font 9 /Properties << /P << /Type /Pagination /BBox [1 2 3 4] >> /Q 7 >> >>", 78)]
    [InlineData("/Resources 5 0 R", "<< /Font 9 /Pattern << /P << /PatternType 2 >> /Q << /PatternType 2 >> >> >>", 83)]
    public void Each_value_pages_that_move_apart_share_counts_each_time_it_is_copied(string page, string shared, int values)
    {
        using var document = Two(values);
        var move = () => MoveApart(document);
        move.Should().NotThrow();

        using var refused = Two(values - 1);
        var past = () => MoveApart(refused);
        past.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxGeometryCopies));

        PdfDocument Two(int limit) => Limited(limit, TwoPages(page, shared.Replace("LONG", new string('x', 600), StringComparison.Ordinal), Appearance()));
    }

    [Fact]
    public void The_data_of_a_stream_counts_each_time_it_is_copied()
    {
        const int Data = 10 * 256;
        const string Shared = "<< /N 6 0 R >>";
        var least = Enumerable.Range(1, 200).First(limit => Moves(limit, 0));

        Moves(least + 9, Data).Should().BeFalse();
        Moves(least + 10, Data).Should().BeTrue();

        static bool Moves(int limit, int data)
        {
            using var document = Limited(limit, TwoPages(
                "/Annots [<< /AP 5 0 R >>]", Shared, $"<< /Type /XObject /Subtype /Form /BBox [0 0 9 9] /Length {data} >>\nstream\n{new string(' ', data)}\nendstream"));

            try
            {
                MoveApart(document);
                return true;
            }
            catch (PdfLimitExceededException)
            {
                return false;
            }
        }
    }

    [Fact]
    public void What_is_written_for_the_first_time_is_not_measured()
    {
        // Each list holds the one before it twice, as a caller's may: measured, they are a billion.
        var nested = new PdfArray();

        for (var level = 0; level < 30; level++)
        {
            nested = new PdfArray([nested, nested]);
        }

        using var document = Limited(1, Catalog(), Node, "<< /Type /Page /Parent 2 0 R >>");
        var started = ThreadCpuTime.Used;

        new SharedMoves(document).Count(nested);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void An_element_that_leads_back_to_the_list_it_is_in_moves_with_what_is_past_it()
    {
        const string Box = "/A << /O /Layout /BBox [1 2 3 4] >>";
        using var document = Open(
            Catalog("/StructTreeRoot 4 0 R"),
            Node,
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            $"<< /S /Sect {Box} /K [6 0 R << /S /Span /Pg 3 0 R >>] >>",
            $"<< /S /P {Box} /K 5 0 R >>");

        Move(document, Larger);

        Text(document, 5).Should().NotContain("/BBox [1 2 3 4]");
        Text(document, 6).Should().NotContain("/BBox [1 2 3 4]");
    }

    [Fact]
    public void What_does_not_move_alike_leaves_the_next_uncounted()
    {
        using var document = Limited(1, Catalog(), Node, "<< /Type /Page /Parent 2 0 R >>");
        var moves = new SharedMoves(document);
        var shared = new PdfObjectId(3);
        _ = moves.Move(shared, PdfNull.Instance, SharedMoves.Shape.Points, Larger, points => points);
        moves.Move(shared, PdfNull.Instance, SharedMoves.Shape.Points, Turned, _ => null).Should().BeNull();

        moves.Invoking(next => next.Count(1_000)).Should().NotThrow("it is written for the first time");
    }

    private static string[] TwoPages(string page, string shared, string appearance) =>
    [
        Catalog(),
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
        $"<< /Type /Page /Parent 2 0 R {page} >>",
        $"<< /Type /Page /Parent 2 0 R {page} >>",
        shared,
        appearance,
    ];

    private static void MoveApart(PdfDocument document)
    {
        var pages = document.Pages;
        var list = pages.Listed();
        new PageCoordinateMover(document, list, new Dictionary<PdfObjectId, PageMove>
        {
            [new PdfObjectId(3)] = new(0, Turned.Then(PageMatrix.Scaling(2)), pages.InheritedResources(list, 0)),
            [new PdfObjectId(4)] = new(1, PageMatrix.Turn(2).Then(PageMatrix.Scaling(3)), pages.InheritedResources(list, 1)),
        }).Move();
    }

    [Fact]
    public void No_number_of_values_is_too_many_where_the_limit_is_the_largest()
    {
        using var document = Limited(int.MaxValue, Catalog(), Node, "<< /Type /Page /Parent 2 0 R >>");
        var moves = new SharedMoves(document);
        var shared = new PdfObjectId(3);
        _ = moves.Move(shared, PdfNull.Instance, SharedMoves.Shape.Points, Larger, points => points);

        var again = () => moves.Move(shared, PdfNull.Instance, SharedMoves.Shape.Points, Turned, _ =>
        {
            moves.Count(int.MaxValue);
            moves.Count(int.MaxValue);
            return null;
        });

        again.Should().NotThrow();
    }

    [Fact]
    public void A_list_thousands_of_annotations_share_costs_what_the_file_holds()
    {
        const int Many = 20_000;
        using var document = Open(
            Catalog(),
            Node,
            $"<< /Type /Page /Parent 2 0 R /Annots [{string.Concat(Enumerable.Repeat("<< /QuadPoints 4 0 R /AP 5 0 R >> ", Many))}] >>",
            $"[{string.Concat(Enumerable.Repeat("1 2 3 4 ", Many))}]",
            $"<< /N << {string.Concat(Enumerable.Range(0, Many).Select(state => $"/S{state} 6 0 R "))} >> >>",
            Appearance());
        var started = ThreadCpuTime.Used;

        Move(document, Turned);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(3), "each state is looked at once, not once an annotation");

        // Written for each annotation, the points alone would be 1.6 billion numbers.
        document.Changes!.Count.Should().Be(4, "the page, the points, the appearances and the one they share");
    }

    /// <summary>Opens a page with three annotations that share four numbers, two of which stay upright and so move apart.</summary>
    private static PdfDocument Apart(int limit) => Limited(limit,
        Catalog(),
        Node,
        "<< /Type /Page /Parent 2 0 R /Annots [<< /QuadPoints 4 0 R >> << /F 16 /Rect [0 0 5 5] /QuadPoints 4 0 R >> << /F 16 /Rect [0 0 9 9] /QuadPoints 4 0 R >>] >>",
        "[1 2 3 4]");

    // ---- The patterns of a page ----

    [Theory]
    [InlineData("/Resources << /Font 9 /Pattern << /P 4 0 R /Bad 3 >> >>", "")]
    [InlineData("/Resources 5 0 R", "")]
    [InlineData("", "/Resources << /Font 9 /Pattern << /P 4 0 R /Bad 3 >> >>")]
    [InlineData("", "/Resources 5 0 R")]
    public void The_patterns_a_page_draws_with_move_with_it(string page, string node)
    {
        // A pattern lies in the page's own space, which no transformation of its content moves.
        using var document = Open(
            Catalog(),
            $"<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 100 100] {node} >>",
            $"<< /Type /Page /Parent 2 0 R {page} >>",
            "<< /PatternType 2 /Matrix [0.24 0 0 0.24 10 20] /Shading << >> >>",
            "<< /Font 9 /Pattern << /P 4 0 R /Bad 3 >> >>",
            "<< /Type /Page /Parent 2 0 R >>");

        Move(document, Larger);

        var resources = Of(document, 3).GetDictionary(PdfName.Resources)!;
        var patterns = resources.GetDictionary(PdfName.Get("Pattern"))!;
        Text(patterns.GetDictionary(PdfName.Get("P"))!).Should().Contain("/Matrix [0.48 0 0 0.48 30 40]");
        patterns.GetInteger(PdfName.Get("Bad")).Should().Be(3);
        resources.GetInteger(PdfName.Get("Font")).Should().Be(9, "the rest stays");
        document.Changes!.TryGet(4, out _).Should().BeFalse("another page may draw with it");
        document.Changes.TryGet(5, out _).Should().BeFalse();
        document.Changes.TryGet(6, out _).Should().BeFalse("the other page stays as it is");
    }

    [Fact]
    public void Pages_that_move_alike_share_their_resources_still()
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] /Resources << /Pattern << /P 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /PatternType 1 /BBox [0 0 5 5] /XStep 5 /YStep 5 /Length 3 >>\nstream\n0 g\nendstream");

        document.Pages.FitTo(PdfPageSize.A4);

        var shared = Of(document, 3).GetRaw(PdfName.Resources).Should().BeOfType<PdfReference>().Subject;
        ((PdfReference)Of(document, 4).GetRaw(PdfName.Resources)!).Id.Should().Be(shared.Id);
        var pattern = ((PdfDictionary)shared.Resolve()).GetDictionary(PdfName.Get("Pattern")).GetStream(PdfName.Get("P"))!;
        pattern.GetRawBytes().ToArray().Should().Equal("0 g"u8.ToArray());
        Text(pattern.Dictionary).Should().Contain("/Matrix [5.95").And.Contain("/XStep 5 ");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Resources 7")]
    [InlineData("/Resources << /Font 9 >>")]
    [InlineData("/Resources << /Pattern 3 >>")]
    [InlineData("/Resources << /Pattern << >> >>")]
    [InlineData("/Resources << /Properties 3 >>")]
    [InlineData("/Resources << /Properties << >> >>")]
    [InlineData("/Resources << /Properties << /A << /MCID 0 >> /B 5 /C << /BBox [1 2 3] >> >> >>")]
    [InlineData("/Resources << /Properties << /A << /Type /OCG /BBox [1 2 3 4] >> /B << /Type /OCMD /BBox [1 2 3 4] >> >> >>")]
    public void A_page_with_nothing_to_move_in_its_resources_keeps_them(string entries)
    {
        using var document = Open(Catalog(), Node, $"<< /Type /Page /Parent 2 0 R {entries} >>");

        Move(document, Larger);

        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData("/Rect")]
    [InlineData("/F 16 /Rect")]
    public void A_corner_past_what_a_double_holds_once_moved_is_held(string entries)
    {
        var huge = "9" + new string('0', 307);
        var act = () => Annotation($"{entries} [0 0 {huge} {huge}]", Turned.Then(PageMatrix.Scaling(100)));

        act.Should().NotThrow().Which.Should().NotContain("9" + new string('0', 50));
    }

    [Fact]
    public void An_upright_annotation_past_what_a_reader_holds_still_hangs_from_its_upper_left_corner() =>
        Annotation($"/F 16 /Rect [0 0 5 9{new string('0', 307)}]", Turned).Should().EndWith(" 0]", "its upper left corner goes to the upper left of the page turned");

    [Fact]
    public void An_appearances_matrix_past_what_a_reader_holds_is_held()
    {
        using var document = Appearing("/AP << /N 5 0 R >>", $"/Matrix [1 0 0 1 9{new string('0', 307)} 0]");

        Move(document, Turned);

        Text(Of(document, 4).GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N"))!.Dictionary).Should().NotContain("E+307");
    }

    [Theory]
    [InlineData("/OpenAction [3 0 R /FitR 0 0 HUGE 5]", "")]
    [InlineData("", "/TrimBox [0 0 HUGE 5] /BleedBox [-HUGE 0 5 5] /ArtBox [0 0 5 HUGE]")]
    public void A_corner_past_what_a_double_holds_stops_no_page_from_being_fitted(string catalog, string page)
    {
        var huge = "9" + new string('0', 307);
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R {catalog.Replace("HUGE", huge, StringComparison.Ordinal)} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R {page.Replace("HUGE", huge, StringComparison.Ordinal)} >>");

        document.Pages.FitTo(PdfPageSize.A4);

        document.Pages[PdfPageIndex.Create(0)].MediaBox.Should().Be(new PdfRectangle(0, 0, PdfPageSize.A4.Width, PdfPageSize.A4.Height));
    }

    // ---- The property lists of a page ----

    [Theory]
    [InlineData("/Resources << /Font 9 /Properties << /P 4 0 R /L 7 0 R /Bad 3 >> >>", "")]
    [InlineData("/Resources 5 0 R", "")]
    [InlineData("/Resources << /Font 9 /Properties 8 0 R >>", "")]
    [InlineData("", "/Resources << /Font 9 /Properties << /P 4 0 R /L 7 0 R /Bad 3 >> >>")]
    [InlineData("", "/Resources 5 0 R")]
    public void The_box_a_property_list_gives_moves_with_the_page(string page, string node)
    {
        using var document = Open(
            Catalog(),
            $"<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 100 100] {node} >>",
            $"<< /Type /Page /Parent 2 0 R {page} >>",
            "<< /Type /Pagination /Subtype /Header /BBox [1 2 3 4] >>",
            "<< /Font 9 /Properties << /P 4 0 R /L 7 0 R /Bad 3 >> >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /OCG /Name (Layer) >>",
            "<< /P 4 0 R /L 7 0 R /Bad 3 >>");

        Move(document, Larger);

        var resources = Of(document, 3).GetDictionary(PdfName.Resources)!;
        var lists = resources.GetDictionary(PdfName.Get("Properties"))!;
        Text(lists.GetDictionary(PdfName.Get("P"))!).Should().Be("<< /Type /Pagination /Subtype /Header /BBox [12 4 16 8] >>");
        lists.GetRaw(PdfName.Get("L")).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(7, "a layer is known by its object");
        lists.GetInteger(PdfName.Get("Bad")).Should().Be(3);
        resources.GetInteger(PdfName.Get("Font")).Should().Be(9, "the rest stays");

        for (var number = 4; number <= 8; number++)
        {
            document.Changes!.TryGet(number, out _).Should().BeFalse("another page may name object {0}", number);
        }
    }

    [Fact]
    public void Patterns_and_property_lists_of_one_page_move_together()
    {
        using var document = Open(
            Catalog(), Node, "<< /Type /Page /Parent 2 0 R /Resources << /Pattern << /P << /PatternType 2 >> >> /Properties << /A << /BBox [1 2 3 4] >> >> >> >>");

        Move(document, Larger);

        Text(document, 3).Should().Contain("/Matrix [2 0 0 2 10 0]").And.Contain("/BBox [12 4 16 8]");
    }

    [Fact]
    public void A_property_list_pages_share_is_written_once_for_those_that_move_alike()
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /A 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /B 5 0 R >> >> >>",
            "<< /BBox [0 0 10 10] >>");

        document.Pages.FitTo(new PdfPageSize(200, 200));

        var first = List(3, "A");
        first.Id.Number.Should().NotBe(5);
        List(4, "B").Id.Should().Be(first.Id);
        Text(first.Resolve()).Should().Be("<< /BBox [0 0 20 20] >>");

        PdfReference List(int page, string name) =>
            (PdfReference)Of(document, page).GetDictionary(PdfName.Resources).GetDictionary(PdfName.Get("Properties")).GetRaw(PdfName.Get(name))!;
    }

    [Fact]
    public void What_does_not_move_is_looked_at_once_whatever_number_of_pages_move_apart()
    {
        // More layers than the reader keeps, each long: read again for each page, they would take minutes.
        const int Layers = 9_000;
        const int Pages = 60;
        const int First = 4 + Pages;
        var bodies = new List<string>
        {
            Catalog(),
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(4, Pages).Select(page => $"{page} 0 R"))}] /Count {Pages} /Resources << /Properties 3 0 R >> >>",
            $"<< {string.Join(' ', Enumerable.Range(First, Layers).Select(layer => $"/L{layer} {layer} 0 R"))} >>",
        };
        bodies.AddRange(Enumerable.Range(1, Pages).Select(page => $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {100 + page} 100] >>"));
        bodies.AddRange(Enumerable.Repeat($"<< /Type /OCG /Name (Layer) /Usage [{string.Concat(Enumerable.Repeat("0 ", 300))}] >>", Layers));

        // What does not move is not written again, and so not counted.
        using var document = Limited(1, [.. bodies]);
        var started = ThreadCpuTime.Used;

        document.Pages.FitTo(PdfPageSize.A4);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(8));
        document.Changes!.Count.Should().Be(Pages, "the pages alone are written");
    }

    [Fact]
    public void Long_text_written_again_counts_for_several_values()
    {
        using var document = Two(20);
        var move = () => document.Pages.FitTo(PdfPageSize.A4);
        move.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxGeometryCopies));

        using var allowed = Two(100);
        allowed.Pages.FitTo(PdfPageSize.A4);
        allowed.Changes.Should().NotBeNull();

        static PdfDocument Two(int limit) => Limited(limit,
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Properties << /A 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << /Properties << /A 5 0 R >> >> >>",
            $"<< /BBox [1 2 3 4] /Contents ({new string('x', 10_000)}) >>");
    }

    [Theory]
    [InlineData("/Properties << /A 5 0 R >>", "<< /BBox [1 2 3 4] /X [[] [] <<>>] >>", 2 + 4 + 3 + (5 * 7) + 4 + 8)]
    [InlineData("/Pattern << /A 5 0 R >>", "<< /PatternType 2 /X [[] [] <<>>] >>", 2 + 3 + (4 * 7) + 6 + 8 + 8)]
    public void What_is_written_in_a_shared_value_counts_with_it(string resources, string shared, int values)
    {
        // Its two entries, what the containers in it hold, seven more for each of those, the numbers of the box or of the
        // matrix written, the list of the latter, and eight for the object.
        using var document = Two(values);
        document.Pages.FitTo(PdfPageSize.A4);
        document.Changes.Should().NotBeNull();

        using var refused = Two(values - 1);
        var past = () => refused.Pages.FitTo(PdfPageSize.A4);
        past.Should().Throw<PdfLimitExceededException>();

        PdfDocument Two(int limit) => Limited(limit,
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << {resources} >> >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << {resources} >> >>",
            shared);
    }

    [Fact]
    public void The_data_of_a_pattern_written_again_counts_for_several_values()
    {
        using var document = Two(20);
        var move = () => document.Pages.FitTo(PdfPageSize.A4);
        move.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxGeometryCopies));

        using var allowed = Two(100);
        allowed.Pages.FitTo(PdfPageSize.A4);
        allowed.Changes.Should().NotBeNull();

        static PdfDocument Two(int limit) => Limited(limit,
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Pattern << /A 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << /Pattern << /A 5 0 R >> >> >>",
            $"<< /PatternType 1 /Length 10000 >>\nstream\n{new string(' ', 10_000)}\nendstream");
    }

    // ---- Destinations ----

    [Theory]
    [InlineData("/XYZ 1 2 3", "/XYZ 12 4 3", "/XYZ 2 99 3")]
    [InlineData("/XYZ null 2 0", "/XYZ null 4 0", "/XYZ 2 null 0")]
    [InlineData("/XYZ 1 null null", "/XYZ 12 null null", "/XYZ null 99 null")]
    [InlineData("/XYZ", "/XYZ", "/XYZ")]
    [InlineData("/FitH 2", "/FitH 4", "/FitV 2")]
    [InlineData("/FitBH 2", "/FitBH 4", "/FitBV 2")]
    [InlineData("/FitV 1", "/FitV 12", "/FitH 99")]
    [InlineData("/FitBV 1", "/FitBV 12", "/FitBH 99")]
    [InlineData("/FitH null", "/FitH null", "/FitV null")]
    [InlineData("/FitR 1 2 3 4", "/FitR 12 4 16 8", "/FitR 2 97 4 99")]
    [InlineData("/FitR 1 2 3 null", "/FitR 1 2 3 null", "/FitR 1 2 3 null")]
    [InlineData("/Fit", "/Fit", "/Fit")]
    [InlineData("/FitB", "/FitB", "/FitB")]
    public void Each_kind_of_destination_moves_with_its_page(string view, string larger, string turned)
    {
        Destination(view, Larger).Should().Be(larger);
        Destination(view, Turned).Should().Be(turned);
    }

    [Theory]
    [InlineData("/Dest [3 0 R /XYZ 1 2 0]", "/Dest [3 0 R /XYZ 12 4 0]")]
    [InlineData("/Dest [0 /XYZ 1 2 0]", "/Dest [0 /XYZ 12 4 0]")]
    [InlineData("/Dest << /D [3 0 R /XYZ 1 2 0] >>", "/Dest << /D [3 0 R /XYZ 12 4 0] >>")]
    [InlineData("/Dest /Name", "/Dest /Name")]
    [InlineData("/Dest [4 0 R /XYZ 1 2 0]", "/Dest [4 0 R /XYZ 1 2 0]")]
    [InlineData("/Dest [9 /XYZ 1 2 0]", "/Dest [9 /XYZ 1 2 0]")]
    [InlineData("/A << /S /GoTo /D [3 0 R /FitH 2] >>", "/A << /S /GoTo /D [3 0 R /FitH 4] >>")]
    [InlineData("/A << /S /GoToR /D [0 /FitH 2] >>", "/A << /S /GoToR /D [0 /FitH 2] >>")]
    [InlineData("/A << /S /URI /Next << /S /GoTo /D [3 0 R /FitH 2] >> >>", "/A << /S /URI /Next << /S /GoTo /D [3 0 R /FitH 4] >> >>")]
    [InlineData("/A << /S /URI /Next [<< /S /GoTo /D [3 0 R /FitH 2] >>] >>", "/A << /S /URI /Next [<< /S /GoTo /D [3 0 R /FitH 4] >>] >>")]
    [InlineData("/AA << /E << /S /GoTo /D [3 0 R /FitH 2] >> >>", "/AA << /E << /S /GoTo /D [3 0 R /FitH 4] >> >>")]
    [InlineData(
        "/A << /S /GoTo /D [3 0 R /FitH 2] /SD [5 0 R /FitH 2] >>", "/A << /S /GoTo /D [3 0 R /FitH 4] /SD [5 0 R /FitH 4] >>")]
    public void A_link_on_a_page_that_stays_leads_to_the_same_point_of_the_one_that_moves(string entries, string expected)
    {
        using var document = Open(
            Catalog(),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /S /P /K [<< /S /Span /Pg 3 0 R >>] >>",
            $"<< /Subtype /Link {entries} >>");

        Move(document, Larger);

        Text(document, 6).Should().Be($"<< /Subtype /Link {expected} >>");
    }

    [Theory]
    [InlineData("/OpenAction [3 0 R /FitH 2]", "/OpenAction [3 0 R /FitH 4]")]
    [InlineData("/OpenAction [0 /FitH 2]", "/OpenAction [0 /FitH 4]")]
    [InlineData("/OpenAction [1 /FitH 2]", "/OpenAction [1 /FitH 2]")]
    [InlineData("/OpenAction [3 0 R]", "/OpenAction [3 0 R]")]
    [InlineData("/OpenAction []", "/OpenAction []")]
    [InlineData("/Threads [<< /F << /R [1 2 3 4] >> >>]", "/Threads [<< /F << /R [1 2 3 4] >> >>]")]
    [InlineData("/Threads [<< /F << /P 2 0 R /R [1 2 3 4] >> >>]", "/Threads [<< /F << /P 2 0 R /R [1 2 3 4] >> >>]")]
    [InlineData("/OpenAction << /S /GoTo /D [3 0 R /FitH 2] >>", "/OpenAction << /S /GoTo /D [3 0 R /FitH 4] >>")]
    [InlineData("/AA << /WC << /S /GoTo /D [3 0 R /FitH 2] >> >>", "/AA << /WC << /S /GoTo /D [3 0 R /FitH 4] >> >>")]
    [InlineData("/Dests << /A [3 0 R /FitH 2] >>", "/Dests << /A [3 0 R /FitH 4] >>")]
    [InlineData("/Names << /Dests << /Names [(A) [3 0 R /FitH 2]] >> >>", "/Names << /Dests << /Names [(A) [3 0 R /FitH 4]] >> >>")]
    [InlineData("/Outlines << /First << /Dest [3 0 R /FitH 2] >> >>", "/Outlines << /First << /Dest [3 0 R /FitH 4] >> >>")]
    public void Each_owner_of_a_destination_in_the_catalog_is_moved(string entries, string expected)
    {
        using var document = Open(Catalog(entries), Node, "<< /Type /Page /Parent 2 0 R >>");

        Move(document, Larger);

        Text(document, 1).Should().Contain(expected);
    }

    [Fact]
    public void Trees_lists_and_loops_of_objects_are_each_walked_once()
    {
        using var document = Open(
            Catalog("/Names << /Dests 4 0 R >> /Outlines 6 0 R /Threads [9 0 R]"),
            Node,
            "<< /Type /Page /Parent 2 0 R /AA << /O 12 0 R >> >>",
            "<< /Kids [4 0 R 5 0 R] >>",
            "<< /Names [(A) 11 0 R (B) << /D 11 0 R >>] >>",
            "<< /First 7 0 R >>",
            "<< /Dest 11 0 R /Next 8 0 R >>",
            "<< /A 12 0 R /Next 7 0 R /First 8 0 R >>",
            "<< /F 10 0 R >>",
            "<< /N 10 0 R /P 3 0 R /R [1 2 3 4] >>",
            "[3 0 R /FitH 2]",
            "<< /S /GoTo /D 11 0 R /Next 12 0 R >>");

        Move(document, Larger);

        Text(document, 10).Should().Contain("/R [12 4 16 8]");
        Text(document, 11).Should().Be("[3 0 R /FitH 4]", "the destination five owners share moves once");
        document.Changes!.TryGet(5, out _).Should().BeFalse("what holds no coordinate is not written");
    }

    // ---- Logical structure ----

    [Theory]
    [InlineData("/Pg 3 0 R /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [12 4 16 8]")]
    [InlineData("/Pg 4 0 R /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    [InlineData("/Pg 3 0 R /A [<< /O /Layout /BBox [1 2 3 4] >> 0]", "/BBox [12 4 16 8]")]
    [InlineData("/Pg 3 0 R /A << /O /Table /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    [InlineData("/K << /Type /MCR /Pg 3 0 R /MCID 0 >> /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [12 4 16 8]")]
    [InlineData("/K [<< /S /Span /K [<< /Type /OBJR /Pg 3 0 R >>] >>] /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [12 4 16 8]")]
    [InlineData("/K 0 /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [12 4 16 8]")]
    [InlineData("/K [0 << /Type /MCR /Pg 4 0 R /MCID 0 >>] /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    [InlineData("/K [<< /S /Span /K [1 2] >> << /S /Span >> << /S /Span /Pg 4 0 R >> << /S /Span /Pg 3 0 R >>] /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    [InlineData("/K [8 0 R 9 0 R 10 0 R] /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    [InlineData("/K 11 0 R /A << /O /Layout /BBox [1 2 3 4] >>", "/BBox [1 2 3 4]")]
    public void An_elements_bounding_box_moves_with_the_page_its_content_lies_on(string element, string expected)
    {
        using var document = Open(
            Catalog("/StructTreeRoot 5 0 R"),
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 6 0 R >>",
            "<< /S /Sect /Pg 3 0 R /K [7 0 R] >>",
            $"<< /S /Figure {element} >>",
            "<< /S /Span /K [0 8 0 R] >>",
            "<< /S /Span /K 8 0 R >>",
            "<< /S /Span /Pg 4 0 R >>",
            "[8 0 R 9 0 R 10 0 R]");

        Move(document, Larger);

        Text(document, 7).Should().Contain(expected);
    }

    [Fact]
    public void What_elements_share_or_nest_is_gone_through_once_for_the_page_of_them_all()
    {
        // Each element holds the next, then a list all share that leads to no page: the last alone names one.
        const int Many = 10_000;
        const int First = 6;
        var bodies = new List<string>
        {
            Catalog("/StructTreeRoot 4 0 R"),
            Node,
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /StructTreeRoot /K {First} 0 R >>",
            $"[{string.Concat(Enumerable.Repeat("0 ", 40 * Many))}]",
        };
        bodies.AddRange(Enumerable.Range(First, Many).Select(number => $"<< /S /Sect /K [5 0 R {number + 1} 0 R] /A << /O /Layout /BBox [1 2 3 4] >> >>"));
        bodies.Add("<< /S /Span /Pg 3 0 R >>");
        using var document = Open([.. bodies]);
        var started = ThreadCpuTime.Used;

        Move(document, Larger);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5), "neither the list nor what is below is gone through once an element");
        Text(document, First).Should().Contain("/BBox [12 4 16 8]");
        Text(document, First + 1).Should().Contain("/BBox [12 4 16 8]", "what the search for the first went through is known for the next");
        Text(document, First + Many - 1).Should().Contain("/BBox [12 4 16 8]");
    }

    [Fact]
    public void Each_of_the_elements_written_in_one_another_moves_with_the_page_of_the_innermost()
    {
        const string Box = "/A << /O /Layout /BBox [1 2 3 4] >>";
        using var document = Open(
            Catalog("/StructTreeRoot 4 0 R"),
            Node,
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /K << {Box} /K [<< {Box} /K << {Box} /K [0 << /Pg 3 0 R >>] >> >>] >> >>");

        Move(document, Larger);

        Text(document, 4).Should().NotContain("[1 2 3 4]");
    }

    [Fact]
    public void A_list_deep_in_elements_written_in_one_another_is_gone_through_once()
    {
        const int Levels = 100;
        using var document = Open(
            Catalog("/StructTreeRoot 4 0 R"),
            Node,
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /K {string.Concat(Enumerable.Repeat("<< /A << /O /Layout >> /K ", Levels))}[{string.Concat(Enumerable.Repeat("0 ", 4_000_000))}]{string.Concat(Enumerable.Repeat(" >>", Levels))} >>");
        _ = document.GetObject(new PdfObjectId(4));
        var started = ThreadCpuTime.Used;

        Move(document, Larger);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(3), "the list is not gone through once a level");
        document.Changes.Should().BeNull();
    }

    // ---- Hostile documents ----

    [Fact]
    public void Owners_that_are_not_what_they_are_named_for_are_left()
    {
        using var document = Open(
            Catalog("/Dests 5 /Names [1] /Outlines 99 0 R /OpenAction 7 /AA (x) /Threads << >> /StructTreeRoot 5 0 R"),
            Node,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R null 5] /VP 3 >>",
            "(no annotation)",
            "<< /K [5 0 R << /K 5 0 R >>] >>");

        Move(document, Larger);

        document.Changes.Should().BeNull();
    }

    // ---- Documents ----

    private const string Node = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>";

    private static string Catalog(string entries = "") => $"<< /Type /Catalog /Pages 2 0 R {entries} >>";

    private static string Annotation(string entries, PageMatrix matrix)
    {
        using var document = Open(Catalog(), Node, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", $"<< {entries} >>");
        Move(document, matrix);
        return Text(document, 4)[3..^3];
    }

    private static PdfDictionary Of(PdfDocument document, int number) => (PdfDictionary)document.GetObject(new PdfObjectId(number));

    /// <summary>Opens a page with annotation 4, whose appearance is object 5 with <paramref name="appearance"/>'s entries.</summary>
    private static PdfDocument Appearing(string annotation, string appearance = "") =>
        Open(Catalog(), Node, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", $"<< {annotation} >>", Appearance(appearance), "(no appearance)");

    private static string Appearance(string entries = "") =>
        $"<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] {entries} /Length 3 >>\nstream\n0 g\nendstream";

    private static string Destination(string view, PageMatrix matrix)
    {
        using var document = Open(Catalog("/Dests 4 0 R"), Node, "<< /Type /Page /Parent 2 0 R >>", $"<< /A [3 0 R {view}] >>");
        Move(document, matrix);
        return Text(document, 4)["<< /A [3 0 R ".Length..^4];
    }

    private static void Move(PdfDocument document, PageMatrix matrix, int page = 3) => new PageCoordinateMover(
        document, document.Pages.Listed(), new Dictionary<PdfObjectId, PageMove> { [new PdfObjectId(page)] = new(0, matrix, document.Pages.InheritedResources(document.Pages.Listed(), 0)) }).Move();

    /// <summary>Gives an object as its text, a space between two of its parts.</summary>
    private static string Text(PdfDocument document, int number) => Text(document.GetObject(new PdfObjectId(number)));

    private static string Text(PdfObject value) => value switch
    {
        PdfDictionary dictionary => $"<< {string.Join(' ', dictionary.Select(entry => $"/{entry.Key.Value} {Text(entry.Value)}"))} >>",
        PdfArray array => $"[{string.Join(' ', array.Select(Text))}]",
        PdfReference reference => $"{reference.Id.Number} 0 R",
        PdfName name => "/" + name.Value,
        PdfString text => $"({text.ToText()})",
        PdfNull => "null",
        _ => value.AsNumber()!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static IReadOnlyList<PdfOperationEntry> Report(PdfDocument document)
    {
        using var output = new MemoryStream();
        return document.Save(output).Report.Entries;
    }

    private static PdfDocument Open(params string[] bodies) => Limited(PdfReaderLimits.Default.MaxGeometryCopies, bodies);

    private static PdfDocument Limited(int copies, params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var at = 0; at < bodies.Length; at++)
        {
            _ = builder.WithObject(at + 1, bodies[at]);
        }

        return new PdfReader(reader => reader.Limit(limits => limits.CapGeometryCopies(copies))).Open(builder.BuildClassic(rootNumber: 1));
    }
}
