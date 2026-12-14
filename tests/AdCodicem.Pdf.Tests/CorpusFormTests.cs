using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's sixth slice on the corpus: the fields of every committed form, named as the merge of forms names them, are the
/// fields qpdf lists through pikepdf, as the manifest records them (<c>expect.formFields</c>).
/// </summary>
public class CorpusFormTests
{
    /// <summary>The documents whose fields the manifest records.</summary>
    public static TheoryData<string> Forms => [.. Corpus.PathsWhere(document => document.Expect.FormFields is { Length: > 0 })];

    [Theory]
    [MemberData(nameof(Forms))]
    public void A_form_names_the_fields_the_referee_names(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.Encrypted, $"{entry.Name}: its field names are encrypted strings, which the reader decrypts from M16.");
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_form_names_the_fields_the_referee_names)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));

        var names = FormFieldTree.Of(document)!.QualifiedNames();

        names.Should().BeEquivalentTo(entry.Expect.FormFields!, $"{entry.Name}: pikepdf lists these fields");
    }
}
