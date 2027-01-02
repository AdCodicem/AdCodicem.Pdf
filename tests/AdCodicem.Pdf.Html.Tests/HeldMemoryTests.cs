using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Tests.Resources;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a render holds of a document once it is done with it, which is measured alone: the memory counted is the process's.</summary>
[Collection(nameof(HeldMemoryTests))]
[CollectionDefinition(nameof(HeldMemoryTests), DisableParallelization = true)]
public class HeldMemoryTests
{
    /// <summary>A section is held until its last page is written, which the start of the next says.</summary>
    private const string OnItsPage = "<p style='break-before: page'>";

    /// <summary>A section of the first takes twenty megabytes, by its elements; the names of the second take forty in all, each of another element.</summary>
    [Theory]
    [InlineData("<i></i>", 50_000, "")]
    [InlineData("b", 1_000_000, "<x{0}")]
    [InlineData("<i></i>", 50_000, "<b style='position: fixed'>a</b>")]
    [InlineData("<i></i>", 50_000, "<div class=fixed-after>")]
    public async Task A_section_is_let_go_before_the_next_is_read(string repeated, int count, string before)
    {
        List<long> held = [];

        IEnumerable<string> Sections()
        {
            for (var section = 0; section < 20; section++)
            {
                held.Add(GC.GetTotalMemory(forceFullCollection: true));
                yield return OnItsPage + string.Format(CultureInfo.InvariantCulture, before, section) + string.Concat(Enumerable.Repeat(repeated, count)) + ">a";
            }
        }

        await Rendered.Of(HtmlSource.FromSections("<title>a</title><style>.fixed-after::after { content: 'a'; position: fixed }</style>", Sections()));

        // The text of the last is the caller's own to let go of, and the parser keeps its buffers.
        (held[^1] - held[1]).Should().BeLessThan(10_000_000);
    }

    /// <summary>The margins keep the element, which any page after may ask for, and not what was around it.</summary>
    [Fact]
    public async Task An_element_that_runs_does_not_hold_the_section_it_was_in()
    {
        List<long> held = [];

        IEnumerable<string> Sections()
        {
            for (var section = 0; section < 20; section++)
            {
                held.Add(GC.GetTotalMemory(forceFullCollection: true));
                yield return string.Create(CultureInfo.InvariantCulture, $"<div><div style='position: running(n{section})'>G</div><div style='position: running(n{section})'>H</div>{OnItsPage}a{string.Concat(Enumerable.Repeat("<i></i>", 50_000))}</div>");
            }
        }

        await Rendered.Of(HtmlSource.FromSections("<title>a</title>", Sections()));

        // Of the twenty megabytes of each, the text stays, which its place is counted in.
        (held[^1] - held[1]).Should().BeLessThan(60_000_000);
    }

    /// <summary>What is read of a <c>style</c> attribute is kept for the sections that come after, and an image of each section's own is not.</summary>
    [Fact]
    public async Task The_attributes_of_a_section_are_let_go_however_long_they_are()
    {
        List<long> held = [];
        var image = new string('A', 500_000);

        IEnumerable<string> Sections()
        {
            for (var section = 0; section < 40; section++)
            {
                held.Add(GC.GetTotalMemory(forceFullCollection: true));
                yield return string.Create(CultureInfo.InvariantCulture, $"{OnItsPage}<p style='background-image: url(data:image/png;base64,{section}{image})'>a");
            }
        }

        await Rendered.Of(HtmlSource.FromSections("<title>a</title>", Sections()));

        (held[^1] - held[1]).Should().BeLessThan(20_000_000);
    }

    /// <summary>The document takes a hundred megabytes, by its elements.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_document_is_let_go_before_its_pages_are_written(bool inStream)
    {
        var html = string.Concat(Enumerable.Repeat("<i>a</i> ", 200_000));
        var bytes = Encoding.UTF8.GetBytes(html);
        HtmlSource source = inStream ? HtmlSource.FromStream(() => new MemoryStream(bytes)) : HtmlSource.FromText(html);
        var before = GC.GetTotalMemory(forceFullCollection: true);
        long held = 0;
        var progress = new Watch(report => held = held == 0 && report.Stage == PdfProgressStage.Writing ? GC.GetTotalMemory(forceFullCollection: true) : held);

        await new PdfRenderer().RenderAsync(source, Stream.Null, progress, TestContext.Current.CancellationToken);

        held.Should().BePositive();
        (held - before).Should().BeLessThan(30_000_000);
        GC.KeepAlive(html);
        GC.KeepAlive(bytes);
    }

    /// <summary>A stylesheet of seven million characters, which its rules are read from once: a text of fourteen megabytes, and seven of bytes, which are kept.</summary>
    [Fact]
    public async Task The_stylesheets_of_a_document_are_let_go_before_its_pages_are_written()
    {
        var before = GC.GetTotalMemory(forceFullCollection: true);
        using var folder = new TemplateFolder();
        WriteSheet();
        var renderer = new PdfRenderer(options => options.LoadResources(resources => resources.AllowFolder(folder.Allowed)));
        long held = 0;
        var progress = new Watch(report => held = held == 0 && report.Stage == PdfProgressStage.Writing ? GC.GetTotalMemory(forceFullCollection: true) : held);

        await renderer.RenderAsync(HtmlSource.FromText("<link rel=stylesheet href=site.css><p>a"), Stream.Null, progress, TestContext.Current.CancellationToken);

        held.Should().BePositive();
        (held - before).Should().BeLessThan(14_000_000);

        // On its own: the text would be held by the frame of the test, where the render goes all the way without a wait.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void WriteSheet() => folder.Write("templates/site.css", $"/*{new string('x', 7_000_000)}*/ p {{ top: 0 }}");
    }

    private sealed class Watch(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
