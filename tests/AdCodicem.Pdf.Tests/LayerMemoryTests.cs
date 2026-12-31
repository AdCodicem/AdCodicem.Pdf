using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Layers;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What reading layers keeps in memory. In the timing collection, which runs alone: the heap of the process is measured.</summary>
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
}
