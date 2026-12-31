using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>annotations</c> in-process (M11, slice 12): what <c>list</c> writes and <c>add</c> reads, what is left out and what is refused of a list someone else wrote, the
/// text, the JSON and the exit codes.
/// </summary>
public class ToolAnnotationsTests
{
    /// <summary>One annotation of each kind that is written, with every member its listing gives.</summary>
    private const string EveryKind = """
        [
          { "page": 1, "type": "Highlight", "name": "h1", "area": [100, 700, 200, 712], "by": "Me Martin", "about": "Clause 4", "saying": "À voir", "at": "2026-12-31T12:00:00+01:00",
            "color": [1, 0.5, 0], "opacity": 0.5, "flags": ["Print", "Locked"], "layer": "Remarks", "quads": [[[100, 712], [200, 712], [100, 700], [200, 700]]],
            "replies": [
              { "type": "Text", "name": "r1", "by": "Me Durand", "saying": "Agreed", "at": "2027-01-01T00:00:00+00:00", "replies": [{ "by": "Me Martin", "about": "Re", "saying": "Thanks" }] },
              { "by": "Me Durand", "state": "Accepted" } ] },
          { "page": 1, "type": "Underline", "area": [100, 680, 200, 692], "quads": [[[100, 692], [200, 692], [100, 680], [200, 680]]] },
          { "page": 1, "type": "StrikeOut", "area": [100, 660, 200, 672], "quads": [[[100, 672], [200, 672], [100, 660], [200, 660]]] },
          { "page": 1, "type": "Squiggly", "area": [100, 640, 200, 652], "quads": [[[100, 652], [200, 652], [100, 640], [200, 640]]] },
          { "page": 1, "type": "Text", "area": [300, 680, 320, 700], "icon": "Key", "open": true, "flags": ["Print", "NoZoom", "NoRotate"] },
          { "page": 1, "type": "Caret", "area": [300, 600, 310, 610], "paragraph": false },
          { "page": 1, "type": "Caret", "area": [300, 570, 317.5, 580], "paragraph": true },
          { "page": 1, "type": "FreeText", "area": [100, 500, 200, 560], "saying": "In a frame", "color": [1, 1, 0.5], "typewritten": false },
          { "page": 1, "type": "FreeText", "area": [100, 450, 200, 490], "saying": "Typed", "typewritten": true, "flags": [] },
          { "page": 1, "type": "FreeText", "area": [250, 400, 500, 490], "saying": "Look there", "typewritten": false, "callout": [[250, 400], [380, 470], [400, 470]], "calloutEnding": "Circle",
            "textArea": [400, 450, 500, 490] },
          { "page": 1, "type": "Square", "area": [99, 399, 151, 441], "lineWidth": 2, "fill": [0.5], "color": [0, 0, 1], "flags": ["Print", "NoView"] },
          { "page": 1, "type": "Circle", "area": [159, 399, 211, 441], "lineWidth": 2, "fill": [0, 0, 0, 1] },
          { "page": 3, "type": "Line", "area": [0, 0, 1, 1], "saying": "2 m", "lineWidth": 1.5, "points": [[100, 300], [300, 300]], "endings": ["OpenArrow", "Butt"], "captioned": true, "leaders": 12, "fill": [1, 0, 0] },
          { "page": 3, "type": "Polygon", "area": [0, 0, 1, 1], "lineWidth": 1, "points": [[100, 200], [150, 250], [200, 200]], "fill": [0.9] },
          { "page": 3, "type": "PolyLine", "area": [0, 0, 1, 1], "lineWidth": 1, "points": [[220, 200], [250, 250], [300, 200]], "endings": ["None", "ClosedArrow"] },
          { "page": 3, "type": "Ink", "area": [0, 0, 1, 1], "lineWidth": 3, "strokes": [[[100, 100], [120, 130], [140, 100]], [[150, 100], [170, 130]]] },
          { "page": 3, "type": "Link", "area": [300, 80, 400, 92], "saying": "To the first page", "quads": [[[300, 92], [400, 92], [300, 80], [400, 80]]],
            "target": { "page": 1, "fit": "XYZ", "left": 10, "top": 700, "zoom": 1.5 } },
          { "page": 3, "type": "Link", "area": [300, 60, 400, 72], "target": { "uri": "https://example.com/a" } },
          { "page": 3, "type": "Link", "area": [300, 40, 400, 52], "target": { "destination": "chapter" } },
          { "page": 3, "type": "Link", "area": [300, 20, 400, 32], "target": { "file": "other.pdf", "page": 2 } },
          { "page": 3, "type": "Link", "area": [410, 20, 500, 32], "target": { "attachment": "exhibit.pdf", "destination": "annex" } }
        ]
        """;

    [Fact]
    public void What_a_list_says_of_every_kind_is_added_and_listed_again()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, $$"""{ "version": 1, "annotations": {{EveryKind}} }""", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var said = JsonDocument.Parse(run.Output);
        said.RootElement.GetProperty("annotations").GetInt32().Should().Be(21);
        said.RootElement.GetProperty("replies").GetInt32().Should().Be(3);
        said.RootElement.GetProperty("leftOut").GetArrayLength().Should().Be(0, run.Output);

        // Each member the list gave is in the document's own listing, as it was given, but for the areas a drawing has.
        using var given = JsonDocument.Parse(EveryKind);
        using var listed = Listed(output);
        var kept = listed.RootElement.GetProperty("annotations").EnumerateArray().Where(static annotation => annotation.GetProperty("type").GetString() != "Popup").ToList();
        kept.Should().HaveCount(21);

        foreach (var (annotation, written) in given.RootElement.EnumerateArray().Zip(kept))
        {
            Same(annotation, written, annotation.GetProperty("type").GetString()!);
        }

        // And the listing, added to another copy, gives the same listing: nothing drifts.
        var again = Path.Combine(directory.Path, "again.pdf");
        Add(directory, input, again, listed.RootElement.GetRawText()).ExitCode.Should().Be(ToolExitCode.Success);
        using var second = Listed(again);
        ToolRun.Compact(second.RootElement).Should().Be(ToolRun.Compact(listed.RootElement));
    }

    [Fact]
    public void A_list_is_written_page_after_page_and_answered_in_place()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """
            { "annotations": [
              { "page": 3, "type": "Square", "area": [10, 10, 20, 20], "saying": "last" },
              { "page": 1, "type": "Square", "area": [10, 10, 20, 20], "saying": "first" },
              { "page": 1, "type": "Square", "area": [30, 10, 40, 20], "saying": "second", "replies": [{ "saying": "yes" }] } ] }
            """);

        run.Output.Should().StartWith($"Added 3 annotations and 1 reply into {output}: full rewrite, ").And.NotContain("left out");
        ToolRun.Of("annotations", output, "list").Output.ReplaceLineEndings("\n").Should().Be($"""
              page 1    Square          first
              page 1    Square          second
              page 1    reply           yes
              page 3    Square          last
            4 annotations on 2 pages of {output}.

            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("/Subtype /Highlight /T (Me\nMartin) /Contents (À voir)", "  page 1    Highlight       Me Martin: À voir")]
    [InlineData("/Subtype /Highlight /T (Me Martin)", "  page 1    Highlight       Me Martin")]
    [InlineData("/Subtype /Highlight /T () /Contents ( )", "  page 1    Highlight")]
    [InlineData("/Contents (Said)", "  page 1    no type         Said")]
    [InlineData("/Subtype /Square /Contents <FEFF0053001B005B>", "  page 1    Square          S\\u001b[")]
    public void The_line_of_an_annotation_says_its_kind_who_wrote_it_and_what_it_says(string annotation, string line)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Annotated($"<< {annotation} >>"));

        ToolRun.Of("annotations", input, "list").Output.ReplaceLineEndings("\n").Should().Be($"{line}\n1 annotation on 1 page of {input}.\n");
    }

    [Fact]
    public void A_review_is_listed_by_its_state_and_a_long_text_by_its_start()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [30 0 R 31 0 R] >>")
            .WithObject(30, $"<< /Subtype /Text /Contents ({new string('x', 200)}) >>")
            .WithObject(31, "<< /Subtype /Text /IRT 30 0 R /T (A) /State (Rejected) /Contents (no) >>")
            .BuildClassic(1));

        var lines = ToolRun.Of("annotations", input, "list").Output.ReplaceLineEndings("\n").Split('\n');

        lines[0].Length.Should().BeLessThan(120);
        lines[1].Should().Be("  page 1    reply           A: Rejected");
    }

    [Fact]
    public void A_document_without_annotations_lists_none()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);

        var text = ToolRun.Of("annotations", input, "list");
        var json = ToolRun.Of("annotations", input, "list", "--json");

        (text.ExitCode, text.Output.TrimEnd()).Should().Be((ToolExitCode.Success, $"No annotation in {input}."));
        using var listed = JsonDocument.Parse(json.Output);
        listed.RootElement.GetProperty("annotations").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public void A_listing_is_alone_on_the_standard_output_and_what_the_reader_met_is_beside_it()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Annotated("<< /Subtype /Square /Rect [0 0 1 1] >>").AsSpan()[..^20].ToArray());

        var run = ToolRun.Of("annotations", input, "list", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        using var listed = JsonDocument.Parse(run.Output);
        listed.RootElement.GetProperty("$schema").GetString().Should().EndWith("/annotations-1.json");
        run.Error.Should().Contain("xref.");
        ToolRun.Of("annotations", input, "list").Output.Should().Contain("xref.");
    }

    [Theory]
    [InlineData("""{ "page": 1, "type": "Widget" }""", "annotations[1]", "the face of a form field goes with its field, which the list does not have")]
    [InlineData("""{ "page": 1, "type": "Stamp", "stamp": "Draft" }""", "annotations[1]", "the list does not say what a stamp draws: adpdf stamp --as-annotation puts one")]
    [InlineData("""{ "page": 1, "type": "FileAttachment", "file": "a.txt", "icon": "Tag" }""", "annotations[1]", "the list does not have the file a pin holds")]
    [InlineData("""{ "page": 1, "type": "Redact", "overlay": "x", "quads": [] }""", "annotations[1]", "an annotation of type Redact is not written")]
    [InlineData("""{ "page": 1, "type": "Square" }""", "annotations[1]", "the list does not say where it lies: it has no 'area'")]
    [InlineData("""{ "page": 1, "type": "Highlight" }""", "annotations[1]", "the list does not say where it lies: it has no 'area'")]
    [InlineData("""{ "page": 1, "type": "Line" }""", "annotations[1]", "the list does not say where it lies: it has no 'points'")]
    [InlineData("""{ "page": 1, "type": "Line", "points": [[1, 2]] }""", "annotations[1]", "a line goes from a point to another")]
    [InlineData("""{ "page": 1, "type": "Ink" }""", "annotations[1]", "the list does not say where it lies: it has no 'strokes'")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9] }""", "annotations[1]", "the list does not say where it leads")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "action": "JavaScript" } }""", "annotations[1]", "it runs an action, JavaScript, which the list names without holding it")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 9 } }""", "annotations[1]", "it leads to page 9, which the document does not have")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 4 } }""", "annotations[1]", "it leads to page 4, which the document does not have")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "flags": ["Hidden", "Print"] }""", "annotations[1]", "it is neither shown nor printed, and one added would be")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "flags": ["NoView"] }""", "annotations[1]", "it is neither shown nor printed, and one added would be")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "repliesTo": { "number": 3, "generation": 0 } }""", "annotations[1]", "it answers an annotation it is not listed in the replies of")]
    [InlineData("""{ "page": 1, "type": "Foo", "area": [0, 0, 9, 9], "appearance": false }""", "annotations[1]", "it is of a type ISO 32000 does not name")]
    [InlineData("""{ "page": 1, "type": "", "area": [0, 0, 9, 9], "appearance": true }""", "annotations[1]", "it is of a type ISO 32000 does not name")]
    [InlineData("""{ "page": 1, "area": [0, 0, 9, 9], "appearance": false }""", "annotations[1]", "the document gives it no type")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "lineWidth": 2e9 }""", "annotations[1]", "a length is above 0 as it is written, with four decimals, and a billion points at most")]
    public void An_annotation_that_is_not_written_is_left_out_with_its_reason(string annotation, string where, string reason)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var list = $$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }, {{annotation}}] }""";

        var run = Add(directory, input, output, list, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        LeftOutOf(run).Should().Equal((where, reason));
        Add(directory, input, output, list, "--overwrite").Output.Should().Contain($"  left out: {where}: {reason}");
        using var document = new PdfReader().Open(output);
        document.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "flags": ["Print", "ReadOnly", "Invisible"] }""", "flags|the flag Invisible is not written", "flags|the flag ReadOnly is not written")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "flags": ["Print", "NoZoom"] }""", "flags|the flag NoZoom is not written")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "layer": "" }""", "layer|a layer without a name is not found by it")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "groupedWith": { "number": 1, "generation": 0 } }""", "groupedWith|annotations are written each by itself, not as a group")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "state": "Accepted" }""", "state|a state is given by a reply")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "lineWidth": 0 }""", "lineWidth|a shape is drawn with a line, 1 thick where the list says 0")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "richText": "Rich", "saying": "Plain" }""", "richText|a text is written as 'saying' has it, or 'richText' for a free text without one")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "richText": "Same", "saying": "Same" }""")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "modified": "2026-12-31T00:00:00Z" }""", "modified|an annotation is written with one date, 'at'")]
    [InlineData("""{ "points": [[0, 0], [9, 9]], "type": "Line", "endings": ["Fish", "None"] }""", "endings[0]|a line is ended with what ISO 32000 names alone: None was taken")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Link", "target": { "page": 2 }, "color": [1], "by": "A", "replies": [{ "saying": "a" }] }""", "by|a link is written without 'by'", "color|a link is written without 'color'", "replies|a link is not answered")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "replies": [{ "saying": " " }, { "saying": "ok" }, { "state": "Perhaps" }] }""", "replies[0]|it answers with neither a text nor a state", "replies[2]|it gives a state that ISO 32000 does not name")]
    [InlineData("""{ "area": [0, 0, 9, 9], "type": "Square", "object": { "number": 1, "generation": 0 }, "appearance": true, "color": [0] }""")]
    [InlineData("""{ "type": "Square", "area": [0, 0, 9, 9], "appearance": true }""", "color|the document gives it no color: it is written in the library's")]
    [InlineData("""{ "type": "Square", "area": [0, 0, 9, 9], "color": [1, 0, 0], "appearance": true }""")]
    [InlineData("""{ "type": "FreeText", "area": [0, 0, 9, 9], "richText": "One\nTwo", "appearance": true }""")]
    [InlineData("""{ "type": "FreeText", "area": [0, 0, 90, 90], "saying": "One\rTwo", "richText": "One\nTwo" }""")]
    [InlineData("""{ "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "saying": "r", "flags": ["Hidden", "Print"] }, { "state": "Accepted", "flags": ["Hidden", "Print"] }] }""", "replies[0]|it is neither shown nor printed, and one added would be")]
    [InlineData(
        """{ "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "type": "Highlight", "saying": "r", "quads": [], "color": [0, 0, 1], "opacity": 0.5, "layer": "L", "flags": ["Print", "Locked"] }] }""",
        "replies[0].type|an answer is written as a note, with no place of its own on the page",
        "replies[0].color|an answer is written without 'color'",
        "replies[0].opacity|an answer is written without 'opacity'",
        "replies[0].layer|an answer is written without 'layer'",
        "replies[0].flags|the flag Locked is not written")]
    [InlineData(
        """{ "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "saying": "r", "flags": ["Print", "NoView", "NoZoom", "ReadOnly"], "icon": "Key", "open": true, "richText": "R" }, { "saying": "r", "flags": [], "icon": "Note", "open": false }, { "state": "Accepted", "flags": ["Locked"], "icon": "Key", "color": [1, 0, 0], "layer": "L" }] }""",
        "replies[0].richText|a text is written as 'saying' has it, or 'richText' for a free text without one",
        "replies[0].icon|an answer is written without 'icon'",
        "replies[0].open|the window of an answer is written closed",
        "replies[0].flags|an answer is written to be shown and printed",
        "replies[0].flags|the flag ReadOnly is not written",
        "replies[1].flags|an answer is written to be shown and printed",
        "replies[2].color|an answer is written without 'color'",
        "replies[2].layer|an answer is written without 'layer'",
        "replies[2].flags|the flag Locked is not written")]
    public void A_member_that_is_not_written_is_left_out_and_the_rest_is_kept(string annotation, params string[] leftOut)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, $$"""{ "annotations": [{ "page": 1, {{annotation[1..]}}] }""", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        LeftOutOf(run).Select(static left => $"{left.Where["annotations[0].".Length..]}|{left.Reason}").Should().BeEquivalentTo(leftOut);
    }

    [Fact]
    public void The_window_of_a_note_is_passed_over_and_a_note_gets_its_own()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """
            { "isComplete": true, "annotations": [
              { "page": 1, "type": "Text", "area": [10, 10, 30, 30] },
              { "page": 1, "type": "Popup", "parent": { "number": 9, "generation": 0 }, "open": true } ] }
            """, "--json");

        LeftOutOf(run).Should().BeEmpty();
        using var document = new PdfReader().Open(output);
        document.Annotations.Count(static annotation => annotation is PdfNoteAnnotation).Should().Be(1);
    }

    [Fact]
    public void The_answers_to_what_is_left_out_are_said_to_be_left_out_too()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """
            { "annotations": [
              { "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [{ "replies": [{ "saying": "a" }] }] },
              { "page": 1, "type": "Stamp", "replies": [{ "saying": "a" }] },
              { "page": 1, "type": "Square", "area": [0, 0, 1e300, 9], "replies": [{ "saying": "a" }] },
              { "page": 1, "type": "Stamp", "replies": [] } ] }
            """, "--json");

        LeftOutOf(run).Where(static left => left.Reason == "what they answer is left out").Select(static left => left.Where)
            .Should().BeEquivalentTo("annotations[0].replies[0].replies", "annotations[1].replies", "annotations[2].replies");
    }

    [Fact]
    public void Annotations_are_put_page_after_page_whatever_the_order_of_the_list()
    {
        using var directory = new TempDirectory();
        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, """
            { "annotations": [
              { "page": 2, "type": "Square", "area": [0, 0, 9, 9] },
              { "page": 1, "type": "Circle", "area": [0, 0, 9, 9] },
              { "page": 2, "type": "Circle", "area": [0, 0, 9, 9] } ] }
            """);

        // The names of a page are read again each time another page was added to: a list that goes back and forth would take their product.
        AnnotationList.Read(notes, isUnbounded: false).Annotations.Select(static annotation => annotation.Where).Should().Equal("annotations[1]", "annotations[0]", "annotations[2]");
    }

    [Fact]
    public void One_name_given_twice_on_a_page_is_kept_once()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """
            { "annotations": [
              { "page": 1, "type": "Square", "area": [0, 0, 9, 9], "name": "n", "replies": [{ "saying": "r", "name": "n" }] },
              { "page": 2, "type": "Square", "area": [0, 0, 9, 9], "name": "n" } ] }
            """, "--json");

        LeftOutOf(run).Should().Equal(("annotations[0].replies[0].name", "another annotation of the page has the name in the list: a name is made up in its place"));
        using var document = new PdfReader().Open(output);
        document.Annotations.Count(static annotation => annotation.Name?.Value == "n").Should().Be(2);
    }

    [Fact]
    public void Reasons_are_said_once_with_their_count()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """
            { "annotations": [
              { "page": 1, "type": "Widget" }, { "page": 1, "type": "Square", "area": [0, 0, 9, 9] }, { "page": 2, "type": "Widget" }, { "page": 2, "type": "Widget" } ] }
            """, "--incremental");

        run.Output.Should().StartWith($"Added 1 annotation into {output}: incremental update, ")
            .And.Contain("  left out: annotations[0] and 2 more: the face of a form field goes with its field, which the list does not have");
    }

    /// <summary>What a list may not say: each is refused with its place, before the document is opened.</summary>
    [Theory]
    [InlineData("[]", "the list is not an object")]
    [InlineData("{", "is not JSON")]
    [InlineData("""{ "version": 2, "annotations": [] }""", "version")]
    [InlineData("""{ "version": 1 }""", "the list has no annotations")]
    [InlineData("""{ "annotations": [] }""", "annotations")]
    [InlineData("""{ "annotations": {} }""", "annotations")]
    [InlineData("""{ "notes": [] }""", "the list has a member 'notes' that annotations-1.json does not name")]
    [InlineData("""{ "$schema": 1, "annotations": [] }""", "$schema")]
    [InlineData("""{ "isComplete": 1, "annotations": [] }""", "isComplete")]
    [InlineData("""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }], "isComplete": false }""", "isComplete is false: a limit of the reader left annotations of the document out of the list. List them again with --no-limits, or take this member out")]
    [InlineData("""{ "annotations": [1] }""", "annotations[0]")]
    [InlineData("""{ "annotations": [], "annotations": [] }""", "is not JSON")]
    public void A_list_that_does_not_follow_its_schema_is_refused(string list, string because) => Refused(list, because);

    [Theory]
    [InlineData("""{ "page": 1 }""", "names no type: give its type, one of Caret, Circle, FreeText")]
    [InlineData("""{ "page": 1, "type": 3 }""", ".type")]
    [InlineData("""{ "page": 1, "type": "Fish" }""", ".type is 'Fish', none of Caret, ")]
    [InlineData("""{ "type": "Square", "area": [0, 0, 9, 9] }""", "names no page: give the page it is on, counted from 1")]
    [InlineData("""{ "page": 0, "type": "Square", "area": [0, 0, 9, 9] }""", ".page")]
    [InlineData("""{ "page": 1.5, "type": "Square", "area": [0, 0, 9, 9] }""", ".page")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "text": "x" }""", "has a member 'text' that annotations-1.json does not name")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "strokes": [] }""", "has a member 'strokes', which an annotation of type Text does not take")]
    [InlineData("""{ "page": 1, "type": "Widget", "area": "here" }""", ".area")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9] }""", ".area is not four numbers")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9, 9, 9] }""", ".area is not four numbers")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, "9"] }""", ".area[3]")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 1e999] }""", ".area[3]")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "at": "yesterday" }""", ".at")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "modified": "yesterday" }""", ".modified")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "at": "2026-13-01T00:00:00Z" }""", ".at is '2026-13-01T00:00:00Z', which names no moment")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "color": [1, 1] }""", ".color is no color")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "fill": [1, 2, 0] }""", ".fill is no color")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "opacity": 1.5 }""", ".opacity is no number from 0 to 1")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "flags": ["Bright"] }""", ".flags[0]")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "name": "" }""", ".name")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "appearance": "yes" }""", ".appearance")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "object": 3 }""", ".object")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "icon": "" }""", ".icon is '', which is no PDF name")]
    [InlineData("""{ "page": 1, "type": "Highlight", "quads": [[[0, 0], [1, 1]]] }""", ".quads[0] is not four points")]
    [InlineData("""{ "page": 1, "type": "Highlight", "quads": [[[0, 0], [1, 1], [2, 2], [3]]] }""", ".quads[0][3] is not a point")]
    [InlineData("""{ "page": 1, "type": "Line", "points": [[0, 0], [1, true]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "Line", "points": [[0, 0], [1, 1]], "endings": ["None"] }""", ".endings is not two endings")]
    [InlineData("""{ "page": 1, "type": "Ink", "strokes": [[[0, 0], [1, 1]], 3] }""", ".strokes[1]")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": {} }""", ".target leads nowhere")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 1, "uri": "a" } }""", ".target leads to several places")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "file": "a", "uri": "a" } }""", ".target leads to several places")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 1, "destination": "a" } }""", ".target gives a page and a destination")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "destination": "a", "zoom": 1 } }""", ".target says how a page is shown, 'zoom', and gives no page")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 1, "fit": "FitZ" } }""", ".target.fit is 'FitZ', none of ")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 1, "zoom": -1 } }""", ".target.zoom is no magnification")]
    [InlineData("""{ "page": 1, "type": "Link", "area": [0, 0, 9, 9], "target": { "page": 1, "colour": 1 } }""", ".target has a member 'colour'")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [3] }""", ".replies[0]")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [{ "saying": "a", "replies": [{ "saying": 3 }] }] }""", ".replies[0].replies[0].saying")]
    [InlineData("""{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [{ "said": "a" }] }""", ".replies[0] has a member 'said'")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "icon": "€" }""", ".icon is '€', which is no PDF name")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], 3] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], [1, 2, 3]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], ["a", 1]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], [1, "a"]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], [1e999, 1]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], [1, 1e999]] }""", ".points[1] is not a point")]
    [InlineData("""{ "page": 1, "type": "PolyLine", "points": [[1, 1], [2, 2]], "endings": ["None", "None", "None"] }""", ".endings is not two endings")]
    [InlineData("""{ "page": 1, "type": "Highlight", "quads": [[[1, 1], [2, 1], [1, 2], [2, 2], [3, 3]]] }""", ".quads[0] is not four points")]
    [InlineData("""{ "page": 1, "type": "Widget", "at": "today" }""", ".at is 'today'")]
    [InlineData("""{ "page": 1, "type": "Widget", "lineWidth": "thick" }""", ".lineWidth")]
    [InlineData("""{ "page": 1, "type": "Widget", "points": 3 }""", ".points")]
    [InlineData("""{ "page": 1, "type": "Widget", "target": 3 }""", ".target")]
    [InlineData("""{ "page": 1, "type": "Widget", "open": 3 }""", ".open")]
    [InlineData("""{ "page": 1, "type": "Widget", "color": [9] }""", ".color is no color")]
    [InlineData("""{ "page": 1, "type": "Widget", "flags": ["Nope"] }""", ".flags[0] is 'Nope'")]
    [InlineData("""{ "page": 1, "type": "Widget", "area": [9] }""", ".area is not four numbers")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "saying": "r", "page": -3 }] }""", ".replies[0].page is not a whole number")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "saying": "r", "opacity": 7 }] }""", ".replies[0].opacity is no number from 0 to 1")]
    [InlineData("""{ "page": 1, "type": "Text", "area": [0, 0, 9, 9], "replies": [{ "saying": "r", "modified": "today" }] }""", ".replies[0].modified is 'today'")]
    public void An_annotation_that_does_not_follow_the_schema_is_refused_with_its_place(string annotation, string because) =>
        Refused($$"""{ "annotations": [{ "page": 2, "type": "Square", "area": [0, 0, 9, 9] }, {{annotation}}] }""", $"annotations[1]{(because[0] == '.' ? string.Empty : " ")}{because}");

    [Fact]
    public void Answers_past_the_depth_a_list_nests_are_refused()
    {
        var replies = new StringBuilder();

        for (var level = 0; level < 100_000; level++)
        {
            replies.Append("""{"saying":"a","replies":[""");
        }

        Refused($$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [{{replies}}""", "is not JSON");
    }

    [Fact]
    public void Answers_are_read_to_the_last_level_a_list_nests()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        // The object, the array, the annotation, then two levels an answer: the last of thirty ends with an array, the sixty-fourth level.
        static string Of(int answers, string last) => $$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9]{{string.Concat(Enumerable.Repeat(""", "replies": [{ "saying": "a" """, answers))}}{{last}}{{string.Concat(Enumerable.Repeat("}]", answers))}} }] }""";

        Add(directory, input, output, Of(30, """, "replies": []""")).ExitCode.Should().Be(ToolExitCode.Success);
        Add(directory, input, output, Of(31, string.Empty), "--overwrite").Error.Should().Contain("is not JSON");
    }

    public static TheoryData<string> Bounds => ["points", "text", "layers", "layer name"];

    [Theory]
    [MemberData(nameof(Bounds))]
    public void What_an_annotation_is_made_of_is_bounded_unless_the_list_is_trusted(string bound)
    {
        const string Square = """{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], """;
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        // One more than each bound, which the list at the bound does not pass.
        string Of(int past) => bound switch
        {
            "points" => $$"""{ "annotations": [{ "page": 1, "type": "PolyLine", "points": [{{string.Join(',', Enumerable.Repeat("[0,0]", AnnotationList.MaxPoints - 3 + past))}},[9,9]] }, { "page": 1, "type": "PolyLine", "points": [[1, 1], [2, 2]] }] }""",
            "text" => $$"""{ "annotations": [{{Square}} "saying": "{{new string('a', AnnotationList.MaxText + past)}}" }] }""",
            "layers" => $$"""{ "annotations": [{{string.Join(',', Enumerable.Range(1, AnnotationList.MaxLayers + past).Select(static layer => $$"""{{Square}} "layer": "{{layer}}" }"""))}}, {{Square}} "layer": "" }] }""",
            _ => $$"""{ "annotations": [{{Square}} "layer": "{{new string('a', AnnotationList.MaxLayerName + past)}}" }] }""",
        };

        var refused = Add(directory, input, output, Of(1));
        var trusted = Add(directory, input, output, Of(1), "--no-limits", "--overwrite");
        var held = Add(directory, input, output, Of(0), "--overwrite");

        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().Contain(bound switch
        {
            "points" => "annotations[1].points is past the 1000000 points a list may have. Run with --no-limits",
            "text" => "annotations[0].saying is past the 1000000 characters a text may have. Run with --no-limits",
            "layers" => "annotations[200].layer is past the 200 layers a list may name. Run with --no-limits",
            _ => "annotations[0].layer is past the 250 characters the name of a layer may have. Run with --no-limits",
        });
        (trusted.ExitCode, held.ExitCode).Should().Be((ToolExitCode.Success, ToolExitCode.Success), trusted.Error + held.Error);
    }

    [Fact]
    public void Strokes_without_a_point_are_bounded_as_points_are()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, $$"""{ "annotations": [{ "page": 1, "type": "Ink", "strokes": [{{string.Join(',', Enumerable.Repeat("[]", AnnotationList.MaxPoints + 1))}}] }] }""");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("annotations[0].strokes[1000000] is past the 1000000 points a list may have. Run with --no-limits");
    }

    [Fact]
    public void A_listing_a_limit_cut_is_not_added()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 400 } };
        using var cut = new PdfReader(options).Open(ImposedDocument.Of(
            ["/Annots [40 0 R 41 0 R]"],
            more: static file => file.WithObject(40, "<< /Subtype /Text /Rect [0 0 9 9] >>").WithObject(41, $"{new string(' ', 600)}<< /Subtype /Text >>")));

        var run = Add(directory, input, output, cut.Annotations.ToJson());

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("isComplete is false: a limit of the reader left annotations of the document out of the list.");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_date_without_end_is_refused_briefly()
    {
        var run = ToolRun.Of("annotations", "a.pdf", "remove", "--before", new string('2', 100_000), "-o", "b.pdf");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Length.Should().BeLessThan(500);
    }

    [Fact]
    public void The_help_names_what_the_verb_does()
    {
        ToolRun.Of("--help").Output.Should().Contain("  annotations ").And.Contain("List the annotations of a document, add those a JSON file describes, or remove some.");
        ToolRun.Of("annotations", "--help").Output.Should().StartWith("Usage: adpdf annotations FILE list | add NOTES.json -o OUT | remove -o OUT [options]\n");
    }

    [Fact]
    public void What_a_refusal_quotes_is_cut()
    {
        Refused($$"""{ "annotations": [{ "page": 1, "type": "{{new string('A', 100_000)}}" }] }""", $"annotations[0].type is '{new string('A', 199)}");
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        Add(directory, input, output, $$"""{ "annotations": [{ "page": 1, "type": "Square", "{{new string('A', 100_000)}}": 1 }] }""").Error.Length.Should().BeLessThan(1000);
        var named = $$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "name": "{{new string('A', 100_000)}}" }] }""";
        Add(directory, input, output, named).ExitCode.Should().Be(ToolExitCode.Success);
        var again = Add(directory, output, output, named, "--overwrite");
        again.ExitCode.Should().Be(ToolExitCode.Usage);
        again.Error.Length.Should().BeLessThan(1000);
    }

    [Fact]
    public void A_list_of_more_annotations_than_the_bound_is_refused_unless_it_is_trusted()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        // Left out, each of them, which counts as much: the reading is what the bound is for.
        string Many(int count) => $$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }{{string.Concat(Enumerable.Repeat(""", { "page": 1, "type": "Popup" }""", count - 1))}}] }""";

        Add(directory, input, output, Many(AnnotationList.MaxAnnotations)).ExitCode.Should().Be(ToolExitCode.Success);
        var refused = Add(directory, input, output, Many(AnnotationList.MaxAnnotations + 1), "--overwrite");
        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().Contain("annotations[20000] is past the 20000 annotations a list may have. Run with --no-limits to read past it, for a file you trust.");
        Add(directory, input, output, Many(AnnotationList.MaxAnnotations + 1), "--overwrite", "--no-limits").ExitCode.Should().Be(ToolExitCode.Success);

        // The answers count with what they answer; these say nothing, and are left out.
        var answers = $$"""{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "replies": [{{string.Join(',', Enumerable.Repeat("{}", AnnotationList.MaxAnnotations))}}] }] }""";
        Add(directory, input, output, answers, "--overwrite").Error.Should().Contain("annotations[0].replies[19999] is past the 20000 annotations a list may have.");
    }

    [Fact]
    public void A_list_longer_than_the_bound_is_refused_unless_it_is_trusted()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var notes = Path.Combine(directory.Path, "notes.json");
        var list = """{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }] }""";

        using (var file = new FileStream(notes, FileMode.Create))
        {
            file.Write(Encoding.UTF8.GetBytes(list));
            var blank = new byte[1 << 20];
            blank.AsSpan().Fill((byte)' ');

            while (file.Length <= AnnotationList.MaxLength)
            {
                file.Write(blank);
            }

            file.SetLength(AnnotationList.MaxLength);
        }

        ToolRun.Of("annotations", input, "add", notes, "-o", output).ExitCode.Should().Be(ToolExitCode.Success);
        File.AppendAllText(notes, " ");
        var refused = ToolRun.Of("annotations", input, "add", notes, "-o", output);
        refused.ExitCode.Should().Be(ToolExitCode.Unreadable);
        refused.Error.Should().Contain("--no-limits");
        ToolRun.Of("annotations", input, "add", notes, "-o", output, "--overwrite", "--no-limits").ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Fact]
    public void A_page_the_document_lacks_is_refused_with_its_place()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """{ "annotations": [{ "page": 4, "type": "Square", "area": [0, 0, 9, 9] }] }""");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain($"annotations[0].page: page 4 is past the 3 pages of {input}.");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_list_added_twice_is_refused_by_the_names_it_gives()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        const string List = """{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9], "name": "n" }] }""";
        Add(directory, input, output, List).ExitCode.Should().Be(ToolExitCode.Success);

        var again = Add(directory, output, output, List);

        again.ExitCode.Should().Be(ToolExitCode.Usage);
        again.Error.Should().Contain("annotations[0].name: Page 1 has an annotation known as n already: give this one another name.");
    }

    [Fact]
    public void A_list_that_adds_nothing_writes_no_file()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var one = Add(directory, input, output, """{ "annotations": [{ "page": 1, "type": "Widget" }] }""");
        var two = Add(directory, input, output, """{ "annotations": [{ "page": 1, "type": "Widget" }, { "page": 1, "type": "Widget" }] }""");
        var windows = Add(directory, input, output, """{ "annotations": [{ "page": 1, "type": "Popup" }] }""");

        (one.ExitCode, two.ExitCode, windows.ExitCode).Should().Be((ToolExitCode.Usage, ToolExitCode.Usage, ToolExitCode.Usage));
        one.Error.Should().Contain("holds no annotation that is written: annotations[0]: the face of a form field goes with its field, which the list does not have.");
        two.Error.Should().Contain("which the list does not have, and 1 more.");
        windows.Error.Should().Contain("holds no annotation that is written.");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void An_annotation_that_breaks_a_claim_is_refused_unless_the_claim_may_go()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var claiming = Corpus.PathOf("documents/archival/libreoffice-report-pdfa2b.pdf");

        // PDF/A has no mark that is on the paper and not on the screen.
        const string List = """{ "annotations": [{ "page": 1, "type": "Square", "area": [50, 50, 90, 90], "flags": ["Print", "NoView"] }] }""";

        var refused = Add(directory, claiming, output, List);
        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Contain("annotations[0]: ").And.Contain("pass --remove-broken-claims").And.NotContain("RemoveBrokenClaims");
        File.Exists(output).Should().BeFalse();
        Add(directory, claiming, output, List, "--remove-broken-claims").ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Fact]
    public void A_page_that_cannot_be_edited_is_left_to_a_repair()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page /MediaBox [0 0 612 792] >>] /Count 1 >>")
            .BuildClassic(1));

        var run = Add(directory, input, output, """{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }] }""");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Contain("repair the document's page tree first");
    }

    [Fact]
    public void The_list_is_never_replaced_by_the_document()
    {
        using var directory = new TempDirectory();
        var (input, _) = Files(directory);
        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, "{}");

        var run = ToolRun.Of("annotations", input, "add", notes, "-o", notes, "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain("is the list of the annotations to add, which the document would replace");
        File.ReadAllText(notes).Should().Be("{}");
    }

    [Theory]
    [InlineData("Missing arguments: FILE, then the action.")]
    [InlineData("Missing argument: the action, list, add or remove.", "a.pdf")]
    [InlineData("Unknown action 'show': list, add or remove.", "a.pdf", "show")]
    [InlineData("Unexpected argument 'b'.", "a.pdf", "list", "b")]
    [InlineData("Unexpected argument 'c'.", "a.pdf", "add", "b", "c")]
    [InlineData("Missing argument: the JSON file of the annotations to add.", "a.pdf", "add")]
    [InlineData("Unexpected argument 'x'.", "a.pdf", "remove", "x", "-o", "b.pdf")]
    [InlineData("Missing option: -o OUT.", "a.pdf", "remove")]
    [InlineData("Option '--remove-broken-claims' goes with add only.", "a.pdf", "remove", "--remove-broken-claims", "-o", "b.pdf")]
    [InlineData("Option '--type' goes with remove only.", "a.pdf", "list", "--type", "Text")]
    [InlineData("Option '--pages' goes with remove only.", "a.pdf", "add", "n.json", "-o", "b.pdf", "--pages", "1")]
    [InlineData("Option '--output' goes with add and remove only.", "a.pdf", "list", "-o", "b.pdf")]
    [InlineData("Option '--remove-broken-claims' goes with add only.", "a.pdf", "list", "--remove-broken-claims")]
    [InlineData("Missing option: -o OUT.", "a.pdf", "add", "b.json")]
    public void A_wrong_command_line_is_refused(string because, params string[] arguments)
    {
        var run = ToolRun.Of(["annotations", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain(because);
    }

    [Fact]
    public void What_the_verb_writes_follows_its_schema_and_the_list_it_reads_the_library_s()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, """{ "annotations": [{ "page": 1, "type": "Square", "area": [0, 0, 9, 9] }, { "page": 1, "type": "Widget" }] }""", "--json");

        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.AnnotationsSchema.Value, json, "add");
        using var listed = Listed(output);
        AnnotationJsonTests.Follows(listed.RootElement.GetRawText());
    }

    private const string Letter = "/MediaBox [0 0 612 792]";

    /// <summary>Notes of two authors, on two pages, at four moments: one is answered, and has a window, and one does not say when.</summary>
    private const string Notes = """
        { "annotations": [
          { "page": 1, "type": "Highlight", "area": [10, 10, 90, 20], "by": "A", "saying": "one", "at": "2026-12-01T09:00:00Z", "replies": [{ "by": "B", "saying": "answer", "at": "2026-12-09T09:00:00Z" }] },
          { "page": 1, "type": "Square", "area": [10, 40, 90, 60], "by": "B", "saying": "two", "at": "2026-12-18T00:00:00Z" },
          { "page": 2, "type": "Highlight", "area": [10, 10, 90, 20], "by": "B", "saying": "three", "at": "2026-12-18T10:30:00+01:00" },
          { "page": 3, "type": "Circle", "area": [10, 10, 90, 20], "saying": "four" },
          { "page": 3, "type": "Link", "area": [10, 40, 90, 60], "saying": "five", "target": { "page": 1 } } ] }
        """;

    [Theory]
    [InlineData(6, "five")]
    [InlineData(4, "two four five", "--type", "highlight")]
    [InlineData(1, "one answer three four five", "--type", "Square")]
    [InlineData(5, "four five", "--type", "Highlight", "--type", "SQUARE")]
    [InlineData(1, "one answer two three four", "--type", "Link")]
    [InlineData(3, "two three four five", "--by", "A")]
    [InlineData(5, "four five", "--by", "A", "--by", "B")]
    [InlineData(0, "one answer two three four five", "--by", "a")]
    [InlineData(3, "two three four five", "--before", "2026-12-08")]
    [InlineData(1, "one answer two four five", "--after", "2026-12-18")]
    [InlineData(2, "one answer four five", "--after", "2026-12-17")]
    [InlineData(4, "three four five", "--before", "2026-12-18T09:30:00z")]
    [InlineData(1, "one answer three four five", "--after", "2026-12-17T23:59:59Z", "--before", "2026-12-18T00:00:01Z")]
    [InlineData(1, "one answer two four five", "--pages", "2")]
    [InlineData(0, "one answer two three four five", "--pages", "3", "--type", "Square")]
    [InlineData(0, "one answer two three four five", "--type", "OfOurOwn")]
    public void The_annotations_every_condition_takes_are_removed(int removed, string left, params string[] conditions)
    {
        using var directory = new TempDirectory();
        var (input, noted) = Files(directory);
        var output = Path.Combine(directory.Path, "removed.pdf");
        Add(directory, input, noted, Notes).ExitCode.Should().Be(ToolExitCode.Success);

        var run = ToolRun.Of(["annotations", noted, "remove", "-o", output, "--json", .. conditions]);
        var text = ToolRun.Of(["annotations", noted, "remove", "-o", output, "--overwrite", .. conditions]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.Evaluate(CorpusToolTests.AnnotationsSchema.Value, json, left);
        json.RootElement.GetProperty("removed").GetInt32().Should().Be(removed);
        text.Output.Should().StartWith($"Removed {(removed == 0 ? "no annotation" : removed == 1 ? "1 annotation" : $"{removed} annotations")} from {output}: full rewrite, ");
        text.Error.TrimEnd().Should().Be(conditions switch
        {
            [_, "OfOurOwn"] => "No annotation of the document is of the kind OfOurOwn.",
            [_, "a"] => "No annotation of the document is by a.",
            _ => string.Empty,
        }).And.Be(run.Error.TrimEnd());
        using var document = new PdfReader().Open(output);
        string.Join(' ', document.Annotations.Where(static annotation => annotation is not PdfPopupAnnotation).Select(static annotation => annotation.Contents)).Should().Be(left);
    }

    [Theory]
    [InlineData("Invalid value 'widget' of --type: the face of a form field stays, or the field would have none.", "--type", "widget")]
    [InlineData("Invalid value '\u0100' of --type: no kind of annotation has that name.", "--type", "\u0100")]
    [InlineData("Invalid value '18/12/2026' of --before: a day, 2026-12-18, or a moment with its offset, 2026-12-18T10:30:00+01:00.", "--before", "18/12/2026")]
    [InlineData("Invalid value '2026-02-30T00:00:00Z' of --after: a day, ", "--after", "2026-02-30T00:00:00Z")]
    [InlineData("Invalid value '2026-12-18T10:30:00' of --after: a day, ", "--after", "2026-12-18T10:30:00")]
    [InlineData("Invalid value '2026-12-18T10:30:00+0100' of --before: ", "--before", "2026-12-18T10:30:00+0100")]
    [InlineData("Options '--after' and '--before' leave no moment between them.", "--after", "2026-12-18", "--before", "2026-12-18")]
    [InlineData("Invalid pages '4': ", "--pages", "4")]
    [InlineData("Invalid pages 'x-', at character ", "--pages", "x-")]
    public void A_condition_that_is_none_is_refused(string because, params string[] conditions)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of(["annotations", input, "remove", "-o", output, .. conditions]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {because}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void An_annotation_a_page_cannot_lose_leaves_the_document_to_a_repair()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [30 0 R] >>] /Count 1 >>")
            .WithObject(30, "<< /Subtype /Square /Rect [0 0 9 9] >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        foreach (string[] verb in (string[][])[["annotations", input, "remove"], ["flatten", input]])
        {
            var run = ToolRun.Of([.. verb, "-o", output]);

            run.ExitCode.Should().Be(ToolExitCode.Unreadable);
            run.Error.Should().StartWith($"adpdf: {input}: ").And.Contain("age 1 ").And.Contain("repair");
            File.Exists(output).Should().BeFalse();
        }
    }

    private static (string Input, string Output) Files(TempDirectory directory) => (ToolRun.WriteFile(directory, ImposedDocument.Of([Letter, Letter, Letter])), Path.Combine(directory.Path, "out.pdf"));

    private static byte[] Annotated(string annotation) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [30 0 R] >>")
        .WithObject(30, annotation)
        .BuildClassic(1);

    private static ToolRun Add(TempDirectory directory, string input, string output, string list, params string[] options)
    {
        var notes = Path.Combine(directory.Path, "notes.json");
        File.WriteAllText(notes, list);
        return ToolRun.Of(["annotations", input, "add", notes, "-o", output, .. options]);
    }

    private static JsonDocument Listed(string file)
    {
        var run = ToolRun.Of("annotations", file, "list", "--json");
        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        return JsonDocument.Parse(run.Output);
    }

    private static List<(string Where, string Reason)> LeftOutOf(ToolRun run)
    {
        using var json = JsonDocument.Parse(run.Output);
        return [.. json.RootElement.GetProperty("leftOut").EnumerateArray().Select(static left => (left.GetProperty("where").GetString()!, left.GetProperty("reason").GetString()!))];
    }

    private static void Refused(string list, string because)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = Add(directory, input, output, list);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: {Path.Combine(directory.Path, "notes.json")}: ").And.Contain(because).And.NotContain("   at ");
        File.Exists(output).Should().BeFalse();
    }

    /// <summary>Holds each member <paramref name="given"/> has to what <paramref name="written"/> lists, numbers to a hundredth.</summary>
    private static void Same(JsonElement given, JsonElement written, string where)
    {
        switch (given.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var member in given.EnumerateObject())
                {
                    // What is drawn makes the area of a mark over lines or along them, and a date is the same instant whatever its offset.
                    if (member.Name == "area" && (given.TryGetProperty("points", out _) || given.TryGetProperty("strokes", out _) || given.TryGetProperty("quads", out _) || given.TryGetProperty("callout", out _)))
                    {
                        continue;
                    }

                    written.TryGetProperty(member.Name, out var other).Should().BeTrue($"{where}.{member.Name} is listed: {written.GetRawText()}");

                    if (member.Name == "at")
                    {
                        other.GetDateTimeOffset().Should().Be(member.Value.GetDateTimeOffset(), where);
                        continue;
                    }

                    if (member.Name == "callout")
                    {
                        // From the point it shows, the library draws the line its own way.
                        Same(member.Value[0], other[0], $"{where}.callout[0]");
                        continue;
                    }

                    Same(member.Value, other, $"{where}.{member.Name}");
                }

                break;
            case JsonValueKind.Array:
                written.GetArrayLength().Should().Be(given.GetArrayLength(), where);

                foreach (var (one, other) in given.EnumerateArray().Zip(written.EnumerateArray()))
                {
                    Same(one, other, $"{where}[]");
                }

                break;
            case JsonValueKind.Number:
                written.GetDouble().Should().BeApproximately(given.GetDouble(), 0.01, where);
                break;
            default:
                written.ToString().Should().Be(given.ToString(), where);
                break;
        }
    }
}
