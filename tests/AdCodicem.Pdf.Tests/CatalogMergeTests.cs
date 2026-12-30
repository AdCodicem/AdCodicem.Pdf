using System.IO.Compression;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's seventh slice, row by row of the catalog table: extensions, layers, output intents, permissions, document actions,
/// viewer preferences, requirements and every remaining key are carried, merged or dropped exactly as written, each drop
/// with its report entry.
/// </summary>
public class CatalogMergeTests
{
    private const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R >>";

    private static readonly PdfName OCProperties = PdfName.Get("OCProperties");
    private static readonly PdfName OCGs = PdfName.Get("OCGs");
    private static readonly PdfName D = PdfName.Get("D");

    [Fact]
    public void Extensions_are_unioned_by_prefix_at_the_highest_level()
    {
        using var first = Document("/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >> >>");
        using var second = Document("/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 8 /URL 4 0 R >> /XYZ << /BaseVersion /1.6 /ExtensionLevel 1 >> >>", "(https://example.org)");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var extensions = merged.Catalog!.GetDictionary(PdfName.Get("Extensions"))!;
            var adobe = extensions.GetDictionary(PdfName.Get("ADBE"))!;
            adobe.GetInteger(PdfName.Get("ExtensionLevel")).Should().Be(8);
            adobe.GetText(PdfName.Get("URL")).Should().Be("https://example.org", "a reference the extension holds is carried");
            extensions.GetDictionary(PdfName.Get("XYZ"))!.GetInteger(PdfName.Get("ExtensionLevel")).Should().Be(1);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Extensions_named_in_the_array_form_keep_every_level()
    {
        using var first = Document("/Extensions << /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32001 >>] >>");
        using var second = Document("/Extensions << /ISO_ << /BaseVersion /2.0 /ExtensionLevel 32002 >> >>");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var levels = merged.Catalog!.GetDictionary(PdfName.Get("Extensions"))!.GetArray(PdfName.Get("ISO_"))!;
            levels.Select(level => ((PdfDictionary)level).GetInteger(PdfName.Get("ExtensionLevel"))).Should().Equal(32001L, 32002L);
            merged.Version.Should().Be(PdfVersion.Pdf20);
        }
    }

    [Fact]
    public void Layers_named_alike_in_two_parts_stay_two_layers_with_their_visibility()
    {
        using var first = Layered("/D << /OFF [4 0 R] /Order [4 0 R] /Name (First) >>");
        using var second = Layered("/D << /Order [4 0 R] /Name (Second) >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = properties.GetArray(OCGs)!;
            groups.Count.Should().Be(2, "two layers named alike are two layers");
            var firstGroup = ((PdfReference)groups[0]).Id;
            var secondGroup = ((PdfReference)groups[1]).Id;
            firstGroup.Should().NotBe(secondGroup);
            LayerOfPage(merged, 0).Should().Be(firstGroup, "the content names the group the catalog lists");
            LayerOfPage(merged, 1).Should().Be(secondGroup);

            var configuration = properties.GetDictionary(D)!;
            Ids(configuration.GetArray(PdfName.Get("OFF"))).Should().Equal(firstGroup);
            Ids(configuration.GetArray(PdfName.Get("Order"))).Should().Equal(firstGroup, secondGroup);
            configuration.GetText(PdfName.Get("Name")).Should().Be("First", "the name is the base's");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    /// <summary>Lists of layers written as objects of their own are read as those written in place: what a part hides stays hidden.</summary>
    [Fact]
    public void Lists_of_layers_that_are_objects_are_merged()
    {
        using var first = Layered("/D << >>");
        using var second = Document(
            "/OCProperties << /OCGs 5 0 R /D << /ON 5 0 R /OFF 5 0 R /Locked 5 0 R /Order 5 0 R /RBGroups 6 0 R >> >>",
            "<< /Type /OCG /Name (Hidden) >>",
            "[4 0 R]",
            "[[4 0 R]]");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var group = Ids(properties.GetArray(OCGs)).Should().HaveCount(2).And.Subject.Last();
            var configuration = properties.GetDictionary(D)!;

            foreach (var key in new[] { "ON", "OFF", "Locked", "Order" })
            {
                Ids(configuration.GetArray(PdfName.Get(key))).Should().Contain(group, key);
            }

            configuration.GetArray(PdfName.Get("RBGroups"))!.Should().ContainSingle();
        }
    }

    /// <summary>A layer a letterhead hides through a list that is an object stays hidden in the document stamped with it.</summary>
    [Fact]
    public void A_layer_hidden_by_a_list_that_is_an_object_stays_hidden_once_stamped()
    {
        using var document = Document("");
        using var letterhead = Document("/OCProperties << /OCGs 5 0 R /D << /OFF 5 0 R >> >>", "<< /Type /OCG /Name (Hidden) >>", "[4 0 R]");
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Build());
        var output = new MemoryStream();
        _ = document.Save(output);

        using var stamped = new PdfReader().Open(output.ToArray());

        var properties = stamped.Catalog!.GetDictionary(OCProperties)!;
        var hidden = Ids(properties.GetArray(OCGs)).Should().ContainSingle().Subject;
        Ids(properties.GetDictionary(D)!.GetArray(PdfName.Get("OFF"))).Should().Equal(hidden);
    }

    [Fact]
    public void A_group_a_part_lists_twice_is_listed_once()
    {
        using var first = Layered("/D << >>");
        using var second = Document(
            "/OCProperties << /OCGs [4 0 R 4 0 R] /D << /OFF [4 0 R 4 0 R] >> >>",
            "<< /Type /OCG /Name (Twice) >>");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = Ids(properties.GetArray(OCGs));
            groups.Should().HaveCount(2).And.OnlyHaveUniqueItems();
            Ids(properties.GetDictionary(D)!.GetArray(PdfName.Get("OFF"))).Should().Equal(groups[1]);
        }
    }

    [Fact]
    public void A_part_whose_groups_start_off_keeps_them_off_but_those_it_turns_on()
    {
        using var first = Layered("/D << >>");
        using var second = Document(
            "/OCProperties << /OCGs [4 0 R 5 0 R] /D << /BaseState /OFF /ON [5 0 R] /Locked [5 0 R] /Intent [/View /Design] >> >>",
            "<< /Type /OCG /Name (Off) >>",
            "<< /Type /OCG /Name (On) >>");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = Ids(properties.GetArray(OCGs));
            var configuration = properties.GetDictionary(D)!;
            configuration.ContainsKey(PdfName.Get("BaseState")).Should().BeFalse("the output starts its groups on");
            Ids(configuration.GetArray(PdfName.Get("OFF"))).Should().Equal(groups[1]);
            Ids(configuration.GetArray(PdfName.Get("ON"))).Should().Equal(groups[2]);
            Ids(configuration.GetArray(PdfName.Get("Locked"))).Should().Equal(groups[2]);
            configuration.GetArray(PdfName.Get("Intent"))!.Select(name => ((PdfName)name).Value).Should().Equal("View", "Design");
        }
    }

    [Fact]
    public void Each_part_s_layer_tree_is_grouped_under_its_title()
    {
        using var first = Layered("/D << /Order [4 0 R] >>");
        using var second = Layered("/D << /Order [4 0 R] >>");
        using var third = Layered("/D << /Order [4 0 R] >>");

        var (_, merged) = MergeParts([new(first, [0], "Contract"), new(second, [0], "Appendix"), new(third, [0])]);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = Ids(properties.GetArray(OCGs));
            var order = properties.GetDictionary(D)!.GetArray(PdfName.Get("Order"))!;
            order.Count.Should().Be(3);
            ((PdfArray)order[0])[0].Should().BeOfType<PdfString>().Which.ToText().Should().Be("Contract");
            ((PdfReference)((PdfArray)order[0])[1]).Id.Should().Be(groups[0]);
            ((PdfArray)order[1])[0].Should().BeOfType<PdfString>().Which.ToText().Should().Be("Appendix");
            ((PdfReference)order[2]).Id.Should().Be(groups[2], "a part with no title gives its items at the top level");
        }
    }

    [Fact]
    public void A_single_part_keeps_its_layer_tree_as_it_is_whatever_its_title()
    {
        using var document = Layered("/D << /Order [4 0 R] >>");

        var (_, merged) = MergeParts([new(document, [0], "Alone")]);

        using (merged)
        {
            var order = merged.Catalog!.GetDictionary(OCProperties)!.GetDictionary(D)!.GetArray(PdfName.Get("Order"))!;
            order.Count.Should().Be(1);
            order[0].Should().BeOfType<PdfReference>();
        }
    }

    [Fact]
    public void Radio_button_groups_usage_and_configurations_are_merged()
    {
        using var first = Document(
            "/OCProperties << /OCGs [4 0 R] /D << /RBGroups [[4 0 R]] /AS [<< /Event /View /Category [/Zoom] /OCGs [4 0 R] >> 7] /Intent /All >>"
            + " /Configs [<< /Name (Print) >>] >>",
            "<< /Type /OCG /Name (A) >>");
        using var second = Document(
            "/OCProperties << /OCGs [4 0 R] /D << /RBGroups [[4 0 R] /Bad] /AS [<< /Event /View /Category [/Zoom] /OCGs [4 0 R] >> << /Event /Print /Category [/Print] /OCGs [4 0 R] >> << /OCGs [4 0 R] >>] >>"
            + " /Configs [<< /Name (Other) >>] >>",
            "<< /Type /OCG /Name (B) >>");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = Ids(properties.GetArray(OCGs));
            var configuration = properties.GetDictionary(D)!;
            configuration.GetArray(PdfName.Get("RBGroups"))!.Count.Should().Be(2, "only arrays are radio-button groups");

            var usage = configuration.GetArray(PdfName.Get("AS"))!;
            usage.Count.Should().Be(2, "the two parts' viewing by zoom is one application");
            Ids(((PdfDictionary)usage[0]).GetArray(OCGs)).Should().Equal(groups[0], groups[1]);
            Ids(((PdfDictionary)usage[1]).GetArray(OCGs)).Should().Equal(groups[1]);

            configuration.GetName(PdfName.Get("Intent"))!.Value.Should().Be("All");
            properties.GetArray(PdfName.Get("Configs"))!.Count.Should().Be(2);
        }
    }

    /// <summary>
    /// Where no part orders a layer, the first with layers says whether the document written has an empty order: a viewer may list every layer where there is
    /// none.
    /// </summary>
    [Theory]
    [InlineData("/Order []", "/Order []", 0)]
    [InlineData("/Order []", "", 0)]
    [InlineData("", "/Order []", null)]
    [InlineData("/Order []", "/Order [4 0 R]", 1)]
    [InlineData(null, "/Order []", 0)]
    [InlineData("", null, null)]
    public void An_order_that_names_no_layer_stays_empty(string? first, string? second, int? expected)
    {
        using var one = Part(first);
        using var other = Part(second);

        var (_, merged) = Merge(one, other);

        using (merged)
        {
            (merged.Catalog!.GetDictionary(OCProperties)!.GetDictionary(D)!.GetArray(PdfName.Get("Order"))?.Count).Should().Be(expected);
        }

        // Without an entry, a part that has no layer and an empty order.
        static PdfDocument Part(string? order) => order is null ? Document("/OCProperties << /OCGs [] /D << /Order [] >> >>") : Layered($"/D << {order} >>");
    }

    /// <summary>Radio button groups and usage applications that are objects, or name one, are kept as the part wrote them, each once.</summary>
    [Fact]
    public void Radio_button_groups_and_usage_that_are_objects_are_merged()
    {
        const string Entries = "/Event /View /OCProperties << /OCGs [4 0 R 5 0 R] /D << /RBGroups [6 0 R 6 0 R 7 0 R] /AS [8 0 R 8 0 R 1 0 R << /Event /Print /Category [/Print] /OCGs 6 0 R >>"
            + " << /Event /Print /Category 9 0 R /OCGs [4 0 R] >> << /Event /Print /Category [10 0 R] /OCGs [4 0 R] >> << /Event 10 0 R /OCGs [4 0 R] >> 7 0 R"
            + " << /Event /Print /OCGs [5 0 R] >> << /Event /Print /OCGs [4 0 R] >>] >> >>";
        string[] objects =
        [
            "<< /Type /OCG /Name (A) >>", "<< /Type /OCG /Name (B) >>", "[4 0 R 5 0 R]", "/Bad", "<< /Event /View /Category [/Zoom] /OCGs [5 0 R] >>", "[/Print /Zoom]", "/Export",
        ];
        using var first = Document(Entries, objects);
        using var second = Document(Entries, objects);

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            var groups = Ids(properties.GetArray(OCGs));
            var configuration = properties.GetDictionary(D)!;
            configuration.GetArray(PdfName.Get("RBGroups"))!.Select(group => Ids((PdfArray)group.Resolve())).Should().BeEquivalentTo(
                [groups[..2], groups[2..]], options => options.WithStrictOrdering());

            var usage = configuration.GetArray(PdfName.Get("AS"))!.Select(application => (PdfDictionary)application.Resolve()).ToArray();
            usage.Select(application => application.GetName(PdfName.Get("Event"))!.Value).Should().Equal(
                "View", "Print", "Print", "Print", "Export", "Print", "View", "Print", "Print", "Print", "Export");
            usage.Select(application => string.Join(' ', Ids(application.GetArray(OCGs)).Select(group => groups.IndexOf(group)))).Should().Equal(
                "1", "0 1", "0", "0", "0", "1 0 3 2", "3", "2 3", "2", "2", "2");
            usage[2].GetArray(PdfName.Get("Category"))!.Should().HaveCount(2);
        }
    }

    /// <summary>Each element of a list is a check of cancellation, one that is left out too.</summary>
    [Theory]
    [InlineData("RBGroups")]
    [InlineData("AS")]
    public void Each_element_of_a_list_of_layers_checks_cancellation(string key)
    {
        (Checks(1000) - Checks(0)).Should().BeGreaterThanOrEqualTo(1000);

        long Checks(int elements)
        {
            using var document = Layered($"/D << /{key} [{string.Concat(Enumerable.Repeat("7 ", elements))}] >>");
            var (_, merged) = Merge(document);
            merged.Dispose();
            return document.Reader.LastOperationChecks;
        }
    }

    /// <summary>What many usage applications share is written once: the document merged is no heavier than its parts.</summary>
    [Fact]
    public void A_list_many_usage_applications_share_is_written_once()
    {
        const int Applications = 1000;
        const int Layers = 2000;
        var applications = string.Concat(Enumerable.Range(0, Applications).Select(i => $"<< /Event /E{i} /Category 5 0 R /OCGs 6 0 R >> "));
        using var document = Document(
            $"/OCProperties << /OCGs 6 0 R /D << /AS [{applications}] /RBGroups [{string.Concat(Enumerable.Repeat("6 0 R ", 50_000))}] >> >>",
            [
                "<< /Type /OCG /Name (A) >>",
                $"[{string.Concat(Enumerable.Range(0, 2000).Select(i => $"/C{i} "))}]",
                $"[{string.Concat(Enumerable.Range(7, Layers).Select(number => $"{number} 0 R "))}]",
                .. Enumerable.Repeat("<< /Type /OCG /Name (A) >>", Layers),
            ]);

        var (result, merged) = Merge(document);

        using (merged)
        {
            result.BytesWritten.Should().BeLessThan(1_000_000);
            var configuration = merged.Catalog!.GetDictionary(OCProperties)!.GetDictionary(D)!;
            configuration.GetArray(PdfName.Get("AS"))!.Should().HaveCount(Applications);
            configuration.GetArray(PdfName.Get("RBGroups"))!.Should().ContainSingle();
        }
    }

    [Fact]
    public void A_part_without_a_default_configuration_still_gives_the_output_one()
    {
        using var document = Document("/OCProperties << /OCGs [4 0 R 9 0 R] >>", "<< /Type /OCG /Name (A) >>");

        var (_, merged) = Merge(document);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            properties.GetArray(OCGs)!.Count.Should().Be(1, "a group the file lacks is nothing");
            properties.GetDictionary(D)!.Count.Should().Be(0, "every group starts on, viewed");
        }
    }

    [Fact]
    public void Layer_entries_of_the_wrong_kind_are_left_out()
    {
        using var first = Document(
            "/OCProperties << /D << /ON /Bad /RBGroups /Bad /AS [<< /Event /View /Category [7] >>] /Intent /Design >> >>");
        using var second = Document(
            "/OCProperties << /OCGs [4 0 R] /D << /AS /Bad /Intent /Design >> >>", "<< /Type /OCG /Name (A) >>");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var properties = merged.Catalog!.GetDictionary(OCProperties)!;
            properties.GetArray(OCGs)!.Count.Should().Be(1, "the first part lists no group");

            var configuration = properties.GetDictionary(D)!;
            configuration.ContainsKey(PdfName.Get("ON")).Should().BeFalse("a name lists no group");
            configuration.ContainsKey(PdfName.Get("RBGroups")).Should().BeFalse("a name is no radio-button group");
            var application = (PdfDictionary)configuration.GetArray(PdfName.Get("AS"))!.Should().ContainSingle().Subject.Resolve();
            application.GetArray(OCGs)!.Count.Should().Be(0, "the application lists no group");
            configuration.GetName(PdfName.Get("Intent"))!.Value.Should().Be("Design", "both parts name that intent alone");
        }
    }

    [Fact]
    public void A_document_with_no_layers_gives_the_output_none()
    {
        using var document = Document(string.Empty);

        var (_, merged) = Merge(document);

        using (merged)
        {
            merged.Catalog!.ContainsKey(OCProperties).Should().BeFalse();
        }
    }

    [Fact]
    public void An_output_intent_whose_profile_is_equal_once_decoded_is_written_once()
    {
        var profile = "profile bytes, the same in both"u8.ToArray();
        using var first = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), Profile(profile, compressed: false));
        using var second = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB IEC61966-2.1", "5 0 R"), Profile(profile, compressed: true));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            intents.Count.Should().Be(1);
            ((PdfDictionary)intents.Resolved(0)).GetText(PdfName.Get("OutputConditionIdentifier")).Should().Be("sRGB", "the base's is kept");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Two_different_profiles_for_one_subtype_are_a_conflict_and_the_base_s_is_kept()
    {
        using var first = Intents("[4 0 R]", Intent("GTS_PDFA1", "Adobe RGB", "5 0 R"), Profile("adobe"u8.ToArray(), compressed: false));
        using var second = Intents("[4 0 R 6 0 R]", Intent("GTS_PDFA1", "Apple RGB", "5 0 R"), Profile("apple"u8.ToArray(), compressed: false), Intent("GTS_PDFX", "FOGRA39", null));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            intents.Select(intent => ((PdfDictionary)intent.Resolve()).GetName(PdfName.Get("S"))!.Value).Should().Equal("GTS_PDFA1", "GTS_PDFX");
            ((PdfDictionary)intents.Resolved(0)).GetText(PdfName.Get("OutputConditionIdentifier")).Should().Be("Adobe RGB");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.OutputIntentConflict);
        entry.Part.Should().Be(1);
        entry.Message.Should().Contain("/GTS_PDFA1").And.Contain("Apple RGB");
    }

    [Theory]
    [InlineData("/N 3 /Range [0 1 0 1 0 1]", "/N 3", false)]
    [InlineData("/N 3 /Filter /FlateDecode", "/N 3 /Filter /FlateDecode", false)]
    [InlineData("/N 3 /Filter /FlateDecode", "/N 4 /Filter /FlateDecode", true)]
    public void A_profile_is_compared_on_its_decoded_bytes_or_as_written_where_it_does_not_decode(string first, string second, bool conflict)
    {
        // Not a zlib stream: under /FlateDecode the profile does not decode, and is compared with its dictionary as written.
        var bytes = "profile bytes, the same in both"u8.ToArray();
        using var one = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), (first, bytes));
        using var two = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), (second, bytes));

        var (result, merged) = Merge(one, two);

        merged.Dispose();
        result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(conflict ? 1 : 0);
    }

    [Theory]
    [InlineData("<< /N 3 >>", false)]
    [InlineData("<< /N 4 >>", true)]
    public void A_profile_that_is_no_stream_is_compared_by_its_structure(string second, bool conflict)
    {
        using var one = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), "<< /N 3 >>");
        using var two = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), second);

        var (result, merged) = Merge(one, two);

        merged.Dispose();
        result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(conflict ? 1 : 0);
    }

    [Theory]
    [InlineData("FOGRA39", "FOGRA39", false)]
    [InlineData("FOGRA39", "FOGRA51", true)]
    public void Intents_naming_no_profile_compare_their_condition_identifiers(string first, string second, bool conflict)
    {
        using var one = Intents("[4 0 R]", Intent("GTS_PDFX", first, null));
        using var two = Intents("[4 0 R 5 0 R]", Intent("GTS_PDFX", second, null), "7");

        var (result, merged) = Merge(one, two);

        merged.Dispose();
        result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(conflict ? 1 : 0);
    }

    [Fact]
    public void A_conflicting_intent_with_no_condition_identifier_is_reported_as_such()
    {
        using var one = Intents("[4 0 R]", Intent("GTS_PDFA1", "Adobe RGB", "5 0 R"), Profile("adobe"u8.ToArray(), compressed: false));
        using var two = Intents("[4 0 R]", "<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>", Profile("apple"u8.ToArray(), compressed: false));

        var (result, merged) = Merge(one, two);

        merged.Dispose();
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("(no condition identifier)");
    }

    [Fact]
    public void A_profile_the_caller_referenced_names_nothing_and_is_left_out()
    {
        using var document = Intents("[4 0 R]", Intent("GTS_PDFA1", "sRGB", "5 0 R"), Profile("srgb"u8.ToArray(), compressed: false));

        // A reference the caller built reads no object of the file, though its number is one of the file's.
        var intent = ((PdfDictionary)document.GetObject(new PdfObjectId(4))).Clone();
        intent.Set(PdfName.Get("DestOutputProfile"), new PdfReference(new PdfObjectId(5)));
        document.SetObject(new PdfObjectId(4), intent);

        var (result, merged) = Merge(document);

        using (merged)
        {
            var kept = (PdfDictionary)merged.Catalog!.GetArray(PdfName.OutputIntents)!.Should().ContainSingle().Subject.Resolve();
            kept.ContainsKey(PdfName.Get("DestOutputProfile")).Should().BeFalse();
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void An_intent_with_a_profile_and_one_without_conflict()
    {
        using var one = Intents("[4 0 R]", Intent("GTS_PDFX", "FOGRA39", "5 0 R"), Profile("cmyk"u8.ToArray(), compressed: false));
        using var two = Intents("[<< /Type /OutputIntent /OutputConditionIdentifier (FOGRA39) >> 4 0 R]", Intent("GTS_PDFX", "FOGRA39", null));

        var (result, merged) = Merge(one, two);

        using (merged)
        {
            merged.Catalog!.GetArray(PdfName.OutputIntents)!.Count.Should().Be(2, "an intent naming no subtype is filed apart");
        }

        result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(1);
    }

    [Fact]
    public void Usage_rights_are_removed_and_reported_and_a_certification_is_left_to_its_policy()
    {
        using var rights = Document("/Perms << /UR3 4 0 R /DocMDP 4 0 R /Other 7 >>", "<< /Type /Sig >>");

        var (result, merged) = Merge(rights);

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Get("Perms")).Should().BeFalse();
        }

        result.Report.Entries.Select(entry => entry.Code).Should().BeEquivalentTo([PdfOperationCode.CatalogEntryDropped, PdfOperationCode.UsageRightsRemoved]);
        result.Report.Entries.Should().Contain(entry => entry.Message.Contains("/Perms /Other", StringComparison.Ordinal));
    }

    [Fact]
    public void The_older_usage_rights_are_removed_too()
    {
        using var rights = Document("/Perms << /UR 4 0 R >>", "<< /Type /Sig >>");

        var (result, merged) = Merge(rights);

        merged.Dispose();
        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.UsageRightsRemoved);
        entry.Message.Should().Contain("(/Perms /UR)");
    }

    [Fact]
    public void The_base_s_document_actions_are_kept_and_the_others_reported()
    {
        using var first = Document("/AA << /WC 4 0 R >>", "<< /S /JavaScript /JS (app.alert(1);) >>");
        using var second = Document("/AA << /WP << /S /JavaScript /JS (print) >> >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.GetDictionary(PdfName.Get("AA"))!.GetDictionary(PdfName.Get("WC"))!.GetText(PdfName.Get("JS")).Should().Be("app.alert(1);");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.DocumentActionDropped);
        entry.Part.Should().Be(1);
    }

    [Fact]
    public void Document_actions_that_name_nothing_are_not_written()
    {
        using var document = Document("/AA 9 0 R");

        var (_, merged) = Merge(document);

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Get("AA")).Should().BeFalse();
        }
    }

    [Fact]
    public void The_base_s_viewer_preferences_page_mode_and_layout_are_kept_with_every_key()
    {
        using var first = Document("/ViewerPreferences << /DisplayDocTitle true /Private 7 >> /PageMode /UseOutlines /PageLayout 9 0 R");
        using var second = Document("/ViewerPreferences << /HideToolbar true >> /PageMode /FullScreen /PageLayout /TwoPageLeft");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var catalog = merged.Catalog!;
            var preferences = catalog.GetDictionary(PdfName.Get("ViewerPreferences"))!;
            preferences.GetBoolean(PdfName.Get("DisplayDocTitle"), false).Should().BeTrue();
            preferences.GetInteger(PdfName.Get("Private")).Should().Be(7, "a key the library does not know is kept");
            preferences.ContainsKey(PdfName.Get("HideToolbar")).Should().BeFalse("the other part's are not the output's");
            catalog.GetName(PdfName.Get("PageMode"))!.Value.Should().Be("UseOutlines");
            catalog.ContainsKey(PdfName.Get("PageLayout")).Should().BeFalse("the base's names nothing");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Requirements_are_unioned_one_for_each_type()
    {
        using var first = Document("/Requirements [<< /Type /Requirement /S /EnableJavaScripts /V 4 0 R >> 7]", "(first)");
        using var second = Document("/Requirements [<< /Type /Requirement /S /EnableJavaScripts >> << /Type /Requirement /S /Other >> << /Type /Requirement >>]");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var requirements = merged.Catalog!.GetArray(PdfName.Get("Requirements"))!;
            requirements.Select(requirement => ((PdfDictionary)requirement).GetName(PdfName.Get("S"))!.Value).Should().Equal("EnableJavaScripts", "Other");
            ((PdfDictionary)requirements[0]).GetText(PdfName.Get("V")).Should().Be("first", "the first met is kept");
        }
    }

    [Fact]
    public void A_key_no_row_names_is_the_base_s_and_each_other_part_s_is_reported()
    {
        using var first = Document("/PieceInfo << /App << /Private 4 0 R >> >> /NeedsRendering true /Gone 9 0 R", "(data)");
        using var second = Document("/PieceInfo << /App << >> >> /SpiderInfo << >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var catalog = merged.Catalog!;
            catalog.GetDictionary(PdfName.Get("PieceInfo"))!.GetDictionary(PdfName.Get("App"))!.GetText(PdfName.Get("Private")).Should().Be("data");
            catalog.GetBoolean(PdfName.Get("NeedsRendering"), false).Should().BeTrue();
            catalog.ContainsKey(PdfName.Get("SpiderInfo")).Should().BeFalse();
            catalog.ContainsKey(PdfName.Get("Gone")).Should().BeFalse("a reference to nothing is not written");
        }

        result.Report.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Part == 1);
    }

    [Theory]
    [InlineData("Extensions")]
    [InlineData("PageLabels")]
    [InlineData("Dests")]
    [InlineData("Outlines")]
    [InlineData("AcroForm")]
    [InlineData("OCProperties")]
    [InlineData("OutputIntents")]
    [InlineData("StructTreeRoot")]
    [InlineData("MarkInfo")]
    [InlineData("Lang")]
    [InlineData("Metadata")]
    [InlineData("ViewerPreferences")]
    [InlineData("PageMode")]
    [InlineData("PageLayout")]
    [InlineData("OpenAction")]
    [InlineData("AA")]
    [InlineData("URI")]
    [InlineData("Threads")]
    [InlineData("Perms")]
    [InlineData("DSS")]
    [InlineData("Legal")]
    [InlineData("Collection")]
    [InlineData("AF")]
    [InlineData("Requirements")]
    public void A_key_another_row_names_is_its_merge_s_alone(string key)
    {
        // The last row never takes a key another row names: no merge left to come, each such key has its own.
        var owners = CatalogAssembly.Table(new AssemblySettings()).Count(merge => merge.Owns(PdfName.Get(key)));

        owners.Should().Be(1);
    }

    private static List<PdfObjectId> Ids(PdfArray? array) => [.. array!.Select(item => ((PdfReference)item).Id)];

    private static PdfObjectId LayerOfPage(PdfDocument document, int page) =>
        ((PdfReference)document.Pages[(PdfPageIndex)page].Resources!.GetDictionary(PdfName.Get("Properties"))!.GetRaw(PdfName.Get("L"))!).Id;

    /// <summary>A one-page document whose page shows its content under one group, named <c>Watermark</c>, as object 4.</summary>
    private static PdfDocument Layered(string configuration)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R] {configuration} >> >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /L 4 0 R >> >> >>");
        builder.WithObject(4, "<< /Type /OCG /Name (Watermark) >>");
        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static string Intent(string subtype, string identifier, string? profile) =>
        $"<< /Type /OutputIntent /S /{subtype} /OutputConditionIdentifier ({identifier}){(profile is null ? string.Empty : $" /DestOutputProfile {profile}")} >>";

    private static (string Entries, byte[] Data) Profile(byte[] bytes, bool compressed)
    {
        if (!compressed)
        {
            return ("/N 3", bytes);
        }

        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return ("/N 3 /Filter /FlateDecode", output.ToArray());
    }

    private static PdfDocument Intents(string intents, string intent, (string Entries, byte[] Data) profile, string? other = null)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OutputIntents {intents} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        builder.WithObject(4, intent);
        builder.Stream(5, profile.Entries, profile.Data);

        if (other is not null)
        {
            builder.WithObject(6, other);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static PdfDocument Intents(string intents, string intent, string? other = null)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OutputIntents {intents} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        builder.WithObject(4, intent);

        if (other is not null)
        {
            builder.WithObject(5, other);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A one-page document whose catalog holds <paramref name="entries"/>, objects 4 and on given in order.</summary>
    private static PdfDocument Document(string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(4 + i, objects[i]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(params PdfDocument[] documents)
    {
        var parts = new PageAssemblyWriter.Part[documents.Length];

        for (var i = 0; i < documents.Length; i++)
        {
            parts[i] = new(documents[i], [0]);
        }

        return MergeParts(parts);
    }

    private static (PdfSaveResult Result, PdfDocument Merged) MergeParts(PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
