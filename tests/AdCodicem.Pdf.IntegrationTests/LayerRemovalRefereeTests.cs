using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M11's removal and flattening of layers held to poppler and to qpdf: a page whose layers are flattened, or that lost one, shows the pixels and the text it showed where a viewer
/// hides the same layers.
/// </summary>
[Collection(RefereeCollection.Name)]
public class LayerRemovalRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>The pages compared of each document, which its producer wrote all alike, and the layers removed of each, one at a time.</summary>
    private const int Pages = 12;
    private const int Layers = 3;

    /// <summary>What a comparison allows: text that follows text taken out is placed by a number the font's widths give, which may fall a hair apart.</summary>
    private const int MostPixels = 40;

    /// <summary>A layer that hides a form by the form's own <c>/OC</c>: poppler draws none of it hidden, and <c>pdftotext</c> reads its words all the same, which MuPDF does not.</summary>
    private const string ReadHidden = "vendor/pdfjs/acrobat23-ink-three-editors.pdf, without 269 0 R";

    /// <summary>Compares a document with another. Each pair is a command of its own: a map takes a good part of the time one has.</summary>
    private const string Script = """
        work=$(mktemp -d)
        pdftoppm -r 40 -l 12 "$1" "$work/before" 2> /dev/null
        pdftoppm -r 40 -l 12 "$2" "$work/after" 2> /dev/null
        pages=0; most=0
        for page in "$work"/before-*.ppm; do
          other="$work/after-${page##*before-}"
          apart=$(cmp -l "$page" "$other" 2> /dev/null | awk '{ a = $2 % 10 + int($2 / 10) % 10 * 8 + int($2 / 100) * 64; b = $3 % 10 + int($3 / 10) % 10 * 8 + int($3 / 100) * 64; d = a - b; if (d < -40 || d > 40) n++ } END { print n + 0 }')
          test -s "$other" && test "$(wc -c < "$page")" = "$(wc -c < "$other")" || apart=999999
          test "$apart" -gt "$most" && most=$apart
          pages=$((pages + 1))
        done
        pdftotext "$1" "$work/before.txt" 2> /dev/null; pdftotext "$2" "$work/after.txt" 2> /dev/null
        text=0; cmp -s "$work/before.txt" "$work/after.txt" && text=1
        qpdf --check "$1" > /dev/null 2>&1; was=$?; qpdf --check "$2" > /dev/null 2>&1; is=$?
        checked=0; test "$is" -gt "$was" && checked=1
        rm -rf "$work"
        echo "$pages|$most|$text|$checked"
        """;

    [Fact]
    public async Task Pages_show_without_their_layers_what_they_showed_with_them_hidden_or_shown()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var compared = new List<(string Name, string Before, string After)>();

        foreach (var file in Corpus.PathsWhere(static document => document.Features.Contains("optional-content") && !document.Expect.Encrypted).Where(static file => File.Exists(Corpus.PathOf(file))))
        {
            Compare($"{file}, flattened", document => document.Layers.Flatten(PdfLayerEvent.View), static document => Hide(document));

            using var layered = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: token);

            foreach (var id in layered.Layers.Take(Layers).Select(static layer => layer.Id))
            {
                Compare(
                    $"{file}, without {id}",
                    document => document.Layers.Remove(document.Layers.Single(layer => layer.Id == id)),
                    document => Hide(document, id));
            }

            void Compare(string name, Action<PdfDocument> edit, Action<PdfDocument> hide) =>
                compared.Add((name, Written(file, $"{compared.Count}-hidden", hide), Written(file, $"{compared.Count}-edited", edit)));
        }

        compared.Should().NotBeEmpty();
        var judged = new List<string[]>(compared.Count);

        foreach (var (name, before, after) in compared)
        {
            var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Script, "judge", before, after);
            exitCode.Should().Be(0, $"{name} is compared: {stderr}");
            judged.Add([name, .. stdout.Trim().Split('|')]);
        }

        judged.Where(static line => int.Parse(line[1], CultureInfo.InvariantCulture) is 0 or > Pages).Select(static line => line[0]).Should().BeEmpty("poppler draws the pages compared");
        judged.Where(static line => int.Parse(line[2], CultureInfo.InvariantCulture) > MostPixels).Select(static line => $"{line[0]}: {line[2]}").Should().BeEmpty("a page shows what it showed");
        judged.Where(static line => line[3] != "1").Select(static line => line[0]).Should().Equal([ReadHidden], "poppler reads the text it read, and what it reads though hidden goes with its layer");
        judged.Where(static line => line[4] != "0").Select(static line => line[0]).Should().BeEmpty("qpdf finds no fault that the document did not have");
    }

    [Fact]
    public async Task Removing_a_watermark_removes_its_word_alone()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string File = "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf";
        var poppler = new PopplerReferee(referee);
        var before = (await poppler.TextAsync(Corpus.PathOf(File))).Value!;

        using var document = new PdfReader().Open(Corpus.PathOf(File), cancellationToken: TestContext.Current.CancellationToken);
        document.Layers.Remove(document.Layers.Single(static layer => layer.Name == "Watermark"));
        var path = output.PathOf("layers-ozev.pdf");
        document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        var after = (await poppler.TextAsync(path)).Value!;

        // Poppler cuts the word, which is written aslant, in pieces: what went is its six letters, and nothing came.
        var left = Words(before).ToList();
        Words(after).Should().OnlyContain(word => left.Remove(word), "nothing new is read");
        string.Concat(string.Concat(left).Order()).Should().Be("Saelmp");
        after.Should().Contain("Sample invoice");
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private string Written(string file, string name, Action<PdfDocument> change)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        change(document);
        var path = output.PathOf($"layers-{name}.pdf");
        using var stream = File.Create(path);
        document.Save(stream, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return referee.Map(path);
    }

    /// <summary>Has the document open with the layers a viewer hides hidden, and <paramref name="also"/>, by its default configuration alone.</summary>
    private static void Hide(PdfDocument document, PdfObjectId? also = null)
    {
        var shown = document.Layers.VisibilityFor(PdfLayerEvent.View);
        var layers = document.Layers.Where(layer => layer.Id == also || !shown.Shows(layer)).ToList();
        var name = PdfName.Get("OCProperties");
        var catalog = document.Catalog!.Clone();
        var hidden = new PdfDictionary();
        hidden.Set(PdfName.Get("OFF"), new PdfArray(layers.Select(layer => document.ReferenceTo(layer.Id))));
        var properties = catalog.GetDictionary(name)!.Clone();
        properties.Set(PdfName.Get("D"), hidden);
        catalog.Set(name, properties);
        document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
    }
}
