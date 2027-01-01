using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M11's eleventh slice on the corpus: sections put into real pages' content are taken out of it, and what is left paints as it did.</summary>
public class CorpusContentEditorTests
{
    /// <summary>How many pages of a document are edited, and how long the content of one may be: a producer writes all its pages alike.</summary>
    private const int Pages = 3;

    private const int LongestContent = 200_000;

    public static TheoryData<string> Documents => new(Corpus.PathsWhere(document => !document.Expect.Encrypted));

    [Theory]
    [MemberData(nameof(Documents))]
    public void What_is_left_of_a_real_page_s_content_paints_as_it_did(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file)) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var (number, sections, rewritten) = (0, 0, 0);

        foreach (var (content, resources) in ContentsOf(document))
        {
            number++;

            for (var seed = 0; seed < 4; seed++)
            {
                var sectioned = WithSections(content, seed);
                var edited = EditedContent.Edit(sectioned, resources: resources);
                sections += sectioned.AsSpan().IndexOf("\n/OC /R BDC\n"u8) >= 0 ? 1 : 0;
                rewritten += edited is PdfContentEdited.Rewritten ? 1 : 0;
                EditedContent.Difference(sectioned, edited, resources).Should().BeNull($"page {number}, sections {seed}");
            }
        }

        // What is left as it is, or not understood, is compared with nothing.
        rewritten.Should().BeGreaterThanOrEqualTo(sections - (sections / 4), $"{sections} of the contents edited have a section to take out");
    }

    /// <summary>Gives the content of the first pages, and the resources it names.</summary>
    internal static IEnumerable<(byte[] Content, PdfDictionary Resources)> ContentsOf(PdfDocument document, int longest = LongestContent)
    {
        foreach (var page in document.Pages.Take(Pages))
        {
            if (page.Dictionary.Get(PdfName.Contents) is not { } contents)
            {
                continue;
            }

            var content = PdfContentSequence.Join(contents, document.Reader.Guard, document.Reader, new PdfDiagnostics());

            if (content.Length > 0 && content.Length <= longest)
            {
                yield return (content.ToArray(), page.Resources ?? new PdfDictionary());
            }
        }
    }

    /// <summary>Puts sections taken out, emptied of their wrapper, renamed and kept around some of the operations of <paramref name="content"/>.</summary>
    internal static byte[] WithSections(byte[] content, int seed)
    {
        var random = new Random(seed);
        var starts = new List<int>();

        using (var reader = new PdfContentReader(content, new PdfDiagnostics()))
        {
            while (reader.Read())
            {
                starts.Add(reader.End);
            }
        }

        var result = new MemoryStream();
        var (from, open) = (0, 0);

        for (var i = 0; i < starts.Count; i++)
        {
            result.Write(content.AsSpan(from, starts[i] - from));
            from = starts[i];

            // About ten sections a page, a few operations to a tenth of the page long.
            if (random.Next(starts.Count) < 10)
            {
                result.Write(Encoding.ASCII.GetBytes($"\n/OC /{(random.Next(4) switch { 0 => "U", 1 => "N", _ => "R" })} BDC\n"));
                open++;
            }
            else if (open > 0 && random.Next(Math.Max(8, starts.Count / 20)) == 0)
            {
                result.Write("\nEMC\n"u8);
                open--;
            }
        }

        result.Write(content.AsSpan(from));
        return result.ToArray();
    }
}
