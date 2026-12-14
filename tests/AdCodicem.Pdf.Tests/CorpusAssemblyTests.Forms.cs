using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M06's acceptance of the merge of interactive forms (slice 6), on the corpus.</summary>
/// <remarks>
/// What pikepdf says of the merged Cerfa forms — every field, its name, its type and its value — is the integration suite's
/// <c>FormMergeRefereeTests</c>.
/// </remarks>
public sealed partial class CorpusAssemblyTests
{
    private const string Cerfa13983 = "vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf";
    private const string Cerfa12156 = "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf";
    private const string FilledDupont = "documents/form/pyhanko-subscription-form-filled-dupont.pdf";
    private const string FilledMartin = "documents/form/pyhanko-subscription-form-filled-martin.pdf";

    [Fact]
    public void Colliding_form_fields_are_renamed_not_joined()
    {
        var (merged, result) = MergeForms(Cerfa13983, Cerfa12156);

        using (merged)
        {
            var names = FormFieldNames.Of(merged);
            var expected = Corpus.Get(Cerfa13983).Expect.FormFields!.Length + Corpus.Get(Cerfa12156).Expect.FormFields!.Length;
            names.Should().OnlyHaveUniqueItems().And.HaveCount(expected, "every field of either form keeps a name of its own");
            names.Should().Contain(["Nom", "Nom_3", "Prénom", "Prénom_3", "Code postal", "Code postal_3", "Commune", "Commune_3"]);

            var renamed = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.FieldRenamed).ToList();
            renamed.Should().HaveCount(4).And.OnlyContain(entry => entry.Part == 1, "the later form's fields give way");
            result.Report.Count(PdfOperationCode.FieldJoined).Should().Be(0);

            var form = merged.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!;
            var fonts = form.GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!;
            fonts.Keys.Select(key => key.Value).Should().BeEquivalentTo(["Arial", "ZaDb", "Helv", "HeBo"], "the two forms' /Helv are one font, shared");
            form.GetArray(PdfName.Get("CO"))!.Count.Should().Be(CalculationOrder(Cerfa12156), "the one calculation order is carried whole");
        }
    }

    [Fact]
    public void Merging_two_fillings_of_one_form_keeps_both_values()
    {
        var (merged, result) = MergeForms(FilledDupont, FilledMartin);

        using (merged)
        {
            var values = FieldValues(merged);
            values.Should().Equal(new Dictionary<string, string?>
            {
                ["nom"] = "Dupont",
                ["prenom"] = "Claire",
                ["societe"] = "Atelier Dupont",
                ["courriel"] = "claire.dupont@example.org",
                ["newsletter"] = "Yes",
                ["nom_2"] = "Martin",
                ["prenom_2"] = "Louis",
                ["societe_2"] = "Martin et Fils",
                ["courriel_2"] = "louis.martin@example.net",
                ["newsletter_2"] = "Off",
            });
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(5);
        }
    }

    private static (PdfDocument Merged, PdfSaveResult Result) MergeForms(string firstFile, string secondFile)
    {
        using var first = new PdfReader().Open(Corpus.PathOf(firstFile));
        using var second = new PdfReader().Open(Corpus.PathOf(secondFile));
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(first, AllPages(first)), new(second, AllPages(second))], output, null, default);
        return (new PdfReader().Open(output.ToArray()), result);
    }

    private static int[] AllPages(PdfDocument document) => [.. Enumerable.Range(0, document.Pages.Count)];

    private static int CalculationOrder(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        return document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("CO"))!.Count;
    }

    /// <summary>The value of each top field, by partial name: a string's text, a name's value.</summary>
    private static Dictionary<string, string?> FieldValues(PdfDocument document)
    {
        var fields = document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!;
        var values = new Dictionary<string, string?>();

        for (var i = 0; i < fields.Count; i++)
        {
            var field = (PdfDictionary)fields.Resolved(i);
            values[field.GetText(PdfName.Get("T"))!] = field.Get(PdfName.Get("V")) switch
            {
                PdfString text => text.ToText(),
                PdfName name => name.Value,
                _ => null,
            };
        }

        return values;
    }
}
