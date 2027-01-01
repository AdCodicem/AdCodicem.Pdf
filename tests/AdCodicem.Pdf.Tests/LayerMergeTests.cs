using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What bringing documents together does to what their layers show: nothing, but where their intents differ, which is said of each layer it hides.</summary>
public sealed class LayerMergeTests
{
    private const string Printed = "/AS [<< /Event /Print /Category [/Print] /OCGs [10 0 R 11 0 R] >>]";

    /// <summary>A layer's state is asked before and after of the layers as a caller reads them: the report names those it changed for, and no other.</summary>
    [Theory]
    [InlineData("/OFF [10 0 R]", "/OFF [11 0 R]")]
    [InlineData("/OFF [10 0 R]", "/Intent /Other", "0A both")]
    [InlineData("/Intent /Design /OFF [10 0 R 11 0 R]", "", "0B both")]
    [InlineData("/Intent /Design /OFF [10 0 R 11 0 R]", "/Intent /Design")]
    [InlineData("/Intent /Design /OFF [10 0 R 11 0 R]", "/Intent /All", "0A both", "0B both")]
    [InlineData("/Intent /Design /BaseState /OFF /ON [13 0 R]", "/Intent [/View /Other]", "0A both", "0B both", "0C both")]
    [InlineData("/Intent /Other /BaseState /OFF", "/Intent /Design", "0D both")]
    [InlineData("/Intent [] /OFF [10 0 R 11 0 R]", "", "0B both")]
    [InlineData("/Intent [] /OFF [10 0 R 11 0 R]", "/Intent [() 3]", "0B both")]
    [InlineData("/Intent /Design /OFF [11 0 R] " + Printed, "", "0B screen")]
    [InlineData("/Intent /Design /OFF [12 0 R] /AS [<< /Event /View /Category /Print /OCGs [11 0 R] >>]", "", "0C both")]
    [InlineData("/Intent /Design /AS [<< /Event /Print /Category /View /OCGs [11 0 R] >>]", "", "0B paper")]
    [InlineData("/Intent /Design /OFF [11 0 R]", "/Intent /View /OFF [13 0 R]", "0B both", "1D both")]
    public void A_merge_says_which_layers_it_hides(string first, string second, params string[] conflicts)
    {
        using var one = Part(first);
        using var other = Part(second);

        Conflicts([one, other], out _).Should().Equal(conflicts);
    }

    [Fact]
    public void A_part_without_layers_and_one_without_a_configuration_are_as_any()
    {
        using var plain = new PdfReader().Open(ImposedDocument.Of(1));
        using var bare = Open(Declared);
        using var design = Part("/Intent /Design /OFF [11 0 R]");

        Conflicts([plain, design], out _).Should().BeEmpty();
        Conflicts([plain, design, bare], out var entry).Should().Equal("1B both");
        entry!.ObjectId.Should().Be(new PdfObjectId(11, 0));
        entry.Message.Should().Contain("\"B\"");
    }

    /// <summary>Documents of the same intents hide no layer, and theirs are not even read: what reading them says is their own affair.</summary>
    [Fact]
    public void Documents_of_the_same_intents_are_not_asked_for_their_layers()
    {
        using var one = Part("/RBGroups [[10 0 R 11 0 R]]");
        using var other = Part("/RBGroups [[10 0 R 11 0 R]]");

        var assembler = new PdfAssembler();
        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(one), PdfAssemblyPart.FromDocument(other)]), new MemoryStream());

        one.Diagnostics.Should().BeEmpty();
    }

    /// <summary>An empty name, which no layer has for its intent, is written as it was, and is not said to hide what it does not.</summary>
    [Fact]
    public void An_intent_that_is_an_empty_name_hides_nothing()
    {
        using var one = Part("/Intent / /OFF [10 0 R 11 0 R]");
        using var other = Part("/Intent /Design /OFF [10 0 R 11 0 R]");
        using var output = new MemoryStream();

        var assembler = new PdfAssembler();
        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(one), PdfAssemblyPart.FromDocument(other)]), output);

        report.Entries.Should().NotContain(static entry => entry.Code == PdfOperationCode.LayerMergeConflict);
        using var merged = new PdfReader().Open(output.ToArray());
        merged.Shown().Should().Be("ABCDABCD");
    }

    /// <summary>A page brought onto another brings its document's layers the same way.</summary>
    [Fact]
    public void A_page_drawn_on_another_document_says_which_layers_it_hides()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of([""], "/OCProperties << /OCGs [60 0 R] /D << /OFF [60 0 R] >> >>", more: static file => file.WithObject(60, "<< /Type /OCG /Name (Own) /Intent /Design >>")));
        using var source = Part("/Intent /Design /OFF [11 0 R]");
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());

        using var output = new MemoryStream();
        var entries = document.Save(output).Report.Entries.Where(static entry => entry.Code == PdfOperationCode.LayerMergeConflict).ToList();

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Shown().Should().Be("ACD");
        entries.Select(static entry => (entry.Part, entry.ObjectId)).Should().BeEquivalentTo([((int?)0, (PdfObjectId?)new PdfObjectId(60, 0)), (1, new PdfObjectId(11, 0))]);
    }

    /// <summary>Each document of the corpus with layers, beside one that uses its own for everything.</summary>
    [Theory]
    [MemberData(nameof(CorpusOptionalContentTests.Files), MemberType = typeof(CorpusOptionalContentTests))]
    public void A_document_of_the_corpus_keeps_what_its_layers_show_or_says_so(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

        if (document.Layers.Count == 0 || document.Pages.Count == 0)
        {
            return;
        }

        using var all = Part("/Intent /All /OFF [11 0 R]");
        _ = Conflicts([document, all], out _);
    }

    /// <summary>A layer of each intent: A is for a thing of its own, B for viewing, as one that says nothing, C for that and a third, D for design.</summary>
    private static PdfDocument Part(string configuration) => Open(
        $"{Declared} /D << {configuration} >>",
        (10, "<< /Type /OCG /Name (A) /Intent /Other >>"),
        (11, "<< /Type /OCG /Name (B) /Usage << /Print << /PrintState /ON >> /View << /ViewState /OFF >> >> >>"),
        (12, "<< /Type /OCG /Name (C) /Intent [/View /Third] >>"),
        (13, "<< /Type /OCG /Name (D) /Intent /Design >>"));

    /// <summary>Merges the parts, and gives what the report says of their layers, which is what reading them before and after says.</summary>
    private static List<string> Conflicts(PdfDocument[] parts, out PdfOperationEntry? last)
    {
        using var output = new MemoryStream();
        var assembler = new PdfAssembler();
        var report = assembler.Write(assembler.Analyze([.. parts.Select(static part => PdfAssemblyPart.FromDocument(part))]), output);
        using var merged = new PdfReader().Open(output.ToArray());

        var before = parts.SelectMany(static (part, index) => States(part).Select(state => (Part: index, state.Name, state.Viewed, state.Printed))).ToList();
        var after = States(merged).ToList();
        after.Select(static state => state.Name).Should().Equal(before.Select(static state => state.Name));
        var changed = before.Zip(after)
            .Where(static pair => (pair.First.Viewed, pair.First.Printed) != (pair.Second.Viewed, pair.Second.Printed))
            .Select(static pair =>
            {
                (pair.First.Viewed || !pair.Second.Viewed).Should().BeTrue("no layer comes to be seen");
                (pair.First.Printed || !pair.Second.Printed).Should().BeTrue();
                var (viewed, printed) = (pair.First.Viewed != pair.Second.Viewed, pair.First.Printed != pair.Second.Printed);
                return $"{pair.First.Part}{pair.First.Name} {(viewed && printed ? "both" : viewed ? "screen" : "paper")}";
            }).ToList();

        var entries = report.Entries.Where(static entry => entry.Code == PdfOperationCode.LayerMergeConflict).ToList();
        last = entries.LastOrDefault();
        entries.Select(entry => $"{entry.Part}{parts[entry.Part!.Value].Layers.Single(layer => layer.Id == entry.ObjectId).Name} {Where(entry.Message)}").Should().Equal(changed);
        return changed;

        static IEnumerable<(string Name, bool Viewed, bool Printed)> States(PdfDocument document)
        {
            var (viewed, printed) = (document.Layers.VisibilityFor(PdfLayerEvent.View), document.Layers.VisibilityFor(PdfLayerEvent.Print));
            return document.Layers.Select(layer => (layer.Name, viewed.Shows(layer), printed.Shows(layer)));
        }

        static string Where(string message) =>
            message.Contains("on the screen and on paper", StringComparison.Ordinal) ? "both" : message.Contains("on the screen", StringComparison.Ordinal) ? "screen" : "paper";
    }
}
