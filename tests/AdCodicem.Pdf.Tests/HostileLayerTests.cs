using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Validation;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Layers written to exhaust their reader: each file here costs a recursion its stack, or a reading without memory of what it met more time than there is, and is
/// read in what its size costs.
/// </summary>
public sealed class HostileLayerTests
{
    private const int Deep = 100_000;

    [Fact]
    public void An_order_nested_through_as_many_objects_is_read_flat()
    {
        using var document = Open($"{Declared} /D << /Order 1000 0 R >>", Chain(static next => $"[10 0 R {next}]", "[11 0 R]"));

        var panel = document.Layers.Default.Panel;

        panel.Should().HaveCount(Deep);
        panel[^1].Should().BeOfType<PdfLayerPanelLayer>().Which.Level.Should().Be(Deep - 1);
        _ = new Validation.PdfValidator().Validate(document);
    }

    [Fact]
    public void An_expression_nested_through_as_many_objects_is_evaluated()
    {
        using var document = Open(Declared, [(20, "<< /Type /OCMD /VE 1000 0 R >>"), .. Chain(static next => $"[/Not {next}]", "[/Not 10 0 R]")]);

        var condition = document.Condition(20)!;

        condition.Rule.Should().Be(PdfLayerRule.Expression);
        condition.Layers.Should().ContainSingle();
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(condition).Should().Be(Deep % 2 == 0);
        _ = new Validation.PdfValidator().Validate(document);
    }

    [Fact]
    public void An_expression_that_ends_in_itself_that_deep_is_none()
    {
        using var document = Open(Declared, [(20, "<< /Type /OCMD /OCGs 11 0 R /VE 1000 0 R >>"), .. Chain(static next => $"[/Not {next}]", "[/Not 1000 0 R]")]);

        document.Condition(20)!.Layers.Names().Should().Be("B");
        document.Diagnostics.Select(static each => each.Code).Should().Equal(PdfDiagnosticCode.LayerExpressionIgnored);
    }

    [Fact]
    public void Parts_that_double_at_each_level_are_read_once_each()
    {
        // Two to the power of sixty-four, for who follows each reference.
        const int Levels = 64;
        (int, string)[] doubling = [.. Enumerable.Range(0, Levels).Select(static i => (1000 + i, i == Levels - 1 ? "[/And 10 0 R 11 0 R]" : $"[/Or {1001 + i} 0 R {1001 + i} 0 R]"))];
        using var document = Open($"{Declared} /D << /OFF [11 0 R] /Order 1000 0 R >>", [(20, "<< /Type /OCMD /VE 1000 0 R >>"), .. doubling]);

        var condition = document.Condition(20)!;

        condition.Layers.Names().Should().Be("AB");
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(condition).Should().BeFalse();
        document.Layers.Default.Panel.Should().HaveCount(2);
        _ = new Validation.PdfValidator().Validate(document);
    }

    [Fact]
    public void What_many_share_is_gone_through_once()
    {
        // Thousands of memberships, sets, applications and layers, each naming the same list of thousands: millions of elements, for who reads the list each time.
        const int Many = 4_000;
        var list = "[" + Repeat("10 0 R ", Many) + "]";
        var objects = new List<(int, string)>
        {
            (10, "<< /Name (A) /Usage 900 0 R >>"),
            (900, "<< /View << /ViewState /OFF >> /User << /Type /Org /Name 901 0 R >> >>"),
            (901, "[" + Repeat("(Someone else) ", Many) + "]"),
            (902, list),
            (903, "[" + Repeat("/View /User ", Many) + "]"),
            (904, "[" + Repeat("/Design ", Many) + "]"),
        };
        var (sets, applications, groups) = (new StringBuilder(), new StringBuilder(), new StringBuilder());

        for (var i = 0; i < Many; i++)
        {
            objects.Add((1000 + i, "<< /Type /OCMD /OCGs 902 0 R /P /AllOff >>"));
            objects.Add((10_000 + i, "<< /Usage 900 0 R /Intent 904 0 R >>"));
            // Each through an object of its own that leads to the list.
            objects.Add((20_000 + i, "902 0 R"));
            _ = sets.Append(20_000 + i).Append(" 0 R ");
            _ = applications.Append("<< /Event /View /Category 903 0 R /OCGs ").Append(20_000 + i).Append(" 0 R >> ");
            _ = groups.Append(10_000 + i).Append(" 0 R ");
        }

        using var document = Open($"/OCGs [10 0 R {groups}] /D << /RBGroups [{sets}] /Order [{sets}] /AS [{applications}] >>", [.. objects]);
        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.View, context: PdfLayerContext.CreateBuilder().InOrganization("Acme").Build());

        document.Layers.Default.RadioGroups.Should().ContainSingle();
        document.Layers.Default.Panel.Should().HaveCount(Many);
        visibility.Shows(document.Layers.First()).Should().BeFalse();
        document.Layers.Skip(1).Should().OnlyContain(layer => visibility.Shows(layer) && ReferenceEquals(layer.Intents, document.Layers.Last().Intents));

        for (var i = 0; i < Many; i++)
        {
            visibility.Shows(document.Condition(1000 + i)!).Should().BeTrue();
        }
    }

    [Fact]
    public void A_read_a_limit_stops_leaves_nothing_half_known()
    {
        // The guard throws within the expression: asked again, it throws again rather than take what it was reading for a loop.
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 300 } };
        using var document = Open(Declared, options, (20, "<< /Type /OCMD /OCGs 11 0 R /VE 21 0 R >>"), (21, "[/And 22 0 R 10 0 R]"), (22, $"[/Or 10 0 R ({new string('x', 400)})]"));

        for (var i = 0; i < 2; i++)
        {
            FluentActions.Invoking(() => document.Condition(20)).Should().Throw<PdfLimitExceededException>();
        }

        document.Diagnostics.Should().NotContain(static each => each.Code == PdfDiagnosticCode.LayerExpressionIgnored);
    }

    [Fact]
    public void A_language_thousands_of_layers_share_is_read_once()
    {
        // Two megabytes of a tag, checked again for each of 8,000 layers, took 25 seconds.
        var layers = Enumerable.Range(1000, 8000).Select(static number => (number, "<< /Usage << /Language << /Lang 900 0 R >> >> >>"));
        using var document = Open($"/OCGs [{References(1000, 8000)}]", [(900, $"(a{Repeat("-a", 1_000_000)})"), .. layers]);

        var elapsed = Stopwatch.StartNew();
        document.Layers.Count.Should().Be(8000);

        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        document.Layers.Select(static layer => layer.Usage.Language!.Language.Value).Distinct(ReferenceEqualityComparer.Instance).Should().ContainSingle();
    }

    [Theory]
    [InlineData("<< >>")]
    [InlineData("<< /Order [5 0 R] /RBGroups [5 0 R] /Locked 5 0 R /BaseState /OFF >>")]
    public void Going_through_thousands_of_configurations_keeps_the_lists_of_one(string configuration)
    {
        const int Count = 2000;
        using var document = Open(
            $"/OCGs 5 0 R /D << /Order 5 0 R /RBGroups [5 0 R] >> /Configs [{Repeat(configuration, Count)}]",
            [(5, $"[{References(1000, Count)}]"), .. Enumerable.Range(1000, Count).Select(static number => (number, "<< >>"))]);
        var configurations = document.Layers.Configurations;
        configurations.Should().HaveCount(Count);
        var before = GC.GetTotalMemory(forceFullCollection: true);

        foreach (var each in configurations)
        {
            each.Panel.Should().HaveCount(Count);
            each.RadioGroups.Should().ContainSingle();
            _ = (each.Shown.Count, each.Locked.Count, document.Layers.VisibilityFor(PdfLayerEvent.View, each));
        }

        // Every list of each configuration was kept: over 100 MB.
        (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(64 * 1024 * 1024);
        configurations[7].Shown.Should().BeSameAs(configurations[7].Shown, "the last asked for is kept");
        document.Diagnostics.Count(static each => each.Code == PdfDiagnosticCode.LayerRadioGroupConflict).Should().BeLessThanOrEqualTo(Count + 1, "a conflict is said once");
        GC.KeepAlive(document);
    }

    [Fact]
    public void A_conflict_is_said_once_however_often_a_configuration_is_gone_back_to()
    {
        using var document = Open($"{Declared} /D << >> /Configs [<< /RBGroups [[10 0 R 11 0 R]] >> << >>]");
        var configurations = document.Layers.Configurations;

        for (var i = 0; i < 3; i++)
        {
            configurations[0].Shown.Names().Should().Be("ABCD");
            configurations[1].Shown.Names().Should().Be("ABCD");
        }

        document.Diagnostics.Count(static each => each.Code == PdfDiagnosticCode.LayerRadioGroupConflict).Should().Be(1);
    }

    [Fact]
    public void What_layers_and_applications_share_is_looked_through_once()
    {
        // The intents and the names of 30,000 layers, and the categories of 40,000 applications: over a billion looks, for who looks through them for each.
        const int Many = 30_000;
        const int Applications = 40_000;
        var intents = string.Concat(Enumerable.Range(0, Many).Select(static at => $"/I{at} "));
        var names = string.Concat(Enumerable.Range(0, Many).Select(at => $"({new string('n', 300)}{at:D5}) "));
        using var document = Open(
            $"/OCGs [10 0 R {References(1000, Many)}] /D << /AS [{Repeat("<< /Event /View /Category 903 0 R /OCGs 905 0 R >> ", Applications)}] >>",
            [
                (900, "<< /User << /Type /Org /Name 901 0 R >> >>"), (901, $"[{names}]"), (903, $"[{Repeat("/Nothing ", Applications)}/User]"), (904, $"[{intents}]"),
                (905, $"[{References(1000, Many)}]"), .. Enumerable.Range(1000, Many).Select(static number => (number, "<< /Usage 900 0 R /Intent 904 0 R >>")),
            ]);
        document.Layers.Count.Should().Be(Many + 1);
        var context = PdfLayerContext.CreateBuilder().InOrganization(new string('n', 305)).Build();

        var elapsed = Stopwatch.StartNew();
        _ = document.Layers.VisibilityFor(PdfLayerEvent.View, context: context);

        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(4));
    }

    [Fact]
    public void A_list_thousands_of_applications_share_is_gone_through_once_for_all_of_them()
    {
        const int Many = 3000;
        using var document = Open(
            $"/OCGs 905 0 R /D << /AS [{Repeat("<< /Event /View /Category /View /OCGs 905 0 R >> ", Many)}] >>",
            [(905, $"[{References(1000, Many)}]"), .. Enumerable.Range(1000, Many).Select(static number => (number, "<< /Usage << /View << /ViewState /OFF >> >> >>"))]);
        document.Layers.Count.Should().Be(Many);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.View);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000, "a list of the layers for each application is 70 MB and more");
        visibility.Shows(document.Layers.First()).Should().BeFalse();
    }

    [Fact]
    public void Conditions_are_judged_in_one_pass_over_their_table()
    {
        const int Many = 4000;
        using var document = Open(Declared, [.. Enumerable.Range(1000, Many).Select(static number => (number, "<< /Type /OCMD /VE [/Or 10 0 R [/Not 11 0 R]] >>"))]);
        var conditions = Enumerable.Range(1000, Many).Select(number => document.Condition(number)!).ToList();
        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.View);
        var before = GC.GetAllocatedBytesForCurrentThread();

        conditions.Count(visibility.Shows).Should().Be(Many);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1_000_000, "the table judged again for each condition is tens of megabytes");
    }

    [Theory]
    [InlineData("<< /A ({0}) >>", PdfLayerRule.Expression)]
    [InlineData("[({0})]", PdfLayerRule.AnyShown)]
    public void What_is_no_expression_is_read_once_however_often_expressions_name_it(string body, PdfLayerRule rule)
    {
        // The reader keeps 64 objects: each of these would be read again each time.
        var others = Enumerable.Range(1000, 70).Select(number => (number, body.Replace("{0}", new string('x', 50_000), StringComparison.Ordinal)));
        var options = PdfReaderOptions.Default with { ObjectCacheCapacity = 64 };
        using var document = Open(Declared, options, [(20, $"<< /Type /OCMD /VE [/And 10 0 R {Repeat(References(1000, 70), 500)}] >>"), .. others]);
        var before = GC.GetAllocatedBytesForCurrentThread();

        document.Condition(20)!.Rule.Should().Be(rule);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(400_000_000, "50 kB read 35,000 times is 1.7 GB");
    }

    [Fact]
    public void Configurations_that_start_from_the_default_s_do_not_go_through_its_lists_again()
    {
        const int Configurations = 3000;
        using var document = Open($"{Declared} /D << /OFF [{Repeat("10 0 R ", 300_000)}] >> /Configs [{Repeat("<< /BaseState /Unchanged >> ", Configurations)}]");
        document.Layers.Configurations.Should().HaveCount(Configurations);

        var elapsed = Stopwatch.StartNew();
        document.Layers.Configurations.Should().OnlyContain(static each => each.Shown.Count == 3);

        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), "the default's list is of 300,000");
    }

    [Fact]
    public void An_object_a_list_names_again_and_again_is_read_once()
    {
        // The reader keeps 64 objects: each of these would be read again each time.
        var others = Enumerable.Range(1000, 70).Select(static number => (number, $"<< /A ({new string('x', 50_000)}) >>"));
        var options = PdfReaderOptions.Default with { ObjectCacheCapacity = 64 };
        using var document = Open($"{Declared} /D << /ON 500 0 R >>", options, [(500, $"[{Repeat(References(1000, 70), 500)}]"), .. others]);
        var before = GC.GetAllocatedBytesForCurrentThread();

        new PdfValidator().Validate(document).Findings.Count(static finding => finding.RuleId == PdfValidationRuleId.LayerConfigurationUnknownGroup).Should().Be(70);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(400_000_000, "50 kB read 35,000 times is 1.7 GB");
    }

    private static string References(int first, int count) => string.Concat(Enumerable.Range(first, count).Select(static number => $"{number} 0 R "));

    private static (int, string)[] Chain(Func<string, string> body, string last) =>
        [.. Enumerable.Range(0, Deep).Select(i => (1000 + i, i == Deep - 1 ? last : body($"{1001 + i} 0 R")))];

    private static string Repeat(string text, int count) => new StringBuilder().Insert(0, text, count).ToString();
}
