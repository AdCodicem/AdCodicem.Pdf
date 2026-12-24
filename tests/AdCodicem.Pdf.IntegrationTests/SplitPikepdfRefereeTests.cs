using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A form split by page, held to pikepdf: each part has the fields whose widgets its page holds, and no other.</summary>
[Collection(PythonRefereeCollection.Name)]
public class SplitPikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Split_parts_carry_only_their_own_fields()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string file = "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf";
        var pikepdf = new PikepdfReferee(referee);
        var (all, _) = await pikepdf.FieldsAsync(file);

        var parts = CorpusSplitTests.Split(output, file, PdfSplitStrategy.ByPageCount(1), "fields");
        parts.Should().HaveCountGreaterThan(1);
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var found = new List<(string Name, string Type, string? Value)>();

        foreach (var (part, path) in parts)
        {
            var (fields, warnings) = await pikepdf.FieldsAsync(path);
            warnings.Should().BeEmpty(part.Title);
            fields.Select(field => field.Name).Distinct().Should().BeEquivalentTo(OnPage(document.Pages[part.Pages[0]]), $"{part.Title} has the fields of its widgets, and no other");
            found.AddRange(fields);
        }

        found.Distinct().Should().BeEquivalentTo(all.Distinct(), "every field of the form is in some part, as it was");
    }

    /// <summary>The full name of each field with a widget among <paramref name="page"/>'s annotations.</summary>
    private static HashSet<string> OnPage(PdfPage page)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var annotation in (page.Dictionary.Get(PdfName.Annots) as PdfArray)?.Select(item => item.Resolve()).OfType<PdfDictionary>() ?? [])
        {
            if (annotation.GetName(PdfName.Get("Subtype"))?.Value != "Widget")
            {
                continue;
            }

            var name = string.Empty;

            for (var node = annotation; node is not null; node = node.GetDictionary(PdfName.Get("Parent")))
            {
                if (node.Get(PdfName.Get("T")) is PdfString partial)
                {
                    name = name.Length == 0 ? partial.ToText() : $"{partial.ToText()}.{name}";
                }
            }

            _ = names.Add(name);
        }

        return names;
    }
}
