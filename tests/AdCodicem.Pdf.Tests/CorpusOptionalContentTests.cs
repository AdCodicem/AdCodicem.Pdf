using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M11's layers on the corpus: each document has the layers pikepdf lists, shown as its default configuration says. The integration suite holds pdf.js to them.</summary>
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
}
