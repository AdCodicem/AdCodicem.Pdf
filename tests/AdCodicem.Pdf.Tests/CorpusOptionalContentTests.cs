using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M11's layers on the corpus: each document has the layers pikepdf lists, shown as its default configuration says,
/// and shows what it did once they are removed. The integration suite holds pdf.js to them.</summary>
public sealed class CorpusOptionalContentTests
{
    /// <summary>The documents of the corpus, but those whose encryption hides their names until M16.</summary>
    public static TheoryData<string> Files => [.. Corpus.PathsWhere(static document => !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Files))]
    public void A_document_has_the_layers_pikepdf_lists_in_the_state_it_opens_in(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var found = document.Layers.Select(layer => new CorpusLayer(layer.Name, document.Layers.Default.Shown.Contains(layer))).ToList();

        // A remote document's are held to pdf.js alone, and so are those of a damaged file pikepdf does not open.
        if (entry.Expect.Layers is null && (entry.Origin == "remote" || entry.Expect.RefereeCheckSucceeds == false))
        {
            return;
        }

        found.Should().Equal(entry.Expect.Layers ?? [], file);
    }

    /// <summary>M06's merge, asked through what a caller reads of layers: two named alike, off by default, listed in no order, printed only and shown only.</summary>
    [Fact]
    public void Merged_layers_keep_every_parts_visibility()
    {
        string[] files =
        [
            "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf",
            "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf",
            "vendor/pdf-association/handwritten-utf16le-strings.pdf",
            "documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf",
        ];
        var parts = files.Select(static file => new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file))).ToList();

        try
        {
            using var output = new MemoryStream();
            var assembler = new PdfAssembler();
            _ = assembler.Write(assembler.Analyze([.. parts.Select(static part => PdfAssemblyPart.FromDocument(part))]), output);
            using var merged = new PdfReader().Open(output.ToArray());

            Seen(merged).Should().Equal(parts.SelectMany(Seen));
            merged.Layers.Should().OnlyHaveUniqueItems().And.HaveCountGreaterThan(4);
            merged.Layers.Count(static layer => layer.Name == "Watermark").Should().Be(2, "layers of one name in two parts stay two");
        }
        finally
        {
            parts.ForEach(static part => part.Dispose());
        }

        static IEnumerable<(string Name, bool Opened, bool Viewed, bool Printed, bool Exported)> Seen(PdfDocument document)
        {
            var layers = document.Layers;
            PdfLayerVisibility[] visible = [.. Enum.GetValues<PdfLayerEvent>().Select(@event => layers.VisibilityFor(@event))];
            return layers.Select(layer => (layer.Name, layers.Default.Shown.Contains(layer), visible[0].Shows(layer), visible[1].Shows(layer), visible[2].Shows(layer)));
        }
    }

    /// <summary>The documents that have layers.</summary>
    public static TheoryData<string> Layered => new(Corpus.PathsWhere(static document => !document.Expect.Encrypted && document.Features.Contains("optional-content")));

    [Theory]
    [MemberData(nameof(Layered))]
    public void Flattening_layers_keeps_what_the_viewer_showed(string file)
    {
        foreach (var @event in Enum.GetValues<PdfLayerEvent>())
        {
            using var before = Open(file);
            using var edited = Open(file);
            var visibility = before.Layers.VisibilityFor(@event);
            var hidden = before.Layers.Where(layer => !visibility.Shows(layer)).Select(static layer => layer.Id).ToArray();

            edited.Layers.Flatten(@event);

            using var after = Saved(edited, out var report);
            after.Catalog.GetRaw(LayerKeys.OCProperties).Should().BeNull(string.Join('\n', report.Entries));
            Same(before, hidden, after, []);
        }
    }

    [Theory]
    [MemberData(nameof(Layered))]
    public void Removing_a_layer_removes_what_it_drew_and_nothing_else(string file)
    {
        using var before = Open(file);
        var layers = before.Layers.ToList();

        foreach (var layer in layers.Take(4))
        {
            using var edited = Open(file);
            edited.Layers.Remove(edited.Layers.Single(own => own.Id == layer.Id));

            using var after = Saved(edited, out _);
            after.Layers.Count.Should().Be(layers.Count - 1);
        }

        // Compared before a rewrite numbers the layers anew.
        foreach (var layer in layers.Take(4))
        {
            using var edited = Open(file);
            edited.Layers.Remove(edited.Layers.Single(own => own.Id == layer.Id));
            Same(before, [layer.Id], edited, []);
            var others = layers.Where(other => other != layer).Select(static other => other.Id).ToArray();
            Same(before, [layer.Id, .. others], edited, others);
        }
    }

    private static PdfDocument Open(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        return new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
    }

    private static PdfDocument Saved(PdfDocument document, out PdfOperationReport report)
    {
        var output = new MemoryStream();
        report = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }).Report;
        return new PdfReader().Open(output.ToArray());
    }

    private static void Same(PdfDocument before, PdfObjectId[] hidden, PdfDocument after, PdfObjectId[] hiddenAfter)
    {
        after.Pages.Count.Should().Be(before.Pages.Count);

        for (var index = 0; index < before.Pages.Count; index++)
        {
            LayerPictures.Difference(LayerPictures.Paint(before, index, hidden), LayerPictures.Paint(after, index, hiddenAfter)).Should().BeNull($"page {index}");
        }
    }
}
