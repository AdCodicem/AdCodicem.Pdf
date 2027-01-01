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
    /// empty <c>/Order</c> (docs/milestones/M06.md, the layers row), then one group printed only and one shown only.</summary>
    private static readonly string[] Files =
    [
        "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf",
        "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf",
        "vendor/pdf-association/handwritten-utf16le-strings.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
        "documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf",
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

        var states = await new PdfJsReferee(container).LayerStatesAsync([.. Files, merged]);
        states[^1].Groups.Should().Equal(states.Take(Files.Length).SelectMany(static part => part.Groups), "each group is seen on a screen and on paper as in its part");
        states[^1].Pages.Should().BeEquivalentTo(states.Take(Files.Length).SelectMany(static part => part.Pages), static options => options.WithStrictOrdering(), "and so is each content that waits on one");
        states[^1].Groups.Should().Contain(static group => group.Display != group.Print);
    }

    /// <summary>A letterhead with layers, replaced and then removed (#1353), on a document that hides and orders its own, and holds no signature a save would invalidate.</summary>
    [Fact]
    public async Task The_layers_of_a_letterhead_leave_the_tree_pdf_js_shows_with_it()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var (replaced, removed) = (output.PathOf("layers-letterhead-replaced.pdf"), output.PathOf("layers-letterhead-removed.pdf"));
        var stamper = new PdfStamper();
        var cancellation = TestContext.Current.CancellationToken;
        var id = (PdfMarkId)"letterhead";

        using (var document = new PdfReader().Open(Corpus.PathOf(Files[2]), cancellationToken: cancellation))
        using (var first = new PdfReader().Open(Corpus.PathOf(Files[1]), cancellationToken: cancellation))
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Page(first).KnownAs(id.Value).Build());
            using var stamped = new MemoryStream();
            document.Save(stamped, cancellationToken: cancellation);
            using var again = new PdfReader().Open(stamped.ToArray(), cancellationToken: cancellation);
            using var second = new PdfReader().Open(Corpus.PathOf(Files[3]), cancellationToken: cancellation);
            stamper.Stamp(again, PdfStamp.CreateBuilder().Page(second).KnownAs(id.Value).Build());
            again.Save(replaced, cancellationToken: cancellation);
        }

        using (var document = new PdfReader().Open(replaced, cancellationToken: cancellation))
        {
            stamper.Remove(document, id);
            document.Save(removed, cancellationToken: cancellation);
        }

        var answers = await new PdfJsReferee(container).LayersAsync([Files[2], Files[3], replaced, removed]);

        answers[2].Groups.Should().Equal(answers[0].Groups.Concat(answers[1].Groups), "the document's own, and those of the letterhead it has now");
        answers[3].Groups.Should().Equal(answers[0].Groups);
        Tree(answers[3]).Should().BeEquivalentTo(Tree(answers[0]));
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
