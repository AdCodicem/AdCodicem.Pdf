using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's acceptance on the corpus. This part holds the seventh slice's rows: layers, output intents and extensions, merged
/// from real documents.
/// </summary>
/// <remarks>
/// Each slice writes its rows in a part of its own, so that slices written side by side do not share a file. What pdf.js and
/// qpdf say of the volumes is the integration suite's.
/// </remarks>
public partial class CorpusAssemblyTests
{
    private static readonly PdfName OCProperties = PdfName.Get("OCProperties");
    private static readonly PdfName OCGs = PdfName.Get("OCGs");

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
