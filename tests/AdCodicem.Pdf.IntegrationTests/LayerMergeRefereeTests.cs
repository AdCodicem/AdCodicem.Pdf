using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's seventh slice held to pdf.js: layers merged from several documents show in a viewer as they showed in each part —
/// each group under its own name with its default visibility, each part's layer tree under the part's title.
/// </summary>
[Collection(PdfJsRefereeCollection.Name)]
public class LayerMergeRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    /// <summary>Two layers both named <c>Watermark</c>, groups off by default with UTF-16LE names, a group absent from an
    /// empty <c>/Order</c> (docs/milestones/M06.md, the layers row).</summary>
    private static readonly string[] Files =
    [
        "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf",
        "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf",
        "vendor/pdf-association/handwritten-utf16le-strings.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
    ];

    [Fact]
    public async Task Merged_layers_show_in_pdf_js_as_they_showed_in_their_parts()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var merged = output.PathOf("layers-merged.pdf");
        var titles = Files.Select(Path.GetFileNameWithoutExtension).ToArray();
        Write(merged, titles);

        var answers = await new PdfJsReferee(container).LayersAsync([.. Files, merged]);
        var volume = answers[^1];
        var parts = answers.Take(Files.Length).Select(Tree).ToList();

        volume.Groups.Should().Equal(
            answers.Take(Files.Length).SelectMany(part => part.Groups), "each group keeps its name and its default visibility, in its part's order");

        var tree = Tree(volume);
        var expected = new List<string>();

        for (var i = 0; i < Files.Length; i++)
        {
            if (parts[i].Listed.Count > 0)
            {
                expected.Add($"{{\"name\":{JsonSerializer.Serialize(titles[i])},\"order\":[{string.Join(',', parts[i].Listed)}]}}");
            }
        }

        tree.Listed.Should().Equal(expected, "each part's tree is shown under its title, as pdf.js showed it alone");
        tree.Unlisted.Should().Equal(parts.SelectMany(part => part.Unlisted), "a group its part's /Order left out stays out of the tree");
    }

    /// <summary>A layer tree as pdf.js shows it: the entries <c>/Order</c> lists, each as compact JSON, and the names of the
    /// groups it leaves out, which pdf.js gathers last under a null label.</summary>
    private static (List<string> Listed, List<string?> Unlisted) Tree(PdfJsLayers layers)
    {
        var listed = new List<string>();
        var unlisted = new List<string?>();

        if (layers.Order.ValueKind == JsonValueKind.Null)
        {
            return (listed, unlisted);
        }

        foreach (var entry in layers.Order.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Object && entry.GetProperty("name").ValueKind == JsonValueKind.Null)
            {
                unlisted.AddRange(entry.GetProperty("order").EnumerateArray().Select(name => name.GetString()));
                continue;
            }

            listed.Add(JsonSerializer.Serialize(entry));
        }

        return (listed, unlisted);
    }

    private static void Write(string path, string?[] titles)
    {
        var documents = Files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            var parts = new List<PageAssemblyWriter.Part>();

            for (var i = 0; i < documents.Count; i++)
            {
                parts.Add(new(documents[i], [.. Enumerable.Range(0, documents[i].Pages.Count)], titles[i]));
            }

            using var stream = File.Create(path);
            _ = PageAssemblyWriter.Write(parts, stream, null, default);
        }
        finally
        {
            documents.ForEach(document => document.Dispose());
        }
    }
}
