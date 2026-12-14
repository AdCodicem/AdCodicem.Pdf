using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's sixth slice held to pikepdf: after two forms are merged, qpdf's form helper lists every field of both, each with
/// the type and the value it had, under its own name or, for a field of the later form whose name an earlier one holds,
/// under the name the merge gave it.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class FormMergeRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Pikepdf_lists_every_field_of_the_two_cerfa_forms_merged()
    {
        await AssertMergedFieldsAsync(
            "vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
            "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf",
            new(StringComparer.Ordinal) { ["Nom"] = "Nom_3", ["Prénom"] = "Prénom_3", ["Code postal"] = "Code postal_3", ["Commune"] = "Commune_3" });
    }

    [Fact]
    public async Task Pikepdf_lists_both_values_of_two_fillings_merged()
    {
        await AssertMergedFieldsAsync(
            "documents/form/pyhanko-subscription-form-filled-dupont.pdf",
            "documents/form/pyhanko-subscription-form-filled-martin.pdf",
            new(StringComparer.Ordinal) { ["nom"] = "nom_2", ["prenom"] = "prenom_2", ["societe"] = "societe_2", ["courriel"] = "courriel_2", ["newsletter"] = "newsletter_2" });
    }

    /// <summary>
    /// Merges two corpus documents, every page of each, and holds the fields pikepdf lists in the output to those it lists in
    /// the two, the later's top fields named <paramref name="renamed"/> renamed so, with their fields below them.
    /// </summary>
    private async Task AssertMergedFieldsAsync(string firstFile, string secondFile, Dictionary<string, string> renamed)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var merged = output.PathOf($"form-merge-{Path.GetFileNameWithoutExtension(firstFile)}.pdf");

        using (var first = new PdfReader().Open(Corpus.PathOf(firstFile), cancellationToken: token))
        using (var second = new PdfReader().Open(Corpus.PathOf(secondFile), cancellationToken: token))
        using (var stream = File.Create(merged))
        {
            _ = PageAssemblyWriter.Write(
                [new(first, [.. Enumerable.Range(0, first.Pages.Count)]), new(second, [.. Enumerable.Range(0, second.Pages.Count)])],
                stream, null, default);
        }

        var (before, beforeWarnings) = await _pikepdf.FieldsAsync(firstFile);
        var (later, laterWarnings) = await _pikepdf.FieldsAsync(secondFile);
        var (after, afterWarnings) = await _pikepdf.FieldsAsync(merged);

        beforeWarnings.Concat(laterWarnings).Should().BeEmpty("the forms merged are sound");
        afterWarnings.Should().BeEmpty("qpdf reads the merged form without a repair");
        var expected = before.Concat(later.Select(field => field with { Name = Renamed(field.Name, renamed) })).ToList();
        after.Should().BeEquivalentTo(expected, "every field keeps its type and its value, under a name of its own");
        after.Select(field => field.Name).Distinct(StringComparer.Ordinal).Count()
            .Should().Be(before.Concat(later).Select(field => field.Name).Distinct(StringComparer.Ordinal).Count() + renamed.Count);
    }

    /// <summary>The fully qualified name <paramref name="name"/> takes once the top fields named in the table are renamed.</summary>
    private static string Renamed(string name, Dictionary<string, string> renamed)
    {
        var period = name.IndexOf('.', StringComparison.Ordinal);
        var top = period < 0 ? name : name[..period];
        return renamed.TryGetValue(top, out var given) ? given + name[top.Length..] : name;
    }
}
