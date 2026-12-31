using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M11's layers held to pdf.js, on every document of the corpus that has some and on what no document of it has.</summary>
[Collection(PdfJsRefereeCollection.Name)]
public class CorpusOptionalContentTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    /// <summary>
    /// What the corpus lacks: every policy, expressions, a base state, radio sets, titles in the order, layers printed only and shown only. The configuration
    /// applies the usages for both events, since pdf.js follows them whether it does or not, and shows the layers they hide, since pdf.js never lets one show a layer the
    /// configuration hides, as ISO 32000-1 (8.11.4.5) does.
    /// </summary>
    private const string Properties = """
        /OCGs [10 0 R 11 0 R 12 0 R 13 0 R] /D << /Name (Main) /Creator (Us) /BaseState /OFF /ON [10 0 R 11 0 R 12 0 R 13 0 R] /OFF [12 0 R]
          /Order [10 0 R [(Title) 11 0 R [(Deeper) 12 0 R]]] /RBGroups [[10 0 R 12 0 R]]
          /AS [<< /Event /View /Category [/View] /OCGs [11 0 R 13 0 R] >> << /Event /Print /Category [/Print] /OCGs [11 0 R 13 0 R] >>] >>
        """;

    /// <summary>
    /// The layers the two differ on, which the test keeps: each is off in the configuration, and the print usage the configuration applies shows it, as ISO 32000-1 (8.11.4.5)
    /// says. pdf.js lets a usage hide a layer, and never show one.
    /// </summary>
    private static readonly (string File, string Layer)[] ShownByTheirUsage =
    [
        ("documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf", "PrintOnly Layer"),
        ("documents/contract/pikepdf-contract-fr-layers.pdf", "Papier seul"),
    ];

    [Fact]
    public async Task Every_layer_reads_as_pdfjs_reads_it()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var written = output.PathOf("layers-every-rule.pdf");
        await File.WriteAllBytesAsync(written, EveryRule(), TestContext.Current.CancellationToken);
        string[] files =
        [
            .. Corpus.PathsWhere(static document => document.Features.Contains("optional-content") || document.Expect.Layers is not null)
                .Where(static file => File.Exists(Corpus.PathOf(file))),
            written,
        ];
        var referee = new PdfJsReferee(container);

        var (configurations, states) = (await referee.LayersAsync(files), await referee.LayerStatesAsync(files));
        var shownByTheirUsage = new List<(string File, string Layer)>();

        for (var i = 0; i < files.Length; i++)
        {
            var isOurs = files[i] == written;

            if (!isOurs && Corpus.Get(files[i]).Expect is { } expect)
            {
                // Without a default configuration, which ISO 32000 requires, pdf.js reads no layer and shows everything, as ours does with every layer shown.
                if (expect.Layers is { } recorded && configurations[i].Groups.Count > 0)
                {
                    configurations[i].Groups.Should().Equal(recorded.Select(static layer => ((string?)layer.Name, layer.Shown)), $"pdf.js opens {files[i]} as the manifest records");
                }

                // The reader opens an encrypted document from M16; the AR-11 form's decrypted twin is read below.
                if (expect.Encrypted)
                {
                    continue;
                }
            }

            using var document = new PdfReader().Open(isOurs ? written : Corpus.PathOf(files[i]), cancellationToken: TestContext.Current.CancellationToken);
            var layers = document.Layers;
            var (view, print) = (layers.VisibilityFor(PdfLayerEvent.View), layers.VisibilityFor(PdfLayerEvent.Print));
            var apart = layers.Where(layer => !layers.Default.Shown.Contains(layer) && (view.Shows(layer) || print.Shows(layer))).ToHashSet();
            shownByTheirUsage.AddRange(apart.Select(layer => (files[i], layer.Name)));

            if (document.Catalog.GetDictionary(PdfName.Get("OCProperties"))?.GetDictionary(PdfName.Get("D")) is null)
            {
                configurations[i].Groups.Should().BeEmpty(files[i]);
                layers.Should().OnlyContain(layer => view.Shows(layer) && print.Shows(layer), files[i]);
            }
            else
            {
                layers.Default.Name.Should().Be(configurations[i].Name, files[i]);
                layers.Default.Creator.Should().Be(configurations[i].Creator, files[i]);
                layers.Select(static layer => layer.Name).Should().Equal(configurations[i].Groups.Select(static group => group.Name ?? string.Empty), files[i]);
                Tree(layers.Default.Panel).Should().Equal(Listed(configurations[i].Order), files[i]);
                layers.Select(layer => apart.Contains(layer) ? (false, false) : (view.Shows(layer), print.Shows(layer))).Should().Equal(states[i].Groups, files[i]);
            }

            for (var page = 0; page < document.Pages.Count; page++)
            {
                // What waits on a layer the two differ on is counted, and not compared.
                var theirs = states[i].Pages[page];
                Contents(document, document.Pages[(PdfPageIndex)page])
                    .Select((condition, at) => condition is null ? (true, true)
                        : condition.Layers.Any(apart.Contains) ? theirs.ElementAtOrDefault(at)
                        : (view.Shows(condition), print.Shows(condition)))
                    .Should().Equal(theirs, $"what is optional on page {page + 1} of {files[i]}");
            }
        }

        shownByTheirUsage.Should().BeEquivalentTo(ShownByTheirUsage);
    }

    [Fact]
    public async Task A_document_without_its_layers_draws_what_pdfjs_showed_of_it()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var rules = output.PathOf("layers-rules.pdf");
        await File.WriteAllBytesAsync(rules, EveryRule(), TestContext.Current.CancellationToken);
        string[] files =
        [
            .. Corpus.PathsWhere(static document => document.Features.Contains("optional-content") && !document.Expect.Encrypted).Select(Corpus.PathOf).Where(File.Exists),
            rules,
        ];
        var flattened = files.Select((file, at) =>
        {
            using var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken);
            document.Layers.Flatten(PdfLayerEvent.View);
            var path = output.PathOf($"layers-flattened-{at}.pdf");
            document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
            return path;
        }).ToArray();
        var referee = new PdfJsReferee(container);

        var (before, after) = (await referee.ShownAsync(files), await referee.ShownAsync(flattened));
        var left = await referee.LayersAsync(flattened);

        for (var i = 0; i < files.Length; i++)
        {
            left[i].Groups.Should().BeEmpty(files[i]);
            after[i].Should().HaveSameCount(before[i], files[i]);
            before[i].Sum(static page => page.Count).Should().BePositive(files[i]);

            for (var page = 0; page < before[i].Count; page++)
            {
                after[i][page].Should().Equal(before[i][page], $"page {page + 1} of {files[i]} shows what it showed");
            }
        }
    }

    /// <summary>
    /// A stamp printed only, on a document without a structure, where it is an annotation, on one that claims PDF/UA-1, where it is one too, and on two tagged that
    /// claim nothing, where it is in a layer; and one shown only. The page is drawn as the original to the pixel where the stamp is not to be seen.
    /// </summary>
    [Fact]
    public async Task A_print_only_stamp_prints_and_does_not_show()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        (string File, bool IsAnnotation)[] marked =
        [
            ("documents/invoice/pdf24-invoice-fr.pdf", true),
            ("documents/contract/chromium-contract-fr.pdf", false),
            ("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", true),
            ("vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf", false),
        ];
        var printed = marked.Select(mark => SeenOnlyStamp.Write(output, mark.File, PdfVisibility.OnlyWhenPrinted, mark.IsAnnotation)).ToArray();
        var shown = marked.Select(mark => SeenOnlyStamp.Write(output, mark.File, PdfVisibility.OnlyOnScreen, mark.IsAnnotation)).ToArray();

        var drawn = await new PdfJsReferee(container).DrawnAsync([.. marked.Select(static mark => mark.File), .. printed, .. shown]);

        for (var at = 0; at < marked.Length; at++)
        {
            var (original, onPaper, onScreen) = (drawn[at], drawn[at + marked.Length], drawn[at + (2 * marked.Length)]);
            onPaper.OnScreen.Should().Be(original.OnScreen, $"the stamp of {marked[at].File} is printed only");
            onPaper.Printed.Should().NotBe(original.Printed, $"the stamp of {marked[at].File} is printed");
            onScreen.OnScreen.Should().NotBe(original.OnScreen, $"the stamp of {marked[at].File} is shown");
            onScreen.Printed.Should().Be(original.Printed, $"the stamp of {marked[at].File} is shown only");
        }
    }

    /// <summary>A page with a content for each rule: the eight, one or several layers under each policy, then expressions.</summary>
    private static byte[] EveryRule()
    {
        string[] conditions =
        [
            .. from policy in (string[])["", "/P /AnyOn", "/P /AllOn", "/P /AnyOff", "/P /AllOff"]
               from groups in (string[])["[10 0 R 11 0 R]", "[10 0 R 13 0 R]", "[11 0 R 12 0 R]", "12 0 R"]
               select $"/OCGs {groups} {policy}",
            "/OCGs 10 0 R /VE [/Not 10 0 R]", "/VE [/And 10 0 R [/Not 12 0 R] [/Or 11 0 R 13 0 R]]", "/VE [/Or 12 0 R [/And 10 0 R 11 0 R]]", "/VE [/Not [/Or 12 0 R 11 0 R]]",
        ];
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OCProperties << {Properties} >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << /XObject << /X 5 0 R >> /Properties << /A 10 0 R /B 11 0 R /C 12 0 R /D 13 0 R {string.Concat(conditions.Select((_, at) => $"/M{at} {100 + at} 0 R "))} >> >> >>")
            .Stream(4, string.Empty, string.Concat(((string[])["A", "B", "C", "D", .. conditions.Select(static (_, at) => $"M{at}")]).Select(static name => $"/OC /{name} BDC 0 0 1 1 re f EMC\n")) + "/X Do")
            .Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 9 9] /OC 13 0 R /Resources << /Properties << /In 12 0 R >> >>", "/OC /In BDC 0 0 1 1 re f EMC")
            .WithObject(10, "<< /Type /OCG /Name (On) >>")
            .WithObject(11, "<< /Type /OCG /Name (Printed only) /Usage << /View << /ViewState /OFF >> /Print << /PrintState /ON >> >> >>")
            .WithObject(12, "<< /Type /OCG /Name (Off) >>")
            .WithObject(13, "<< /Type /OCG /Name (Shown only) /Usage << /View << /ViewState /ON >> /Print << /PrintState /OFF >> >> >>");

        for (var i = 0; i < conditions.Length; i++)
        {
            builder.WithObject(100 + i, $"<< /Type /OCMD {conditions[i]} >>");
        }

        return builder.BuildClassic(1);
    }

    /// <summary>Gives what each optional content of a page waits on, forms and images that have an <c>/OC</c> included, in the order they are drawn.</summary>
    private static List<PdfLayerCondition?> Contents(PdfDocument document, PdfPage page)
    {
        var conditions = new List<PdfLayerCondition?>();
        using var content = new MemoryStream();

        foreach (var part in page.Dictionary.Get(PdfName.Contents) switch { PdfArray parts => parts.Select(static part => part.Resolve()).ToList(), { } one => [one], _ => [] })
        {
            if (part is PdfStream stream)
            {
                content.Write(stream.Decode().Span);
                content.WriteByte((byte)'\n');
            }
        }

        Add(content.ToArray(), page.Resources ?? [], 0);
        return conditions;

        void Add(ReadOnlyMemory<byte> drawn, PdfDictionary resources, int depth)
        {
            using var reader = new PdfContentReader(drawn, new PdfDiagnostics());

            while (reader.Read())
            {
                if (reader.Operator.SequenceEqual("BDC"u8) && reader.Operands.Length == 2 && reader.ToObject(reader.Operands[0]) is PdfName { Value: "OC" })
                {
                    var named = reader.ToObject(reader.Operands[1]);
                    conditions.Add(document.Layers.ConditionOf((named is PdfName key ? resources.GetDictionary(PdfName.Get("Properties")).GetRaw(key) : named) ?? PdfNull.Instance));
                }
                else if (reader.Operator.SequenceEqual("Do"u8) && reader.Operands.Length == 1 && reader.ToObject(reader.Operands[0]) is PdfName name
                    && resources.GetDictionary(PdfName.XObject).GetRaw(name)?.Resolve() is PdfStream drawing)
                {
                    if (drawing.Dictionary.GetRaw(PdfName.Get("OC")) is { } waits)
                    {
                        conditions.Add(document.Layers.ConditionOf(waits));
                    }

                    if (drawing.Dictionary.GetName(PdfName.Subtype)?.Value == "Form" && depth < 8)
                    {
                        Add(drawing.Decode(), drawing.Dictionary.GetDictionary(PdfName.Resources) ?? resources, depth + 1);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Writes the lines of a panel as pdf.js's tree is written: a layer's name, and under a title an object with what it holds. What is nested under a layer, by an array
    /// without a title, is left out: pdf.js drops such an array and lists its layers last, with those <c>/Order</c> does not name.
    /// </summary>
    private static List<string> Tree(IReadOnlyList<PdfLayerPanelItem> panel)
    {
        var at = 0;
        return Below(0);

        List<string> Below(int level)
        {
            var written = new List<string>();

            while (at < panel.Count && panel[at].Level >= level)
            {
                switch (panel[at++])
                {
                    case { Level: var deeper } when deeper > level:
                        break;
                    case PdfLayerPanelLayer { Layer: var layer }:
                        written.Add(JsonSerializer.Serialize(layer.Name));
                        break;
                    case PdfLayerPanelTitle { Title: var title }:
                        written.Add($"{{\"name\":{JsonSerializer.Serialize(title)},\"order\":[{string.Join(',', Below(level + 1))}]}}");
                        break;
                }
            }

            return written;
        }
    }

    /// <summary>Gives the entries of pdf.js's tree that <c>/Order</c> lists: those it does not come last, under a null title.</summary>
    private static List<string> Listed(JsonElement order) => order.ValueKind == JsonValueKind.Null
        ? []
        : [.. order.EnumerateArray()
            .Where(static entry => entry.ValueKind != JsonValueKind.Object || entry.GetProperty("name").ValueKind != JsonValueKind.Null)
            .Select(static entry => JsonSerializer.Serialize(entry))];
}
