using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What reading and removing layers keeps in memory, and the time it takes. In the timing collection, which runs alone: the heap of the process, and time, are measured.</summary>
[Collection(TimingCollection.Name)]
public sealed class LayerMemoryTests
{
    [Theory]
    [InlineData("<< >>")]
    [InlineData("<< /Order [5 0 R] /RBGroups [5 0 R] /Locked 5 0 R /BaseState /OFF >>")]
    public void Going_through_thousands_of_configurations_keeps_the_lists_of_few(string configuration)
    {
        const int Count = 2000;
        using var document = Open(
            $"/OCGs 5 0 R /D << /Order 5 0 R /RBGroups [5 0 R] >> /Configs [{string.Concat(Enumerable.Repeat(configuration, Count))}]",
            [(5, $"[{string.Concat(Enumerable.Range(1000, Count).Select(static number => $"{number} 0 R "))}]"), .. Enumerable.Range(1000, Count).Select(static number => (number, "<< >>"))]);
        var configurations = document.Layers.Configurations;
        configurations.Should().HaveCount(Count);
        var before = GC.GetTotalMemory(forceFullCollection: true);

        foreach (var each in configurations)
        {
            each.Panel.Should().HaveCount(Count);
            each.RadioGroups.Should().ContainSingle();
            _ = (each.Shown.Count, each.Locked.Count, document.Layers.VisibilityFor(PdfLayerEvent.View, each));
        }

        // Every list of each configuration was kept: over 100 MB.
        (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(64 * 1024 * 1024);
        configurations[7].Shown.Should().BeSameAs(configurations[7].Shown, "the last asked for is kept");
        document.Diagnostics.Count(static each => each.Code == PdfDiagnosticCode.LayerRadioGroupConflict).Should().BeLessThanOrEqualTo(Count + 1, "a conflict is said once");
        GC.KeepAlive(document);
    }

    /// <summary>A fax whose every code ends a line and is white space is read once, and not again at each.</summary>
    [Fact]
    public void A_fax_of_nothing_but_ends_of_lines_is_read_once()
    {
        // Read again to its end at each, this took 40 s.
        var data = string.Concat(Enumerable.Repeat(" \0", 300_000));
        var content = $"/OC /R BDC BI /W 9 /H 9 /F /CCF ID {data}A EI EMC";
        using var document = Open(
            "/OCGs [10 0 R] /D << >>",
            (3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << /R 10 0 R >> >> >>"),
            (6, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"),
            (10, "<< /Type /OCG /Name (A) >>"));

        var started = ThreadCpuTime.Used;
        document.Layers.Remove(document.Layers.First());

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>The layers a content that cannot be read has stay, each written again: the others are not read for each.</summary>
    [Fact]
    public void Layers_left_behind_cost_the_layers_not_their_square()
    {
        // Read again for each, half as many took over 30 s.
        const int Count = 16_000;
        const string Content = "/OC /L100 BDC BI /W 2 /H 2 ID abcdef EMC EI EMC";
        using var document = Open(
            $"/OCGs [{Each(static number => $"{number} 0 R ")}] /D << /BaseState /OFF >>",
            [
                (3, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Properties << {Each(static number => $"/L{number} {number} 0 R ")} >> >> >>"),
                (6, $"<< /Length {Content.Length} >>\nstream\n{Content}\nendstream"),
                .. Enumerable.Range(100, Count).Select(static number => (number, $"<< /Type /OCG /Name (L{number}) >>")),
            ]);

        var started = ThreadCpuTime.Used;
        document.Layers.Flatten(PdfLayerEvent.View);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(10));
        document.Layers.Should().HaveCount(Count);

        static string Each(Func<int, string> written) => string.Concat(Enumerable.Range(100, Count).Select(written));
    }

    /// <summary>The actions that follow one, half of them taken out, are listed again once.</summary>
    [Fact]
    public void Actions_taken_out_among_many_cost_the_actions_not_their_square()
    {
        // Moved again at each one taken out, half as many took over 6 s.
        const int Count = 400_000;
        using var document = Open(
            "/OCGs [10 0 R] /D << >>",
            [
                (10, "<< /Type /OCG /Name (A) >>"),
                (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /AA << /O << /S /Named /N /NextPage /Next 70 0 R >> >> >>"),
                (70, $"[{string.Concat(Enumerable.Repeat("71 0 R ", Count))}{string.Concat(Enumerable.Repeat("72 0 R ", Count))}]"),
                (71, "<< /S /SetOCGState /State [/ON 10 0 R] >>"),
                (72, "<< /S /URI /URI (x) >>"),
            ]);

        var started = ThreadCpuTime.Used;
        document.Layers.Remove(document.Layers.First());

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
        document.GetObject(new PdfObjectId(70)).Should().BeOfType<PdfArray>().Which.Should().HaveCount(Count);
    }

    /// <summary>An action that thousands of annotations name is judged once.</summary>
    [Fact]
    public void An_action_many_annotations_name_is_judged_once()
    {
        // Judged again at each, its list was copied as many times: over 1 GB.
        const int Count = 10_000;
        using var document = Open(
            "/OCGs [10 0 R 11 0 R] /D << >>",
            [
                (10, "<< /Type /OCG /Name (A) >>"),
                (11, "<< /Type /OCG /Name (B) >>"),
                (3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Link /A 70 0 R >> ", Count))}] >>"),
                (70, $"<< /S /SetOCGState /State [/ON 11 0 R {string.Concat(Enumerable.Repeat("10 0 R ", 2 * Count))}] >>"),
            ]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        document.Layers.Remove(document.Layers.First());

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(256 * 1024 * 1024);
        document.GetObject(new PdfObjectId(70)).Should().BeOfType<PdfDictionary>().Which.GetArray(PdfName.Get("State")).Should().HaveCount(2);
    }
}
