using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.ValueObjects;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="PdfDocument.Layers"/> reads of a document, and what its configurations show.</summary>
public sealed class LayerTests
{
    [Fact]
    public void A_document_without_layers_has_none_and_shows_everything()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").BuildClassic(1));
        IPdfDocument read = document;

        read.Layers.Should().BeEmpty();
        read.Layers.Count.Should().Be(0);
        read.Layers.Configurations.Should().BeEmpty();
        read.Layers.Default.Name.Should().BeNull();
        read.Layers.Default.Shown.Should().BeEmpty();
        read.Layers.Default.Panel.Should().BeEmpty();
        read.Layers.VisibilityFor(PdfLayerEvent.View).Should().NotBeNull();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_layer_has_its_name_its_intents_and_its_usage()
    {
        using var document = Open(
            "/OCGs [10 0 R]",
            (10, """
                << /Type /OCG /Name <FEFF00C9> /Intent [/Design /View /Design 3 /Other] /Usage <<
                  /View << /ViewState /ON >> /Print << /Subtype /Watermark /PrintState /OFF >> /Export << /ExportState /Maybe >>
                  /Zoom << /min 0.5 /max 2 >> /Language << /Lang (fr-FR) /Preferred /ON >> /User << /Type /Ttl /Name [(Clerk) 3 (Judge)] >>
                  /PageElement << /Subtype /HF >> /CreatorInfo << /Creator (Plans) /Subtype /Technical >> >> >>
                """));
        var layer = document.Layers.Should().ContainSingle().Subject;

        layer.Id.Should().Be(new PdfObjectId(10, 0));
        layer.Name.Should().Be("É");
        layer.ToString().Should().StartWith("É (");
        layer.Intents.Should().Equal(PdfLayerIntent.Design, PdfLayerIntent.View, PdfLayerIntent.Create("Other"));
        layer.Usage.IsViewed.Should().BeTrue();
        layer.Usage.IsPrinted.Should().BeFalse();
        layer.Usage.IsExported.Should().BeNull();
        layer.Usage.PrintKind.Should().Be(PdfLayerPrintKind.Watermark);
        layer.Usage.Zoom.Should().Be(new PdfLayerZoomRange((PdfMagnification)0.5, (PdfMagnification)2));
        layer.Usage.Language.Should().Be(new PdfLayerLanguage(PdfLanguage.Create("fr-FR"), true));
        layer.Usage.Audience!.Kind.Should().Be(PdfLayerAudienceKind.Title);
        layer.Usage.Audience.Names.Should().Equal("Clerk", "Judge");
        layer.Usage.PageElement.Should().Be(PdfLayerPageElement.HeaderFooter);
        layer.Usage.Creator.Should().Be(new PdfLayerCreator("Plans", PdfLayerContentKind.Technical));
    }

    [Theory]
    [InlineData("/Ind", "(Ann)", PdfLayerAudienceKind.Individual, "Ann")]
    [InlineData("/Org", "[(Acme)]", PdfLayerAudienceKind.Organization, "Acme")]
    [InlineData("/Ttl", "/Clerk", PdfLayerAudienceKind.Title, "")]
    public void An_audience_is_one_name_or_several(string type, string name, PdfLayerAudienceKind kind, string names)
    {
        using var document = Open("/OCGs [10 0 R]", (10, $"<< /Type /OCG /Usage << /User << /Type {type} /Name {name} >> >> >>"));

        var audience = document.Layers.Single().Usage.Audience;

        audience!.Kind.Should().Be(kind);
        string.Concat(audience.Names).Should().Be(names);
    }

    [Theory]
    [InlineData("/FG", PdfLayerPageElement.Foreground)]
    [InlineData("/BG", PdfLayerPageElement.Background)]
    [InlineData("/Nothing /SubType /BG", null)]
    [InlineData("null /SubType /BG", PdfLayerPageElement.Background)]
    [InlineData("/L", PdfLayerPageElement.Logo)]
    [InlineData("/X", null)]
    public void A_page_element_is_one_of_four(string subtype, PdfLayerPageElement? element)
    {
        using var document = Open("/OCGs [10 0 R]", (10, $"<< /Type /OCG /Usage << /PageElement << /Subtype {subtype} >> >> >>"));

        document.Layers.Single().Usage.PageElement.Should().Be(element);
    }

    [Theory]
    [InlineData("/Usage << >>")]
    [InlineData("/Usage 3")]
    [InlineData("/Usage << /Print << /Subtype /# >> /Language << /Lang (not a tag) >> /User << /Type /Dog /Name (Rex) >> /View /ON >>")]
    public void A_usage_that_says_nothing_known_says_nothing(string usage)
    {
        using var document = Open("/OCGs [10 0 R]", (10, $"<< /Type /OCG {usage} >>"));
        var layer = document.Layers.Single();

        layer.Name.Should().BeEmpty();
        layer.Intents.Should().Equal(PdfLayerIntent.View);
        layer.Usage.Should().BeEquivalentTo(PdfLayerUsage.None, options => options.Excluding(static read => read.PrintKind));
        layer.Usage.Creator.Should().BeNull();
    }

    [Fact]
    public void A_creator_may_say_its_kind_or_its_name_alone()
    {
        using var document = Open(
            "/OCGs [10 0 R 11 0 R]", (10, "<< /Usage << /CreatorInfo << /Subtype /Artwork >> >> >>"), (11, "<< /Usage << /CreatorInfo << /Creator (X) >> >> >>"));

        document.Layers.Select(static layer => layer.Usage.Creator).Should().Equal(new PdfLayerCreator("", PdfLayerContentKind.Artwork), new PdfLayerCreator("X", null));
    }

    [Fact]
    public void A_layer_is_declared_once_however_it_is_named_and_what_is_no_object_is_none()
    {
        using var document = Open("/OCGs [11 0 R 10 0 R 20 0 R 11 0 R << /Type /OCG /Name (Z) >> 21 0 R 99 0 R 22 0 R null]", (20, "10 0 R"), (21, "[3]"), (22, "22 0 R"));

        document.Layers.Names().Should().Be("BA");
    }

    [Fact]
    public void The_layers_are_read_again_once_the_document_changed()
    {
        using var document = Open("/OCGs [10 0 R] /D << /OFF [10 0 R] >>");
        var before = document.Layers.Single();
        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.View);
        document.Layers.Single().Should().BeSameAs(before);

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Layers.Single().Should().NotBeSameAs(before).And.BeEquivalentTo(before);
        visibility.Shows(document.Layers.Single()).Should().BeFalse("what was read of it stays the same document's");
    }

    [Theory]
    [InlineData("", "ABCD")]
    [InlineData("/OFF [11 0 R 99 0 R]", "ACD")]
    [InlineData("/BaseState /OFF", "")]
    [InlineData("/BaseState /OFF /ON [10 0 R 12 0 R]", "AC")]
    [InlineData("/BaseState /OFF /ON [10 0 R 12 0 R] /OFF [10 0 R]", "C")]
    [InlineData("/BaseState /Unchanged /OFF [10 0 R]", "BCD")]
    [InlineData("/BaseState /ON /ON [10 0 R] /OFF [10 0 R]", "BCD")]
    [InlineData("/BaseState /OFF /Intent /Design", "ABCD")]
    [InlineData("/BaseState /OFF /Intent []", "ABCD")]
    [InlineData("/BaseState /OFF /Intent [/Design /View]", "")]
    [InlineData("/BaseState /OFF /Intent /All", "")]
    public void A_configuration_starts_with_its_base_state_then_what_it_lists(string configuration, string shown)
    {
        using var document = Open($"{Declared} /D << {configuration} >>");

        document.Layers.Default.Shown.Names().Should().Be(shown);
        document.Shown().Should().Be(shown);
    }

    [Fact]
    public void A_layer_of_an_intent_the_configuration_has_not_is_shown()
    {
        using var document = Open($"{Declared} /D << /BaseState /OFF >>", (10, "<< /Type /OCG /Name (A) /Intent /Design >>"), (11, "<< /Type /OCG /Name (B) /Intent [] >>"));

        document.Shown().Should().Be("AB");
    }

    /// <summary>A layer whose intents the configuration does not have has no effect on what a content that names others waits on (ISO 32000-1, 8.11.2.3).</summary>
    [Theory]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AnyOn", false, "A is not considered, and B is hidden")]
    [InlineData("/OCGs [10 0 R 11 0 R] /P /AllOff", true)]
    [InlineData("/OCGs [10 0 R 12 0 R] /P /AllOff", false)]
    [InlineData("/OCGs [10 0 R] /P /AllOff", true, "nothing is left to wait on")]
    [InlineData("/OCGs [10 0 R 10 0 R] /P /AnyOff", true)]
    [InlineData("/VE [/Not 10 0 R]", true)]
    [InlineData("/VE [/And [/Not 10 0 R] [/Or 10 0 R 11 0 R]]", false)]
    [InlineData("/VE [/Or [/Not 10 0 R] [/And 10 0 R 12 0 R] 11 0 R]", true)]
    public void A_condition_is_said_without_the_layers_not_considered(string condition, bool isShown, string because = "")
    {
        using var document = Open(
            "/OCGs [10 0 R 11 0 R 12 0 R] /D << /OFF [10 0 R 11 0 R] >>",
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /M 20 0 R >> >> >>"),
            (6, "<< /Length 27 >>\nstream\n/OC /M BDC 0 0 9 9 re f EMC\nendstream"),
            (10, "<< /Type /OCG /Name (A) /Intent /Design >>"),
            (20, $"<< /Type /OCMD {condition} >>"));

        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Condition(20)!).Should().Be(isShown, because);

        document.Layers.Flatten(PdfLayerEvent.View);

        LayerPictures.Paint(document, 0).Should().HaveCount(isShown ? 1 : 0, because);
    }

    [Fact]
    public void Another_configuration_starts_from_the_first_one_where_it_says_so()
    {
        using var document = Open(
            $"""
            {Declared} /D << /Name (First) /Creator (Us) /OFF [10 0 R] /Order [10 0 R] /RBGroups [[10 0 R 11 0 R]] /Locked [13 0 R] >>
            /Configs [<< /Name (Same) /BaseState /Unchanged /OFF [12 0 R] >> 20 0 R 20 0 R 3 << /Order [] /RBGroups [] >>]
            """,
            (20, "<< /BaseState /OFF /ON [13 0 R 13 0 R] >>"));
        var layers = document.Layers;

        layers.Default.Name.Should().Be("First");
        layers.Default.Creator.Should().Be("Us");
        layers.Default.ToString().Should().Be("First");
        layers.Default.Locked.Names().Should().Be("D");
        layers.Default.Locked.Should().BeSameAs(layers.Default.Locked);
        layers.Configurations.Select(static each => each.Name).Should().Equal("Same", null, null);
        layers.Configurations[1].ToString().Should().Be("Unnamed configuration");
        layers.Configurations.Select(static each => each.Shown.Names()).Should().Equal("BD", "D", "ABCD");
        layers.Configurations.Select(each => document.Shown(configuration: each)).Should().Equal("BD", "D", "ABCD");
        layers.Configurations.Select(static each => each.Panel.Count).Should().Equal(1, 1, 0);
        layers.Configurations.Select(static each => each.RadioGroups.Count).Should().Equal(1, 1, 0);
        layers.Configurations.Should().OnlyContain(static each => each.Locked.Count == 0);
    }

    [Fact]
    public void Two_layers_shown_of_one_radio_set_are_reported_once_a_configuration()
    {
        using var document = Open($"{Declared} /D << /OFF [12 0 R] /RBGroups [[11 0 R 12 0 R 11 0 R] 20 0 R 20 0 R 7] >> /Configs [<< /OFF [10 0 R] >>]", (20, "[10 0 R 13 0 R]"));
        var layers = document.Layers;

        layers.Default.RadioGroups.Select(static set => set.Names()).Should().Equal("BC", "AD");
        document.Diagnostics.Should().BeEmpty();
        layers.Default.Shown.Names().Should().Be("ABD");
        _ = document.Shown();
        _ = document.Shown(PdfLayerEvent.Print);
        _ = document.Shown(configuration: layers.Configurations[0]);

        document.Diagnostics.Select(static each => (each.Code, each.Severity)).Should().Equal(
            Enumerable.Repeat((PdfDiagnosticCode.LayerRadioGroupConflict, PdfDiagnosticSeverity.Warning), 2), "each of the two configurations shows two of a set");
    }

    [Fact]
    public void A_radio_set_of_which_one_layer_is_shown_is_no_conflict()
    {
        using var document = Open($"{Declared} /D << /OFF [11 0 R] /RBGroups [[10 0 R 11 0 R]] >>");

        document.Layers.Default.Shown.Names().Should().Be("ACD");
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_panel_lists_layers_under_layers_and_titles()
    {
        using var document = Open(
            $"{Declared} /D << /Order [(Stray) 10 0 R [11 0 R [12 0 R]] [(Plans) 13 0 R [(Deep) 10 0 R]] [] 20 0 R 20 0 R 99 0 R 3 0 R] >>", (20, "[21 0 R 11 0 R 20 0 R]"), (21, "(Shared)"));

        document.Layers.Default.Panel.Should().Equal(
            Line("A", 0), Line("B", 1), Line("C", 2), new PdfLayerPanelTitle("Plans", 0), Line("D", 1), new PdfLayerPanelTitle("Deep", 1), Line("A", 2),
            new PdfLayerPanelTitle("Shared", 0), Line("B", 1));

        PdfLayerPanelItem Line(string name, int level) => new PdfLayerPanelLayer(document.Layers.Single(layer => layer.Name == name), level);
    }

    [Theory]
    [InlineData(PdfLayerEvent.View, "AD")]
    [InlineData(PdfLayerEvent.Print, "BCD")]
    [InlineData(PdfLayerEvent.Export, "ABD")]
    public void A_usage_a_configuration_applies_shows_or_hides_a_layer(PdfLayerEvent @event, string shown)
    {
        // A is viewed and not printed; B is printed and not viewed; C, off, is printed; D says nothing.
        using var document = Open(
            $"""
            {Declared} /D << /OFF [12 0 R] /AS [
              << /Event /View /Category [/View] /OCGs [10 0 R 11 0 R 13 0 R] >>
              << /Event /Print /Category [/Print] /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] >>
              << /Event /Export /Category [/Zoom] /OCGs [10 0 R] >> 7 << /Event /Print /Category /Nothing /OCGs [13 0 R] >> ] >>
            """,
            (10, "<< /Name (A) /Usage << /View << /ViewState /ON >> /Print << /PrintState /OFF >> >> >>"),
            (11, "<< /Name (B) /Usage << /View << /ViewState /OFF >> /Print << /PrintState /ON >> >> >>"),
            (12, "<< /Name (C) /Usage << /Print << /PrintState /ON >> >> >>"));

        document.Shown(@event).Should().Be(shown);
        document.Layers.Default.Shown.Names().Should().Be("ABD");
    }

    [Theory]
    [InlineData("<< /Event /View /Category [/View /Export] /OCGs [10 0 R] >>")]
    [InlineData("<< /Event /View /Category /View /OCGs [10 0 R] >> << /Event /View /Category [/Export] /OCGs [10 0 R] >>")]
    [InlineData("<< /Event /View /Category 21 0 R /OCGs [10 0 R] >> << /Event /View /Category 21 0 R /OCGs [10 0 R] >>")]
    [InlineData("<< /Event /View /Category [/View] /OCGs 20 0 R >> << /Event /View /Category [/Export] /OCGs 22 0 R >>")]
    [InlineData("<< /Event /View /Category [/Export] /OCGs 22 0 R >> << /Event /View /Category [/View] /OCGs 20 0 R >>")]
    public void A_layer_is_shown_only_where_all_that_applies_agrees(string applications)
    {
        using var document = Open(
            $"/OCGs [10 0 R] /D << /AS [{applications}] >>",
            (10, "<< /Name (A) /Usage << /View << /ViewState /ON >> /Export << /ExportState /OFF >> >> >>"), (20, "[10 0 R]"), (21, "[/View /Export]"), (22, "20 0 R"));

        document.Shown().Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "ABCD")]
    [InlineData(0.5, "BD")]
    [InlineData(1.0, "ACD")]
    [InlineData(2.0, "CD")]
    public void A_zoom_shows_the_layers_whose_range_holds_it(double? zoom, string shown)
    {
        using var document = Open(
            $"{Declared} /D << /AS [<< /Event /View /Category [/Zoom] /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] >>] >>",
            (10, "<< /Name (A) /Usage << /Zoom << /min 1 /max 2 >> >> >>"), (11, "<< /Name (B) /Usage << /Zoom << /max 1 >> >> >>"), (12, "<< /Name (C) /Usage << /Zoom << /min 1 >> >> >>"));

        document.Shown(context: new PdfLayerContext { Zoom = (PdfMagnification?)zoom }).Should().Be(shown);
    }

    [Theory]
    [InlineData(null, "ABCD")]
    [InlineData("fr-CA", "AD")]
    [InlineData("FR-ca", "AD")]
    [InlineData("fr-BE", "BD")]
    [InlineData("en", "CD")]
    [InlineData("de", "D")]
    public void A_language_shows_the_layers_in_it_or_the_preferred_one_of_another_place(string? language, string shown)
    {
        using var document = Open(
            $"{Declared} /D << /AS [<< /Event /View /Category [/Language] /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] >>] >>",
            (10, "<< /Name (A) /Usage << /Language << /Lang (fr-CA) >> >> >>"),
            (11, "<< /Name (B) /Usage << /Language << /Lang (fr-FR) /Preferred /ON >> >> >>"),
            (12, "<< /Name (C) /Usage << /Language << /Lang (en-US) /Preferred /ON >> >> >>"));

        var context = language is null ? PdfLayerContext.Default : PdfLayerContext.CreateBuilder().InLanguage(language).Build();
        document.Shown(context: context).Should().Be(shown);
    }

    [Fact]
    public void A_reader_sees_the_layers_made_for_them()
    {
        using var document = Open(
            $"{Declared} /D << /AS [<< /Event /View /Category [/User] /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] >>] >>",
            (10, "<< /Name (A) /Usage << /User << /Type /Ind /Name (Ann) >> >> >>"),
            (11, "<< /Name (B) /Usage << /User << /Type /Ttl /Name [(Clerk) (Judge)] >> >> >>"),
            (12, "<< /Name (C) /Usage << /User << /Type /Org /Name (Acme) >> >> >>"));
        var layers = document.Layers;

        document.Shown().Should().Be("ABCD");
        Shown(layers.VisibilityFor(PdfLayerEvent.View, context => context.ForIndividual("ann"))).Should().Be("BCD");
        Shown(layers.VisibilityFor(PdfLayerEvent.View, layers.Default, context => context.HoldingTitle("Judge").InOrganization("Other"))).Should().Be("ABD");

        string Shown(PdfLayerVisibility visibility) => layers.Where(visibility.Shows).Names();
    }

    [Fact]
    public void What_is_asked_of_another_document_is_refused()
    {
        using var one = Open($"{Declared} /D << >>", (20, "<< /Type /OCMD /OCGs 10 0 R >>"));
        using var other = Open($"{Declared} /D << >>", (20, "<< /Type /OCMD /OCGs 10 0 R >>"));
        var visibility = one.Layers.VisibilityFor(PdfLayerEvent.View);
        var layers = one.Layers;

        FluentActions.Invoking(() => one.Layers.VisibilityFor(PdfLayerEvent.View, other.Layers.Default)).Should().Throw<ArgumentException>().WithParameterName("configuration");
        FluentActions.Invoking(() => one.Layers.VisibilityFor((PdfLayerEvent)9)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("event");
        FluentActions.Invoking(() => visibility.Shows(other.Layers.First())).Should().Throw<ArgumentException>().WithParameterName("layer");
        FluentActions.Invoking(() => visibility.Shows(other.Condition(20)!)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => visibility.Shows((PdfLayer)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => visibility.Shows((PdfLayerCondition)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => layers.VisibilityFor(PdfLayerEvent.View, (Action<PdfLayerContextBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => ((IPdfLayerCollection)null!).VisibilityFor(PdfLayerEvent.View, static _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ((IPdfLayerCollection)null!).VisibilityFor(PdfLayerEvent.View, layers.Default, static _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => layers.VisibilityFor(PdfLayerEvent.View, null!, static _ => { })).Should().Throw<ArgumentNullException>().WithParameterName("configuration");
    }

    [Fact]
    public void A_document_disposed_gives_no_layers()
    {
        var document = Open(Declared);
        var (layers, configuration) = (document.Layers, document.Layers.Default);
        document.Dispose();

        FluentActions.Invoking(() => document.Layers).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => layers.Count).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => configuration.Shown).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_visibility_made_for_a_test_hides_what_it_is_given()
    {
        var (one, other) = (new PdfLayer(new PdfObjectId(1, 0), "One"), new PdfLayer(new PdfObjectId(2, 0), "Two"));
        var visibility = new PdfLayerVisibility(one);

        visibility.Shows(one).Should().BeFalse();
        visibility.Shows(other).Should().BeTrue();
        FluentActions.Invoking(() => new PdfLayer(default, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerVisibility((IEnumerable<PdfLayer>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerVisibility([null!])).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_range_holds_what_is_from_its_lowest_to_under_its_highest()
    {
        var (one, two) = ((PdfMagnification)1, (PdfMagnification)2);

        new PdfLayerZoomRange(null, null).Contains(one).Should().BeTrue();
        new PdfLayerZoomRange(one, two).Contains(one).Should().BeTrue();
        new PdfLayerZoomRange(one, two).Contains(two).Should().BeFalse();
        new PdfLayerZoomRange(two, null).Contains(one).Should().BeFalse();
        new PdfLayerZoomRange(null, two).Contains(two).Should().BeFalse();
    }

    [Fact]
    public void The_bounds_a_file_gives_that_are_no_magnification_are_none()
    {
        using var document = Open("/OCGs [10 0 R]", (10, "<< /Usage << /Zoom << /min 0 /max -2 >> >> >>"));

        document.Layers.Single().Usage.Zoom.Should().Be(new PdfLayerZoomRange(null, null));
    }

    [Fact]
    public void A_creator_s_kind_written_as_a_string_is_read()
    {
        using var document = Open("/OCGs [10 0 R]", (10, "<< /Usage << /CreatorInfo << /Creator (AcroForm) /Subtype (Artwork) >> >> >>"));

        document.Layers.Single().Usage.Creator.Should().Be(new PdfLayerCreator("AcroForm", PdfLayerContentKind.Artwork));
    }

    [Fact]
    public void What_a_print_hides_starts_from_the_configuration_and_not_from_what_a_screen_shows()
    {
        using var document = Open(
            $"{Declared} /D << /AS [<< /Event /View /Category [/View] /OCGs [10 0 R] >>] >>", (10, "<< /Name (A) /Usage << /View << /ViewState /OFF >> >> >>"));

        document.Shown().Should().Be("BCD");
        document.Shown(PdfLayerEvent.Print).Should().Be("ABCD");
    }

    [Fact]
    public void A_collection_of_layers_can_be_stood_in_for()
    {
        var layer = new PdfLayer(new PdfObjectId(1, 0), "One")
        {
            Intents = [PdfLayerIntent.Design],
            Usage = new PdfLayerUsage { IsPrinted = true, Audience = new PdfLayerAudience(PdfLayerAudienceKind.Title, ["Clerk"]) },
        };
        var configuration = new PdfLayerConfiguration
        {
            Name = "Mine",
            Shown = [layer],
            Locked = [layer],
            RadioGroups = [[layer]],
            Panel = [new PdfLayerPanelTitle("Over", 0), new PdfLayerPanelLayer(layer, 1)],
        };

        layer.Intents.Should().Equal(PdfLayerIntent.Design);
        layer.Usage.IsPrinted.Should().BeTrue();
        configuration.Shown.Should().Equal(layer);
        configuration.Locked.Should().Equal(layer);
        configuration.RadioGroups.Should().ContainSingle().Which.Should().Equal(layer);
        configuration.Panel.Should().Equal(new PdfLayerPanelTitle("Over", 0), new PdfLayerPanelLayer(layer, 1));

        var empty = new PdfLayerConfiguration();
        (empty.Shown.Count + empty.Locked.Count + empty.RadioGroups.Count + empty.Panel.Count).Should().Be(0);

        using var document = Open(Declared);
        FluentActions.Invoking(() => document.Layers.VisibilityFor(PdfLayerEvent.View, empty)).Should().Throw<ArgumentException>("no document has it");
    }

    [Fact]
    public void What_a_caller_makes_refuses_what_no_document_gives()
    {
        FluentActions.Invoking(() => new PdfLayer(default, "A") { Intents = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Intents");
        FluentActions.Invoking(() => new PdfLayer(default, "A") { Usage = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Usage");
        FluentActions.Invoking(() => new PdfLayerAudience(PdfLayerAudienceKind.Title, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerConfiguration { RadioGroups = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerConfiguration { Panel = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerPanelTitle(null!, 0)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerPanelLayer(null!, 0)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerPanelTitle("A", -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfLayerCondition(PdfLayerRule.Expression)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfLayerCondition((PdfLayerRule)99)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfLayerCondition(PdfLayerRule.AnyShown, (IEnumerable<PdfLayer>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfLayerCondition(PdfLayerRule.AnyShown, [null!])).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Audiences_of_the_same_names_are_equal_and_keep_their_own()
    {
        var names = new List<string> { "Clerk", "Judge" };
        var audience = new PdfLayerAudience(PdfLayerAudienceKind.Title, names);
        names.Clear();
        PdfLayerAudience same = new(PdfLayerAudienceKind.Title, ["Clerk", "Judge"]);
        (audience with { }).Should().Be(audience, "it shares the names");

        audience.Should().Be(same).And.NotBe(same with { Names = ["Judge", "Clerk"] }).And.NotBe(same with { Kind = PdfLayerAudienceKind.Organization });
        audience.GetHashCode().Should().Be(same.GetHashCode());
        audience.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void Layers_are_gone_through_as_any_collection()
    {
        using var document = Open(Declared);

        var names = string.Empty;

        foreach (var each in (System.Collections.IEnumerable)document.Layers)
        {
            names += ((PdfLayer)each).Name;
        }

        names.Should().Be("ABCD");
    }

    [Fact]
    public void Layers_a_walk_s_guard_cut_are_read_again_once_it_is_over()
    {
        using var document = Alternating("/OCGs [21 0 R] /D << >>", "<< /Type /OCG /Name (Kept) >>");
        int within;
        document.Reader.BeginWalk("test");

        try
        {
            Alternate(document);
            within = document.Layers.Count;
        }
        finally
        {
            document.Reader.EndWalk();
        }

        within.Should().Be(0, "the guard cut the layer's read");
        document.Layers.Should().ContainSingle().Which.Name.Should().Be("Kept");
    }

    [Fact]
    public void What_was_read_before_a_walk_s_cut_serves_the_walk()
    {
        using var document = Alternating("/OCGs [21 0 R] /D << >>", "<< /Type /OCG /Name (Kept) >>");
        document.Layers.Should().ContainSingle();
        var read = document.Layers.Default;
        _ = document.GetObject(23);
        Fill(document);
        document.Reader.BeginWalk("test");

        try
        {
            Alternate(document);
            document.GetObject(21).Should().BeSameAs(PdfNull.Instance, "the guard cut it");
            document.Layers.Default.Should().BeSameAs(read);
        }
        finally
        {
            document.Reader.EndWalk();
        }

        document.Layers.Default.Should().NotBeSameAs(read, "a cut may have been met through it");
    }

    [Fact]
    public void Layers_whose_own_read_is_cut_are_kept_as_they_were_read()
    {
        using var document = Alternating("/OCGs [22 0 R 23 0 R 24 0 R 25 0 R 21 0 R] /D << >>", "<< /Type /OCG /Name (Lost) >>");

        document.Layers.Should().BeEmpty("the guard cut the last one");
        document.Reader.WalkCuts.Should().BePositive();
        document.Layers.Should().BeEmpty("what a cut left is not read again at each access");
    }

    [Fact]
    public void A_list_a_guard_cut_is_read_whole_by_the_layers_read_next()
    {
        // The configuration hides the layer through an object of its own, which the guard cuts the first time.
        using var document = Alternating("/OCGs [3 0 R] /D << /OFF [22 0 R 23 0 R 24 0 R 25 0 R 21 0 R] >>", "3 0 R");
        document.Layers.Should().ContainSingle();

        document.Layers.Default.Shown.Should().ContainSingle("the guard cut what hides it");
        document.Reader.WalkCuts.Should().BePositive();

        document.Layers.Default.Shown.Should().BeEmpty();
    }

    [Fact]
    public void Layers_are_read_again_once_the_index_was_rebuilt()
    {
        // The table says object 5 is free, and has object 6 where the file does not go: reading that one rebuilds it.
        var file = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R 5 0 R] /D << >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>").WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] >>")
            .WithObject(4, "<< /Type /OCG /Name (A) >>").WithObject(5, "<< /Type /OCG /Name (B) >>").WithObject(6, "<< >>").BuildClassic(1);
        var rows = System.Text.Encoding.Latin1.GetString(file).LastIndexOf("0000000000 65535 f", StringComparison.Ordinal);
        file[rows + (5 * 20) + 17] = (byte)'f';
        file[rows + (6 * 20) + 5] = (byte)'9';
        using var document = new PdfReader().Open(file);
        document.Layers.Names().Should().Be("A");

        _ = document.GetObject(6);

        document.Layers.Names().Should().Be("AB");
    }

    [Fact]
    public void What_was_read_is_kept_until_the_document_changes()
    {
        using var document = Open($"{Declared} /D << /Order [10 0 R] /RBGroups [[10 0 R 11 0 R]] >> /Configs [<< /Order [11 0 R] /RBGroups [[12 0 R]] >>]");
        var (standard, other) = (document.Layers.Default, document.Layers.Configurations[0]);
        var shown = standard.Shown;
        _ = other.Shown;

        standard.Shown.Should().BeSameAs(shown, "another configuration starts from the default");
        other.Panel.Should().BeSameAs(other.Panel);
        other.RadioGroups.Should().BeSameAs(other.RadioGroups);
        _ = new Validation.PdfValidator().Validate(document);
        document.Layers.Default.Should().BeSameAs(standard, "the file is all there is");
    }

    [Fact]
    public void Layers_and_what_was_read_of_them_are_refused_once_the_document_is_disposed()
    {
        var document = Open(Declared);
        var layers = document.Layers;
        var configuration = layers.Default;
        _ = configuration.Shown;
        document.Dispose();

        FluentActions.Invoking(() => document.Layers).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => layers.Count).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => configuration.Shown).Should().Throw<ObjectDisposedException>();
    }

    /// <summary>
    /// Opens a document whose objects 21, 22 and 24 are in an object stream, and 23 and 25 in another, which the reader cannot keep together, and of which its guard
    /// lets each be decoded once more within a walk: past that, what they hold reads as null.
    /// </summary>
    private static PdfDocument Alternating(string properties, string last)
    {
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {properties} >> >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var fillers = Enumerable.Range(30, 70).ToDictionary(number => number, number => file.Object(number, "(f)"));
        var ten = file.PaddedObjectStream(10, [(23, "(x)"), (25, "(x)")], Decoded);
        var eleven = file.PaddedObjectStream(11, [(21, last), (22, "(x)"), (24, "(x)")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, pages, 0),
                3 => (1, page, 0),
                >= 30 => (1, fillers[number], 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        var document = new PdfReader(options).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        _ = document.GetObject(21);
        _ = document.GetObject(23);
        Fill(document);
        return document;
    }

    /// <summary>Has the reader let go of every object but these.</summary>
    private static void Fill(PdfDocument document)
    {
        for (var number = 30; number < 100; number++)
        {
            _ = document.GetObject(number);
        }
    }

    private static void Alternate(PdfDocument document)
    {
        for (var number = 22; number < 26; number++)
        {
            _ = document.GetObject(number);
        }
    }

    [Fact]
    public void A_context_refuses_what_is_no_zoom_and_no_language()
    {
        foreach (var zoom in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            FluentActions.Invoking(() => PdfLayerContext.CreateBuilder().AtZoom(zoom)).Should().Throw<ValueObjectException>();
        }

#pragma warning disable VO0010 // The default no caller writes on purpose is what is refused.
        FluentActions.Invoking(() => new PdfLayerContext { Zoom = default(PdfMagnification) }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfLayerContext { Language = default(PdfLanguage) }).Should().Throw<ArgumentException>();
#pragma warning restore VO0010
    }

    [Fact]
    public void Configurations_gone_back_to_are_read_once_until_they_hold_too_much()
    {
        // 2,000 layers that 60 configurations show: 120,000 entries.
        var numbers = Enumerable.Range(100, 2_000).ToList();
        var file = Bytes(
            $"/OCGs [{string.Concat(numbers.Select(static number => $"{number} 0 R "))}] /D << >> /Configs [{string.Concat(Enumerable.Range(0, 60).Select(static name => $"<< /Name ({name}) >> "))}]",
            [.. numbers.Select(static number => (number, "<< /Type /OCG /Name (L) >>"))]);
        using var document = new PdfReader().Open(file);
        var configurations = document.Layers.Configurations;
        var initial = document.Layers.Default.Shown;
        var (first, locked) = (configurations[0].Shown, configurations[0].Locked);

        for (var i = 1; i < 45; i++)
        {
            _ = configurations[i].Shown;
        }

        configurations[0].Shown.Should().BeSameAs(first);
        configurations[0].Locked.Should().BeSameAs(locked);

        for (var i = 45; i < 60; i++)
        {
            _ = configurations[i].Shown;
        }

        var last = configurations[59].Shown;
        configurations[0].Shown.Should().NotBeSameAs(first).And.Equal(first);
        configurations[59].Shown.Should().BeSameAs(last);
        document.Layers.Default.Shown.Should().BeSameAs(initial);
    }

    [Fact]
    public void Configurations_that_list_nothing_hold_something_all_the_same()
    {
        using var document = Open($"/OCGs [10 0 R] /D << >> /Configs [<< >> {string.Concat(Enumerable.Repeat("<< >> ", 100_000))}]");
        var configurations = document.Layers.Configurations;
        var first = configurations[0].Shown;
        configurations[0].Shown.Should().BeSameAs(first);

        foreach (var other in configurations.Skip(1))
        {
            _ = other.Locked;
        }

        configurations[0].Shown.Should().NotBeSameAs(first).And.ContainSingle();
    }

    [Fact]
    public void A_configuration_that_holds_too_much_alone_is_kept_until_another_is_asked_for()
    {
        // One layer, listed 100,001 times in the panel.
        using var document = Open($"/OCGs [10 0 R] /D << /Order [] >> /Configs [<< /Order [{string.Concat(Enumerable.Repeat("10 0 R ", 100_001))}] >> << >>]");
        var configurations = document.Layers.Configurations;
        var panel = configurations[0].Panel;

        configurations[0].Panel.Should().BeSameAs(panel);
        configurations[0].Shown.Should().ContainSingle();
        configurations[0].Panel.Should().BeSameAs(panel);
        _ = configurations[1].Shown;

        configurations[0].Panel.Should().NotBeSameAs(panel).And.HaveCount(100_001);
    }
}
