using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using FsCheck;
using FsCheck.Fluent;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the document is left with once <see cref="IPdfLayerCollection"/> removed layers of it, or flattened them.</summary>
public sealed class LayerEditTests
{
    private const string Shown = "/D << /ON [10 0 R] >>";
    private const string Hidden = "/D << /OFF [10 0 R] >>";

    /// <summary>A page's own resources that name the four layers.</summary>
    private const string Named = "/Properties << /A 10 0 R /B 11 0 R /C 12 0 R /D 13 0 R /M 20 0 R >>";

    // ---- What is said of what waits on several layers ----

    [Theory]
    [InlineData("/OCGs [10 0 R 11 0 R]", false, "B")]
    [InlineData("/OCGs [10 0 R 11 0 R]", true, "shown")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AllOn", false, "hidden")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AllOn", true, "B")]
    [InlineData("/OCGs [10 0 R 11 0 R 12 0 R] /P /AllOn", true, "AllOn BC")]
    [InlineData("/OCGs [10 0 R 11 0 R 12 0 R]", false, "AnyOn BC")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AllOff", false, "AllOff B")]
    [InlineData("/OCGs [10 0 R 11 0 R 12 0 R] /P /AllOff", false, "AllOff BC")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AllOff", true, "hidden")]
    [InlineData("/OCGs [10 0 R 11 0 R 12 0 R] /P /AnyOff", true, "AnyOff BC")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AnyOff", false, "shown")]
    [InlineData("/OCGs [11 0 R 12 0 R]", false, "kept")]
    [InlineData("/OCGs 10 0 R", false, "hidden")]
    [InlineData("/OCGs [99 0 R]", false, "kept", "it waits on a layer the document has not, and is shown")]
    [InlineData("/VE [/Not 10 0 R]", false, "shown")]
    [InlineData("/VE [/Not 10 0 R]", true, "hidden")]
    [InlineData("/VE [/And 10 0 R [/Or 11 0 R [/Not 12 0 R]]]", true, "[Or B [Not C]]")]
    [InlineData("/VE [/Or 10 0 R [/And 11 0 R [/Or 12 0 R 13 0 R]]]", false, "[And B [Or C D]]")]
    [InlineData("/VE [/Or [/And 10 0 R 11 0 R] [/And 12 0 R 13 0 R]]", false, "AllOn CD")]
    [InlineData("/VE [/Not [/And [/Not 11 0 R] 10 0 R]]", true, "[Not [Not B]]")]
    [InlineData("/VE [/Not [/Or 10 0 R [/Not [/Or 11 0 R 12 0 R]]]]", false, "[Not [Not [Or B C]]]")]
    [InlineData("/VE [/Or 11 0 R [/Not 11 0 R]]", false, "kept")]
    public void What_waits_on_several_layers_waits_on_those_left(string membership, bool isShown, string expected, string because = "")
    {
        using var document = Page(
            $"{Declared} {(isShown ? Shown : Hidden)}", Named, "/OC /M BDC /Im Do EMC", (20, $"<< /Type /OCMD {membership} >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        var named = Resources(document).GetDictionary(PdfName.Get("Properties")).GetRaw(PdfName.Get("M"));
        var said = Content(document) switch
        {
            "" => "hidden",
            "/Im Do" => "shown",
            "/OC /M BDC|/Im Do|EMC" when named is PdfReference { Id.Number: 20 } => "kept",
            var content when named is null => content,
            _ => Written(document, named!),
        };
        said.Should().Be(expected, because);
        (named is null).Should().Be(expected is "hidden" or "shown", "what no content names any more is not kept");
        Codes(document).Contains(PdfOperationCode.LayerExpressionSimplified).Should().Be(expected is not ("hidden" or "shown" or "kept"));
        document.Layers.Names().Should().Be("BCD");
    }

    [Fact]
    public void A_part_many_conditions_share_is_written_a_few_times_at_most()
    {
        // Each expression holds the one before it twice: written out, the last would hold 2^40 layers.
        var objects = Enumerable.Range(0, 40).Select(at => (100 + at, at == 0 ? "[/Or 11 0 R [/Not 12 0 R]]" : $"[/{(at % 2 == 0 ? "Or" : "And")} {99 + at} 0 R [/Not {99 + at} 0 R]]"));
        using var document = Page(
            Declared, Named, "/OC /M BDC /Im Do EMC", [.. objects, (20, "<< /Type /OCMD /VE [/And 10 0 R 139 0 R] >>")]);

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        document.Changes!.Count.Should().BeLessThan(60);
        Drawn(document, 11).Should().Be(Drawn(document, 11, 10));
        document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>A list of layers that thousands of memberships share is written once, and gone through once, whether the page is edited or left with its layers.</summary>
    [Theory]
    [InlineData("AllOff", "AnyOff", true)]
    [InlineData("AllOff", "AllOff", true)]
    [InlineData("AnyOn", "AllOn", true)]
    [InlineData("AllOff", "AnyOff", false)]
    [InlineData("AnyOn", "AllOn", false)]
    public void A_list_of_layers_many_memberships_share_is_written_once(string rule, string other, bool isReadable)
    {
        const int Count = 6000;
        var layers = string.Concat(Enumerable.Range(1000, Count).Select(static number => $"{number} 0 R "));
        using var document = Page(
            "/OCGs 70 0 R",
            $"/Properties << {string.Concat(Enumerable.Range(0, Count).Select(static at => $"/M{at} {10_000 + at} 0 R "))} >>",
            isReadable ? string.Concat(Enumerable.Range(0, Count).Select(static at => $"/OC /M{at} BDC 0 0 1 1 re f EMC\n")) : "/OC /M0 BDC EMC",
            [
                .. isReadable ? Array.Empty<(int, string)>() : [(6, Stream("abcdef", "/Filter /FlateDecode"))],
                (70, $"[{layers}]"),
                .. Enumerable.Range(1000, Count).Select(static number => (number, "<< /Type /OCG /Name (L) >>")),
                .. Enumerable.Range(10_000, Count).Select(number => (number, $"<< /Type /OCMD /P /{(number % 2 == 0 ? rule : other)} /OCGs 70 0 R >>")),
            ]);
        document.Layers.Should().HaveCount(Count);
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Layers.Remove(document.Layers.First());

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000_000);
        document.Layers.Should().HaveCount(isReadable ? Count - 1 : Count);
        var output = new MemoryStream();
        document.Save(output);
        output.Length.Should().BeLessThan(2_000_000);

        if (isReadable)
        {
            using var saved = new PdfReader().Open(output.ToArray());
            var properties = saved.Pages[default].Resources.GetDictionary(PdfName.Get("Properties"))!;
            properties.Should().HaveCount(rule == other ? Count : Count / 2, "the layer hidden decides for the others");
            properties.Select(entry => saved.Layers.ConditionOf(entry.Value)!).Should().AllSatisfy(condition => condition.Rule.Should().BeOneOf(
                rule == "AllOff" ? [PdfLayerRule.AllHidden, PdfLayerRule.AnyHidden] : [PdfLayerRule.AnyShown, PdfLayerRule.AllShown]));
            saved.Layers.ConditionOf(properties.First().Value)!.Layers.Should().HaveCount(Count - 1);
        }
    }

    /// <summary>A layer that stays is taken out of the usages once for what shares them: each application is written once, and so is each list, which the document's own stays apart from.</summary>
    [Theory]
    [InlineData("80 0 R ", "70 0 R")]
    [InlineData("<< /Event /View /Category [/View] /OCGs 70 0 R >> ", "70 0 R")]
    [InlineData("80 0 R ", "71 0 R")]
    public void A_list_of_layers_many_usages_share_is_written_once(string application, string listed)
    {
        const int Count = 6000;
        var layers = string.Concat(Enumerable.Range(1000, Count).Select(static number => $"{number} 0 R "));
        using var document = Page(
            $"/OCGs {listed} /D << /BaseState /OFF /AS [{string.Concat(Enumerable.Repeat(application, Count))}] >>",
            "/Properties << /A 1000 0 R >>",
            "",
            [
                (6, Stream("abcdef", "/Filter /FlateDecode")),
                (70, $"[{layers}]"),
                (71, $"[{layers}]"),
                (80, "<< /Event /View /Category [/View] /OCGs 70 0 R >>"),
                .. Enumerable.Range(1000, Count).Select(static number => (number, "<< /Type /OCG /Name (L) /Usage << /View << /ViewState /ON >> >> >>")),
            ]);
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Layers.First()).Should().BeTrue();
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Layers.Remove(document.Layers.First());

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(60_000_000);
        var output = new MemoryStream();
        document.Save(output);
        output.Length.Should().BeLessThan(2_000_000);
        using var saved = new PdfReader().Open(output.ToArray());
        saved.Layers.Should().HaveCount(Count);
        var visibility = saved.Layers.VisibilityFor(PdfLayerEvent.View);
        saved.Layers.Where(layer => !visibility.Shows(layer)).Should().Equal(saved.Layers.First());
    }

    /// <summary>A usage of a layer that stays goes, however it is named, and the others' stay; one that names it alone, or nothing, is no fault.</summary>
    [Fact]
    public void A_layer_left_behind_leaves_the_usages_and_the_others_do_not()
    {
        using var document = Page(
            $"{Declared} /D << /AS [<< /Event /View /Category /View /OCGs [72 0 R 11 0 R] >> << /Event /Print /Category /View /OCGs 11 0 R >> << /Event /Print >> 7 73 0 R 99 0 R] >>",
            Named,
            "",
            (6, Stream("abcdef", "/Filter /FlateDecode")),
            (10, "<< /Type /OCG /Name (A) /Usage << /View << /ViewState /ON >> >> >>"),
            (11, "<< /Type /OCG /Name (B) /Usage << /View << /ViewState /OFF >> >> >>"),
            (72, "10 0 R"),
            (73, "<< /Event /View /Category /View /OCGs [12 0 R] >>"));

        document.Layers.Remove(document.Layers.First());

        document.Shown().Should().NotContain("A").And.NotContain("B").And.Contain("C");
        var usages = document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D).GetArray(LayerKeys.AS)!;
        usages.Count.Should().Be(6);
        ((PdfDictionary)usages[0]).GetArray(LayerKeys.OCGs)!.Should().ContainSingle();
        usages[4].Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(73);
    }

    [Fact]
    public void Usages_that_share_a_list_without_the_layer_stay_as_they_are()
    {
        using var document = Page(
            $"{Declared} /D << /AS [80 0 R 81 0 R 80 0 R] >>",
            Named,
            "",
            (6, Stream("abcdef", "/Filter /FlateDecode")),
            (70, "[11 0 R]"),
            (80, "<< /Event /View /Category [/View] /OCGs 70 0 R >>"),
            (81, "<< /Event /Print /Category [/Print] /OCGs 70 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D).GetArray(LayerKeys.AS)!.Select(static usage => ((PdfReference)usage).Id.Number)
            .Should().Equal(80, 81, 80);
    }

    /// <summary>What a usage application names as its list may be itself, or what another list of applications names as one: each is read as what it is named for.</summary>
    [Theory]
    [InlineData("80 0 R", "80 0 R", 0)]
    [InlineData("80 0 R", "81 0 R", 0, "80 0 R")]
    [InlineData("81 0 R 80 0 R", "81 0 R", 1, "[10 0 R 11 0 R]")]
    [InlineData("80 0 R 81 0 R", "81 0 R", 1, "[10 0 R 11 0 R]")]
    public void A_usage_that_is_its_own_list_is_no_fault(string usages, string list, int left, string other = "null")
    {
        using var document = Page(
            $"{Declared} /D << /AS [{usages}] >>",
            Named,
            "",
            (6, Stream("abcdef", "/Filter /FlateDecode")),
            (80, $"<< /Event /View /Category [/View] /OCGs {list} >>"),
            (81, other));

        document.Layers.Remove(document.Layers.First());

        document.Shown().Should().Be("BCD");
        var written = document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D).GetArray(LayerKeys.AS)!;
        (written.Select(static usage => usage.AsDictionary()).OfType<PdfDictionary>().Single().GetArray(LayerKeys.OCGs)?.Count ?? 0).Should().Be(left);
    }

    /// <summary>A dictionary of names that thousands of pages have among resources of their own is looked into once for what stays.</summary>
    [Fact]
    public void Names_many_unreadable_pages_share_are_looked_into_once()
    {
        const int Pages = 2000;
        using var document = Bytesless(
            [
                (2, $"<< /Type /Pages /Count {Pages} /Kids [{string.Concat(Enumerable.Range(1000, Pages).Select(static number => $"{number} 0 R "))}] >>"),
                (6, Stream("abcdef", "/Filter /FlateDecode")),
                (50, $"<< /M << /Type /OCMD /P /AllOn /OCGs [10 0 R {string.Concat(Enumerable.Repeat("11 0 R ", 20_000))}] >> >>"),
                .. Enumerable.Range(1000, Pages).Select(static number => (number, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties 50 0 R >> >>")),
            ],
            5_000_000);

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("ABCD");

        static PdfDocument Bytesless((int Number, string Body)[] objects, int limit) =>
            new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(Bytes(Declared, objects));
    }

    [Fact]
    public void A_deep_expression_is_written_in_several_objects()
    {
        var expression = "11 0 R";

        for (var depth = 0; depth < 60; depth++)
        {
            expression = $"[/Not {expression}]";
        }

        using var document = Page(Declared, Named, "/OC /M BDC /Im Do EMC", (20, $"<< /Type /OCMD /VE [/And 10 0 R {expression}] >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        document.Layers.ConditionOf(Resources(document).GetDictionary(PdfName.Get("Properties")).GetRaw(PdfName.Get("M"))!)!.Rule.Should().Be(PdfLayerRule.Expression);
        document.Changes!.Count.Should().BeInRange(6, 9, "three parts, the condition, the page's content, the page and the catalog");
        LayerPictures.Paint(document, 0).Should().HaveCount(1);
        LayerPictures.Paint(document, 0, new PdfObjectId(11, 0)).Should().BeEmpty();
    }

    [Fact]
    public void A_part_of_an_expression_is_an_object_of_its_own_at_the_sixteenth_level()
    {
        // Each level has two operands, so that none is written as a list of layers.
        var expression = "[/Not [/Not 11 0 R]]";

        for (var depth = 0; depth < 40; depth++)
        {
            expression = $"[/{(depth % 2 == 0 ? "And" : "Or")} 12 0 R {expression}]";
        }

        using var document = Page(Declared, Named, "/OC /M BDC /Im Do EMC", (20, $"<< /Type /OCMD /VE [/And 10 0 R {expression}] >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        document.Changes!.Recorded.Select(static change => change.Value).OfType<PdfArray>().Select(LevelsOf).Max().Should().Be(16);

        static int LevelsOf(PdfArray array) => 1 + array.Select(static item => item is PdfArray inner ? LevelsOf(inner) : 0).Max();
    }

    [Theory]
    [InlineData(61, true)]
    [InlineData(62, false)]
    public void An_expression_of_more_than_64_values_is_an_object_of_its_own(int layers, bool isWrittenInPlace)
    {
        var numbers = Enumerable.Range(100, layers).ToList();
        var listed = string.Concat(numbers.Select(static number => $"{number} 0 R "));
        using var document = Page(
            $"/OCGs [10 0 R 11 0 R {listed}]",
            Named,
            "/OC /M BDC /Im Do EMC",
            [
                (20, $"<< /Type /OCMD /VE [/And 10 0 R 11 0 R [/Or {listed}]] >>"),
                .. numbers.Select(static number => (number, $"<< /Type /OCG /Name (L{number}) >>")),
            ]);

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        (Resources(document).GetDictionary(PdfName.Get("Properties")).GetDictionary(PdfName.Get("M"))!.GetRaw(PdfName.Get("VE")) is PdfArray).Should().Be(isWrittenInPlace);
    }

    [Fact]
    public void What_is_left_shows_as_it_did_whatever_the_other_layers_are()
    {
        Check.One(PropertyTests.Settings.WithMaxTest(PropertyTests.Settings.MaxTest * 5), Prop.ForAll<int>(seed =>
        {
            var random = new Random(seed);
            var file = LayeredPages(random);
            var taken = new PdfObjectId(10 + random.Next(4), 0);
            using var before = new PdfReader().Open(file);
            using var after = new PdfReader().Open(file);
            var layer = after.Layers.Single(own => own.Id == taken);
            var isShown = random.Next(2) == 0 && after.Layers.VisibilityFor(PdfLayerEvent.View).Shows(layer);

            if (isShown)
            {
                after.Layers.Flatten(layer, PdfLayerEvent.View);
            }
            else
            {
                after.Layers.Remove(layer);
            }

            var others = Enumerable.Range(10, 4).Select(static number => new PdfObjectId(number, 0)).Where(id => id != taken).ToArray();

            for (var states = 0; states < 8; states++)
            {
                var hidden = others.Where((_, at) => (states & (1 << at)) != 0).ToArray();

                for (var page = 0; page < 2; page++)
                {
                    LayerPictures.Difference(LayerPictures.Paint(before, page, isShown ? hidden : [taken, .. hidden]), LayerPictures.Paint(after, page, hidden))
                        .Should().BeNull($"seed {seed}, page {page}, states {states}, taken {taken} {isShown} of {Encoding.Latin1.GetString(file)}");
                }
            }

            using var flattened = new PdfReader().Open(file);
            flattened.Layers.Flatten(PdfLayerEvent.View);
            flattened.Catalog!.ContainsKey(PdfName.Get("OCProperties")).Should().BeFalse();
            LayerPictures.Difference(LayerPictures.Paint(before, 0, [.. before.Layers.Where(own => !before.Layers.VisibilityFor(PdfLayerEvent.View).Shows(own)).Select(static own => own.Id)]), LayerPictures.Paint(flattened, 0)).Should().BeNull();
            Texts(flattened).Should().NotContain("BDC").And.NotContain("OCG");
        }));
    }

    /// <summary>What waits on layers the document considers, and on some it does not, is shown as it was once its layers are made part of the pages, one and then the others.</summary>
    [Fact]
    public void A_condition_on_layers_not_considered_shows_what_it_did() => Check.One(PropertyTests.Settings.WithMaxTest(PropertyTests.Settings.MaxTest * 10), Prop.ForAll<int>(static seed =>
    {
        var random = new Random(seed);
        string[] policies = ["AllOn", "AnyOn", "AllOff", "AnyOff"];
        var condition = random.Next(2) == 0
            ? $"/VE [/And {Expression(random, 3)}]"
            : $"/OCGs [{Some(random, static random => $"{10 + random.Next(4)} 0 R")}] /P /{policies[random.Next(4)]}";
        var off = string.Concat(Enumerable.Range(10, 4).Where(_ => random.Next(2) == 0).Select(static number => $"{number} 0 R "));
        var groups = Enumerable.Range(10, 4).Select(number => (number, $"<< /Type /OCG /Name ({(char)('A' + number - 10)}) /Intent /{(random.Next(2) == 0 ? "Design" : "View")} >>")).ToArray();
        using var document = Page($"{Declared} /D << /OFF [{off}] >>", Named, "/OC /M BDC 0 0 9 9 re f EMC", [(20, $"<< /Type /OCMD {condition} >>"), .. groups]);
        var before = document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Condition(20)!);

        document.Layers.Flatten(document.Layers.ElementAt(random.Next(4)), PdfLayerEvent.View);

        if (document.Layers.ConditionOf(document.Pages.First().Resources.GetDictionary(PdfName.Get("Properties")).GetRaw(PdfName.Get("M"))!) is { } left)
        {
            document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(left).Should().Be(before, $"{condition}, off {off}, {string.Join(' ', groups)}");
        }

        document.Layers.Flatten(PdfLayerEvent.View);
        (LayerPictures.Paint(document, 0).Count > 0).Should().Be(before, $"{condition}, off {off}, {string.Join(' ', groups)}");

        static string Some(Random random, Func<Random, string> one) => string.Join(' ', Enumerable.Range(0, 1 + random.Next(3)).Select(_ => one(random)));

        static string Expression(Random random, int depth) => (depth == 0 ? 0 : random.Next(4)) switch
        {
            0 => $"{10 + random.Next(4)} 0 R",
            1 => $"[/Not {Expression(random, depth - 1)}]",
            var kind => $"[/{(kind == 2 ? "And" : "Or")} {Some(random, random => Expression(random, depth - 1))}]",
        };
    }));

    // ---- Pages ----

    [Fact]
    public void A_page_nothing_of_the_layer_is_on_is_not_written_again()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /Properties << /B 11 0 R >> >> >>"),
            (5, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>"),
            (6, Stream("/OC /B BDC /X Do EMC")),
            (7, Stream("/OC /B BDC /X Do EMC")));

        document.Layers.Remove(document.Layers.First());

        document.Changes!.Changes().Select(static change => change.Id.Number).Should().Equal([1, 3], "the page that named the layer forgets it, and keeps its content");
        Resources(document).GetDictionary(PdfName.Get("Properties"))!.Select(static named => named.Key.Value).Should().Equal("B", "C", "D", "M");
    }

    [Fact]
    public void Pages_that_share_their_content_or_their_resources_share_what_they_become()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R 5 0 R] /Count 4 /Resources 8 0 R >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>"),
            (5, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R] >>"),
            (6, Stream("/OC /A BDC /X Do EMC /Y Do")),
            (7, Stream("/Z Do")),
            (8, $"<< {Named} >>"));

        document.Layers.Remove(document.Layers.First());

        Content(document, 0).Should().Be("/Y Do");
        document.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Contents).Should().BeEquivalentTo(document.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents));
        Content(document, 2).Should().Be("/Y Do|/Z Do");
        document.Changes!.Changes().Should().HaveCount(7, "the catalog, three pages, two contents and the resources");
    }

    [Fact]
    public void Resources_written_in_the_tree_of_pages_are_changed_there()
    {
        using var document = Open(
            Declared,
            (2, $"<< /Type /Pages /Kids [3 0 R] /Count 1 /Resources << {Named} /XObject << /X 9 0 R >> >> >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>"),
            (6, Stream("/OC /A BDC /X Do EMC")),
            (9, Stream("0 0 1 1 re f", "/Subtype /Form")));

        document.Layers.Remove(document.Layers.First());

        Resources(document).GetDictionary(PdfName.Get("Properties"))!.ContainsKey(PdfName.Get("A")).Should().BeFalse();
        Resources(document).GetDictionary(PdfName.XObject).Should().BeEmpty();
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Resources).Should().BeFalse();
    }

    [Fact]
    public void An_XObject_drawn_elsewhere_keeps_its_name()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject 8 0 R >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /XObject 8 0 R >> >>"),
            (6, Stream("/OC /A BDC /X Do /Y Do EMC /Y Do")),
            (7, Stream("/X Do")),
            (8, "<< /X 9 0 R /Y 9 0 R >>"),
            (9, Stream("0 0 1 1 re f", "/Subtype /Form")));

        document.Layers.Remove(document.Layers.First());

        Content(document).Should().Be("/Y Do");
        document.GetObject(8).AsDictionary().Should().HaveCount(2, "the other page draws the first");
    }

    [Fact]
    public void A_layer_named_by_what_is_no_optional_content_keeps_its_name()
    {
        using var document = Page(Declared, Named, "/Span /A BDC /X Do EMC /OC /A BDC /Y Do EMC");

        document.Layers.Remove(document.Layers.First());

        Content(document).Should().Be("/Span /A BDC|/X Do|EMC");
        Resources(document).GetDictionary(PdfName.Get("Properties"))!.ContainsKey(PdfName.Get("A")).Should().BeTrue();
    }

    // ---- What pages draw with ----

    [Theory]
    [InlineData("10 0 R", true, null)]
    [InlineData("10 0 R", false, "gone")]
    [InlineData("20 0 R", false, "11 0 R")]
    [InlineData("11 0 R", false, "11 0 R")]
    public void An_XObject_in_a_layer_is_drawn_or_not(string waits, bool isShown, string? left)
    {
        using var document = Page(
            $"{Declared} {(isShown ? Shown : Hidden)}",
            "/XObject << /X 30 0 R /Y 31 0 R >>",
            "/X Do /Y Do",
            (20, "<< /Type /OCMD /OCGs [10 0 R 11 0 R] >>"),
            (30, Stream("0 0 1 1 re f", $"/Subtype /Form /OC {waits}")),
            (31, Stream("x", "/Subtype /Image")));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        Content(document).Should().Be(left == "gone" ? "/Y Do" : "/X Do|/Y Do");
        var drawn = Resources(document).GetDictionary(PdfName.XObject)!;
        drawn.ContainsKey(PdfName.Get("X")).Should().Be(left != "gone");

        if (left != "gone")
        {
            ((drawn.Get(PdfName.Get("X")) as PdfStream)!.Dictionary.GetRaw(PdfName.Get("OC")) as PdfReference)?.ToString().Should().Be(left);
        }
    }

    [Fact]
    public void The_alternates_of_an_image_follow_their_layers()
    {
        using var document = Page(
            Declared,
            "/XObject << /X 30 0 R >>",
            "/X Do",
            (20, "<< /Type /OCMD /OCGs [10 0 R 11 0 R] >>"),
            (21, "<< /Type /OCMD /OCGs [10 0 R] /P /AllOff >>"),
            (30, Stream("x", "/Subtype /Image /Alternates [<< /Image 31 0 R /OC 10 0 R >> << /Image 32 0 R /OC 20 0 R >> << /Image 33 0 R /OC 21 0 R >> << /Image 34 0 R >>]")));

        document.Layers.Remove(document.Layers.First());

        var alternates = (document.GetObject(30) as PdfStream)!.Dictionary.GetArray(PdfName.Get("Alternates"))!;
        alternates.Select(static alternate => $"{alternate.AsDictionary().GetRaw(PdfName.Get("Image"))}:{alternate.AsDictionary().GetRaw(PdfName.Get("OC"))}")
            .Should().Equal("32 0 R:11 0 R", "33 0 R:", "34 0 R:");
        Content(document).Should().Be("/X Do");
    }

    [Fact]
    public void Forms_patterns_glyphs_and_masks_are_gone_through_as_pages_are()
    {
        const string Drawn = "/OC /A BDC 0 0 1 1 re f EMC 1 1 1 1 re f";
        using var document = Page(
            Declared,
            $"{Named} /XObject << /X 30 0 R >> /Pattern << /P 31 0 R >> /Font << /F 40 0 R /G << /Type /Font /Subtype /Type3 /CharProcs << /g 33 0 R >> >> >> "
            + "/ExtGState << /S << /SMask << /G 34 0 R >> >> >>",
            "/X Do",
            (30, Stream(Drawn, "/Subtype /Form")),
            (31, Stream(Drawn, $"/PatternType 1 /Resources << {Named} /XObject << /X 35 0 R >> >>")),
            (32, Stream(Drawn)),
            (33, Stream(Drawn)),
            (34, Stream(Drawn, $"/Subtype /Form /Resources << {Named} >>")),
            (35, Stream(Drawn, "/Subtype /Form /Resources 36 0 R")),
            (36, $"<< {Named} >>"),
            (40, $"<< /Type /Font /Subtype /Type3 /CharProcs << /a 32 0 R /b 32 0 R >> /Resources << {Named} /Font << /F 40 0 R >> >> >>"));

        document.Layers.Remove(document.Layers.First());

        foreach (var number in new[] { 30, 31, 32, 33, 34, 35 })
        {
            Text(document, document.GetObject(number)).Should().Be("1 1 1 1 re|f", $"object {number}");
        }

        Texts(document).Should().NotContain("10 0 R");
    }

    [Fact]
    public void What_is_hidden_and_drawn_by_no_name_in_a_content_draws_nothing()
    {
        using var document = Page(
            Declared,
            "/ExtGState << /S << /SMask << /G 30 0 R >> >> >>",
            "/S gs",
            (3, "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /S << /SMask << /G 30 0 R >> >> >> >> /Annots [<< /Subtype /Stamp /AP << /N 31 0 R /D << /On 32 0 R >> >> >>] >>"),
            (30, Stream("0 0 1 1 re f", "/Subtype /Form /OC 10 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form /OC 10 0 R")),
            (32, Stream("0 0 1 1 re f", $"/Subtype /Form /Resources << {Named} >>")));

        document.Layers.Remove(document.Layers.First());

        foreach (var number in new[] { 30, 31 })
        {
            document.GetObject(number).Should().BeOfType<PdfStream>().Which.Data.Length.Should().Be(0);
            ((PdfStream)document.GetObject(number)).Dictionary.ContainsKey(PdfName.Get("OC")).Should().BeFalse();
        }

        Text(document, document.GetObject(32)).Should().Be("0 0 1 1 re|f");
    }

    // ---- Annotations ----

    [Fact]
    public void The_annotations_of_a_layer_go_with_their_windows_and_their_replies()
    {
        using var document = Annotated(
            "/Annots [30 0 R 31 0 R 32 0 R 33 0 R 34 0 R 35 0 R << /Subtype /Text /OC 10 0 R /Contents (direct) >> << /Subtype /Text /IRT 33 0 R /Contents (deep) >> 36 0 R]",
            (30, "<< /Subtype /Text /OC 10 0 R /Popup 31 0 R /Contents (note) >>"),
            (31, "<< /Subtype /Popup /Contents (window) >>"),
            (32, "<< /Subtype /Popup /Parent 33 0 R /Contents (window of the reply) >>"),
            (33, "<< /Subtype /Text /IRT 30 0 R /Contents (reply) >>"),
            (34, "<< /Subtype /Text /OC 11 0 R /Contents (other) >>"),
            (35, "<< /Subtype /Text /OC 20 0 R /Contents (both) >>"),
            (36, "<< /Subtype /Widget /IRT 30 0 R /Contents (field) >>"),
            (20, "<< /Type /OCMD /OCGs [10 0 R 11 0 R] >>"));

        document.Layers.Remove(document.Layers.First());

        Annotations(document).Should().Equal("other 11 0 R", "both 11 0 R", "field ");
    }

    [Fact]
    public void The_annotations_a_layer_shows_stay_without_it()
    {
        using var document = Annotated(
            "/Annots 29 0 R",
            (29, "[30 0 R << /Subtype /Text /OC 10 0 R /Contents (direct) >> null]"),
            (30, "<< /Subtype /Text /OC 10 0 R /Contents (note) >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        Annotations(document).Should().Equal("note ", "direct ");
    }

    [Fact]
    public void An_annotation_two_pages_list_goes_from_both()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R 31 0 R] >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R 31 0 R] >>"),
            (5, "<< /Type /Page /Parent 2 0 R /Annots [31 0 R] >>"),
            (30, "<< /Subtype /Text /OC 10 0 R /Contents (a) >>"),
            (31, "<< /Subtype /Text /Contents (b) >>"));

        document.Layers.Remove(document.Layers.First());

        Annotations(document, 0).Should().Equal("b ");
        Annotations(document, 1).Should().Equal("b ");
        document.Changes!.Changes().Select(static change => change.Id.Number).Should().Equal(1, 3, 4, 30);
    }

    [Fact]
    public void The_window_of_an_annotation_taken_out_goes_from_another_page_that_lists_it()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R 31 0 R] >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Annots [31 0 R 32 0 R] >>"),
            (30, "<< /Subtype /Text /OC 10 0 R /Contents (a) /Popup 31 0 R >>"),
            (31, "<< /Subtype /Popup /Parent 30 0 R /Contents (window) >>"),
            (32, "<< /Subtype /Text /Contents (b) >>"));

        document.Layers.Remove(document.Layers.First());

        document.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Select(static listed => listed.ToString()).Should().Equal("32 0 R");
    }

    [Fact]
    public void A_form_field_of_a_layer_stays_in_the_form_hidden()
    {
        using var document = Annotated("/Annots [30 0 R]", (30, "<< /Subtype /Widget /FT /Tx /T (Name) /V (Ann) /F 4 /OC 10 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        var field = document.GetObject(30).AsDictionary()!;
        field.GetInteger(PdfName.Get("F")).Should().Be(6);
        field.ContainsKey(PdfName.Get("OC")).Should().BeFalse();
        var said = Report(document).Entries.Should().ContainSingle().Subject;
        said.Code.Should().Be(PdfOperationCode.LayerFieldHidden);
        said.PageIndex.Should().Be((PdfPageIndex)0);
        said.ObjectId.Should().Be(new PdfObjectId(30, 0));
    }

    // ---- What cannot be read ----

    [Theory]
    [InlineData("damaged")]
    [InlineData("undecoded")]
    [InlineData("guessed")]
    public void A_content_that_cannot_be_read_for_certain_stays_with_its_layer(string fault)
    {
        var content = fault == "guessed"
            ? Stream("/OC /A BDC BI /W 2 /H 2 /ID ID abcdef EI /X Do EMC")
            : Stream("abcdef", fault == "damaged" ? "/Filter /FlateDecode" : "/Filter /Unknown");
        using var document = Open(
            $"{Declared} {Hidden}",
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /X 30 0 R /Y 31 0 R >> >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << {Named} >> >>"),
            (6, content),
            (7, Stream("/OC /A BDC /X Do EMC /OC /B BDC /Y Do EMC")),
            (20, "<< /Type /OCMD /OCGs [11 0 R 12 0 R] >>"),
            (30, Stream("0 0 1 1 re f", "/Subtype /Form /OC 13 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form")));

        document.Layers.Flatten(PdfLayerEvent.View);

        document.Layers.Names().Should().Be("ABC", "the first hides what the page may hold, and a rule of the page names the others; the last shows what it holds, listed or not");
        document.Layers.Select(document.Layers.VisibilityFor(PdfLayerEvent.View).Shows).Should().Equal(false, true, true);
        document.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!.ToString().Should().Be("6 0 R");
        Resources(document).GetDictionary(PdfName.Get("Properties")).Should().HaveCount(5);
        Content(document, 1).Should().Be("/Y Do");
        var said = Report(document).Entries.Should().ContainSingle().Subject;
        said.Code.Should().Be(fault == "guessed" ? PdfOperationCode.LayerInlineImageGuessed : PdfOperationCode.LayerContentUnreadable);
        said.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void An_image_written_in_a_layer_goes_where_its_data_says_that_it_ends()
    {
        using var document = Page(Declared, Named, "/OC /A BDC BI /W 2 /H 2 /BPC 8 /CS /G /F /RL ID \u0003abcd\u0080 EI EMC 1 1 1 1 re f");

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("BCD");
        Report(document).Entries.Should().BeEmpty();
        Content(document).Should().NotContain("BI").And.Contain("1 1 1 1 re");
    }

    [Fact]
    public void An_XObject_hidden_on_a_page_that_cannot_be_read_keeps_its_layer()
    {
        using var document = Page(
            Declared, "/XObject << /X 30 0 R >>", "", (6, "<< /Filter /FlateDecode /Length 6 >>\nstream\nabcdef\nendstream"), (30, Stream("0 0 1 1 re f", "/Subtype /Form /OC 10 0 R")));

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("ABCD");
        ((PdfStream)document.GetObject(30)).Dictionary.ContainsKey(PdfName.Get("OC")).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nothing_changes_where_the_pages_name_the_same_streams_again_and_again(bool isUnused)
    {
        var pages = Enumerable.Range(100, 200).ToList();
        var file = Bytes(
            Declared,
            [
                (2, $"<< /Type /Pages /Kids [{string.Concat(pages.Select(static page => $"{page} 0 R "))}] /Count 200 >>"),
                .. pages.Select(static page => (page, $"<< /Type /Page /Parent 2 0 R /Contents [6 0 R 6 0 R] /Annots [{string.Concat(Enumerable.Repeat("<<>> ", 200))}] /Resources << /Properties << /A 10 0 R >> >> >>")),
                (6, Stream($"/OC /A BDC /X Do EMC {new string(' ', 5000)}")),
            ]);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } }).Open(file);

        var edit = () =>
        {
            if (isUnused)
            {
                document.Layers.RemoveUnused();
            }
            else
            {
                document.Layers.Flatten(PdfLayerEvent.View);
            }
        };

        edit.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        (document.Changes?.Count ?? 0).Should().Be(0);
    }

    /// <summary>Each document says one thing many times, and nothing else: were it not weighed, the edit would pass under the limit given.</summary>
    [Theory]
    [InlineData("the streams of a page", 2_095_000)]
    [InlineData("the annotations of a page", 17_000)]
    [InlineData("the names of resources", 49_000)]
    [InlineData("the names a content uses", 305_000)]
    [InlineData("the alternates of an image", 17_000)]
    [InlineData("the names a form without resources is given", 275_000)]
    [InlineData("the pages that may have a form as their content", 17_000)]
    [InlineData("the streams of a page beside a form", 17_000)]
    [InlineData("what a form taken out draws", 49_000)]
    [InlineData("the parents of a page", 17_000)]
    [InlineData("the keys of the parent tree", 49_000)]
    [InlineData("the nodes of the parent tree", 17_000)]
    [InlineData("the kids elements share", 49_000)]
    [InlineData("a form read again where pages disagree on it", 1_000_000)]
    [InlineData("the layers a content left as it is waits on", 30_000)]
    [InlineData("the usages of the layers", 17_000)]
    [InlineData("the layers of a usage", 17_000)]
    [InlineData("the layers shown", 17_000)]
    [InlineData("the condition put in place of the record of each of many streams", 800_000)]
    public void What_an_edit_goes_through_is_weighed(string what, int limit)
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(SaidManyTimes(what));

        document.Invoking(static document => document.Layers.Remove(document.Layers.First())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    private static byte[] SaidManyTimes(string what)
    {
        const int Many = 2000;
        const string Edited = "/OC /A BDC f EMC";
        var form = (6, Stream(Edited, "/Subtype /Form /Resources << /Properties << /A 10 0 R >> >>"));

        return what switch
        {
            "the streams of a page" => Drawn("", $"[8 0 R {Repeat("null ")}]"),
            "the layers a content left as it is waits on" => Unread("", $"/Type /OCMD /OCGs [10 0 R {Repeat("11 0 R ")}]"),
            "the usages of the layers" => Unread($"/AS [{Repeat("null ")}]"),
            "the layers of a usage" => Unread($"/AS [<< /OCGs [{Repeat("null ")}] >>]"),
            "the layers shown" => Unread($"/ON [{Repeat("null ")}]"),
            "the annotations of a page" => Drawn($"/Annots [{Repeat("<<>> ")}]", "8 0 R"),
            "the names of resources" => Drawn($"/Resources << /Properties << /A 10 0 R {Repeat("/N{0} 99 0 R ")} >> >>", "8 0 R"),
            "the names a content uses" => Drawn($"/Resources << /Properties << /A 10 0 R >> /Font << {Repeat("/N{0} 99 0 R ")} >> >>", "7 0 R", (7, Stream(Edited + Repeat(" /N{0} 1 Tf")))),
            "the alternates of an image" => Drawn("/Resources << /Properties << /A 10 0 R >> /XObject << /I 7 0 R >> >>", "8 0 R", (7, Stream("x", $"/Subtype /Image /Alternates [{Repeat("null ")}]"))),
            "the names a form without resources is given" => Bytes(
                Declared,
                (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
                (3, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /Properties 9 0 R /XObject << /F 7 0 R >> >> >>"),
                (4, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /Properties 9 0 R /XObject << /F 7 0 R >> >> >>"),
                (7, Stream("/F Do", "/Subtype /Form")),
                (8, Stream("/F Do")),
                (9, $"<< {Repeat("/N{0} 10 0 R ")} >>")),
            "the pages that may have a form as their content" => Bytes(
                Declared,
                (2, $"<< /Type /Pages /Kids [3 0 R {Repeat("1{0:D4} 0 R ")}] /Count {Many + 1} >>"),
                form,
                (3, "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /F 6 0 R >> >> /Contents 8 0 R >>"),
                (8, Stream("/F Do"))),
            "the streams of a page beside a form" => Bytes(
                Declared,
                (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
                (3, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
                (4, $"<< /Type /Page /Parent 2 0 R /Contents [6 0 R {Repeat("8 0 R ")}] /Resources << >> >>"),
                form,
                (8, Stream("/F Do"))),
            "what a form taken out draws" => Structured(
                "/OC /A BDC /X Do EMC",
                "/K 42 0 R",
                "/XObject << /X 7 0 R >>",
                (7, Stream("f", $"/Subtype /Form /Resources << /XObject << {Repeat("/N{0} 99 0 R ")} >> >>"))),
            "a form read again where pages disagree on it" => Bytes(
                Declared,
                (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
                (3, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /Properties << /A 10 0 R >> /XObject << /F 7 0 R >> >> >>"),
                (4, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /Properties << /A 11 0 R >> /XObject << /F 7 0 R >> >> >>"),
                (7, Stream($"{Edited}{new string(' ', 1_000_000)}", "/Subtype /Form")),
                (8, Stream("/F Do"))),
            "the condition put in place of the record of each of many streams" => Bytes(
                $"/OCGs [10 0 R {string.Concat(Enumerable.Range(3000, 60).Select(static layer => $"{layer} 0 R "))}]",
                [
                    (2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(4000, 600).Select(static page => $"{page} 0 R "))}] /Count 600 >>"),
                    form,
                    (7, Stream("/F Do")),
                    (9, $"[10 0 R {string.Concat(Enumerable.Range(3000, 60).Select(static layer => $"{layer} 0 R "))}]"),
                    .. Enumerable.Range(3000, 60).Select(static layer => (layer, "<< /Type /OCG /Name (x) >>")),
                    .. Enumerable.Range(4000, 300).Select(static page => (page, $"<< /Type /Page /Parent 2 0 R /Contents [6 0 R {page + 1000} 0 R] /Resources << /XObject << /F 6 0 R >> >> >>")),
                    .. Enumerable.Range(4300, 300).Select(static page => (page, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /Properties {page + 700} 0 R >> >>")),
                    .. Enumerable.Range(5000, 300).Select(static suffix => (suffix, Stream("", "/ADCP_Marks << /Type /OCMD /OCGs 9 0 R /P /AnyOn /Contents 6 0 R >>"))),
                ]),
            "the parents of a page" => Structured("/OC /A BDC /P << /MCID 0 >> BDC f EMC EMC", $"/ParentTree << /Nums [0 [{Repeat("null ")}]] >>"),
            "the keys of the parent tree" => Structured("/OC /A BDC /P << /MCID 0 >> BDC f EMC EMC", $"/ParentTree << /Nums [{Repeat("7{0:D4} null ")}] >>"),
            "the nodes of the parent tree" => Structured("/OC /A BDC /P << /MCID 0 >> BDC f EMC EMC", $"/ParentTree << /Kids [{Repeat("null ")}] >>"),
            "the kids elements share" => Structured("/OC /A BDC /P << /MCID 0 >> BDC f EMC EMC", "/K [42 0 R 43 0 R 44 0 R]", "", (9, $"[{Repeat("null ")}]"), (42, "<< /S /P /K 9 0 R >>"), (43, "<< /S /P /K 9 0 R >>"), (44, "<< /S /P /K 9 0 R >>")),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        static string Repeat(string said) => string.Concat(Enumerable.Range(0, Many).Select(at => string.Format(System.Globalization.CultureInfo.InvariantCulture, said, at)));

        static byte[] Unread(string configuration, string named = "/Type /OCG /Name (x)") => Bytes(
            $"{Declared} /D << {configuration} >>",
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R /M 20 0 R >> >> >>"),
                (6, Stream("abcdef", "/Filter /FlateDecode")),
                (20, $"<< {named} >>"),
            ]);

        static byte[] Drawn(string page, string contents, params (int Number, string Body)[] objects) => Bytes(
            Declared,
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents {contents} {(page.StartsWith("/Resources", StringComparison.Ordinal) ? "" : "/Resources << /Properties << /A 10 0 R >> >>")} {page} >>"),
                (8, Stream(Edited)),
                .. objects,
            ]);

        static byte[] Structured(string content, string root, string resources = "", params (int Number, string Body)[] objects) => Bytes(
            Declared,
            [
                (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /StructTreeRoot 40 0 R >>"),
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /StructParents 0 /Resources << /Properties << /A 10 0 R >> {resources} >> >>"),
                (6, Stream(content)),
                (40, $"<< /Type /StructTreeRoot {root} >>"),
                (42, "<< /S /P /Pg 3 0 R /K 0 >>"),
                .. objects,
            ]);
    }

    [Fact]
    public void Nothing_changes_where_a_limit_is_reached_after_a_page_was_edited()
    {
        var others = Enumerable.Range(100, 20).ToList();
        var file = Bytes(
            Declared,
            [
                (2, $"<< /Type /Pages /Kids [3 0 R {string.Concat(others.Select(static page => $"{page} 0 R "))}] /Count 21 >>"),
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} >> >>"),
                .. others.Select(static page => (page, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << {Named} >> >>")),
                (6, Stream("/OC /A BDC /X Do EMC /Y Do")),
                (7, Stream($"/OC /A BDC /X Do EMC {new string(' ', 5000)}")),
            ]);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 20_000 } }).Open(file);

        document.Invoking(static document => document.Layers.Remove(document.Layers.First())).Should().Throw<PdfLimitExceededException>();

        (document.Changes?.Count ?? 0).Should().Be(0);
        Content(document).Should().Be("/OC /A BDC|/X Do|EMC|/Y Do");
        document.Reader.WalkDepth.Should().Be(0);
    }

    [Fact]
    public void Text_that_may_have_moved_and_a_clip_that_went_are_said_of_the_page()
    {
        using var document = Page(
            Declared, $"{Named} /Font << /F << /Subtype /Type1 >> >>", "BT /F 1 Tf /OC /A BDC (a) Tj EMC (b) Tj ET BT 7 Tr /OC /A BDC (c) Tj EMC ET /X Do");

        document.Layers.Remove(document.Layers.First());

        Codes(document).Should().BeEquivalentTo([PdfOperationCode.LayerTextPlaceGuessed, PdfOperationCode.LayerClipWidened]);
    }

    // ---- What draws with the resources of what draws it ----

    [Fact]
    public void A_form_without_resources_keeps_what_each_page_gives_it()
    {
        const string Own = "/Subtype /Form /Resources << /XObject << /I 32 0 R >> >>";
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /F 30 0 R /H 33 0 R >> >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /F 30 0 R /H 34 0 R >> >> >>"),
            (6, Stream("/OC /A BDC 0 0 1 1 re f EMC /F Do")),
            (30, Stream("/H Do", "/Subtype /Form")),
            (32, Stream("x", "/Subtype /Image")),
            (33, Stream("/I Do", Own)),
            (34, Stream("/I Do", Own)));

        document.Layers.Remove(document.Layers.First());

        Enumerable.Range(33, 2).Should().AllSatisfy(form => document.GetObject(form).Should().BeOfType<PdfStream>().Which.Dictionary.GetDictionary(PdfName.Resources).GetDictionary(PdfName.XObject)!.ContainsKey(PdfName.Get("I")).Should().BeTrue());
        document.Layers.Names().Should().Be("BCD");
    }

    [Theory]
    [InlineData("/Font << /T 30 0 R >>", "BT /T 1 Tf (a) Tj ET", "<< /Type /Font /Subtype /Type3 /CharProcs << /a 31 0 R >> >>")]
    [InlineData("/ExtGState << /T 30 0 R >>", "/T gs", "<< /SMask << /G 31 0 R >> >>")]
    [InlineData("/Pattern << /T 31 0 R >>", "/Pattern cs /T scn", "null")]
    public void What_a_glyph_a_mask_or_a_pattern_without_resources_draws_stays_on_every_page(string resources, string used, string drawnBy)
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} {resources} /XObject << /I 32 0 R /J 32 0 R >> >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} {resources} /XObject << /I 32 0 R >> >> >>"),
            (6, Stream($"/OC /A BDC /I Do /J Do EMC {used}")),
            (30, drawnBy),
            (31, Stream("/I Do", "/Subtype /Form")),
            (32, Stream("x", "/Subtype /Image")));

        document.Layers.Remove(document.Layers.First());

        document.Pages.Select(static page => page.Resources.GetDictionary(PdfName.XObject)!.ContainsKey(PdfName.Get("I"))).Should().AllBeEquivalentTo(true);
    }

    [Fact]
    public void A_form_without_resources_a_page_gives_a_layer_that_stays_is_not_flattened()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R >> /XObject 9 0 R >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 11 0 R >> /XObject 9 0 R >> >>"),
            (6, Stream("/F Do")),
            (9, "<< /F 30 0 R >>"),
            (30, Stream("/OC /A BDC 0 0 1 1 re f EMC", "/Subtype /Form")));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        Text(document, document.GetObject(30)).Should().Be("/OC /A BDC|0 0 1 1 re|f|EMC");
        Report(document).Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LayerContentUnreadable);
    }

    [Theory]
    [InlineData("/XObject << /K 30 0 R /L 30 0 R /X 31 0 R >>", "/K Do", "(30)")]
    [InlineData("/XObject << /X 31 0 R >> /Font << /F1 32 0 R /F2 32 0 R >>", "BT /F1 1 Tf (a) Tj ET", "(33)")]
    public void What_names_a_stream_without_resources_twice_gives_it_the_same_once(string resources, string content, string because)
    {
        using var document = Open(
            Declared,
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R >> {resources} >> >>"),
            (6, Stream($"/OC /A BDC /X Do EMC {content}")),
            (30, Stream("0 0 1 1 re f", "/Subtype /Form")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form")),
            (32, "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /FirstChar 97 /LastChar 97 /Widths [1] /Encoding << /Differences [97 /a] >> /CharProcs << /a 33 0 R >> >>"),
            (33, Stream("1 0 d0 0 0 1 1 re f")));

        document.Layers.Remove(document.Layers.First());

        Resources(document).GetDictionary(PdfName.XObject)!.ContainsKey(PdfName.Get("X")).Should().BeFalse($"nothing draws it any more, and {because} has one set of resources");
    }

    [Fact]
    public void The_names_a_page_gives_are_not_compared_for_each_form_it_alone_draws()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(Bytes(
            Declared,
            [
                (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties 8 0 R /XObject 9 0 R >> >>"),
                (6, Stream("/F0 Do")),
                (8, $"<< {string.Concat(Enumerable.Range(0, 500).Select(static name => $"/N{name} 10 0 R "))} >>"),
                (9, $"<< {string.Concat(Enumerable.Range(0, 500).Select(static form => $"/F{form} {form + 1000} 0 R "))} >>"),
                .. Enumerable.Range(1000, 500).Select(static form => (form, Stream("f", "/Subtype /Form"))),
            ]));

        document.Invoking(static document => document.Layers.Remove(document.Layers.First())).Should().NotThrow();
    }

    [Fact]
    public void Annotations_every_page_lists_are_gone_through_once()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 200_000 } }).Open(Bytes(
            Declared,
            [
                (2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(1000, 300).Select(static page => $"{page} 0 R "))}] /Count 300 >>"),
                (9, $"[20 0 R {string.Concat(Enumerable.Repeat("null ", 1000))}]"),
                (20, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /OC 10 0 R >>"),
                .. Enumerable.Range(1000, 300).Select(static page => (page, "<< /Type /Page /Parent 2 0 R /Annots 9 0 R >>")),
            ]));

        document.Layers.Remove(document.Layers.First());

        document.GetObject(9).Should().BeOfType<PdfArray>().Which.Should().HaveCount(1000);
    }

    [Fact]
    public void Stamped_pages_that_share_their_resources_and_list_what_is_no_stream_keep_their_own_content()
    {
        using var opened = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 99 99] >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents [null 6 0 R] /Resources << {Named} >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents [null 7 0 R] /Resources << {Named} >> >>"),
            (6, Stream("/OC /A BDC f EMC 1 w")),
            (7, Stream("/OC /A BDC f EMC 2 w")));
        new PdfStamper().Stamp(opened, PdfStamp.CreateBuilder().KnownAs("mine").Line("Copy").Build());
        using var stamped = Reopened(opened);
        var shared = stamped.AddObject(stamped.Pages[(PdfPageIndex)0].Resources!.Clone());

        foreach (var page in stamped.Pages.ToList())
        {
            var changed = page.Dictionary.Clone();
            changed.Set(PdfName.Resources, shared);
            stamped.SetObject(page.Id!.Value, changed);
        }

        using var document = Reopened(stamped);
        document.Layers.Remove(document.Layers.First());

        Report(document).Entries.Should().BeEmpty();
        Content(document, 0).Should().Contain("|1 w|").And.NotContain("BDC|f");
        Content(document, 1).Should().Contain("|2 w|").And.NotContain("BDC|f");
    }

    [Theory]
    [InlineData("", "/Properties << /A 10 0 R >>")]
    [InlineData("/Properties << /A 10 0 R >>", "")]
    [InlineData("/Properties << /A 10 0 R >>", "/Properties << /A 11 0 R >>")]
    public void A_form_without_resources_pages_give_different_layers_is_left_as_it_is(string first, string second)
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {first} /XObject 9 0 R >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {second} /XObject 9 0 R >> >>"),
            (6, Stream("/F Do")),
            (9, "<< /F 30 0 R >>"),
            (30, Stream("/OC /A BDC 0 0 1 1 re f EMC", "/Subtype /Form")));

        document.Layers.Remove(document.Layers.First());

        Text(document, document.GetObject(30)).Should().Be("/OC /A BDC|0 0 1 1 re|f|EMC");
        document.Layers.Names().Should().Be("ABCD");
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Layers.First()).Should().BeFalse("it was to be hidden for good");
        Report(document).Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(static said => said.Code == PdfOperationCode.LayerContentUnreadable && said.PageIndex == (PdfPageIndex)0);
    }

    [Fact]
    public void A_form_without_resources_named_from_two_places_is_edited_where_they_agree()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /F 30 0 R >> >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R /Z 10 0 R >> /XObject << /F 30 0 R >> >> >>"),
            (6, Stream("/F Do")),
            (30, Stream("/OC /A BDC 0 0 1 1 re f EMC 0 0 2 2 re f", "/Subtype /Form")));

        document.Layers.Remove(document.Layers.First());

        Text(document, document.GetObject(30)).Should().Be("0 0 2 2 re|f");
        document.Layers.Names().Should().Be("BCD");
        Report(document).Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/OC /A BDC BI /W 8 /H 1 /BPC 8 /CS /Cs1 ID abcdefgh EI 0 0 1 1 re f EMC", "", "10 0 R", "10 0 R", "optional-content.inline-image-guessed")]
    [InlineData("/OC /A BDC BI /W 8 /H 1 /BPC 8 /CS /Cs1 ID abcdefgh EI 0 0 1 1 re f EMC", "", "10 0 R", "11 0 R", "optional-content.inline-image-guessed")]
    [InlineData("abcdef", "/Filter /FlateDecode", "10 0 R", "10 0 R", "optional-content.content-unreadable")]
    [InlineData("abcdef", "/Filter /FlateDecode", "10 0 R", "11 0 R", "optional-content.content-unreadable")]
    [InlineData("abcdef", "/Filter /FlateDecode", "11 0 R", "10 0 R", "optional-content.content-unreadable")]
    [InlineData("abcdef", "/Filter /Unknown", "11 0 R", "10 0 R", "optional-content.content-unreadable")]
    public void A_form_without_resources_that_cannot_be_edited_stays_hidden_on_every_page(string unread, string filter, string first, string second, string code)
    {
        const string Own = "/Resources << /Properties << /A {0} >> /XObject << /F 30 0 R >> >>";
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R {Own.Replace("{0}", first, StringComparison.Ordinal)} >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R {Own.Replace("{0}", second, StringComparison.Ordinal)} >>"),
            (6, Stream("/F Do")),
            (30, Stream(unread, $"/Subtype /Form {filter}")));

        document.Layers.Remove(document.Layers.First());

        document.Pages.Select(static page => page.Resources.GetDictionary(PdfName.Get("Properties"))?.ContainsKey(PdfName.Get("A"))).Should().AllBeEquivalentTo(true, "the form still names it");
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Layers.First()).Should().BeFalse();
        Report(document).Entries.Should().ContainSingle().Which.Code.ToString().Should().Be(code);
    }

    [Theory]
    [InlineData("/XObject << /F 6 0 R >>", "/F Do", "/Resources << /Properties << /A 10 0 R >> >>", false)]
    [InlineData("/XObject << /F 6 0 R >>", "/F Do", "/Resources << /Properties << /A 10 0 R >> >>", true)]
    [InlineData("/Properties << /A 10 0 R >> /XObject << /F 6 0 R >>", "/F Do", "", false)]
    [InlineData("/ExtGState << /G << /SMask << /G 6 0 R >> >> >>", "/G gs", "/OC 10 0 R", false)]
    public void A_page_whose_content_is_also_a_form_keeps_what_the_form_loses(string resources, string content, string form, bool isListed)
    {
        var listed = isListed ? "9 0 R" : "6 0 R";
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents {listed} /Resources << /Properties << /A 11 0 R >> >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << {resources} >> >>"),
            (5, $"<< /Type /Page /Parent 2 0 R /Contents {listed} /Resources << /Properties << /A 11 0 R >> >> >>"),
            (6, Stream("/OC /A BDC 0 0 1 1 re f EMC", $"/Subtype /Form {form}")),
            (7, Stream(content)),
            (8, Stream("1 w")),
            (9, "[8 0 R 6 0 R 9 0 R]"));

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved).Should().Be(isListed ? "1 w|/OC /A BDC|0 0 1 1 re|f|EMC" : "/OC /A BDC|0 0 1 1 re|f|EMC");
        Content(saved, 2).Should().Be(Content(saved));
        Text(document, document.GetObject(6)).Should().BeEmpty();
        saved.Layers.Names().Should().Be("BCD");
        Codes(document).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_page_whose_content_is_also_a_form_keeps_its_marks_the_librarys(bool isListed, bool isMarkFirst)
    {
        using var opened = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 99 99] /Contents {(isListed ? "[8 0 R 6 0 R]" : "6 0 R")} /Resources << >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 99 99] /Contents 7 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
            (6, Stream("/OC /A BDC 0 0 1 1 re f EMC 2 w", "/Subtype /Form /Resources << /Properties << /A 10 0 R >> >>")),
            (7, Stream("/F Do")),
            (8, Stream("1 w")));
        new PdfStamper().Stamp(opened, PdfStamp.CreateBuilder().KnownAs("mine").Line("Copy").Build());
        using var document = Reopened(opened);

        if (isMarkFirst)
        {
            new PdfStamper().Remove(document, (PdfMarkId)"mine").Should().Be(2);
            document.Layers.Remove(document.Layers.First());
        }
        else
        {
            document.Layers.Remove(document.Layers.First());
        }

        using var saved = Reopened(document);
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(isMarkFirst ? 0 : 2);
        using var left = Reopened(saved);
        Content(left).Should().Be($"{(isListed ? "1 w|" : "")}/OC /A BDC|0 0 1 1 re|f|EMC|2 w");
        Content(left, 1).Should().Be("/F Do");
    }

    [Fact]
    public void The_record_of_the_marks_of_a_page_given_a_copy_names_nothing_the_layer_hid()
    {
        using var opened = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 99 99] /Contents 6 0 R /Resources << /XObject << /H 30 0 R /K 31 0 R >> >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 99 99] /Contents 7 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
            (6, Stream("/OC /Z BDC f EMC /K Do", "/Subtype /Form /Resources << /Properties << /Z 10 0 R >> /XObject << /K 31 0 R >> >>")),
            (7, Stream("/F Do")),
            (30, Stream("(secret) Tj", "/Subtype /Form /OC 10 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form")));
        new PdfStamper().Stamp(opened, PdfStamp.CreateBuilder().KnownAs("mine").Line("Copy").Build());
        using var document = Reopened(opened);

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Texts(saved).Should().NotContain("secret");
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(2);
        using var left = Reopened(saved);
        Resources(left).GetDictionary(PdfName.XObject)!.Select(static entry => entry.Key.Value).Should().Equal("K");
    }

    [Fact]
    public void The_record_of_the_marks_of_an_edited_page_has_what_is_left_of_its_resources()
    {
        using var opened = Open(
            $"{Declared} /D << /OFF [11 0 R] >>",
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 99 99] /Contents 6 0 R /Resources << /Properties << /A 10 0 R /B 11 0 R >> /XObject << /H 30 0 R /K 31 0 R /S 32 0 R >> >> >>"),
            (6, Stream("/OC /A BDC 1 0 0 rg EMC /OC /B BDC /S Do EMC /K Do")),
            (30, Stream("(secret) Tj", "/Subtype /Form /OC 11 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form /Resources << >> /OC 10 0 R")),
            (32, Stream("(secret as well) Tj", "/Subtype /Form")));
        new PdfStamper().Stamp(opened, PdfStamp.CreateBuilder().KnownAs("mine").Line("Copy").Build());
        using var document = Reopened(opened);

        document.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(document);
        Texts(saved).Should().NotContain("secret");
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(1);
        using var left = Reopened(saved);
        Resources(left).GetDictionary(PdfName.XObject)!.Select(static entry => entry.Key.Value).Should().Equal(["K"], "the content still draws it");
        Content(left).Should().Be("1 0 0 rg|/K Do");
    }

    [Fact]
    public void Pages_that_name_none_of_what_is_written_stay_as_they_are()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents [8 0 R] /Resources << >> >>"),
            (6, Stream("/OC /A BDC f EMC", $"/Subtype /Form /Resources << {Named} >>")),
            (7, Stream("/F Do")),
            (8, Stream("f")));
        var page = document.Pages[(PdfPageIndex)1].Dictionary;

        document.Layers.Remove(document.Layers.First());

        document.Pages[(PdfPageIndex)1].Dictionary.Should().BeSameAs(page);
    }

    [Theory]
    [InlineData(2000, "", 600_000_000)]
    [InlineData(2000, "/Filter /FlateDecode", 600_000_000)]
    [InlineData(1, "/Filter /FlateDecode /Resources 9 0 R", 30_000_000)]
    public void What_thousands_of_forms_draw_with_is_gone_through_once(int pages, string entries, int allocated)
    {
        const int Forms = 2000;
        using var document = Open(
            Declared,
            [
                (2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(1000, pages).Select(static page => $"{page} 0 R "))}] /Count {pages} >>"),
                (6, Stream("/F1 Do")),
                (8, $"<< {string.Concat(Enumerable.Range(0, Forms).Select(static form => $"/F{form} {form + 3000} 0 R "))} >>"),
                (9, $"<< /Properties << /A 10 0 R {string.Concat(Enumerable.Range(0, Forms).Select(static name => $"/P{name} 10 0 R "))} >> /XObject 8 0 R >>"),
                .. Enumerable.Range(1000, pages).Select(static page => (page, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R >> /XObject 8 0 R >> >>")),
                .. Enumerable.Range(3000, Forms).Select(form => (form, Stream("/OC /A BDC f EMC", $"/Subtype /Form {entries}"))),
            ]);
        var layer = document.Layers.First();
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Layers.Remove(layer);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(allocated);
    }

    [Theory]
    [InlineData(100_000, false, true)]
    [InlineData(100_000, true, false)]
    [InlineData(1_000_000_000, false, false)]
    public void A_record_of_marks_many_streams_name_is_weighed_for_each(int limit, bool isOne, bool isReached)
    {
        const int Pages = 300;
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(Bytes(
            Declared,
            [
                (2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(1000, Pages).Select(static page => $"{page} 0 R "))}] /Count {Pages} >>"),
                (6, Stream("/OC /A BDC f EMC f", $"/Subtype /Form /Resources << {Named} >>")),
                (9, $"<< /Part /Suffix /Contents 6 0 R {string.Concat(Enumerable.Range(0, 300).Select(static key => $"/K{key} 0 "))} >>"),
                .. Enumerable.Range(1000, Pages).Select(page => (page, $"<< /Type /Page /Parent 2 0 R /Contents [6 0 R {(isOne ? 2000 : page + 1000)} 0 R] /Resources << /XObject << /F 6 0 R >> >> >>")),
                .. Enumerable.Range(2000, Pages).Select(static suffix => (suffix, Stream("", "/ADCP_Marks 9 0 R"))),
            ]));

        var remove = document.Invoking(static document => document.Layers.Remove(document.Layers.First()));

        if (isReached)
        {
            remove.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            remove.Should().NotThrow();
        }
    }

    [Theory]
    [InlineData("/Type /OCMD /OCGs 10 0 R", "/Properties 9 0 R", "f", false, "a membership no content uses")]
    [InlineData("/Type /OCMD /OCGs [10 0 R 11 0 R] /P /AnyOn", "/Properties 9 0 R", "/OC /ADCP_Marks BDC f EMC", true, "one that waits on another layer now")]
    [InlineData("/Type /OCMD /OCGs 10 0 R", "/Properties 9 0 R", "/OC /ADCP_Marks BDC f EMC", false, "one whose section goes")]
    public void A_record_of_marks_that_is_a_name_of_resources_as_well_goes_with_the_layer(string record, string resources, string content, bool isKept, string because)
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 9 0 R] /Resources << >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
            (5, $"<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << {resources} >> >>"),
            (6, Stream("/OC /A BDC f EMC f", $"/Subtype /Form /Resources << {Named} >>")),
            (7, Stream("/F Do")),
            (8, Stream(content)),
            (9, Stream("f", $"/ADCP_Marks << {record} /Contents 6 0 R >>")));

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved, 0).Should().Be("/OC /A BDC|f|EMC|f|f", because);
        Texts(saved).Split("ADCP_Marks").Should().HaveCount(isKept ? 4 : 1, "the stream and its copy have one, which a content names, or none");
        saved.Layers.Select(static layer => layer.Name).Should().NotContain("A");
    }

    [Theory]
    [InlineData("4 0 R 5 0 R")]
    [InlineData("5 0 R 4 0 R")]
    public void Resources_that_are_a_membership_of_the_layer_as_well_go_with_it(string pages)
    {
        using var document = Open(
            Declared,
            (2, $"<< /Type /Pages /Kids [{pages}] /Count 2 >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /XObject << /F 9 0 R >> >> >>"),
            (5, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /Properties 9 0 R >> >>"),
            (7, Stream("/F Do")),
            (8, Stream("f")),
            (9, Stream("/OC /A BDC f EMC 1 0 0 rg", "/Subtype /Form /Resources << /Type /OCMD /OCGs 10 0 R /Properties << /A 10 0 R >> >>")));

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Texts(saved).Should().NotContain("BDC").And.Contain("1 0 0 rg");
    }

    [Fact]
    public void The_copy_a_page_is_given_of_a_form_names_nothing_the_form_drew()
    {
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << /XObject << /F 6 0 R >> >> >>"),
            (6, Stream("/OC /A BDC /H Do EMC", "/Subtype /Form /Resources << /Properties << /A 10 0 R >> /XObject << /H 30 0 R >> >>")),
            (7, Stream("/F Do")),
            (30, Stream("(secret) Tj", "/Subtype /Form")));

        document.Layers.Remove(document.Layers.First());

        Texts(document).Should().NotContain("secret").And.NotContain("(A)");
    }

    [Fact]
    public void A_hidden_form_many_names_lead_to_is_emptied_once()
    {
        const int Names = 3000;
        using var document = Open(
            Declared,
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Pattern << {string.Concat(Enumerable.Range(0, Names).Select(static name => $"/P{name} 30 0 R "))} >> >> >>"),
            (6, Stream("")),
            (30, Stream("f", $"/Subtype /Form /OC 10 0 R {string.Concat(Enumerable.Range(0, Names).Select(static key => $"/K{key} 0 "))}")));
        var layer = document.Layers.First();
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Layers.Remove(layer);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(40_000_000, "its dictionary is copied once, not for each name");
        ((PdfStream)document.GetObject(30)).Data.Length.Should().Be(0);
    }

    [Fact]
    public void A_form_left_as_it_is_keeps_its_generation()
    {
        var file = Encoding.Latin1.GetString(LayeredDocument.Bytes(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /F 30 0 R >> >> >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /XObject << /F 30 0 R >> >> >>"),
            (6, Stream("/F Do")),
            (30, Stream("/OC /A BDC 0 0 1 1 re f EMC 0 0 2 2 re f", "/Subtype /Form"))));
        file = file.Replace($"{file.IndexOf("30 0 obj", StringComparison.Ordinal):D10} 00000 n", $"{file.IndexOf("30 0 obj", StringComparison.Ordinal):D10} 00005 n", StringComparison.Ordinal)
            .Replace("30 0 ", "30 5 ", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        saved.Pages.Select(page => Text(saved, page.Resources.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("F"))!)).Should().AllBe("/OC /A BDC|0 0 1 1 re|f|EMC|0 0 2 2 re|f");
    }

    [Theory]
    [InlineData("/Properties << /A 10 0 R >>", "[P [MCR 1]]")]
    [InlineData("", "[P [MCR 0]] [P [MCR 1]]")]
    public void The_structure_loses_the_marks_of_a_form_without_resources_only_where_it_is_edited(string second, string left)
    {
        using var document = Tagged(
            "/F Do",
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /A 10 0 R >> /XObject << /F 30 0 R >> >> >>"),
            (4, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {second} /XObject << /F 30 0 R >> >> >>"),
            (30, Stream("/OC /A BDC /P << /MCID 0 >> BDC 0 0 1 1 re f EMC EMC /P << /MCID 1 >> BDC 0 0 2 2 re f EMC", "/Subtype /Form /StructParents 1")),
            (40, "<< /Type /StructTreeRoot /K [42 0 R 43 0 R] /ParentTree << /Nums [1 [42 0 R 43 0 R]] >> >>"),
            (42, "<< /S /P /Pg 3 0 R /K << /Type /MCR /Stm 30 0 R /MCID 0 >> >>"),
            (43, "<< /S /P /Pg 3 0 R /K << /Type /MCR /Stm 30 0 R /MCID 1 >> >>"));

        document.Layers.Remove(document.Layers.First());

        Structure(document).Should().Be(left);
    }

    [Fact]
    public void Text_that_goes_through_many_fonts_has_each_read_once()
    {
        var widths = $"/W [{string.Concat(Enumerable.Range(0, 3000).Select(static code => $"{code} [500] "))}]";
        var fonts = Enumerable.Range(100, 70).ToList();
        using var document = Open(
            Declared,
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /Font << {string.Concat(fonts.Select(static font => $"/F{font} {font} 0 R "))} >> >> >>"),
                (6, Stream($"/OC /A BDC (x) Tj EMC BT {string.Concat(Enumerable.Repeat(string.Concat(fonts.Select(static font => $"/F{font} 9 Tf <0001> Tj ")), 300))} ET")),
                .. fonts.Select(font => (font, $"<< /Type /Font /Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /Type /Font {widths} >>] >>")),
            ]);

        FluentActions.Invoking(() => document.Layers.Remove(document.Layers.First())).Should().NotThrow("no font is read again for each place that names it");
    }

    // ---- The logical structure ----

    [Fact]
    public void The_structure_forgets_what_is_taken_out_and_the_elements_that_leaves_empty()
    {
        using var document = Tagged(
            "/OC /A BDC /P << /MCID 0 >> BDC /X Do EMC EMC /P << /MCID 1 >> BDC /X Do EMC /OC /A BDC /P /Q BDC /X Do EMC EMC",
            (40, "<< /Type /StructTreeRoot /K [41 0 R 45 0 R 47 0 R] /ParentTree << /Kids [50 0 R] >> /IDTree << /Names [(a) 42 0 R (b) 43 0 R] >> >>"),
            (41, "<< /Type /StructElem /S /Sect /P 40 0 R /Pg 3 0 R /K [42 0 R 43 0 R 41 0 R << /S /Div /K << /S /Span /K 2 >> >> << /S /Div /K [2 1] >>] >>"),
            (42, "<< /Type /StructElem /S /P /P 41 0 R /K 0 /ID (a) >>"),
            (43, "<< /Type /StructElem /S /P /P 41 0 R /K [<< /Type /MCR /Pg 3 0 R /MCID 1 >> << /Type /MCR /Pg 3 0 R /MCID 0 >>] /ID (b) >>"),
            (45, "<< /Type /StructElem /S /Part /P 40 0 R /K 46 0 R >>"),
            (46, "[42 0 R]"),
            (47, "<< /Type /StructElem /S /TD /P 40 0 R >>"),
            (50, "<< /Limits [0 1] /Nums [0 51 0 R 1 47 0 R] >>"),
            (51, "[42 0 R 43 0 R 42 0 R]"));

        document.Layers.Remove(document.Layers.First());

        Structure(document).Should().Be("[Sect [P [MCR 1]] [Div [1]]] [TD]", "an element that held nothing already stays, one that held the paragraph removed does not");
        document.GetObject(51).AsArray()!.Select(static parent => parent.ToString()).Should().Equal("null", "43 0 R", "null");
        document.GetObject(40).AsDictionary().GetDictionary(PdfName.Get("IDTree")).GetArray(PdfName.Names)!.Should().HaveCount(2);
        var said = Report(document).Entries.Should().ContainSingle().Subject;
        said.Code.Should().Be(PdfOperationCode.LayerStructureContentRemoved);
        said.Message.Should().StartWith("4 content item(s)").And.Contain("4 element(s)");
    }

    [Fact]
    public void The_structure_forgets_the_annotations_and_the_forms_that_are_no_more()
    {
        using var document = Tagged(
            "/OC /A BDC /X Do EMC /Y Do",
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /StructParents 0 /Annots [30 0 R 31 0 R] /Resources << {Named} /XObject << /X 32 0 R /Y 33 0 R /Z 35 0 R >> >> >>"),
            (30, "<< /Subtype /Link /OC 10 0 R /StructParent 1 >>"),
            (31, "<< /Subtype /Link /StructParent 2 >>"),
            (32, Stream("/P << /MCID 0 >> BDC /V Do /W Do EMC", "/Subtype /Form /StructParents 3 /Resources << /XObject << /V 34 0 R /W 33 0 R >> >>")),
            (33, Stream("/OC /A BDC /P << /MCID 0 >> BDC 0 0 1 1 re f EMC EMC /P << /MCID 1 >> BDC 0 0 1 1 re f EMC", $"/Subtype /Form /StructParents 4 /Resources << {Named} >>")),
            (34, Stream("x", "/Subtype /Image /StructParent 5")),
            (35, Stream("x", "/Subtype /Image /StructParent 6")),
            (40, """
                << /Type /StructTreeRoot /ParentTree 50 0 R /K [
                  << /S /Link /K << /Type /OBJR /Obj 30 0 R /Pg 3 0 R >> >>
                  << /S /Link /K << /Type /OBJR /Obj 31 0 R /Pg 3 0 R >> >>
                  << /S /Figure /K << /Type /MCR /Stm 32 0 R /MCID 0 /Pg 3 0 R >> >>
                  << /S /P /K [<< /Type /MCR /Stm 33 0 R /MCID 0 >> << /Type /MCR /Stm 33 0 R /MCID 1 >>] >>
                  << /S /Figure /K << /Type /OBJR /Obj 34 0 R >> >>
                  << /S /Figure /K << /Type /OBJR /Obj 35 0 R >> >> ] >>
                """),
            (50, "<< /Limits [0 6] /Nums [0 [null] 1 41 0 R 2 42 0 R 3 [43 0 R] 4 [44 0 R 44 0 R] 5 45 0 R 6 46 0 R] >>"));

        document.Layers.Remove(document.Layers.First());

        Structure(document).Should().Be("[Link [OBJR]] [P [MCR 1]] [Figure [OBJR]]");
        string.Join(' ', document.GetObject(50).AsDictionary().GetArray(PdfName.Get("Nums"))!.Select(static item => item is PdfArray list ? $"[{string.Join(' ', list)}]" : item.ToString()))
            .Should().Be("0 [null] 2 42 0 R 4 [null 44 0 R] 6 46 0 R");
        document.GetObject(50).AsDictionary().GetArray(PdfName.Get("Limits"))!.Select(static limit => limit.AsInteger()).Should().Equal(0, 6);
    }

    [Theory]
    [InlineData("/OC /A BDC /X Do EMC", "")]
    [InlineData("/X Do", "/OC 10 0 R")]
    public void The_structure_loses_what_the_forms_a_form_taken_out_draws_held(string content, string form)
    {
        using var document = Tagged(
            content,
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /X 30 0 R >> >> >>"),
            (30, Stream("/Y Do", $"{form} /Subtype /Form /Resources << /XObject << /Y 31 0 R >> >>")),
            (31, Stream("/Z Do", "/Subtype /Form /Resources << /XObject << /Z 32 0 R >> >>")),
            (32, Stream("/P << /MCID 0 >> BDC f EMC", "/Subtype /Form /StructParents 1")),
            (40, "<< /Type /StructTreeRoot /K [42 0 R 43 0 R] /ParentTree << /Nums [1 [42 0 R] 2 43 0 R] >> >>"),
            (42, "<< /S /P /K << /Type /MCR /Stm 32 0 R /MCID 0 >> >>"),
            (43, "<< /S /Note >>"));

        document.Layers.Remove(document.Layers.First());

        Structure(document).Should().Be("[Note]");
    }

    [Fact]
    public void Numbers_of_marked_content_no_content_can_have_are_passed_over()
    {
        using var document = Tagged(
            "/OC /A BDC /P << /MCID 0 >> BDC f EMC /P << /MCID 7 >> BDC f EMC EMC /P << /MCID 1 >> BDC f EMC",
            (40, "<< /Type /StructTreeRoot /K [42 0 R 43 0 R] /ParentTree << /Nums [0 [42 0 R 43 0 R]] >> >>"),
            (42, "<< /S /P /Pg 3 0 R /K [0 4294967296 -4294967296] >>"),
            (43, "<< /S /P /Pg 3 0 R /K [1 7] >>"));

        document.Layers.Remove(document.Layers.First());

        Structure(document).Should().Be("[P [4294967296] [-4294967296]] [P [1]]");
        string.Join(' ', document.GetObject(40).AsDictionary().GetDictionary(PdfName.Get("ParentTree")).GetArray(PdfName.Get("Nums"))!.Resolved(1).Should().BeOfType<PdfArray>().Subject)
            .Should().Be("null 43 0 R");
    }

    [Fact]
    public void Pages_whose_parents_are_one_list_have_it_changed_once()
    {
        const int Size = 9000;
        using var document = Tagged(
            "/OC /A BDC /P << /MCID 0 >> BDC f EMC EMC",
            (40, $"<< /Type /StructTreeRoot /K [42 0 R] /ParentTree << /Nums [{string.Concat(Enumerable.Repeat("0 9 0 R ", Size))}] >> >>"),
            (42, "<< /S /P /Pg 3 0 R /K 0 >>"),
            (9, $"[{string.Concat(Enumerable.Repeat("42 0 R ", Size))}]"));

        document.Layers.Invoking(static layers => layers.Remove(layers.First())).Should().NotThrow("it is not gone through for each");

        document.GetObject(9).Should().BeOfType<PdfArray>().Which[0].Should().Be(PdfNull.Instance);
    }

    // ---- The library's marks ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_that_names_the_streams_of_a_stamped_one_keeps_what_it_adds(bool ownResources)
    {
        using var stamped = Stamped();
        var page = stamped.Pages[(PdfPageIndex)0];
        var other = page.Dictionary.Clone();

        if (ownResources)
        {
            other.Set(PdfName.Resources, page.Resources!.Clone());
        }
        else
        {
            var more = stamped.AddObject(new PdfStream([], PdfStreamData.FromMemory("7 w 0 0 1 1 re f"u8.ToArray())));
            other.Set(PdfName.Contents, new PdfArray([more, .. other.GetArray(PdfName.Contents)!]));
        }

        AddPage(stamped, other);
        using var document = Reopened(stamped);

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved).Should().NotContain("BDC /X Do").And.Contain("/Y Do");
        var second = Content(saved, 1);
        second.Should().NotContain("/OC").And.Contain("/Y Do");
        second.Contains("7 w", StringComparison.Ordinal).Should().Be(!ownResources);
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(ownResources ? 2 : 1);
    }

    [Fact]
    public void Pages_that_share_a_stamped_content_and_its_resources_stay_one()
    {
        using var stamped = Stamped();
        var page = stamped.Pages[(PdfPageIndex)0].Dictionary.Clone();
        page.Set(PdfName.Resources, stamped.AddObject(stamped.Pages[(PdfPageIndex)0].Resources!.Clone()));
        stamped.SetObject(stamped.Pages[(PdfPageIndex)0].Id!.Value, page);
        AddPage(stamped, page.Clone());
        using var document = Reopened(stamped);

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved).Should().NotContain("/X Do").And.Contain("/Y Do").And.Be(Content(saved, 1));
        saved.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Contents)!.Select(static piece => piece.ToString())
            .Should().Equal(saved.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Contents)!.Select(static piece => piece.ToString()));
        Codes(document).Should().BeEmpty();
    }

    [Fact]
    public void A_page_that_names_the_streams_of_a_stamped_one_and_is_not_edited_keeps_its_marks()
    {
        using var stamped = Stamped();
        var other = stamped.Pages[(PdfPageIndex)0].Dictionary.Clone();
        var resources = stamped.Pages[(PdfPageIndex)0].Resources!.Clone();
        resources.Set(PdfName.Get("Properties"), new PdfDictionary());
        other.Set(PdfName.Resources, resources);
        AddPage(stamped, other);
        using var document = Reopened(stamped);
        var before = Content(document, 1);

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved, 1).Should().Be(before);
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(2);
    }

    [Fact]
    public void Two_pages_whose_only_stream_is_that_of_the_marks_are_both_edited()
    {
        using var stamped = Stamped();
        var alone = stamped.Pages[(PdfPageIndex)0].Dictionary.Clone();
        alone.Set(PdfName.Contents, alone.GetArray(PdfName.Contents)![^1]);
        stamped.SetObject(stamped.Pages[(PdfPageIndex)0].Id!.Value, alone);
        AddPage(stamped, alone.Clone());
        using var document = Reopened(stamped);

        document.Layers.Remove(document.Layers.First());

        Reopened(document).Pages.Should().HaveCount(2);
        document.Layers.Names().Should().NotContain("A");
    }

    [Fact]
    public void A_mark_put_before_is_still_the_librarys_to_remove()
    {
        using var stamped = Stamped();
        var layer = stamped.Layers.First();
        stamped.Layers.Remove(layer);
        using var document = Reopened(stamped);
        Content(document).Should().NotContain("/X Do").And.Contain("/Y Do").And.Contain("/Artifact");

        new PdfStamper().Remove(document, (PdfMarkId)"mine").Should().Be(1);

        using var without = Reopened(document);
        Content(without).Should().Be("/Y Do");
        Resources(without).GetDictionary(PdfName.Get("Properties"))!.ContainsKey(PdfName.Get("A")).Should().BeFalse();
        Codes(stamped).Should().BeEmpty();
    }

    [Fact]
    public void Marks_a_layer_held_a_part_of_become_the_pages()
    {
        using var stamped = Stamped();
        var page = stamped.Pages[(PdfPageIndex)0];
        var form = page.Resources.GetDictionary(PdfName.XObject)!.Where(static named => named.Key.Value.StartsWith("Adc", StringComparison.Ordinal)).Select(static named => (PdfReference)named.Value).First();
        var drawn = (PdfStream)form.Resolve();
        var dictionary = drawn.Dictionary.Clone();
        dictionary.Set(PdfName.Get("OC"), new PdfReference(stamped.Layers.First().Id, stamped.Reader));
        stamped.SetObject(form.Id, new PdfStream(dictionary, drawn.Data));

        stamped.Layers.Remove(stamped.Layers.First());

        Codes(stamped).Should().Equal(PdfOperationCode.LayerMarksJoined);
        new PdfStamper().Remove(stamped, (PdfMarkId)"mine").Should().Be(0);
        Content(stamped).Should().Be("q|/Y Do|Q|q|1 0 0 1 306 396 cm|Q");
    }

    [Fact]
    public void A_mark_a_save_has_still_to_draw_follows_the_layers_it_brought()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        using var letterhead = Page($"{Declared} {Hidden}", Named, "/OC /A BDC 7 7 1 1 re f EMC 1 1 1 1 re f");
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(letterhead, (PdfPageIndex)0).Build());

        document.Layers.RemoveUnused();
        document.Layers.Names().Should().Be("ABCD", "what the mark draws with names them");
        document.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(document);
        saved.Layers.Should().BeEmpty();
        Texts(saved).Should().NotContain("7 7 1 1 re").And.Contain("1 1 1 1 re");
    }

    // ---- The layers themselves ----

    [Fact]
    public void A_layer_removed_leaves_every_list_that_named_it()
    {
        using var document = Page(
            $"{Declared} /D << /ON [10 0 R 11 0 R] /Order [10 0 R [(Group) 10 0 R 11 0 R]] /RBGroups [[10 0 R 11 0 R]] /Locked [10 0 R] >> /Configs [<< /Name (Print) /OFF [10 0 R] >>]", Named, "");

        document.Layers.Remove(document.Layers.First());

        Texts(document).Should().NotContain("10 0 R");
        document.Layers.Names().Should().Be("BCD");
    }

    /// <summary>What sets the layer A alone goes, what sets others sets them still, wherever the document holds it and however it is written.</summary>
    [Theory]
    [InlineData("[/OFF 10 0 R]", "", null)]
    [InlineData("[10 0 R]", "", null)]
    [InlineData("[/OFF 10 0 R /ON 10 0 R 10 0 R]", "", null)]
    [InlineData("[/OFF 10 0 R 11 0 R /Toggle 12 0 R]", "", "<S SetOCGState State [OFF B Toggle C]>")]
    [InlineData("[/ON 10 0 R /OFF 11 0 R]", "", "<S SetOCGState State [OFF B]>")]
    [InlineData("[/ON 11 0 R /OFF 10 0 R]", "", "<S SetOCGState State [ON B]>")]
    [InlineData("[/ON 11 0 R /OFF]", "", "<S SetOCGState State [ON B OFF]>")]
    [InlineData("[]", "", "<S SetOCGState State []>")]
    [InlineData("[/OFF 10 0 R]", "/Next << /S /URI /URI (a) >>", "<S SetOCGState State [] Next <S URI URI (a)>>")]
    [InlineData("[/OFF 10 0 R]", "/Next << /S /SetOCGState /State [/ON 10 0 R] >>", "<S SetOCGState State []>")]
    [InlineData("[/OFF 11 0 R]", "/Next [<< /S /URI /URI (a) >> << /S /SetOCGState /State [/ON 10 0 R] >>]", "<S SetOCGState State [OFF B] Next [<S URI URI (a)>]>")]
    public void An_action_that_sets_a_layer_removed_sets_the_others(string states, string next, string? expected)
    {
        var action = $"<< /S /SetOCGState /State {states} {next} >>";

        foreach (var isUnused in (bool[])[false, true])
        {
            foreach (var (written, list) in ((string, string)[])[(action, states), ("70 0 R", states), ($"<< /S /SetOCGState /State 71 0 R {next} >>", states)])
            {
                using var document = Open(
                    Declared,
                    (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /Outlines 60 0 R /OpenAction {written} /AA << /WC {written} >> /AcroForm << /Fields [32 0 R] >> >>"),
                    (3, $"<< /Type /Page /Parent 2 0 R /AA << /O {written} >> /Annots [30 0 R << /Subtype /Link /A {written} >>] /Resources << /Properties << /B 11 0 R /C 12 0 R /D 13 0 R >> >> >>"),
                    (30, $"<< /Subtype /Link /A {written} >>"),
                    (32, "<< /T (group) /Kids [33 0 R] >>"),
                    (33, $"<< /Parent 32 0 R /AA << /K {written} >> >>"),
                    (60, "<< /First 61 0 R /Last 62 0 R /Count 2 >>"),
                    (61, "<< /Title (One) /Parent 60 0 R /Next 62 0 R >>"),
                    (62, $"<< /Title (Two) /Parent 60 0 R /Prev 61 0 R /A {written} >>"),
                    (70, action),
                    (71, list));

                if (isUnused)
                {
                    document.Layers.RemoveUnused();
                }
                else
                {
                    document.Layers.Remove(document.Layers.First());
                }

                document.Layers.Names().Should().Be("BCD");
                Texts(document).Should().NotContain("OCG Name \"A\"").And.Contain("OCG Name \"B\"");
                using var saved = Reopened(document);
                var page = saved.Pages[default].Dictionary;
                PdfDictionary?[] holders =
                [
                    saved.Catalog, saved.Catalog.GetDictionary(PdfName.Get("AA")), page.GetDictionary(PdfName.Get("AA")), page.GetArray(PdfName.Annots)![0].AsDictionary(), page.GetArray(PdfName.Annots)![1].AsDictionary(),
                    saved.Catalog.GetDictionary(PdfName.Outlines).GetDictionary(PdfName.Get("Last")),
                    saved.Catalog.GetDictionary(PdfName.Get("AcroForm")).GetArray(PdfName.Get("Fields"))![0].AsDictionary().GetArray(PdfName.Kids)![0].AsDictionary().GetDictionary(PdfName.Get("AA")),
                ];
                holders.Zip(["OpenAction", "WC", "O", "A", "A", "A", "K"], (holder, key) => holder.Get(PdfName.Get(key)) is { } left and not PdfNull ? Whole(left) : null)
                    .Should().AllSatisfy(left => left.Should().Be(expected));
            }
        }

        // The layers are renumbered by the save: they are told by their names.
        static string Whole(PdfObject value) => value.Resolve() switch
        {
            PdfDictionary layer when layer.Get(PdfName.Get("Name")) is PdfString name => name.ToText(),
            PdfDictionary dictionary => $"<{string.Join(' ', dictionary.Select(static entry => $"{entry.Key.Value} {Whole(entry.Value)}"))}>",
            PdfArray list => $"[{string.Join(' ', list.Select(Whole))}]",
            PdfName name => name.Value,
            PdfString text => $"({text.ToText()})",
            var other => other.ToString()!,
        };
    }

    /// <summary>Actions that follow one another in a circle, and an outline that does, are gone through once.</summary>
    [Fact]
    public void Actions_that_follow_themselves_are_gone_through_once()
    {
        using var document = Annotated(
            "/Annots [<< /Subtype /Link /A 70 0 R >>] /AA 3 0 R",
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /Outlines 60 0 R /OpenAction [3 0 R /Fit] >>"),
            (60, "<< /First 60 0 R /Next 60 0 R /A 71 0 R >>"),
            (70, "<< /S /SetOCGState /State [/ON 10 0 R 11 0 R] /Next [71 0 R 70 0 R] >>"),
            (71, "<< /S /SetOCGState /State [/ON 10 0 R] /Next 70 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(new PdfObjectId(70))).Should().Be("<S SetOCGState State [ON B] Next [71 0 R 70 0 R]>");
        Written(document, document.GetObject(new PdfObjectId(71))).Should().Be("<S SetOCGState State [] Next 70 0 R>");
    }

    /// <summary>A part that two others share is gone through once for the layers that stay, however many times over.</summary>
    [Fact]
    public void Parts_an_expression_shares_are_gone_through_once_for_the_layers_that_stay()
    {
        const int Depth = 40;
        using var document = Page(
            Declared,
            "/Properties << /M << /Type /OCMD /VE 100 0 R >> >>",
            "",
            [
                (6, Stream("abcdef", "/Filter /FlateDecode")),
                .. Enumerable.Range(100, Depth).Select(static number => (number, $"[/Or {number + 1} 0 R [/Not {number + 1} 0 R]]")),
                (100 + Depth, "[/And 10 0 R 11 0 R]"),
            ]);

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("ABCD");
        document.Shown().Should().Be("BCD");
    }

    /// <summary>What an unread content names keeps the layers taken out alone, and only where it names them.</summary>
    [Theory]
    [InlineData("11 0 R")]
    [InlineData("99 0 R")]
    public void An_unread_content_that_names_none_of_the_layers_keeps_none(string named)
    {
        using var document = Page($"{Declared} /D << /Name (x) >>", $"/Properties << /M {named} >>", "", (6, Stream("abcdef", "/Filter /FlateDecode")), (99, "<< /Type /OCG /Name (E) >>"));

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("BCD");
        Written(document, document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D)!).Should().Be("<Name \"x\">");
    }

    /// <summary>An unread content that waits on no layer at all keeps none.</summary>
    [Fact]
    public void An_unread_content_whose_condition_names_no_layer_keeps_none()
    {
        using var document = Page(Declared, "/Properties << /A 10 0 R /M << /Type /OCMD >> >>", "", (6, Stream("abcdef", "/Filter /FlateDecode")));

        document.Layers.Flatten(PdfLayerEvent.View);

        document.Layers.Names().Should().BeEmpty();
    }

    /// <summary>The data of an image that ends on the byte a marker starts with says nothing of its end, and is not read past it.</summary>
    [Fact]
    public void An_image_that_ends_where_a_marker_starts_is_left()
    {
        using var document = Page(Declared, Named, "/OC /A BDC BI /W 1 /H 1 /BPC 8 /CS /G /F /DCT ID \u00FF\u00D8\u00FF\u00FFEI\nEMC 0 0 1 1 re f");

        document.Layers.Remove(document.Layers.First());

        Codes(document).Should().Contain(PdfOperationCode.LayerInlineImageGuessed);
        document.Layers.Names().Should().Be("ABCD");
    }

    /// <summary>What an unread content draws is looked into once, however many pages have it in resources of their own.</summary>
    [Fact]
    public void What_unread_contents_draw_is_looked_into_once()
    {
        const int Pages = 20;
        using var document = Open(
            Declared,
            [
                (2, $"<< /Type /Pages /Count {Pages} /MediaBox [0 0 9 9] /Kids [{string.Concat(Enumerable.Range(100, Pages).Select(static number => $"{number} 0 R "))}] >>"),
                (6, Stream("abcdef", "/Filter /FlateDecode")),
                (20, "<< /F 21 0 R >>"),
                (21, Stream("0 0 1 1 re f", "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << >> /OC << /Type /OCMD /VE [/Foo] /OCGs [10 0 R] >>")),
                .. Enumerable.Range(100, Pages).Select(static number => (number, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /XObject 20 0 R >> >>")),
            ]);

        document.Layers.Remove(document.Layers.First());

        document.Diagnostics.Count(static each => each.Code == PdfDiagnosticCode.LayerExpressionIgnored).Should().BeLessThan(Pages, "its condition, written in it, is read again each time");
    }

    /// <summary>A reference a caller wrote names the layer, though what answers it is not the document.</summary>
    [Theory]
    [InlineData("abcdef", "ABCD", 3)]
    [InlineData("", "BCD", 2)]
    public void A_reference_that_names_a_layer_is_one_whatever_answers_it(string content, string left, int states)
    {
        using var document = Annotated(
            "", (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} /D << >> >> /OpenAction 70 0 R >>"), (70, "<< /S /GoTo >>"), (80, "<< >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /XObject << /X 30 0 R >> >> >>"), (6, content.Length == 0 ? Stream("") : Stream(content, "/Filter /FlateDecode")), (30, Stream("", "/Subtype /Form /OC 10 0 R")));
        var source = Substitute.For<IPdfObjectSource>();
        source.GetObject(Arg.Any<PdfObjectId>()).Returns(document.ReferenceTo(new PdfObjectId(80)));
        var named = new PdfReference(new PdfObjectId(10), source);
        var action = new PdfDictionary();
        action.Set(PdfName.Get("S"), PdfName.Get("SetOCGState"));
        action.Set(PdfName.Get("State"), new PdfArray([PdfName.Get("ON"), named, document.ReferenceTo(new PdfObjectId(11))]));
        document.SetObject(new PdfObjectId(70), action);
        var catalog = document.Catalog!.Clone();
        var properties = catalog.GetDictionary(LayerKeys.OCProperties)!.Clone();
        var configuration = new PdfDictionary();
        configuration.Set(LayerKeys.On, new PdfArray([named]));
        properties.Set(LayerKeys.D, configuration);
        catalog.Set(LayerKeys.OCProperties, properties);
        document.SetObject(new PdfObjectId(1), catalog);

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be(left, "a content that cannot be read may draw in it");
        document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D).GetArray(LayerKeys.On).Should().BeNullOrEmpty();
        ((PdfDictionary)document.GetObject(new PdfObjectId(70))).GetArray(PdfName.Get("State")).Should().HaveCount(states, "it is the action of a layer that stays, or of one that is gone");
    }

    /// <summary>A list left with sixty-four layers is written where it is named, and a longer one is an object.</summary>
    [Theory]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void A_long_list_of_layers_is_an_object(int left, bool isObject)
    {
        var layers = Enumerable.Range(100, left + 1).ToArray();
        var listed = string.Concat(layers.Select(static number => $"{number} 0 R "));
        using var document = Page($"/OCGs [{listed}]", "/Properties << /M 20 0 R >>", "/OC /M BDC /Im Do EMC", [(20, $"<< /Type /OCMD /P /AnyOn /OCGs [{listed}] >>"), .. layers.Select(static number => (number, "<< /Type /OCG /Name (L) >>"))]);

        document.Layers.Remove(document.Layers.First());

        (Resources(document).GetDictionary(PdfName.Get("Properties")).GetDictionary(PdfName.Get("M")).GetRaw(LayerKeys.OCGs) is PdfReference).Should().Be(isObject);
    }

    /// <summary>An object that is an action where one names it, and an annotation where another does, is gone through as both.</summary>
    [Fact]
    public void An_object_held_as_two_things_is_gone_through_as_each()
    {
        using var document = Annotated(
            "/Annots [70 0 R]",
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /OpenAction 70 0 R >>"),
            (70, "<< /Subtype /Link /A << /S /SetOCGState /State [/ON 10 0 R] >> >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(new PdfObjectId(70))).Should().Be("<Subtype Link>");
    }

    /// <summary>An action a caller has follow itself, written in itself, is gone through once.</summary>
    [Fact]
    public void An_action_written_in_itself_is_gone_through_once()
    {
        using var document = Annotated("");
        var action = new PdfDictionary();
        action.Set(PdfName.Get("Next"), new PdfArray([action]));
        var page = document.Pages.First();
        var changed = page.Dictionary.Clone();
        var events = new PdfDictionary();
        events.Set(PdfName.Get("O"), action);
        changed.Set(PdfName.Get("AA"), events);
        document.SetObject(page.Id!.Value, changed);

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("BCD");
    }

    /// <summary>What an action did before it was changed says whether all that name it drop it.</summary>
    [Fact]
    public void An_action_many_name_is_dropped_by_all_or_by_none()
    {
        using var document = Annotated(
            "/S /SetOCGState /State [/ON 10 0 R] /Annots [<< /A 70 0 R >> << /A << /S /SetOCGState /State 72 0 R >> >>]",
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /OpenAction 70 0 R /AA << /WC << /S /SetOCGState /State 72 0 R /Next 73 0 R >> /WS 74 0 R >> >>"),
            (70, "<< /S /SetOCGState /State [/ON 10 0 R] /Next 71 0 R >>"),
            (71, "<< /S /SetOCGState /State [/OFF 10 0 R] >>"),
            (72, "[/ON 75 0 R]"),
            (75, "10 0 R"),
            (73, "<< /S /GoTo /D [3 0 R /Fit] >>"),
            (74, "<< /S /GoTo /D [3 0 R /Fit] >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(new PdfObjectId(70))).Should().Be("<S SetOCGState State []>");
        Written(document, document.Pages.First().Dictionary.GetArray(PdfName.Annots)!).Should().Be("[<A 70 0 R> <>]");
    }

    [Fact]
    public void The_page_a_document_opens_at_is_no_action()
    {
        using var document = Annotated(
            "/S /SetOCGState /State [/ON 10 0 R]",
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /OpenAction [3 0 R /Fit] >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.Catalog!.GetArray(PdfName.Get("OpenAction"))!).Should().Be("[3 0 R Fit]");
        Written(document, document.Pages.First().Dictionary.GetArray(PdfName.Get("State"))!).Should().Be("[ON A]");
    }

    /// <summary>Actions of a page are judged together, then gone through: each of these is read again, the cache having let it go.</summary>
    [Fact]
    public void Actions_read_again_are_weighed()
    {
        const int Many = 200;
        var destination = string.Concat(Enumerable.Repeat("0 ", 10_000));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(Bytes(
            Declared,
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Annots [{string.Concat(Enumerable.Range(0, Many).Select(static at => $"<< /A {100 + at} 0 R >> "))}] >>"),
                .. Enumerable.Range(0, Many).Select(at => (100 + at, $"<< /S /GoTo /D [{destination}] >>")),
            ]));

        document.Invoking(static document => document.Layers.Remove(document.Layers.First())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        document.Changes.Should().BeNull();
    }

    /// <summary>The steps of the presentation of a page set the layers left.</summary>
    [Fact]
    public void The_steps_of_a_presentation_forget_a_layer_removed()
    {
        using var document = Annotated(
            "/PresSteps 70 0 R /Contents []",
            (70, "<< /Type /NavNode /NA << /S /SetOCGState /State [/ON 10 0 R] >> /PA << /S /SetOCGState /State [/OFF 10 0 R 11 0 R] >> /Next 71 0 R >>"),
            (71, "<< /Type /NavNode /PA << /S /SetOCGState /State [/OFF 10 0 R] >> /Prev 72 0 R >>"),
            (72, "<< /Type /NavNode /NA << /S /SetOCGState /State [/OFF 10 0 R] >> /Next 71 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(new PdfObjectId(70))).Should().Be("<Type NavNode PA <S SetOCGState State [OFF B]> Next 71 0 R>");
        Written(document, document.GetObject(new PdfObjectId(71))).Should().Be("<Type NavNode Prev 72 0 R>");
        Written(document, document.GetObject(new PdfObjectId(72))).Should().Be("<Type NavNode Next 71 0 R>");
    }

    /// <summary>A layer that stays, for what may wait on it, is hidden though the document considered no layer of its intents.</summary>
    [Theory]
    [InlineData("/Intent []", "/Intent /Design")]
    [InlineData("/Intent []", "")]
    [InlineData("/Intent /View", "/Intent /Design")]
    [InlineData("/Intent /Design", "")]
    [InlineData("", "/Intent []")]
    [InlineData("/Intent /All", "/Intent /Design")]
    public void A_layer_left_behind_is_hidden_whatever_its_intents(string configuration, string layer)
    {
        using var document = Page(
            $"{Declared} /D << {configuration} /BaseState /OFF /ON [11 0 R 12 0 R 13 0 R] >>", Named, "/OC /A BDC BI /W 2 /H 2 ID abcdef EMC EI EMC", (10, $"<< /Type /OCG /Name (A) {layer} >>"));
        var others = document.Shown().Replace("A", "", StringComparison.Ordinal);

        document.Layers.Remove(document.Layers.First());

        document.Layers.Names().Should().Be("ABCD");
        document.Shown().Should().Be(others);
        document.Shown(PdfLayerEvent.Print).Should().Be(others);
    }

    /// <summary>A layer left behind that the document considered keeps its intents.</summary>
    [Theory]
    [InlineData("/Intent /All", "Design")]
    [InlineData("/Intent [/Design /Other]", "Other")]
    public void A_layer_left_behind_keeps_intents_that_are_considered(string configuration, string intent)
    {
        using var document = Page(
            $"{Declared} /D << {configuration} >>", Named, "/OC /A BDC BI /W 2 /H 2 ID abcdef EMC EI EMC", (10, $"<< /Type /OCG /Name (A) /Intent /{intent} >>"));

        document.Layers.Remove(document.Layers.First());

        document.Layers.First().Intents.Should().Equal(PdfLayerIntent.Create(intent));
    }

    /// <summary>One made part of the pages that the document did not consider is shown, as it was, and nothing is asked of its intents.</summary>
    [Fact]
    public void A_layer_left_behind_that_shows_keeps_its_intents()
    {
        using var document = Page(
            Declared, "/Properties << /M << /Type /OCMD /OCGs 10 0 R >> >>", "/OC /M BDC BI /W 2 /H 2 ID abcdef EMC EI EMC", (10, "<< /Type /OCG /Name (A) /Intent /Design >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        document.Layers.First().Intents.Should().Equal(PdfLayerIntent.Design);
    }

    /// <summary>What waits on a layer the document does not consider goes on waiting on it, when another is made part of the pages.</summary>
    [Theory]
    [InlineData("/OC /B BDC 0 0 9 9 re f EMC", "")]
    [InlineData("/OC /M BDC 0 0 9 9 re f EMC", "/VE [/And 11 0 R [/Or 11 0 R]]")]
    public void A_layer_not_considered_is_still_waited_on_when_another_goes(string content, string condition)
    {
        using var document = Page(Declared, Named, content, (11, "<< /Type /OCG /Name (B) /Intent /Design >>"), (20, $"<< /Type /OCMD {condition} >>"));

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        Content(document).Should().Contain("BDC");
    }

    /// <summary>A condition left as an expression asks for the version that has them.</summary>
    [Theory]
    [InlineData("/VE [/And 10 0 R [/Or 11 0 R [/Not 12 0 R]]]", "1.6")]
    [InlineData("/VE [/And 10 0 R [/Or 11 0 R 12 0 R]]", "1.5")]
    public void An_expression_written_asks_for_the_version_that_has_them(string condition, string version)
    {
        var file = Bytes(
            Declared,
            [(3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} >> >>"), (6, Stream("/OC /M BDC 0 0 9 9 re f EMC")), (20, $"<< /Type /OCMD {condition} >>")]);
        "%PDF-1.5"u8.CopyTo(file);
        using var document = new PdfReader().Open(file);

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        document.Save(new MemoryStream(), new PdfSaveOptions { Mode = PdfSaveMode.Incremental }).Version.ToString().Should().Be(version);
    }

    /// <summary>A form is drawn with the spacing of its text that was in force where it is: what moved is known only where the form sets it.</summary>
    [Theory]
    [InlineData("(a) Tj", true)]
    [InlineData("1 Tc (a) Tj", false)]
    [InlineData("1 Tc (a b) Tj", true, "a space takes the other spacing")]
    [InlineData("1 Tc 1 Tw (a b) Tj", false)]
    [InlineData("1 1 (a b) \"", false)]
    [InlineData("1 Tc (a) Tj 50 Tz", true, "what makes up for it is under another scaling")]
    [InlineData("1 1 (a) \" 50 Tz", true, "nor does this one set the scaling")]
    [InlineData("[500 ()] TJ", false, "no glyph is spaced")]
    [InlineData("50 Tz 1 Tc (a) Tj", false)]
    public void The_spacing_of_the_text_of_a_form_is_that_of_what_draws_it(string hidden, bool isGuessed, string because = "")
    {
        const string Fonts = "/Font << /F << /Subtype /Type1 /BaseFont /Helvetica >> >>";
        var content = $"BT /F 9 Tf /OC /A BDC {hidden} EMC (b) Tj ET";
        using var drawn = Page(Declared, "/XObject << /X 30 0 R >>", "5 Tc /X Do", (30, Stream(content, $"/Subtype /Form /Resources << {Named} {Fonts} >>")));
        using var page = Page(Declared, $"{Named} {Fonts}", content);
        using var glyph = Page(Declared, "/Font << /T 31 0 R >>", "5 Tc", (30, Stream($"9 0 d0 {content}")), (31, $"<< /Type /Font /Subtype /Type3 /CharProcs << /a 30 0 R >> /Resources << {Named} {Fonts} >> >>"));
        using var appearance = Annotated("/Annots [40 0 R]", (40, "<< /Subtype /Stamp /Rect [0 0 9 9] /AP << /N 30 0 R >> >>"), (30, Stream(content, $"/Subtype /Form /Resources << {Named} {Fonts} >>")));

        foreach (var document in new[] { drawn, glyph, page, appearance })
        {
            document.Layers.Remove(document.Layers.First());
        }

        Codes(drawn).Contains(PdfOperationCode.LayerTextPlaceGuessed).Should().Be(isGuessed, because);
        Codes(glyph).Contains(PdfOperationCode.LayerTextPlaceGuessed).Should().Be(isGuessed, because);
        Codes(page).Should().NotContain(PdfOperationCode.LayerTextPlaceGuessed, "a page starts with none");
        Codes(appearance).Should().NotContain(PdfOperationCode.LayerTextPlaceGuessed, "nor does an appearance take any");
    }

    /// <summary>The layers of an encrypted document are read, and no edit of them is taken that no save would write.</summary>
    [Fact]
    public void The_layers_of_an_encrypted_document_are_not_changed()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(
            System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(Bytes(Declared)).Replace("trailer\n<<", "trailer\n<< /Encrypt << /Filter /Standard >>", StringComparison.Ordinal)));
        document.IsEncrypted.Should().BeTrue();
        document.Layers.Should().HaveCount(4);
        Action[] edits =
        [
            () => document.Layers.Add("New"), () => document.Layers.Remove(document.Layers.First()), () => document.Layers.Flatten(PdfLayerEvent.View),
            () => document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View), document.Layers.RemoveUnused,
        ];

        edits.Should().AllSatisfy(static edit => edit.Should().Throw<PdfEncryptedException>());
        document.Changes.Should().BeNull();
    }

    /// <summary>A document whose actions set none of the layers has none of them written again.</summary>
    [Fact]
    public void What_names_none_of_the_layers_removed_is_not_written_again()
    {
        using var document = Annotated("/Annots [30 0 R]", (30, "<< /Subtype /Link /A 70 0 R >>"), (70, "<< /S /SetOCGState /State 71 0 R /Next 72 0 R >>"), (71, "[/ON 11 0 R]"), (72, "<< /S /GoTo /D [3 0 R /Fit] /State [10 0 R] >>"));

        document.Layers.Remove(document.Layers.First());

        document.Changes!.Recorded.Select(static change => change.Id.Number).Should().Equal(1);
    }

    /// <summary>A mark says no more that it brought a layer removed since, saved already or not, in the page's content or an annotation: the group leaves the file.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void A_mark_forgets_the_layers_removed(bool isSaved, bool isAnnotation, bool isStampedAgain)
    {
        using var letterhead = Page($"{Declared}", Named, "/OC /A BDC 7 7 1 1 re f EMC 1 1 1 1 re f");
        var written = new PdfReader().Open(ImposedDocument.Of(3));
        var stamp = PdfStamp.CreateBuilder().KnownAs("mine").Page(letterhead, (PdfPageIndex)0);
        new PdfStamper().Stamp(written, (isAnnotation ? stamp.OnlyWhenPrinted() : stamp).Build());

        if (isSaved)
        {
            var before = written;
            written = Reopened(before);
            before.Dispose();
        }

        using var document = written;
        document.Layers.Remove(document.Layers.First(static layer => layer.Name == "A"));

        if (isStampedAgain)
        {
            new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().KnownAs("other").Drawing(1, 1, static canvas => canvas.Content.Rectangle(0, 0, 1, 1).Fill()).Build());
        }

        Texts(document).Should().NotContain("OCG Name \"A\"").And.Contain("OCG Name \"B\"").And.NotContain("7 7 1 1 re");
        using var saved = Reopened(document);
        new PdfStamper().Remove(saved, (PdfMarkId)"mine").Should().Be(3);
        saved.Layers.Should().BeEmpty("they came with the mark");
    }

    [Fact]
    public void Layers_nothing_is_in_are_removed_when_asked()
    {
        using var document = Page(
            Declared, "/Properties << /M 20 0 R >>", "", (20, "<< /Type /OCMD /OCGs [11 0 R] >>"), (3, "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /M 20 0 R >> >> /Annots [<< /OC 12 0 R >>] >>"));

        document.Layers.RemoveUnused();

        document.Layers.Names().Should().Be("BC");
        Report(document).Entries.Select(static said => (said.Code, said.ObjectId!.Value.Number)).Should()
            .Equal((PdfOperationCode.LayerUnusedDropped, 10), (PdfOperationCode.LayerUnusedDropped, 13));
        document.Layers.RemoveUnused();
        Report(document).Entries.Should().HaveCount(2, "all that are left are used");
    }

    [Fact]
    public void A_document_without_layers_has_nothing_to_change()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));

        document.Layers.Flatten(PdfLayerEvent.View);
        document.Layers.RemoveUnused();

        document.Changes.Should().BeNull();
    }

    [Fact]
    public void Only_a_layer_the_document_has_can_be_changed()
    {
        using var document = Page(Declared, Named, "");
        using var other = Page(Declared, Named, "");
        var layers = document.Layers;
        var first = document.Layers.First();

        layers.Invoking(static layers => layers.Remove(null!)).Should().Throw<ArgumentNullException>();
        layers.Invoking(layers => layers.Remove(other.Layers.First())).Should().Throw<ArgumentException>();
        layers.Invoking(layers => layers.Flatten(other.Layers.First(), PdfLayerEvent.View)).Should().Throw<ArgumentException>();
        layers.Invoking(layers => layers.Flatten(first, (PdfLayerEvent)9)).Should().Throw<ArgumentOutOfRangeException>();
        layers.Invoking(static layers => layers.Flatten((PdfLayerEvent)9)).Should().Throw<ArgumentOutOfRangeException>();
        layers.Remove(first);
        layers.Invoking(layers => layers.Remove(first)).Should().Throw<ArgumentException>("it was removed");
        layers.Remove(document.Layers.First());
        document.Layers.Names().Should().Be("CD");
        document.Dispose();
        layers.Invoking(static layers => layers.RemoveUnused()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Two_runs_give_the_same_bytes_and_a_content_is_edited_twice()
    {
        var saved = Enumerable.Range(0, 2).Select(static _ =>
        {
            using var document = Page(Declared, Named, "/OC /A BDC /X Do EMC /OC /B BDC /Y Do EMC /Z Do");
            document.Layers.Remove(document.Layers.First());
            Content(document).Should().Be("/OC /B BDC|/Y Do|EMC|/Z Do");
            document.Layers.Remove(document.Layers.First());
            Content(document).Should().Be("/Z Do");
            var output = new MemoryStream();
            document.Save(output);
            return output.ToArray();
        }).ToList();

        saved[0].Should().Equal(saved[1]);
    }

    // ---- Documents ----

    // ---- What the edit leaves behind ----

    [Fact]
    public void What_names_what_went_no_longer_says_it()
    {
        using var document = Open(
            Declared,
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /StructTreeRoot 40 0 R /Outlines 60 0 R >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /StructParents 0 /Thumb 7 0 R /Annots [30 0 R 31 0 R] /Resources << {Named} >> >>"),
            (6, Stream("/OC /A BDC /P << /MCID 0 >> BDC 0 0 1 1 re f EMC EMC /P << /MCID 1 >> BDC 0 0 1 1 re f EMC")),
            (7, Stream("SECRET", "/Width 1 /Height 1")),
            (30, "<< /Type /Annot /Subtype /Text /Contents (left) /Popup 31 0 R >>"),
            (31, "<< /Type /Annot /Subtype /Popup /Parent 30 0 R /OC 10 0 R /Contents (SECRET) >>"),
            (40, "<< /Type /StructTreeRoot /K [41 0 R 42 0 R] /ParentTree << /Nums [0 [41 0 R 42 0 R]] >> >>"),
            (41, "<< /S /P /P 40 0 R /Pg 3 0 R /K 0 /ActualText (SECRET) >>"),
            (42, "<< /S /P /P 40 0 R /Pg 3 0 R /K 1 /Ref [41 0 R] >>"),
            (60, "<< /First 61 0 R /Last 61 0 R /Count 1 >>"),
            (61, "<< /Title (Bookmark) /Parent 60 0 R /SE 41 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        Texts(document).Should().NotContain("SECRET").And.Contain("Bookmark");
        Annotations(document).Should().ContainSingle();
    }

    [Theory]
    [InlineData("", "F 6", "Rect [1 2 3 4]")]
    [InlineData("<pdfaid:part>2</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance>", "F 4", "Rect [0 0 0 0]")]
    public void A_form_field_is_hidden_as_what_the_document_claims_allows(string claim, params string[] expected)
    {
        var metadata = $"<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">{claim}</rdf:Description></rdf:RDF></x:xmpmeta>";
        using var document = Open(
            Declared,
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /Metadata 7 0 R /AcroForm << /Fields [30 0 R] >> >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R] >>"),
            (7, Stream(metadata, "/Type /Metadata /Subtype /XML")),
            (30, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /F 4 /Rect [1 2 3 4] /OC 10 0 R >>"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(30)).Should().ContainAll(expected);
        Report(document).Entries.Single().ObjectId.Should().Be(new PdfObjectId(30, 0));
    }

    [Fact]
    public void What_only_content_taken_out_drew_with_goes_with_it()
    {
        using var document = Page(
            Declared,
            "/XObject << /F 30 0 R /H 31 0 R /I 32 0 R >> /Pattern << /P1 33 0 R /P2 33 0 R >> /ExtGState << /G1 34 0 R /G2 34 0 R >> /Properties << /A 10 0 R /T1 << /ActualText (SECRET) >> /T2 << /ActualText (left) >> >>",
            "/OC /A BDC q /G1 gs /Pattern cs /P1 scn 0 0 1 1 re f /F Do Q /Span /T1 BDC 0 0 1 1 re f EMC EMC /G2 gs /Pattern cs /P2 scn /Span /T2 BDC 0 0 1 1 re f EMC",
            (30, Stream("/I Do", "/Subtype /Form /Resources 35 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form /OC 10 0 R")),
            (32, Stream("i", "/Subtype /Image /Width 1 /Height 1")),
            (33, Stream("0 0 1 1 re f", "/PatternType 1 /Resources << >>")),
            (34, "<< /CA 1 >>"),
            (35, "<< /XObject << /I 32 0 R >> >>"));

        document.Layers.Remove(document.Layers.First());

        var resources = Resources(document)!;
        Content(document).Should().Be("/G2 gs|/Pattern cs|/P2 scn|/Span /T2 BDC|0 0 1 1 re|f|EMC");
        "Pattern ExtGState Properties".Split(' ').SelectMany(category => resources.GetDictionary(PdfName.Get(category))!.Select(static entry => entry.Key.Value))
            .Should().Equal("P2", "G2", "T2");
        resources.GetDictionary(PdfName.XObject)!.Select(static entry => entry.Key.Value).Should().Equal(["I"], "no content named it, taken out or not");
        Texts(document).Should().NotContain("SECRET").And.Contain("left");
    }

    [Theory]
    [InlineData("/F Do /OC /A BDC /G Do EMC", "F I", "what stays draws the image")]
    [InlineData("/OC /A BDC /F Do /G Do EMC", "", "nothing left draws it")]
    [InlineData("/G Do /OC /A BDC /F Do EMC", "G", "what stays does not name it")]
    public void What_a_form_no_longer_drawn_shares_with_the_page_goes_unless_something_draws_it(string content, string left, string why)
    {
        using var document = Open(
            Declared,
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources 35 0 R >>"),
            (6, Stream(content)),
            (30, Stream("/I Do", "/Subtype /Form /Resources 35 0 R")),
            (31, Stream("0 0 1 1 re f", "/Subtype /Form /Resources 35 0 R")),
            (32, Stream("i", "/Subtype /Image /Width 1 /Height 1")),
            (35, $"<< {Named} /XObject << /F 30 0 R /G 31 0 R /I 32 0 R >> >>"));

        document.Layers.Remove(document.Layers.First());

        string.Join(' ', Resources(document)!.GetDictionary(PdfName.XObject)!.Select(static entry => entry.Key.Value)).Should().Be(left, why);
    }

    [Fact]
    public void A_layer_removed_from_a_page_that_cannot_be_read_is_hidden_when_the_document_opens()
    {
        const string Shown = "/OCGs [10 0 R 11 0 R] /D << /ON [10 0 R] /OFF [11 0 R] /AS [<< /Event /Print /Category [/Print] /OCGs [10 0 R 11 0 R] >>] >>";
        using var document = Page(
            Shown, Named, "", (6, "<< /Filter /FlateDecode /Length 6 >>\nstream\nabcdef\nendstream"), (10, "<< /Type /OCG /Name (A) /Usage << /Print << /PrintState /ON >> >> >>"));
        var layer = document.Layers.First();

        document.Layers.VisibilityFor(PdfLayerEvent.Print).Shows(layer).Should().BeTrue();
        document.Layers.Remove(layer);

        document.Layers.Names().Should().Be("AB");
        Enum.GetValues<PdfLayerEvent>().Select(each => document.Layers.VisibilityFor(each).Shows(document.Layers.First())).Should().AllBeEquivalentTo(false);
        Written(document, document.Catalog!.GetDictionary(PdfName.Get("OCProperties"))!.GetRaw(PdfName.Get("D"))!).Should().Contain("AS").And.Contain("Print");
    }

    [Fact]
    public void Layers_removed_one_after_another_leave_what_they_leave_removed_at_once()
    {
        const int Count = 40;
        var numbers = Enumerable.Range(100, Count).ToList();
        var listed = $"/OCGs [{string.Concat(numbers.Select(static number => $"{number} 0 R "))}] /D << >>";
        var file = Bytes(
            listed,
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << {string.Concat(numbers.Select(static number => $"/L{number} {number} 0 R "))} >> >> >>"),
                (6, Stream("0 g " + string.Concat(numbers.Select(static number => $"/OC /L{number} BDC {number} 0 1 1 re f EMC {number} w ")))),
                .. numbers.Select(static number => (number, "<< /Type /OCG /Name (L) >>")),
            ]);
        using var document = new PdfReader().Open(file);

        while (document.Layers.Count > 0)
        {
            document.Layers.Remove(document.Layers.First());
        }

        document.Catalog!.ContainsKey(PdfName.Get("OCProperties")).Should().BeFalse();
        using var saved = Reopened(document);
        Content(saved).Should().Be("0 g|" + string.Join('|', numbers.Select(static number => $"{number} w")));
    }

    [Fact]
    public void A_stream_that_is_a_page_s_content_and_a_form_is_edited_as_both()
    {
        const string Drawing = "/OC /A BDC 0 0 1 1 re f EMC 2 w /X Do";
        using var document = Open(
            Declared,
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /X 6 0 R >> >> >>"),
            (6, Stream(Drawing, $"/Subtype /Form /Resources << {Named} >>")));

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved).Should().Be("2 w|/X Do");
        Text(saved, saved.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X"))!).Should().Be("2 w|/X Do");
    }

    [Fact]
    public void A_content_cut_in_thousands_of_places_is_saved_as_it_was_edited()
    {
        var kept = string.Concat(Enumerable.Range(0, 3000).Select(static width => $"{width} w (a) Tj "));
        using var document = Page(Declared, Named, $"/OC /A BDC {kept}EMC");

        document.Layers.Remove(document.Layers.First());

        using var saved = Reopened(document);
        Content(saved).Should().Be(string.Join('|', Enumerable.Range(0, 3000).Select(static width => $"{width} w")));
    }

    [Theory]
    [InlineData("/Kids", "<< /Kids 9 0 R >>")]
    [InlineData("/Nums", "<< /Limits [0 1] /Nums 8 0 R >>")]
    public void A_parent_tree_whose_nodes_share_a_list_is_changed_once(string list, string node)
    {
        const int Count = 2000;
        var nodes = Enumerable.Range(100, Count).ToList();
        var file = Bytes(
            Declared,
            [
                (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /StructTreeRoot 40 0 R >>"),
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /StructParents 0 /Resources << {Named} >> >>"),
                (6, Stream("/OC /A BDC /P << /MCID 0 >> BDC 0 0 1 1 re f EMC EMC /P << /MCID 1 >> BDC 0 0 1 1 re f EMC")),
                (7, "[41 0 R 42 0 R]"),
                (8, $"[{string.Concat(Enumerable.Repeat("0 7 0 R ", Count))}]"),
                (9, $"[{string.Concat(nodes.Select(static number => $"{number} 0 R "))} 43 0 R]"),
                (40, "<< /Type /StructTreeRoot /K [41 0 R 42 0 R] /ParentTree 50 0 R >>"),
                (41, "<< /S /P /P 40 0 R /Pg 3 0 R /K 0 >>"),
                (42, "<< /S /P /P 40 0 R /Pg 3 0 R /K 1 >>"),
                (43, "<< /Nums [0 7 0 R] >>"),
                (50, "<< /Kids 9 0 R >>"),
                .. nodes.Select(number => (number, node)),
            ]);
        using var document = new PdfReader().Open(file);

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(7)).Should().Be("[null 42 0 R]", list);
        var output = new MemoryStream();
        document.Save(output);
        output.Length.Should().BeLessThan(2 * file.Length);
    }

    [Fact]
    public void Fonts_that_share_their_widths_are_each_weighed()
    {
        var fonts = Enumerable.Range(200, 65).ToList();
        var file = Bytes(
            Declared,
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /Font << {string.Concat(fonts.Select(static font => $"/F{font} {font} 0 R "))} >> >> >>"),
                (6, Stream("/OC /A BDC " + string.Concat(fonts.Select(static font => $"/F{font} 1 Tf (a) Tj ")) + "EMC")),
                .. fonts.Select(static font => (font, "<< /Subtype /Type0 /Encoding /Identity-H /DescendantFonts [8 0 R] >>")),
                (8, $"<< /W [0 [{string.Concat(Enumerable.Repeat("1 ", 2000))}]] >>"),
            ]);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 2_000_000 } }).Open(file);

        FluentActions.Invoking(() => document.Layers.Remove(document.Layers.First())).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void Pages_that_cannot_be_read_and_share_their_resources_are_each_reported()
    {
        const string Damaged = "<< /Filter /FlateDecode /Length 6 >>\nstream\nabcdef\nendstream";
        using var document = Open(
            Declared,
            (2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources 9 0 R >>"),
            (4, "<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources 9 0 R >>"),
            (6, Damaged),
            (7, Damaged),
            (9, $"<< {Named} >>"));

        document.Layers.Remove(document.Layers.First());

        Report(document).Entries.Select(static said => (said.Code, said.PageIndex)).Should().Equal(
            (PdfOperationCode.LayerContentUnreadable, (PdfPageIndex)0), (PdfOperationCode.LayerContentUnreadable, (PdfPageIndex)1));
        document.Layers.Names().Should().Be("ABCD");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Layers_stay_where_a_limit_cuts_what_is_read_of_the_document(bool isUnused)
    {
        // As in PageTests: two object streams the reader cannot keep together, and an annotation in one of them that reads as null once each was decoded again.
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var written = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R] /D << >> >> >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /Annots [22 0 R 23 0 R 24 0 R 25 0 R 21 0 R] >>"),
            [5] = file.Object(5, "<< /Type /OCG /Name (A) >>"),
        };

        for (var number = 30; number < 100; number++)
        {
            written[number] = file.Object(number, "(f)");
        }

        written[10] = file.PaddedObjectStream(10, [(23, "(x)"), (25, "(x)")], Decoded);
        written[11] = file.PaddedObjectStream(11, [(21, "<< /Subtype /Text /OC 5 0 R >>"), (22, "(x)"), (24, "(x)")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => written.TryGetValue(number, out var offset) ? (1, offset, 0) : (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var number in Enumerable.Range(30, 70).Prepend(23).Prepend(21))
        {
            _ = document.GetObject(number);
        }

        if (isUnused)
        {
            document.Layers.RemoveUnused();
            Report(document).Entries.Should().BeEmpty();
        }
        else
        {
            document.Layers.Remove(document.Layers.First());
            Report(document).Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(static said => said.Code == PdfOperationCode.LayerContentUnreadable && said.PageIndex == null);
            document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Layers.Single()).Should().BeFalse();
        }

        document.Layers.Names().Should().Be("A");
    }

    [Theory]
    [InlineData("[<< /Limits [0 1] /Nums [0 41 0 R 1 41 0 R] >> 50 0 R << /Kids [<< /Limits [1 2] /Nums [1 41 0 R 2 41 0 R] >>] >>]", false)]
    [InlineData("51 0 R", true)]
    public void Nodes_of_the_parent_tree_written_in_their_parent_lose_their_keys(string kids, bool isShared)
    {
        const string Written = "[<< /Limits [0 1] /Nums [0 41 0 R 1 41 0 R] >> 50 0 R << /Kids [<< /Limits [1 2] /Nums [1 41 0 R 2 41 0 R] >>] >>]";
        using var document = Tagged(
            "",
            (3, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R] >>"),
            (30, "<< /Subtype /Link /OC 10 0 R /StructParent 1 >>"),
            (40, $"<< /Type /StructTreeRoot /ParentTree << /Kids {kids} >> /K << /S /Link /K << /Type /OBJR /Obj 30 0 R >> >> >>"),
            (41, "<< /S /P >>"),
            (50, "<< /Nums [1 41 0 R 3 41 0 R] >>"),
            (51, Written));

        document.Layers.Remove(document.Layers.First());

        var left = isShared ? document.GetObject(51) : document.GetObject(40).AsDictionary().GetDictionary(PdfName.Get("ParentTree"))!.GetRaw(PdfName.Kids)!;
        LayerEditTests.Written(document, left).Should().Be("[<Limits [0 0] Nums [0 41 0 R]> 50 0 R <Kids [<Limits [2 2] Nums [2 41 0 R]>]>]");
        LayerEditTests.Written(document, document.GetObject(50)).Should().Be("<Nums [3 41 0 R]>");
    }

    [Fact]
    public void The_links_of_a_book_leave_its_parent_tree_whose_nodes_are_written_in_the_root()
    {
        using var document = new PdfReader().Open(Corpus.Read("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf"));
        var links = document.Pages.SelectMany(static page => page.Dictionary.GetArray(PdfName.Annots) ?? []).OfType<PdfReference>().ToList();
        var keys = links.Select(static link => link.AsDictionary().GetInteger(PdfName.Get("StructParent"))).OfType<long>().ToHashSet();
        var root = document.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
        keys.Should().NotBeEmpty();
        Keys().Should().Contain(keys);

        new StructurePruning(document, [], [.. links.Select(static link => link.Id.Number)], [.. keys], static _ => { }).Run();

        root = document.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
        Keys().Should().NotBeEmpty().And.NotContain(keys);

        List<long> Keys() =>
            [.. root.GetDictionary(PdfName.Get("ParentTree")).GetArray(PdfName.Kids)!.SelectMany(static kid => kid.AsDictionary().GetArray(PdfName.Get("Nums"))!.Where(static (_, at) => at % 2 == 0)).Select(static key => key.AsInteger()!.Value)];
    }

    [Fact]
    public void Elements_that_share_their_list_and_the_figures_of_a_form_removed_are_forgotten()
    {
        using var document = Tagged(
            "/OC /A BDC /X Do EMC",
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {Named} /XObject << /X 32 0 R >> >> >>"),
            (32, Stream("/V Do", "/Subtype /Form /Resources << /XObject << /V 34 0 R /W 34 0 R /N 3 >> >>")),
            (34, Stream("x", "/Subtype /Image /StructParent 1")),
            (40, "<< /Type /StructTreeRoot /K [41 0 R 42 0 R << /S /P /K /Odd >>] >>"),
            (41, "<< /S /Figure /P 40 0 R /K 43 0 R >>"),
            (42, "<< /S /Figure /P 40 0 R /K 43 0 R >>"),
            (43, "[<< /Type /OBJR /Obj 34 0 R >>]"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(40)).Should().NotContain("41 0 R").And.NotContain("42 0 R").And.Contain("Odd");
    }

    [Fact]
    public void Leaves_of_the_parent_tree_that_share_their_list_lose_the_same_keys()
    {
        using var document = Tagged(
            "",
            (3, "<< /Type /Page /Parent 2 0 R /Annots [30 0 R] >>"),
            (30, "<< /Subtype /Link /OC 10 0 R /StructParent 1 >>"),
            (40, "<< /Type /StructTreeRoot /ParentTree << /Kids [50 0 R 51 0 R] >> /K << /S /Link /K << /Type /OBJR /Obj 30 0 R >> >> >>"),
            (41, "<< /S /P >>"),
            (50, "<< /Limits [0 1] /Nums 52 0 R >>"),
            (51, "<< /Limits [0 1] /Nums 52 0 R >>"),
            (52, "[0 41 0 R 1 41 0 R]"));

        document.Layers.Remove(document.Layers.First());

        Written(document, document.GetObject(52)).Should().Be("[0 41 0 R]");
        Enumerable.Range(50, 2).Select(number => Written(document, document.GetObject(number))).Should().AllBe("<Limits [0 0] Nums 52 0 R>");
    }

    [Fact]
    public void What_is_said_of_a_mark_to_draw_names_its_page()
    {
        using var brought = Page(Declared, Named, "/OC /A BDC (a) Tj EMC (b) Tj");
        using var document = new PdfReader().Open(ImposedDocument.Of(3));
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(brought, (PdfPageIndex)0).OnPages(PdfPageSelection.Parse("2")).Build());

        document.Layers.Remove(document.Layers.First());

        Report(document).Entries.Single(static said => said.Code == PdfOperationCode.LayerTextPlaceGuessed).PageIndex.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void A_document_whose_trailer_names_no_catalog_is_not_changed()
    {
        var file = Encoding.Latin1.GetString(Bytes(Declared)).Replace("/Root 1 0 R", $"/Root << /Pages 2 0 R /OCProperties << {Declared} >> >>", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));
        var first = document.Layers.First();

        foreach (var edit in (Action[])[() => document.Layers.Remove(first), () => document.Layers.Flatten(PdfLayerEvent.View), document.Layers.RemoveUnused])
        {
            edit.Should().Throw<InvalidOperationException>().WithMessage("*repair*");
        }

        (document.Changes?.Count ?? 0).Should().Be(0);
    }

    [Fact]
    public void A_revision_s_view_takes_no_change_of_its_layers()
    {
        using var document = Page(Declared, "", "");
        using var revision = document.GetRevisions().Revisions[0].Open();

        revision.Layers.Invoking(static layers => layers.RemoveUnused()).Should().Throw<InvalidOperationException>();
        revision.Layers.Invoking(static layers => layers.Flatten(PdfLayerEvent.View)).Should().Throw<InvalidOperationException>();
    }

    // ---- What a file may do to an edit ----

    [Fact]
    public void Annotations_and_the_replies_to_them_go_however_many_they_are()
    {
        // Each replies to the one before it, the last listed first, and only the first is in the layer.
        const int Count = 30_000;
        using var document = Annotated(
            $"/Annots [{string.Concat(Enumerable.Range(0, Count).Reverse().Select(static at => $"{100 + at} 0 R "))} {99} 0 R]",
            [
                (99, "<< /Subtype /Square /Contents (stays) >>"),
                .. Enumerable.Range(0, Count).Select(static at => (100 + at, at == 0 ? "<< /Subtype /Text /OC 10 0 R >>" : $"<< /Subtype /Text /IRT {99 + at} 0 R >>")),
            ]);

        document.Layers.Remove(document.Layers.First());

        document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))!.Select(static raw => ((PdfReference)raw).Id.Number).Should().Equal(99);
    }

    [Fact]
    public void A_structure_as_deep_as_a_file_can_say_is_pruned_to_its_top()
    {
        const int Deep = 30_000;
        using var document = Tagged(
            "/OC /A BDC /P << /MCID 0 >> BDC 0 0 1 1 re f EMC EMC /P << /MCID 1 >> BDC 0 0 1 1 re f EMC",
            [
                (40, "<< /Type /StructTreeRoot /K [100 0 R 41 0 R 42 0 R] /ParentTree 50 0 R >>"),
                (41, "<< /S /P /P 40 0 R /Pg 3 0 R /K 1 >>"),
                (42, "<< /S /P /P 40 0 R /K [42 0 R 43 0 R] >>"),
                (43, "<< /S /P /P 42 0 R /K 42 0 R >>"),
                (50, $"<< /Kids [50 0 R] /Nums [0 [{99 + Deep} 0 R 41 0 R]] >>"),
                .. Enumerable.Range(0, Deep).Select(static at => (100 + at, $"<< /S /Div /P {(at == 0 ? 40 : 99 + at)} 0 R /Pg 3 0 R /K {(at == Deep - 1 ? "0" : $"{101 + at} 0 R")} >>")),
            ]);

        document.Layers.Remove(document.Layers.First());

        ((PdfDictionary)document.GetObject(40)).GetArray(PdfName.Get("K"))!.Select(static raw => ((PdfReference)raw).Id.Number).Should().NotContain(100).And.Contain(41);
        ((PdfDictionary)document.GetObject(50)).GetArray(PdfName.Get("Nums"))![1].AsArray()![0].Should().Be(PdfNull.Instance);
        Report(document).Entries.Single(static said => said.Code == PdfOperationCode.LayerStructureContentRemoved).Message.Should().StartWith($"1 content item(s)").And.Contain($"{Deep} element(s)");
    }

    [Fact]
    public void What_draws_itself_is_gone_through_once()
    {
        using var document = Page(
            Declared,
            $"{Named} /XObject << /X 30 0 R >> /Pattern << /P 32 0 R >>",
            "/X Do /OC /A BDC 0 0 1 1 re f EMC",
            (30, Stream("/X Do /Y Do /OC /A BDC /Gone Do EMC", $"/Subtype /Form /Resources << {Named} /XObject << /X 30 0 R /Y 31 0 R >> >>")),
            (31, Stream("/X Do /OC /A BDC /Gone Do EMC", $"/Subtype /Form /Resources << {Named} /XObject << /X 30 0 R >> >>")),
            (32, Stream("/OC /A BDC /Gone Do EMC /P scn", $"/PatternType 1 /Resources << {Named} /Pattern << /P 32 0 R >> >>")));

        document.Layers.Remove(document.Layers.First());

        Content(document).Should().Be("/X Do");
        Text(document, document.GetObject(30)).Should().Be("/X Do|/Y Do");
        Text(document, document.GetObject(31)).Should().Be("/X Do");
        Text(document, document.GetObject(32)).Should().Be("/P scn");
        document.Layers.Names().Should().Be("BCD");
    }

    [Theory]
    [InlineData("/Contents << /A 1 >>")]
    [InlineData("/Contents [null 7 (text) 99 0 R [6 0 R] 6 0 R]")]
    [InlineData("/Contents 60 0 R")]
    [InlineData("/Resources 7")]
    [InlineData("/Resources << /Properties [10 0 R] /XObject 10 0 R /Pattern (a) /ExtGState null /Font 3 >>")]
    [InlineData("/Resources << /Properties << /A 10 0 R >> /XObject << /X 10 0 R /Y 7 /Z 99 0 R >> /Font << /F << /Type /Font /Subtype /Type3 /CharProcs 7 >> /G 99 0 R /H [1] >> /ExtGState << /G << /SMask << /G 10 0 R >> >> /H 4 >> /Pattern << /P 10 0 R /Q << /OC 10 0 R >> >> >>")]
    [InlineData("/Resources << /Properties << /A 10 0 R >> /Font << /F << /Type /Font /Subtype /Type0 /DescendantFonts [<< /W [1 (a) -4 [/x] 3 99999999999 1] /DW /x >>] /Encoding 7 >> >> >>")]
    [InlineData("/Annots (text)")]
    [InlineData("/Annots 60 0 R")]
    [InlineData("/Annots [7 null 99 0 R << /OC 10 0 R /Popup 3 /IRT 60 0 R /AP 5 >> << /OC [10 0 R] /AP << /N << /On 7 /Off << /OC 10 0 R >> >> >> >>]")]
    [InlineData("/StructParents (a)")]
    public void A_page_that_means_nothing_stops_no_edit(string entries)
    {
        // Every change is asked for, on a page made of the wrong objects: none throws, and what is saved is read again.
        foreach (var edit in (Action<IPdfLayerCollection>[])[static layers => layers.Remove(layers.First()), static layers => layers.Flatten(PdfLayerEvent.View), static layers => layers.RemoveUnused()])
        {
            using var document = Open(
                Declared,
                (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /StructTreeRoot 40 0 R >>"),
                (3, $"<< /Type /Page /Parent 2 0 R {entries} {(entries.Contains("/Contents", StringComparison.Ordinal) ? "" : "/Contents 6 0 R")} {(entries.Contains("/Resources", StringComparison.Ordinal) ? "" : $"/Resources << {Named} >>")} >>"),
                (6, Stream("/OC /A BDC BT /F 1 Tf (abc) Tj ET EMC /X Do /Y Do /Z Do")),
                (40, "<< /K [7 (a) [41 0 R] 41 0 R << /Type /MCR /MCID -4 /Pg 7 >> << /Type /OBJR /Obj 9 >> << /Type /MCR /MCID 99999999999 >>] /ParentTree << /Nums [0 7 /x 41 0 R 1] /Kids 5 >> /IDTree 3 >>"),
                (41, "<< /K << /K 5 /Pg (a) >> /Pg 41 0 R >>"),
                (60, "60 0 R"));

            edit.Invoking(edit => edit(document.Layers)).Should().NotThrow();

            using var reopened = Reopened(document);
            reopened.Pages.Count.Should().Be(1);
        }
    }

    private static string Stream(string data, string entries = "") => $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static PdfDocument Page(string layers, string resources, string content, params ReadOnlySpan<(int Number, string Body)> objects) => Open(
        layers, [(3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {resources} >> >>"), (6, Stream(content)), .. objects]);

    private static PdfDocument Annotated(string annotations, params ReadOnlySpan<(int Number, string Body)> objects) =>
        Open(Declared, [(3, $"<< /Type /Page /Parent 2 0 R {annotations} >>"), .. objects]);

    private static PdfDocument Tagged(string content, params ReadOnlySpan<(int Number, string Body)> objects) => Open(
        Declared,
        [
            (1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Declared} >> /StructTreeRoot 40 0 R /MarkInfo << /Marked true >> >>"),
            (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /StructParents 0 /Resources << {Named[..^2]} /Q << /MCID 2 >> >> >> >>"),
            (6, Stream(content)),
            .. objects,
        ]);

    /// <summary>Gives a document saved with a mark over a page that draws in a layer.</summary>
    private static PdfDocument Stamped()
    {
        using var letterhead = new PdfReader().Open(ImposedDocument.Of(1));
        using var document = Page(Declared, Named, "/OC /A BDC /X Do EMC /Y Do");
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().KnownAs("mine").Line("Copy").Page(letterhead, (PdfPageIndex)0).Build());
        return Reopened(document);
    }

    private static void AddPage(PdfDocument document, PdfDictionary page)
    {
        var tree = (PdfReference)page.GetRaw(PdfName.Parent)!;
        var pages = ((PdfDictionary)tree.Resolve()).Clone();
        pages.Set(PdfName.Kids, new PdfArray([.. pages.GetArray(PdfName.Kids)!, document.AddObject(page)]));
        pages.Set(PdfName.Count, PdfInteger.Create(2));
        document.SetObject(tree.Id, pages);
    }

    /// <summary>Gives two pages, forms and annotations that wait on random conditions of the four layers.</summary>
    private static byte[] LayeredPages(Random random)
    {
        var objects = new List<(int, string)>();
        var names = new StringBuilder("/Properties << /A 10 0 R /B 11 0 R /C 12 0 R /D 13 0 R ");

        for (var number = 20; number < 26; number++)
        {
            objects.Add((number, $"<< /Type /OCMD {(random.Next(2) == 0 ? $"/VE {Expression(0)}" : $"/OCGs [{string.Join(' ', Enumerable.Range(0, random.Next(4)).Select(_ => Layer()))}] /P /{Pick("AllOn", "AnyOn", "AnyOff", "AllOff")}")} >>"));
            names.Append(CultureInfo.InvariantCulture, $"/M{number} {number} 0 R ");
        }

        objects.Add((26, $"[/And {Layer()} [/Not {Layer()}]]"));
        var drawn = "/XObject << /X 30 0 R /Y 31 0 R /Z 32 0 R >>";
        objects.Add((2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"));
        objects.Add((3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << {names}>> {drawn} >> /Annots [{string.Concat(Enumerable.Range(0, 3).Select(_ => $"<< /Subtype /Text /OC {Waits()} >> "))}] >>"));
        objects.Add((4, $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R /Resources << {names}>> {drawn} >> >>"));
        objects.Add((6, Stream(Drawing())));
        objects.Add((7, Stream(Drawing())));

        for (var number = 30; number < 33; number++)
        {
            var own = random.Next(3) switch { 0 => "", _ => $"/Resources << {names}>> {drawn} >>" };
            objects.Add((number, Stream(Drawing(), $"/Subtype /Form {(random.Next(2) == 0 ? $"/OC {Waits()}" : "")} {own}")));
        }

        return Bytes($"{Declared} /D << /OFF [{string.Join(' ', Enumerable.Range(10, 4).Where(_ => random.Next(2) == 0).Select(static layer => $"{layer} 0 R"))}] >>", [.. objects]);

        string Pick(params string[] values) => values[random.Next(values.Length)];

        string Layer() => $"{random.Next(10, 14)} 0 R";

        string Waits() => random.Next(2) == 0 ? Layer() : $"{random.Next(20, 26)} 0 R";

        string Expression(int depth) => random.Next(depth == 0 ? 3 : 6) switch
        {
            0 => $"[/And {Operand(depth)} {Operand(depth)}]",
            1 => $"[/Or {Operand(depth)} {Operand(depth)} {Operand(depth)}]",
            2 => $"[/Not {Operand(depth)}]",
            3 => "26 0 R",
            _ => Layer(),
        };

        string Operand(int depth) => depth > 3 ? Layer() : Expression(depth + 1);

        string Drawing()
        {
            var content = new StringBuilder();
            var open = 0;

            for (var at = random.Next(3, 14); at > 0; at--)
            {
                if (open > 0 && random.Next(3) == 0)
                {
                    content.Append("EMC ");
                    open--;
                    continue;
                }

                if (random.Next(2) == 0)
                {
                    content.Append(CultureInfo.InvariantCulture, $"/OC /{(random.Next(2) == 0 ? Pick("A", "B", "C", "D") : $"M{random.Next(20, 26)}")} BDC ");
                    open++;
                }

                content.Append(Pick("/X Do ", "/Y Do ", "/Z Do ", "0 0 1 1 re f ", $"{random.Next(9)} w "));
            }

            return content.Append(string.Concat(Enumerable.Repeat("EMC ", open))).ToString();
        }
    }

    // ---- What they are left with ----

    private static PdfDictionary Resources(PdfDocument document, int page = 0) => document.Pages[(PdfPageIndex)page].Resources!;

    /// <summary>Gives the operations of a page, one after the other.</summary>
    private static string Content(PdfDocument document, int page = 0) => Text(document, document.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Contents)!);

    private static string Text(PdfDocument document, PdfObject contents)
    {
        var content = PdfContentSequence.Join(contents, document.Reader.Guard, null, new PdfDiagnostics());
        var said = new List<string>();
        var from = 0;
        using var reader = new PdfContentReader(content, new PdfDiagnostics());

        while (reader.Read())
        {
            said.Add(Encoding.Latin1.GetString(content.Span[from..reader.End]).Trim());
            from = reader.End;
        }

        return string.Join('|', said);
    }

    private static string Drawn(PdfDocument document, params int[] hidden) =>
        string.Concat(LayerPictures.Paint(document, 0, [.. hidden.Select(static number => new PdfObjectId(number, 0))]).Select(static painted => painted.What));

    private static PdfDocument Reopened(PdfDocument document)
    {
        var output = new MemoryStream();
        document.Save(output);
        return new PdfReader().Open(output.ToArray());
    }

    /// <summary>Gives the whole of the document saved, its content decoded.</summary>
    private static string Texts(PdfDocument document)
    {
        using var saved = Reopened(document);
        var said = new StringBuilder();

        for (var number = 1; saved.GetObject(number) is var value && number < 200; number++)
        {
            said.AppendLine(Written(saved, value));

            if (value is PdfStream stream && !stream.HasImageFilter())
            {
                said.AppendLine(Text(saved, stream));
            }
        }

        return said.ToString();
    }

    private static PdfOperationReport Report(PdfDocument document) => document.PendingReport;

    private static List<PdfOperationCode> Codes(PdfDocument document) => [.. Report(document).Entries.Select(static said => said.Code)];

    private static List<string> Annotations(PdfDocument document, int page = 0) =>
    [
        .. document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots)!.Select(static item => item.AsDictionary()).Where(static item => item is not null)
            .Select(static annotation => $"{(annotation.Get(PdfName.Contents) as PdfString)!.ToText()} {annotation.GetRaw(PdfName.Get("OC"))}"),
    ];

    /// <summary>Gives a condition, or any value, with the layers by their names.</summary>
    private static string Written(PdfDocument document, PdfObject value) => value switch
    {
        PdfReference { Id.Number: >= 10 and < 14 and var layer } => $"{(char)('A' + layer - 10)}",
        PdfReference reference when document.GetObject(reference.Id).AsDictionary() is { } membership && membership.GetName(PdfName.Type)?.Value == "OCMD" =>
            membership.GetRaw(PdfName.Get("VE")) is { } expression
                ? Written(document, expression)
                : $"{membership.GetName(PdfName.Get("P"))?.Value} {string.Concat(membership.GetArray(PdfName.Get("OCGs"))!.Select(layer => Written(document, layer)))}",
        PdfArray list => $"[{string.Join(' ', list.Select(item => Written(document, item)))}]",
        PdfDictionary dictionary => $"<{string.Join(' ', dictionary.Select(entry => $"{entry.Key.Value} {Written(document, entry.Value)}"))}>",
        PdfStream stream => Written(document, stream.Dictionary),
        PdfName name => name.Value,
        _ => value.ToString()!,
    };

    private static string Structure(PdfDocument document)
    {
        return string.Join(' ', document.GetObject(40).AsDictionary().GetArray(PdfName.Get("K"))!.Select(Element));

        static string Element(PdfObject item)
        {
            if (item.AsDictionary() is not { } element)
            {
                return item.ToString()!;
            }

            if (element.GetName(PdfName.Type)?.Value is "MCR" or "OBJR")
            {
                return $"{element.GetName(PdfName.Type)!.Value} {element.GetRaw(PdfName.Get("MCID"))}".Trim();
            }

            var kids = element.Get(PdfName.Get("K"));
            var name = element.GetName(PdfName.Get("S"))!.Value;
            return kids is null || item is PdfReference { Id.Number: 41 } && name == "" ? $"[{name}]"
                : $"[{name} {string.Join(' ', ((kids as PdfArray) ?? new PdfArray([kids])).Where(kid => kid is not PdfReference { Id.Number: 41 }).Select(kid => Element(kid) is var said && said[0] is '[' ? said : $"[{said}]"))}]";
        }
    }
}
