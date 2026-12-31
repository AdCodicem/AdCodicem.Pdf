using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's outline as JSON (#1115): written as <c>docs/website/static/schemas/outline-1.json</c> says, read back as the same
/// value, and refused where it is not an outline's or passes a bound.
/// </summary>
public class OutlineJsonTests
{
    /// <summary>The schema, built once: the schema registry refuses a second registration of its URI.</summary>
    private static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(SchemaPath)));

    private static string SchemaPath => Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "outline-1.json");

    [Fact]
    public void An_outline_is_written_as_its_schema_describes()
    {
        var outline = new PdfOutline(
        [
            new PdfOutlineItem("Été", PdfOutlineTarget.ToPage((PdfPageIndex)0))
            {
                IsOpen = true,
                IsBold = true,
                IsItalic = true,
                Color = new PdfRgbColor(1, 0.5, 0),
                Children = [new PdfOutlineItem("Below", PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.XYZ, Left = 1.5, Top = 2, Zoom = (PdfMagnification)1.25 }))],
            },
            new PdfOutlineItem("Group"),
            new PdfOutlineItem("Named", PdfOutlineTarget.ToNamedDestination("chapter")),
            new PdfOutlineItem("File", PdfOutlineTarget.ToRemote("b.pdf", new PdfDestination((PdfPageIndex)2))),
            new PdfOutlineItem("Attached", PdfOutlineTarget.ToEmbedded("c.pdf", "end")),
            new PdfOutlineItem("Site", PdfOutlineTarget.ToUri("https://example.org/")),
        ]);
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.LowerRoman, null, 1)]);

        var json = outline.ToJson(labels);

        json.Should().Be("""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/outline-1.json",
              "version": 1,
              "items": [
                {
                  "title": "Été",
                  "page": 1,
                  "label": "i",
                  "open": true,
                  "color": [
                    1,
                    0.5,
                    0
                  ],
                  "bold": true,
                  "italic": true,
                  "children": [
                    {
                      "title": "Below",
                      "page": 2,
                      "fit": "XYZ",
                      "left": 1.5,
                      "top": 2,
                      "zoom": 1.25,
                      "label": "ii"
                    }
                  ]
                },
                {
                  "title": "Group"
                },
                {
                  "title": "Named",
                  "destination": "chapter"
                },
                {
                  "title": "File",
                  "file": "b.pdf",
                  "page": 3
                },
                {
                  "title": "Attached",
                  "attachment": "c.pdf",
                  "destination": "end"
                },
                {
                  "title": "Site",
                  "uri": "https://example.org/"
                }
              ]
            }
            """.ReplaceLineEndings("\n"));
        Follows(json).Should().BeTrue();
        Read(json).Should().Be(outline);
    }

    [Fact]
    public void An_empty_outline_is_written_and_read()
    {
        var json = PdfOutline.Empty.ToJson();

        json.Should().Contain("\"items\": []");
        Follows(json).Should().BeTrue();
        Read(json).Should().Be(PdfOutline.Empty);
    }

    [Fact]
    public void The_schema_is_one_and_names_the_uri_the_outline_writes()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(SchemaPath));

        MetaSchemas.Draft202012.Evaluate(schema.RootElement).IsValid.Should().BeTrue("the schema is a draft 2020-12 schema");
        schema.RootElement.GetProperty("$id").GetString().Should().Be(OutlineJson.SchemaUri);
    }

    [Fact]
    public void Any_outline_reads_back_from_its_json_as_itself()
    {
        var text = Gen.ArrayOf(Gen.Elements('a', 'Z', ' ', '"', '\\', '/', 'é', '\u20AC', '\0', '\n', '\u200F', '\uFFFD'), 6).Select(static characters => new string(characters));
        var filled = text.Where(static value => value.Length > 0);
        var number = Gen.OneOf(Gen.Constant((double?)null), Gen.Choose(-100_000, 100_000).Select(static value => (double?)(value / 7d)));
        var destination =
            from page in Gen.OneOf(Gen.Choose(0, 20), Gen.Constant(int.MaxValue))
            from fit in Gen.Elements("XYZ", "Fit", "FitH", "FitV", "FitR", "FitB", "FitBH", "FitBV")
            from left in number
            from top in number
            from right in number
            from bottom in number
            from zoom in number
            select new PdfDestination((PdfPageIndex)page) { Fit = PdfDestinationFit.Create(fit), Left = left, Top = top, Right = right, Bottom = bottom, Zoom = PdfMagnification.TryCreate(Math.Abs(zoom ?? 0), out var z) ? z : null };
        var remote = Gen.OneOf(Gen.Constant(default(PdfRemoteDestination)), destination.Select(static page => (PdfRemoteDestination)page), filled.Select(static name => (PdfRemoteDestination)name));
        var target = Gen.OneOf(
            Gen.Constant((PdfOutlineTarget?)null),
            destination.Select(static page => (PdfOutlineTarget?)PdfOutlineTarget.ToPage(page)),
            filled.Select(static name => (PdfOutlineTarget?)PdfOutlineTarget.ToNamedDestination(name)),
            Gen.Elements("https://example.org/?a=\"b\"", "x").Select(static uri => (PdfOutlineTarget?)PdfOutlineTarget.ToUri(uri)),
            from file in filled from opened in remote select (PdfOutlineTarget?)PdfOutlineTarget.ToRemote(file, opened),
            from attachment in filled from opened in remote select (PdfOutlineTarget?)PdfOutlineTarget.ToEmbedded(attachment, opened));
        var amount = Gen.Choose(0, 3).Select(static third => third / 3d);
        var color = Gen.OneOf(Gen.Constant((PdfRgbColor?)null), from red in amount from green in amount from blue in amount select (PdfRgbColor?)new PdfRgbColor(red, green, blue));
        var item =
            from title in text
            from leads in target
            from shown in color
            from flags in Gen.Choose(0, 7)
            from depth in Gen.Choose(0, 4)
            select (Depth: depth, Item: new PdfOutlineItem(title, leads) { Color = shown, IsOpen = (flags & 1) != 0, IsBold = (flags & 2) != 0, IsItalic = (flags & 4) != 0 });

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(300), Prop.ForAll(Gen.ListOf(item).ToArbitrary(), items =>
        {
            var outline = PdfOutline.Empty;

            // Each item goes under the last one, as deep as it says or as the outline goes.
            foreach (var (depth, given) in items)
            {
                outline = outline.Count == 0 || depth == 0 ? outline.Add(given) : outline.Replace(outline.Items.Count - 1, Below(outline.Items[^1], given, depth - 1));
            }

            var json = outline.ToJson();
            return Read(json).Equals(outline) && Follows(json) && Read(json).ToJson() == json;
        }));

        static PdfOutlineItem Below(PdfOutlineItem item, PdfOutlineItem given, int depth) =>
            depth == 0 || item.Children.Count == 0 ? item.Add(given) : item.Replace(item.Children.Count - 1, Below(item.Children[^1], given, depth - 1));
    }

    [Fact]
    public void An_outline_a_hundred_thousand_levels_deep_is_written_and_read_where_the_caller_lets_it()
    {
        var item = new PdfOutlineItem("Deepest");

        for (var level = 1; level < 100_000; level++)
        {
            item = new PdfOutlineItem("Level") { Children = [item] };
        }

        var outline = new PdfOutline([item]);
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = int.MaxValue }))
        {
            outline.WriteJson(writer);
        }

        PdfOutline.FromJson(buffer.WrittenSpan, out _, new PdfOutlineJsonOptions { MaxDepth = 100_000 }).Should().Be(outline);
        Refused(buffer.WrittenSpan.ToArray(), PdfOutlineJsonOptions.Default).Should().Contain("1000 levels, PdfOutlineJsonOptions.MaxDepth");
    }

    [Theory]
    [InlineData("""{"version":1,"items":[{"title":"A","children":[{"title":"B"}]}]}""", 1, 9, 9, "MaxDepth")]
    [InlineData("""{"version":1,"items":[{"title":"A","children":[{"title":"B"}]},{"title":"C"}]}""", 2, 2, 9, "MaxItems")]
    [InlineData("""{"version":1,"items":[{"title":"Long"}]}""", 1, 1, 3, "MaxTitleLength")]
    public void Json_past_a_bound_is_refused_naming_it_and_read_at_it(string json, int depth, int items, int title, string named)
    {
        var options = new PdfOutlineJsonOptions { MaxDepth = depth, MaxItems = items, MaxTitleLength = title };

        Refused(Encoding.UTF8.GetBytes(json), options).Should().Contain($"PdfOutlineJsonOptions.{named}");
        PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out _, options with { MaxDepth = depth + 1, MaxItems = items + 1, MaxTitleLength = title + 1 })
            .Count.Should().BePositive();
    }

    [Fact]
    public void A_bound_is_one_at_least()
    {
        foreach (var given in (Func<object>[])[() => new PdfOutlineJsonOptions { MaxDepth = 0 }, () => new PdfOutlineJsonOptions { MaxItems = 0 }, () => new PdfOutlineJsonOptions { MaxTitleLength = 0 }])
        {
            given.Should().Throw<ArgumentOutOfRangeException>();
        }

        PdfOutline.FromJson("""{"version":1,"items":[{"title":"A"}]}"""u8, out _, new PdfOutlineJsonOptions { MaxDepth = int.MaxValue, MaxItems = int.MaxValue, MaxTitleLength = int.MaxValue })
            .Count.Should().Be(1, "each bound is raised as far as it goes");

        var item = new PdfOutlineItem("Deepest");

        for (var level = 1; level < 100; level++)
        {
            item = new PdfOutlineItem("Level") { Children = [item] };
        }

        PdfOutline.FromJson(Encoding.UTF8.GetBytes(new PdfOutline([item]).ToJson()), out _, new PdfOutlineJsonOptions { MaxDepth = int.MaxValue })
            .Count.Should().Be(100);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"items":[]}""")]
    [InlineData("""{"version":2,"items":[]}""")]
    [InlineData("""{"version":"1","items":[]}""")]
    [InlineData("""{"version":1.5,"items":[]}""")]
    [InlineData("""{"version":1,"version":1,"items":[]}""")]
    [InlineData("""{"version":1,"items":[],"items":[]}""")]
    [InlineData("""{"version":1,"items":{}}""")]
    [InlineData("""{"version":1,"items":[]} {}""")]
    [InlineData("""{"version":1,"items":[]""")]
    [InlineData("""{"version":1,"items":[{"title":"A" """)]
    [InlineData("""{"version":1,"items":[1]}""")]
    [InlineData("""{"version":1,"items":[[]]}""")]
    public void What_is_no_outline_is_refused(string json) =>
        Refused(Encoding.UTF8.GetBytes(json), PdfOutlineJsonOptions.Default).Should().NotBeEmpty().And.NotContain("not valid Unicode", "the refusal says what is wrong");

    [Fact]
    public void A_magnification_of_zero_keeps_the_viewer_s_and_is_not_written_again()
    {
        var read = PdfOutline.FromJson("""{"version":1,"items":[{"title":"A","page":1,"fit":"XYZ","left":2,"zoom":0}]}"""u8, out _);

        read.Should().Be(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage(new PdfDestination(default) { Fit = PdfDestinationFit.XYZ, Left = 2 }))]));
        read.ToJson().Should().NotContain("zoom");
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"title\":null")]
    [InlineData("\"title\":\"A\",\"title\":\"A\"")]
    [InlineData("\"title\":\"A\",\"page\":0")]
    [InlineData("\"title\":\"A\",\"page\":2147483649")]
    [InlineData("\"title\":\"A\",\"page\":1.5")]
    [InlineData("\"title\":\"A\",\"page\":\"1\"")]
    [InlineData("\"title\":\"A\",\"page\":1,\"fit\":\"Whole\"")]
    [InlineData("\"title\":\"A\",\"fit\":\"Fit\"")]
    [InlineData("\"title\":\"A\",\"left\":1")]
    [InlineData("\"title\":\"A\",\"top\":1")]
    [InlineData("\"title\":\"A\",\"right\":1")]
    [InlineData("\"title\":\"A\",\"bottom\":1")]
    [InlineData("\"title\":\"A\",\"zoom\":1")]
    [InlineData("\"title\":\"A\",\"page\":1,\"zoom\":-1")]
    [InlineData("\"title\":\"A\",\"page\":1,\"left\":\"1\"")]
    [InlineData("\"title\":\"A\",\"page\":1,\"left\":1e999")]
    [InlineData("\"title\":\"A\",\"page\":1,\"destination\":\"d\"")]
    [InlineData("\"title\":\"A\",\"uri\":\"u\",\"page\":1")]
    [InlineData("\"title\":\"A\",\"uri\":\"u\",\"destination\":\"d\"")]
    [InlineData("\"title\":\"A\",\"uri\":\"\u00E9\"")]
    [InlineData("\"title\":\"A\",\"file\":\"f\",\"attachment\":\"a\"")]
    [InlineData("\"title\":\"A\",\"file\":\"f\",\"uri\":\"u\"")]
    [InlineData("\"title\":\"A\",\"attachment\":\"a\",\"action\":\"Launch\"")]
    [InlineData("\"title\":\"A\",\"action\":\"Launch\",\"page\":1")]
    [InlineData("\"title\":\"A\",\"open\":1")]
    [InlineData("\"title\":\"A\",\"partial\":\"yes\"")]
    [InlineData("\"title\":\"A\",\"color\":\"red\"")]
    [InlineData("\"title\":\"A\",\"color\":[1,0]")]
    [InlineData("\"title\":\"A\",\"color\":[1,0,0,0]")]
    [InlineData("\"title\":\"A\",\"color\":[1,0,1.1]")]
    [InlineData("\"title\":\"A\",\"color\":[-0.1,0,1]")]
    [InlineData("\"title\":\"A\",\"children\":{}")]
    public void An_item_that_is_none_is_refused(string members)
    {
        var json = $$"""{"version":1,"items":[{{{members}}}]}""";

        Refused(Encoding.UTF8.GetBytes(json), PdfOutlineJsonOptions.Default).Should().Contain("at byte").And.NotContain("not valid Unicode", "the refusal says what is wrong");

        // A member given twice is what the schema cannot say: the parser it reads through keeps one.
        (members.Contains("\"title\":\"A\",\"title\"", StringComparison.Ordinal) || members.Contains("1e999", StringComparison.Ordinal) || !Follows(json)).Should().BeTrue();
    }

    [Fact]
    public void Text_that_is_not_unicode_is_refused()
    {
        byte[] invalid = [.. "{\"version\":1,\"items\":[{\"title\":\""u8, 0xFF, .. "\"}]}"u8];

        Refused(invalid, PdfOutlineJsonOptions.Default).Should().NotBeEmpty();
        Refused("""{"version":1,"items":[{"title":"\uD800"}]}"""u8.ToArray(), PdfOutlineJsonOptions.Default).Should().Contain("not valid Unicode");
    }

    [Fact]
    public void What_the_schema_does_not_name_is_passed_over()
    {
        byte[] json = [0xEF, 0xBB, 0xBF, .. """{"by":{"items":[1]},"items":[{"x":[{"title":"No"}],"title":"A","label":"iv","page":4,"children":[]}],"version":1}"""u8];

        PdfOutline.FromJson(json, out var report).Should().Be(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)3))]));
        report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void An_action_json_does_not_hold_is_named_then_left_out_and_reported()
    {
        using var document = SetOutlineTests.Document(
            "<< /Title (Script) /Parent 6 0 R /Next 8 0 R /A << /S /JavaScript /JS (app.alert\\(1\\)) >> >>",
            "<< /Title (Then) /Parent 6 0 R /Next 9 0 R /A << /S /GoTo /D [4 0 R /Fit] /Next << /S /Named /N /Print >> >> >>",
            "<< /Title (Untyped) /Parent 6 0 R /A << /Type /Action >> >>");

        var json = document.Outline.ToJson();
        var read = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);

        json.Should().Contain("\"action\": \"JavaScript\"").And.Contain("\"partial\": true").And.Contain("\"action\": \"\"").And.NotContain("alert");
        Follows(json).Should().BeTrue();
        read.Items.Select(item => item.Target).Should().Equal(null, PdfOutlineTarget.ToPage((PdfPageIndex)1), null);
        report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.OutlineActionDropped, PdfOperationCode.OutlineActionShortened, PdfOperationCode.OutlineActionDropped);
        report.Entries[0].Message.Should().StartWith("Item 1 of the JSON, in its order, runs an action of type JavaScript,");
        report.Entries[2].Message.Should().StartWith("Item 3 of the JSON, in its order, runs an action, which");
    }

    [Fact]
    public void A_destination_that_is_not_read_is_marked_and_reported_as_the_go_to_action_it_equals()
    {
        using var document = SetOutlineTests.Document(
            "<< /Title (No view) /Parent 6 0 R /Next 8 0 R /Dest [4 0 R] >>",
            "<< /Title (Lost page) /Parent 6 0 R /Next 9 0 R /Dest [99 0 R /Fit] >>",
            "<< /Title (Action) /Parent 6 0 R /Next 10 0 R /A << /S /GoTo /D [4 0 R] >> >>",
            "<< /Title (Name) /Parent 6 0 R /Next 11 0 R /Dest (nowhere) >>",
            "<< /Title (Null) /Parent 6 0 R /Next 12 0 R /Dest null >>",
            "<< /Title (Heading) /Parent 6 0 R >>");

        var json = document.Outline.ToJson();
        var read = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);

        json.Split("\"action\": \"GoTo\"").Should().HaveCount(4, "three of them");
        Follows(json).Should().BeTrue();
        read.Items.Select(item => item.Target).Should().Equal(null, null, null, PdfOutlineTarget.ToNamedDestination("nowhere"), null, null);
        report.Entries.Select(entry => entry.Code).Should().Equal(Enumerable.Repeat(PdfOperationCode.OutlineActionDropped, 3));
        report.Entries[0].Message.Should().StartWith("Item 1 of the JSON, in its order, runs an action of type GoTo,");
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D [3 /Zoomed]", true)]
    [InlineData("/S /GoToE /T << /R /C /N (b.pdf) >> /D [3]", true)]
    [InlineData("/S /GoToR /F (b.pdf) /D [3 /Fit]", false)]
    [InlineData("/S /GoToR /F (b.pdf) /D null", false)]
    [InlineData("/S /GoToE /T << /R /C /N (b.pdf) >>", false)]
    public void Where_a_file_opens_is_marked_where_it_is_not_read(string action, bool partial)
    {
        using var document = SetOutlineTests.Document($"<< /Title (File) /Parent 6 0 R /A << {action} >> >>");

        var json = document.Outline.ToJson();
        _ = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);

        json.Contains("\"partial\": true", StringComparison.Ordinal).Should().Be(partial);
        report.Entries.Select(entry => entry.Code).Should().Equal(partial ? [PdfOperationCode.OutlineActionShortened] : []);
    }

    [Fact]
    public void A_target_given_in_place_of_a_destination_not_read_is_written_unmarked()
    {
        using var document = SetOutlineTests.Document("<< /Title (No view) /Parent 6 0 R /Dest [4 0 R] >>");

        var json = new PdfOutline([document.Outline.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)1) }]).ToJson();

        json.Should().Contain("\"page\": 2").And.NotContain("action").And.NotContain("partial");
    }

    [Fact]
    public void A_structure_element_json_does_not_hold_is_marked_then_counted()
    {
        using var document = SetOutlineTests.Document(
            "<< /Title (A) /Parent 6 0 R /Next 8 0 R /SE 3 0 R /Dest [4 0 R /Fit] >>", "<< /Title (B) /Parent 6 0 R /Prev 7 0 R /Next 9 0 R /SE null >>", "<< /Title (C) /Parent 6 0 R /Prev 8 0 R /SE 3 0 R >>");
        var json = document.Outline.ToJson();

        var read = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);

        json.Split("\"structure\": true").Should().HaveCount(3);
        Follows(json).Should().BeTrue();
        read.Should().Be(document.Outline);
        report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.OutlineStructureDropped && entry.Message.StartsWith("The JSON marks 2 item(s)"));
        _ = PdfOutline.FromJson("""{"version":1,"items":[{"title":"A","structure":false}]}"""u8, out report);
        report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(16, true)]
    [InlineData(17, false)]
    [InlineData(20_000, false)]
    public void The_text_of_a_deep_outline_is_not_indented(int levels, bool indented)
    {
        var item = new PdfOutlineItem("T");

        for (var level = 1; level < levels; level++)
        {
            item = new PdfOutlineItem("T") { Children = [item] };
        }

        var json = new PdfOutline([item]).ToJson();

        json.Contains('\n', StringComparison.Ordinal).Should().Be(indented);
        json.Length.Should().BeLessThan(10_000 + (levels * 40));
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(10_001, false)]
    public void The_text_of_an_outline_of_many_items_is_not_indented(int items, bool indented)
    {
        var item = new PdfOutlineItem("T");

        new PdfOutline(Enumerable.Repeat(item, items)).ToJson().Contains('\n', StringComparison.Ordinal).Should().Be(indented);
    }

    [Theory]
    [InlineData(128, 128)]
    [InlineData(129, 128)]
    [InlineData(127, 127, "\U0001F600")]
    [InlineData(126, 128, "\U0001F600")]
    public void A_long_label_is_cut(int length, int written, string end = "")
    {
        var outline = new PdfOutline([new PdfOutlineItem("T", PdfOutlineTarget.ToPage((PdfPageIndex)0))]);
        var labels = new PdfPageLabels([new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.None, new string('p', length) + end)]);

        using var json = JsonDocument.Parse(outline.ToJson(labels));

        json.RootElement.GetProperty("items")[0].GetProperty("label").GetString()!.Length.Should().Be(written);
    }

    [Fact]
    public void A_whole_number_may_be_written_with_a_fraction_or_an_exponent()
    {
        const string Json = """{"version":1.0,"items":[{"title":"A","page":3.0},{"title":"B","page":1e1}]}""";

        Follows(Json).Should().BeTrue();
        Read(Json).Items.Select(item => ((PdfPageTarget)item.Target!).Destination.Page.Value).Should().Equal(2, 9);

        foreach (var page in (string[])["1.5", "1e300", "2147483649.0", "0.0", "-1.0"])
        {
            _ = Refused(Encoding.UTF8.GetBytes($$"""{"version":1,"items":[{"title":"A","page":{{page}}}]}"""), PdfOutlineJsonOptions.Default);
        }
    }

    [Fact]
    public void A_title_far_past_the_bound_is_refused_before_it_is_decoded()
    {
        var json = Encoding.UTF8.GetBytes($$"""{"version":1,"items":[{"title":"{{new string('t', 4_000_000)}}"}]}""");
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        Refused(json, PdfOutlineJsonOptions.Default).Should().Contain(nameof(PdfOutlineJsonOptions.MaxTitleLength));

        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(1_000_000);
        Read($$"""{"version":1,"items":[{"title":"{{string.Concat(Enumerable.Repeat("\\u0074", 65_536))}}"}]}""").Items[0].Title.Length.Should().Be(65_536);
    }

    [Fact]
    public void An_action_s_type_is_quoted_short_and_in_ascii()
    {
        _ = PdfOutline.FromJson(Encoding.UTF8.GetBytes($$"""{"version":1,"items":[{"title":"A","action":"\n\u00E9{{new string('x', 100)}}"}]}"""), out var report);

        report.Entries.Should().ContainSingle().Which.Message.Should().Contain($"of type ??{new string('x', 38)},");
    }

    [Fact]
    public void Every_corpus_outline_reads_back_from_its_json()
    {
        var outlines = 0;

        foreach (var file in Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted))
        {
            using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var outline = document.Outline;

            if (outline.Count == 0)
            {
                continue;
            }

            outlines++;
            var json = outline.ToJson(document.Pages.Labels);
            Follows(json).Should().BeTrue(file);
            var read = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);
            read.ToJson().Should().Be(PdfOutline.FromJson(Encoding.UTF8.GetBytes(read.ToJson()), out _).ToJson());

            if (report.IsEmpty)
            {
                read.Should().Be(outline, file);
            }
        }

        outlines.Should().BeGreaterThan(10);
    }

    private static PdfOutline Read(string json)
    {
        var outline = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);
        report.IsEmpty.Should().BeTrue();
        return outline;
    }

    private static string Refused(byte[] json, PdfOutlineJsonOptions options)
    {
        var read = () => PdfOutline.FromJson(json, out _, options);
        return read.Should().Throw<JsonException>().Which.Message;
    }

    private static bool Follows(string json)
    {
        using var document = JsonDocument.Parse(json);
        return Schema.Value.Evaluate(document.RootElement).IsValid;
    }
}
