using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's acceptance on the corpus. This part holds the seventh slice's rows: layers, output intents, extensions, conformance
/// claims and the name trees no other slice owns, merged from real documents.
/// </summary>
/// <remarks>
/// Each slice writes its rows in a part of its own, so that slices written side by side do not share a file. What pdf.js,
/// qpdf and veraPDF say of the volumes is the integration suite's.
/// </remarks>
public partial class CorpusAssemblyTests
{
    private static readonly PdfName OCProperties = PdfName.Get("OCProperties");
    private static readonly PdfName OCGs = PdfName.Get("OCGs");
    private static readonly PdfName Uri = PdfName.Get("URI");

    [Fact]
    public void Layers_keep_their_identity_and_visibility()
    {
        string[] files =
        [
            "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf",
            "vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf",
            "vendor/pdf-association/handwritten-utf16le-strings.pdf",
            "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
        ];
        var documents = files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            var sources = documents.Select(Layers).ToList();
            var (_, merged) = Merge(documents, [.. files.Select(Path.GetFileNameWithoutExtension)]);

            using (merged)
            {
                var properties = merged.Catalog!.GetDictionary(OCProperties)!;
                var groups = properties.GetArray(OCGs)!;
                groups.Count.Should().Be(sources.Sum(source => source.Groups.Count), "every group of every part is kept");
                groups.Select(group => ((PdfReference)group).Id).Should().OnlyHaveUniqueItems("a group is never shared");

                var names = groups.Select(group => ((PdfDictionary)group.Resolve()).GetText(PdfName.Get("Name"))).ToList();
                names.Count(name => name == "Watermark").Should().Be(2, "the two layers named Watermark stay two layers");

                var configuration = properties.GetDictionary(PdfName.Get("D"))!;
                var off = Names(configuration.GetArray(PdfName.Get("OFF")));
                off.Should().BeEquivalentTo(sources.SelectMany(source => source.Off), "each group off by default stays off");

                var order = configuration.GetArray(PdfName.Get("Order"))!;
                order.OfType<PdfArray>().Select(group => ((PdfString)group[0]).ToText())
                    .Should().Equal(files.Where((_, i) => sources[i].Ordered).Select(Path.GetFileNameWithoutExtension), "each part's tree is under its title");
            }
        }
        finally
        {
            documents.ForEach(document => document.Dispose());
        }
    }

    [Fact]
    public void Extensions_are_unioned_and_what_cannot_survive_is_reported()
    {
        string[] files = ["vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf"];
        var documents = files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            var (result, merged) = Merge(documents, null);

            using (merged)
            {
                merged.Version.Should().Be(PdfVersion.Pdf17);
                var adobe = merged.Catalog!.GetDictionary(PdfName.Get("Extensions"))!.GetDictionary(PdfName.Get("ADBE"))!;
                adobe.GetInteger(PdfName.Get("ExtensionLevel")).Should().Be(8);
                merged.Catalog!.ContainsKey(PdfName.Get("Perms")).Should().BeFalse();
            }

            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UsageRightsRemoved).Which.Part.Should().Be(1);
        }
        finally
        {
            documents.ForEach(document => document.Dispose());
        }
    }

    [Theory]
    [InlineData("vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf", "vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", false)]
    [InlineData("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf", false)]
    [InlineData("vendor/verapdf/pdfa1b-annotations-pass.pdf", "vendor/verapdf/pdfa2b-content-pass.pdf", true)]
    public void One_output_intent_is_kept_for_equal_profiles_and_a_conflict_reported_otherwise(string first, string second, bool conflict)
    {
        using var one = new PdfReader().Open(Corpus.PathOf(first));
        using var two = new PdfReader().Open(Corpus.PathOf(second));

        var (result, merged) = Merge([one, two], null);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            intents.Count.Should().Be(1, "both parts give one PDF/A intent");
            var kept = (PdfDictionary)intents.Resolved(0);
            kept.GetText(PdfName.Get("OutputConditionIdentifier")).Should().Be(
                one.Catalog!.GetArray(PdfName.OutputIntents)!.Resolved(0).AsDictionary()!.GetText(PdfName.Get("OutputConditionIdentifier")),
                "the base's is kept");
        }

        result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(conflict ? 1 : 0);
    }

    [Theory]
    [InlineData("vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf", "vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", null)]
    [InlineData("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf", null)]
    [InlineData("vendor/verapdf/pdfa1b-annotations-pass.pdf", "vendor/verapdf/pdfa2b-content-pass.pdf", "The PDF/A-1b claim was removed: part 1 claims PDF/A-2b.")]
    [InlineData("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf", "vendor/zugferd/mustang-zugferd1-basic-invoice.pdf", "The PDF/A-3u claim was removed: the output intents conflict.")]
    [InlineData("vendor/opf-format-corpus/pdfmaker9-word-distiller-pdfa1b-test-document.pdf", "vendor/opf-format-corpus/acrobat11-image-conversion-pdfa1b-image.pdf", "")]
    [InlineData("vendor/docentric/fop-factur-x-visualization.pdf", "vendor/docentric/fop-factur-x-visualization.pdf", "")]
    public void Conformance_claims_are_kept_only_while_they_stay_true(string first, string second, string? removed)
    {
        using var one = new PdfReader().Open(Corpus.PathOf(first));
        using var two = first == second ? null : new PdfReader().Open(Corpus.PathOf(second));
        var claims = ClaimsOf(one);
        var others = ClaimsOf(two ?? one);

        var (result, merged) = Merge([one, two ?? one], null);
        var entries = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).ToList();

        using (merged)
        {
            var kept = ClaimsOf(merged);

            // A claim kept is the base's, and one every part makes; a claim removed is reported, each by an entry of its own.
            if (kept.PdfA is not null)
            {
                kept.PdfA.Should().Be(claims.PdfA).And.Be(others.PdfA);
                result.Report.Count(PdfOperationCode.OutputIntentConflict).Should().Be(0);
            }

            if (kept.PdfUA is not null)
            {
                kept.PdfUA.Should().Be(claims.PdfUA).And.Be(others.PdfUA);
            }

            entries.Should().HaveCount((kept.PdfA != claims.PdfA ? 1 : 0) + (kept.PdfUA != claims.PdfUA ? 1 : 0));
            entries.Should().AllSatisfy(entry => entry.Message.Should().Match(message =>
                (claims.PdfA != null && message.Contains(claims.PdfA)) || (claims.PdfUA != null && message.Contains(claims.PdfUA))));
        }

        // Where the outcome does not wait on the structure's merge, it is the one written.
        if (removed is not null)
        {
            entries.Select(entry => entry.Message).Should().Equal(removed.Length == 0 ? [] : [removed]);
        }
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf", "vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf", "AP")]
    [InlineData("vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf", "vendor/us-federal/omniform-usda-rd1924-5-hidden-widgets.pdf", "JavaScript")]
    public void Name_trees_are_merged_the_base_keeping_its_keys_and_later_collisions_renamed(string first, string second, string tree)
    {
        using var one = new PdfReader().Open(Corpus.PathOf(first));
        using var two = new PdfReader().Open(Corpus.PathOf(second));
        var name = PdfName.Get(tree);

        // The base comes again last: each of its keys collides once.
        List<PdfDocument> documents = [one, two, one];
        var keys = documents.Select(document => KeysOf(document, name)).ToList();
        var given = new HashSet<string>(keys[0], StringComparer.Ordinal);
        var collisions = keys.Skip(1).SelectMany(part => part).Count(key => !given.Add(key));

        var (result, merged) = Merge(documents, null);

        using (merged)
        {
            var written = KeysOf(merged, name);
            written.Should().OnlyHaveUniqueItems().And.HaveCount(keys.Sum(part => part.Count), "no entry of any part is lost");
            written.Should().Contain(keys[0], "the base keeps its keys");
        }

        collisions.Should().BePositive();
        result.Report.Count(PdfOperationCode.NameRenamed).Should().Be(collisions);
        result.Report.Count(PdfOperationCode.ActiveContentCarried).Should().Be(tree == "JavaScript" ? 3 : 0);
        result.Report.Entries.Should().NotContain(
            entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/Names", StringComparison.Ordinal),
            "every tree of these parts' /Names has its merge");
    }

    [Theory]
    [InlineData("vendor/jasper-modular/openpdf-jasperreports-financial-statement.pdf", null, null, "PrintScaling=AppDefault")]
    [InlineData("vendor/opf-format-corpus/indesign-cs-puppet-guild-event-flyer.pdf", null, null, "Direction=L2R")]
    [InlineData("vendor/opf-format-corpus/pdfmaker9-word-distiller-embedded-quattro-pro-spreadsheet.pdf", "UseAttachments", "OneColumn", "")]
    [InlineData("vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf", null, "SinglePage", "DisplayDocTitle=True")]
    [InlineData("vendor/eu-publications/pdflib-oj-exchange-rates-greek.pdf", "UseOutlines", null, "DisplayDocTitle=True")]
    [InlineData("documents/invoice/word-invoice-fr.pdf", null, null, "DisplayDocTitle=True")]
    [InlineData("documents/invoice/chromium-invoice-fr.pdf", null, null, "DisplayDocTitle=True")]
    public void Viewer_preferences_are_read_as_written_and_a_case_file_s_set_over_them(string file, string? mode, string? layout, string preferences)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        // As pikepdf lists them.
        (document.PageMode?.Value).Should().Be(mode);
        (document.PageLayout?.Value).Should().Be(layout);
        Given(document.ViewerPreferences).Should().Be(preferences);

        // A case file opens on its bookmarks, its title shown (M06, *Viewer preferences and open action*).
        var settings = new AssemblySettings
        {
            ViewerPreferences = new PdfViewerPreferences { DisplayDocTitle = true },
            PageMode = PdfPageMode.UseOutlines,
        };
        var output = new MemoryStream();
        PageAssemblyWriter.Write([new PageAssemblyWriter.Part(document, [0])], output, null, default, settings);
        using var merged = new PdfReader().Open(output.ToArray());

        merged.PageMode.Should().Be(PdfPageMode.UseOutlines);
        (merged.PageLayout?.Value).Should().Be(layout);
        merged.ViewerPreferences.Should().Be(document.ViewerPreferences with { DisplayDocTitle = true });

        // Word writes the preferences as an object of their own, Chromium with a /Type: every key is kept.
        var written = merged.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences"))!;
        if (document.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences")) is { } source)
        {
            written.Keys.Should().Contain(source.Keys);
        }
    }

    /// <summary>The preferences given, each <c>Name=value</c>, in the order the type declares them.</summary>
    private static string Given(PdfViewerPreferences preferences) =>
        string.Join(' ', typeof(PdfViewerPreferences).GetProperties()
            .Where(property => property.GetMethod!.IsStatic is false && property.GetValue(preferences) is not null)
            .Select(property => $"{property.Name}={property.GetValue(preferences)}"));

    [Fact]
    public void A_later_part_s_relative_links_are_resolved_against_its_own_base_and_the_base_s_left_as_written()
    {
        // LibreOffice writes the exhibits list's links as the source gives them; the variant adds a base (M06's corpus).
        using var contract = new PdfReader().Open(Corpus.PathOf("documents/contract/chromium-contract-fr.pdf"));
        using var exhibits = new PdfReader().Open(Corpus.PathOf("documents/contract/qpdf-exhibits-list-fr-uri-base.pdf"));
        const string Folder = "https://dossiers.example.org/2026-0417/";
        var written = UrisOf(exhibits);

        var (result, merged) = Merge([contract, exhibits], null);

        using (merged)
        {
            merged.Catalog!.ContainsKey(Uri).Should().BeFalse("the base part gives none");
            UrisOf(merged).Should().Equal(written.Select(uri => uri switch
            {
                "pieces/piece-01-contrat.pdf" => Folder + "bordereau/pieces/piece-01-contrat.pdf",
                "pieces/piece-02-avenant.pdf#page=2" => Folder + "bordereau/pieces/piece-02-avenant.pdf#page=2",
                "pieces/piece-04-courrier.pdf" => Folder + "bordereau/pieces/piece-04-courrier.pdf",
                "../annexes/annexe-financiere.pdf" => Folder + "annexes/annexe-financiere.pdf",
                _ => uri,
            }));
        }

        result.Report.Count(PdfOperationCode.UriBaseResolved).Should().Be(1);
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.UriBaseResolved).Message.Should().Contain(", 4 of them,");

        // The base part keeps its base, and its links read against it as they did.
        var (kept, again) = Merge([exhibits, contract], null);

        using (again)
        {
            again.Catalog!.GetDictionary(Uri)!.GetText(PdfName.Get("Base")).Should().Be(Folder + "bordereau/");
            UrisOf(again).Should().Equal(written);
        }

        kept.Report.Count(PdfOperationCode.UriBaseResolved).Should().Be(0);
    }

    /// <summary>The URI of each URI action of a document's links, page by page, each a character per byte.</summary>
    private static List<string> UrisOf(PdfDocument document)
    {
        var uris = new List<string>();

        for (var page = 0; page < document.Pages.Count; page++)
        {
            foreach (var annotation in document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots) ?? [])
            {
                if (((PdfDictionary)annotation.Resolve()).GetDictionary(PdfName.Get("A")) is { } action && action.GetName(PdfName.Get("S")) == Uri)
                {
                    uris.Add(System.Text.Encoding.Latin1.GetString(((PdfString)action.Get(Uri)!).Bytes.Span));
                }
            }
        }

        return uris;
    }

    /// <summary>The keys of a document's tree <paramref name="tree"/> of <c>/Names</c>, each a character per byte.</summary>
    private static List<string> KeysOf(PdfDocument document, PdfName tree) =>
        [.. NameTreeReader.Read(document, document.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(tree), out _).Select(pair => System.Text.Encoding.Latin1.GetString(pair.Key.Bytes.Span))];

    /// <summary>The claims of a document's packet, none where it has none or it does not parse.</summary>
    private static ConformanceClaims ClaimsOf(PdfDocument document) =>
        document.Catalog!.Get(PdfName.Metadata) is PdfStream metadata
            && Metadata.XmpPacketReader.Read(Pdf.IO.Filters.PdfFilterPipeline.Decode(metadata, null).Span, out _) is { } packet
            ? ConformanceClaims.Of(packet)
            : ConformanceClaims.None;

    /// <summary>The names of the groups a document gives, those its default configuration turns off, and whether it orders them.</summary>
    private static (List<string?> Groups, List<string?> Off, bool Ordered) Layers(PdfDocument document)
    {
        var properties = document.Catalog!.GetDictionary(OCProperties)!;
        var configuration = properties.GetDictionary(PdfName.Get("D"));
        var groups = Names(properties.GetArray(OCGs));
        var off = Names(configuration?.GetArray(PdfName.Get("OFF")));

        if (configuration?.GetName(PdfName.Get("BaseState"))?.Value == "OFF")
        {
            var on = Names(configuration.GetArray(PdfName.Get("ON")));
            off = [.. groups.Where(group => !on.Contains(group))];
        }

        return (groups, off, configuration?.GetArray(PdfName.Get("Order")) is { Count: > 0 });
    }

    private static List<string?> Names(PdfArray? groups) =>
        groups is null ? [] : [.. groups.Select(group => group.Resolve().AsDictionary()?.GetText(PdfName.Get("Name")))];

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(List<PdfDocument> documents, string?[]? titles)
    {
        var parts = new List<PageAssemblyWriter.Part>();

        for (var i = 0; i < documents.Count; i++)
        {
            parts.Add(new(documents[i], [.. Enumerable.Range(0, documents[i].Pages.Count)], titles?[i]));
        }

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
