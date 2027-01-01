using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.ValueObjects;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfLayerCollection.Add"/> adds to a document, read back once saved.</summary>
public sealed class LayerAdditionTests
{
    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_document_without_layers_is_given_one(PdfSaveMode mode)
    {
        using var document = Open("", (1, "<< /Type /Catalog /Pages 2 0 R >>"));

        var added = document.Layers.Add("Mentions é");

        added.Name.Should().Be("Mentions é");
        added.Intents.Should().Equal(PdfLayerIntent.View);
        added.Usage.Should().Be(new PdfLayerUsage());
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(added).Should().BeTrue();
        using var saved = Reopened(document, mode);
        saved.Layers.Should().ContainSingle().Which.Name.Should().Be("Mentions é");
        saved.Layers.Default.Name.Should().Be("Layers", "PDF/A and PDF/UA ask for a name");
        saved.Layers.Default.Panel.Should().ContainSingle().Which.Should().BeOfType<PdfLayerPanelLayer>().Which.Layer.Name.Should().Be("Mentions é");
        saved.Layers.Default.Locked.Should().BeEmpty();
        saved.Shown(PdfLayerEvent.Print).Should().Be("Mentions é");
    }

    /// <summary>The names are read on the index the edit is made on: a layer the table leaves out has its name taken still.</summary>
    [Fact]
    public void A_name_is_looked_for_once_the_index_is_settled()
    {
        var text = Encoding.Latin1.GetString(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R] /D << >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Padding ({new string('x', 1024)}) >>")
            .WithObject(4, "(four)")
            .WithObject(5, "<< /Type /OCG /Name (Taken) >>")
            .BuildClassic(1));
        var table = text.IndexOf("xref\n", StringComparison.Ordinal);
        var rows = text[table..].Split('\n');
        // Object 4's entry places it where object 1 is, which has the index rebuilt; object 5 has none.
        rows[1] = "0 5";
        rows[6] = rows[3];
        rows[7] = null!;
        text = text[..table] + string.Join('\n', rows.Where(static row => row is not null)).Replace("/Size 6", "/Size 5", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        FluentActions.Invoking(() => document.Layers.Add("Taken")).Should().Throw<ArgumentException>().WithMessage("*already*");
    }

    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "", "New")]
    [InlineData(PdfVisibility.OnlyOnScreen, "New", "")]
    [InlineData(PdfVisibility.EverywhereAlike, "New", "New")]
    public void A_layer_is_seen_where_it_is_said_to_be(PdfVisibility visibility, string shown, string printed)
    {
        using var document = Open($"{Declared} /D << /Name (Main) /BaseState /OFF >>");

        document.Layers.Add("New", new PdfLayerOptions { Visibility = visibility });

        using var saved = Reopened(document);
        saved.Shown().Should().Be(shown);
        saved.Shown(PdfLayerEvent.Print).Should().Be(printed);
        saved.Layers.Default.Shown.Names().Should().Be("New", "a viewer that knows no usage shows it");
    }

    [Theory]
    [InlineData("", "ABCD")]
    [InlineData("/BaseState /ON", "ABCD")]
    [InlineData("/BaseState /Unchanged", "ABCD")]
    [InlineData("/BaseState /OFF", "")]
    [InlineData("/OFF [11 0 R]", "ACD")]
    public void A_layer_is_visible_or_hidden_whatever_the_configuration_starts_from(string configuration, string others)
    {
        using var visible = Open($"{Declared} /D << {configuration} >>");
        using var hidden = Open($"{Declared} /D << {configuration} >>");

        visible.Layers.Add("V", l => l.Visible());
        hidden.Layers.Add("H", l => l.Hidden());

        visible.Shown().Should().Be(others + "V");
        hidden.Shown().Should().Be(others);
        hidden.Shown(PdfLayerEvent.Print).Should().Be(others);
    }

    [Theory]
    [InlineData("/Intent /Design", "Design")]
    [InlineData("/Intent [/Design /Other]", "Design")]
    [InlineData("/Intent [/Design /View]", "View")]
    [InlineData("/Intent /All", "View")]
    [InlineData("/Intent /View", "View")]
    [InlineData("/Intent []", "ADCP_Layer")]
    public void A_layer_has_an_intent_its_document_considers(string intent, string expected)
    {
        using var document = Open($"{Declared} /D << {intent} >>");

        var added = document.Layers.Add("New", l => l.Hidden());

        added.Intents.Should().Equal(PdfLayerIntent.Create(expected));
        document.Shown().Should().NotContain("New");
    }

    /// <summary>Where the document considers no layer, one that is to be seen somewhere alone is considered, and no other.</summary>
    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "ABCD", "ABCDNew")]
    [InlineData(PdfVisibility.OnlyOnScreen, "ABCDNew", "ABCD")]
    [InlineData(PdfVisibility.EverywhereAlike, "ABCDNew", "ABCDNew")]
    public void A_document_that_considers_no_layer_considers_the_one_added(PdfVisibility visibility, string viewed, string printed)
    {
        using var document = Open($"{Declared} /D << /Intent [] /BaseState /OFF >>");

        document.Layers.Add("New", PdfLayerOptions.Default with { Visibility = visibility });

        document.Shown().Should().Be(viewed);
        document.Shown(PdfLayerEvent.Print).Should().Be(printed);
    }

    [Theory]
    [InlineData("/Order [10 0 R [(Title) 11 0 R]]", true, "A Title B New")]
    [InlineData("/Order [10 0 R [(Title) 11 0 R]]", false, "A Title B")]
    [InlineData("/Order []", true, "New")]
    [InlineData("", true, "A B C D New")]
    [InlineData("", false, "A B C D")]
    public void A_layer_is_listed_in_the_panel_or_left_out_of_it(string order, bool isListed, string expected)
    {
        using var document = Open($"{Declared} /D << {order} >>");

        document.Layers.Add("New", l => _ = isListed ? l.ListedInPanel() : l.LeftOutOfPanel());

        using var saved = Reopened(document);
        string.Join(' ', saved.Layers.Default.Panel.Select(static item => item switch
        {
            PdfLayerPanelLayer layer => layer.Layer.Name,
            PdfLayerPanelTitle title => title.Title,
        })).Should().Be(expected);
        document.Catalog.GetDictionary(LayerKeys.OCProperties).GetDictionary(LayerKeys.D).GetArray(LayerKeys.Order).Should().NotBeNull("some viewers list every layer where there is none");
    }

    [Fact]
    public void A_layer_is_locked_where_it_is_asked_to_be()
    {
        using var document = Open($"{Declared} /D << /Locked [10 0 R] >>");

        document.Layers.Add("Free", l => l.Unlocked());
        document.Layers.Add("Held", l => l.Locked());

        document.Layers.Default.Locked.Names().Should().Be("AHeld");
    }

    [Fact]
    public void What_the_file_shares_stays_as_it_was()
    {
        // One array says which layers there are, which are shown and how they are ordered; one configuration is the default and another.
        using var document = Open(
            "/OCGs 20 0 R /D 21 0 R /Configs [21 0 R]", (20, "[10 0 R 11 0 R]"), (21, "<< /Name (Main) /BaseState /OFF /ON 20 0 R /Order 20 0 R >>"));

        document.Layers.Add("New");

        document.Layers.Names().Should().Be("ABNew");
        document.Layers.Default.Panel.Should().HaveCount(3);
        document.Layers.Default.Shown.Names().Should().Be("ABNew");
        document.Layers.Default.Name.Should().Be("Main");
        document.Layers.Configurations.Should().ContainSingle().Which.Shown.Names().Should().Be("AB");
        document.Layers.Configurations[0].Panel.Should().HaveCount(3, "a configuration that orders layers orders them all");
        document.GetObject(20).Should().BeOfType<PdfArray>().Which.Should().HaveCount(2);
    }

    [Fact]
    public void Configurations_that_name_one_order_name_another_that_has_the_layer_added()
    {
        using var document = Open(
            "/OCGs [10 0 R 11 0 R] /D << /Name (Main) >> /Configs [<< /Name (1) /Order 20 0 R >> << /Name (2) /Order 20 0 R >> << /Name (3) >> << /Name (4) /Order [10 0 R] >>]", (20, "[10 0 R 11 0 R]"));

        document.Layers.Add("New");

        document.Layers.Configurations.Select(static other => other.Panel.Count).Should().Equal(3, 3, 3, 2);
        document.Catalog.GetDictionary(LayerKeys.OCProperties).GetArray(LayerKeys.Configs)!.Take(2).Select(static other => other.AsDictionary().GetRaw(LayerKeys.Order)!.ToString())
            .Distinct().Should().ContainSingle("a list many name is written once");
    }

    [Fact]
    public void A_layer_left_out_of_the_panel_is_left_out_of_every_configuration_s()
    {
        using var document = Open("/OCGs [10 0 R] /D << /Name (Main) /Order [10 0 R] >> /Configs [<< /Name (1) /Order [10 0 R] >>]");

        document.Layers.Add("New", l => l.LeftOutOfPanel());

        document.Layers.Default.Panel.Should().ContainSingle();
        document.Layers.Configurations[0].Panel.Should().ContainSingle();
    }

    [Fact]
    public void A_name_the_document_has_is_refused_and_so_is_one_no_file_writes()
    {
        using var document = Open($"{Declared} /D << >>");

        FluentActions.Invoking(() => document.Layers.Add("A")).Should().Throw<ArgumentException>().WithMessage("*named \"A\" already*").WithParameterName("name");
        FluentActions.Invoking(() => document.Layers.Add("")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => document.Layers.Add("\uD800")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => document.Layers.Add(null!)).Should().Throw<ArgumentNullException>().WithParameterName("name");
        FluentActions.Invoking(() => document.Layers.Add("a", (Action<PdfLayerOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => ((IPdfLayerCollection)null!).Add("a", static l => l.Hidden())).Should().Throw<ArgumentNullException>().WithParameterName("layers");
        document.Changes.Should().BeNull();

        document.Layers.Add("a").Name.Should().Be("a", "the case counts");
    }

    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    [InlineData(PdfVisibility.OnlyOnScreen)]
    public void A_hidden_layer_is_not_said_to_be_seen_somewhere(PdfVisibility visibility)
    {
        using var document = Open($"{Declared} /D << >>");

        FluentActions.Invoking(() => document.Layers.Add("New", new PdfLayerOptions { Visibility = visibility, IsVisible = false }))
            .Should().Throw<ArgumentException>().WithParameterName("options");
    }

    [Fact]
    public void Where_a_layer_is_seen_is_one_of_the_three()
    {
        FluentActions.Invoking(() => new PdfLayerOptions { Visibility = (PdfVisibility)3 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Visibility");
    }

    [Fact]
    public void A_document_whose_catalog_is_no_object_takes_no_layer()
    {
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(
            Encoding.Latin1.GetString(ImposedDocument.Of(1)).Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 2 0 R >>", StringComparison.Ordinal)));

        FluentActions.Invoking(() => document.Layers.Add("New")).Should().Throw<InvalidOperationException>().WithMessage("*no catalog*");
    }

    [Fact]
    public void A_document_is_raised_to_the_version_that_has_layers()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>").BuildClassic(1, version: "1.3"));
        document.Layers.Add("New");
        using var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Never });

        result.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.WriteVersionRaised).Which.Message.Should().Contain("a layer").And.Contain("1.5");
    }

    [Fact]
    public void A_disposed_document_takes_no_layer()
    {
        var document = Open($"{Declared} /D << >>");
        var layers = document.Layers;
        document.Dispose();

        FluentActions.Invoking(() => layers.Add("New")).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData(StampConformanceTests.A1, PdfVisibility.EverywhereAlike, true, "*PDF/A-1b*\"New\"*ISO 19005-1, 6.1.13*")]
    [InlineData(StampConformanceTests.A2, PdfVisibility.OnlyWhenPrinted, true, "*PDF/A-2b*/AS*ISO 19005-2, 6.9*")]
    [InlineData(StampConformanceTests.A2, PdfVisibility.EverywhereAlike, false, "*panel*ISO 19005-2, 6.9*")]
    [InlineData(StampConformanceTests.A4, PdfVisibility.EverywhereAlike, false, "*PDF/A-4*panel*ISO 19005-4, 6.10*")]
    [InlineData(StampConformanceTests.UA1, PdfVisibility.OnlyOnScreen, true, "*PDF/UA-1*/AS*ISO 14289-1, 7.10*")]
    [InlineData(StampConformanceTests.UA2, PdfVisibility.OnlyOnScreen, true, "*PDF/UA-2*ISO 14289-2, 8.7*")]
    public void A_layer_that_breaks_a_claim_is_refused(string claim, PdfVisibility visibility, bool isListed, string message)
    {
        using var document = new PdfReader().Open(StampConformanceTests.Claiming(claim, 3, language: $"/Lang (en) /OCProperties << /OCGs [] /D << >> >>"));

        FluentActions.Invoking(() => document.Layers.Add("New", new PdfLayerOptions { Visibility = visibility, IsListedInPanel = isListed }))
            .Should().Throw<PdfConformanceException>().WithMessage(message);
        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData(StampConformanceTests.A2, PdfVisibility.EverywhereAlike)]
    [InlineData(StampConformanceTests.A4, PdfVisibility.OnlyWhenPrinted)]
    [InlineData(StampConformanceTests.UA1, PdfVisibility.EverywhereAlike)]
    public void A_layer_a_claim_allows_is_added(string claim, PdfVisibility visibility)
    {
        using var document = new PdfReader().Open(StampConformanceTests.Claiming(claim, 3));

        document.Layers.Add("New", new PdfLayerOptions { Visibility = visibility }).Name.Should().Be("New");
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return new PdfReader().Open(output.ToArray());
    }
}
