using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What is held of where links lead, measured alone: a measure of the whole process, bounded from above.</summary>
[Collection(TimingCollection.Name)]
public sealed class LinkMemoryTests
{
    [Fact]
    public void Past_the_limit_what_a_link_left_out_had_read_is_let_go()
    {
        const int Links = 10_000;
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [<< /Subtype /Link /A << /S /URI /URI (x:{new string('b', 40_000)}) >> >> {string.Join(' ', Enumerable.Range(0, Links).Select(i => $"<< /Subtype /Link /A << /S /GoToR /F {1_000 + i} 0 R /D 101 0 R >> >>"))}]"],
            more: file =>
            {
                _ = file.WithObject(101, $"[({new string('d', 3_000)})]");

                for (var i = 0; i < Links; i++)
                {
                    _ = file.WithObject(1_000 + i, $"({i:D5}{new string('f', 3_000)})");
                }
            }));
        var before = GC.GetTotalMemory(forceFullCollection: true);

        document.Annotations.Cast<PdfLinkAnnotation>().Count(link => link.Target is null).Should().Be(Links);

        (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(35_000_000, "the names of the files of all these links take 60 MB");
    }

    [Fact]
    public void The_addresses_links_lead_to_are_let_go()
    {
        const int Links = 20_000;
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = 30_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [{string.Join(' ', Enumerable.Range(0, Links).Select(i => $"<< /Subtype /Link /A << /S /URI /URI {1_000 + i} 0 R >> >>"))}]"],
            more: file =>
            {
                for (var i = 0; i < Links; i++)
                {
                    _ = file.WithObject(1_000 + i, $"(x:{i:D5}{new string('f', 1_900)})");
                }
            }));
        var before = GC.GetTotalMemory(forceFullCollection: true);

        document.Annotations.Cast<PdfLinkAnnotation>().Count(link => link.Target is PdfUriTarget).Should().Be(Links);

        (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(60_000_000, "the addresses of all these links take 76 MB, beside the objects the reader keeps");
    }
}
