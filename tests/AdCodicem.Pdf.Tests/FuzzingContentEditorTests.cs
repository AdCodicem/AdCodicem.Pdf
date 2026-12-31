using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The content editor's targets of the mutation campaign (<see cref="FuzzingTests"/>): the corpus's page content, sections put
/// into it and then damaged, is edited the same way twice, paints what it did, and has nothing left to take out; and a font whose
/// character map or dictionary is damaged moves text by a number.
/// </summary>
public sealed class FuzzingContentEditorTests
{
    /// <summary>How long the content of a page used as a seed may be: a mutation of a long one falls where another did.</summary>
    private const int LongestSeed = 20_000;

    public static TheoryData<string> Documents => FuzzingTests.SeedDocuments;

    [Theory]
    [MemberData(nameof(Documents))]
    public void Mutated_content_with_sections_is_edited_the_same_way_twice_and_paints_as_it_did(string file)
    {
        using var document = new PdfReader(FuzzingTests.ReaderOptions with { ThrowOnEncrypted = false }).Open(Corpus.Read(file));
        var pages = CorpusContentEditorTests.ContentsOf(document, LongestSeed).Take(1).ToList();
        Assert.SkipWhen(pages.Count == 0, "its first pages have no content, or too much");
        var (content, resources) = pages[0];

        for (var seed = 0; seed < FuzzingTests.Iterations; seed++)
        {
            var mutated = FuzzingTests.Mutate(CorpusContentEditorTests.WithSections(content, seed), seed);

            FuzzingTests.Survives(
                () =>
                {
                    var edited = EditedContent.Edit(mutated, resources: resources);
                    Holds(EditedContent.Difference(mutated, edited, resources));

                    if (edited is PdfContentEdited.Rewritten first)
                    {
                        var second = EditedContent.Edit(mutated, resources: resources);
                        Holds(second is PdfContentEdited.Rewritten again && again.Patch.Apply(mutated).Span.SequenceEqual(first.Patch.Apply(mutated).Span) ? null : "it is edited once and not the next time");
                    }
                },
                mutated,
                $"the content of {file.Replace('/', '-')}, seed {seed}",
                allowTypedExceptions: false);
        }
    }

    [Fact]
    public void A_font_with_a_mutated_map_or_dictionary_moves_text_by_a_number()
    {
        var map = Encoding.ASCII.GetBytes(
            "/CIDInit /ProcSet findresource begin begincmap /WMode 1 def /Other usecmap 2 begincodespacerange <00> <7F> <8140> <9FFC> endcodespacerange\n"
            + "2 begincidrange <20> <7e> 1 <8140> <817e> 633 endcidrange 1 begincidchar <8180> 700 endcidchar endcmap");
        var fonts = Encoding.ASCII.GetBytes(
            "[<< /Type /Font /Subtype /Type0 /Encoding /Identity-V /DescendantFonts [<< /DW 1000 /W [1 [500 600] 10 20 700] /DW2 [880 -1000] /W2 [1 [-500 250 880] 10 20 -900 250 880] >>] >>\n"
            + "<< /Subtype /Type1 /BaseFont /Helvetica /Encoding << /BaseEncoding /WinAnsiEncoding /Differences [65 /B /C 97 /eacute] >> /FirstChar 32 /Widths [278 500] /FontDescriptor << /MissingWidth 300 >> >>\n"
            + "<< /Subtype /Type3 /FontMatrix [0.001 0 0 0.001 0 0] /FirstChar 65 /Widths [500 600] >>]");
        var composite = ((PdfDictionary)new PdfObjectParser("<< /Subtype /Type0 /DescendantFonts [<< /DW 500 >>] >>"u8.ToArray()).ParseObject()).Clone();
        var shown = "\0\u0001AB \u0081\u0041\u00FF"u8.ToArray();

        for (var seed = 0; seed < FuzzingTests.Iterations * 40; seed++)
        {
            var mutatedMap = FuzzingTests.Mutate(map, seed);
            var mutatedFonts = FuzzingTests.Mutate(fonts, seed);

            FuzzingTests.Survives(
                () =>
                {
                    composite.Set(PdfName.Get("Encoding"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(mutatedMap)));
                    Moves(composite, shown);
                },
                mutatedMap,
                $"a character map, seed {seed}",
                allowTypedExceptions: false);

            FuzzingTests.Survives(
                () =>
                {
                    if (new PdfObjectParser(mutatedFonts).ParseObject() is PdfArray all)
                    {
                        foreach (var font in all)
                        {
                            Moves(font as PdfDictionary ?? new PdfDictionary(), shown);
                        }
                    }
                },
                mutatedFonts,
                $"a font, seed {seed}",
                allowTypedExceptions: false);
        }
    }

    private static void Moves(PdfDictionary font, byte[] shown)
    {
        var advance = ShownFont.Of(font).Measure(shown);
        Holds(double.IsFinite(advance.Glyphs) && advance.Characters <= shown.Length && advance.Spaces <= advance.Characters ? null : $"it moves by {advance}");
    }

    private static void Holds(string? wrong)
    {
        if (wrong is not null)
        {
            throw new InvalidOperationException(wrong);
        }
    }
}
