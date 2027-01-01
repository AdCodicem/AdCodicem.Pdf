using System.Text;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Mutates the sources of the corpus: whatever becomes of them, each is rendered, without an exception, within what the guards allow.</summary>
public class FuzzingHtmlTests
{
    /// <summary>The characters or bytes read of each document, or of each of its sections.</summary>
    private const int MostRead = 200_000;

    private static readonly byte[][] Breaks = [.. new[]
    {
        "<", ">", "</", "/", "=", "\"", "'", "&", "&#x110000;", "&#0;", "&notit;", "\0", "\r", "\uFEFF", "\uD7FF", "<!", "<!--", "-->", "--!>", "<?", "<![CDATA[", "]]>", "<!DOCTYPE html>",
        "<b>", "<i a=b c=d>", "</b>", "<a href=x>", "<nobr>", "<p>", "</p>", "<div>", "<li>", "<dd>", "<h1>", "</h2>", "<br>", "</br>", "<hr>", "<pre>\n", "<table>", "<tr>", "<td>", "</table>", "<caption>", "<col>",
        "<select>", "<option>", "<button>", "<input type=hidden>", "<form>", "<textarea>", "<template>", "</template>", "<svg>", "<math>", "<mi>", "<foreignObject>", "<annotation-xml encoding=text/html>", "<desc>",
        "<style>", "<script>", "<title>", "<noscript>", "<noframes>", "<plaintext>", "<xmp>", "<iframe srcdoc='<p>a'>", "<frameset>", "<frame src=a>", "<object data=a>", "<image>", "<ruby>", "<rt>",
        "<html a=b>", "<head>", "<body c=d>", "</body>", "</html>", "<base href=a@b>", "<meta charset=utf-16>", "<meta charset=iso-2022-jp>", "<a href='java\nscript:x'>", " onclick=x", " style='", " hidden",
    }.Select(Encoding.UTF8.GetBytes)];

    public static TheoryData<string> Sources =>
        [.. Directory.EnumerateFiles(Root, "*.html").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal), Path.Combine("third-party", "tailwindcss", "invoice.html")];

    private static string Root => Path.Combine(Corpus.Root, "sources");

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Fuzzed_documents_are_rendered_within_the_guards(string source)
    {
        // Low enough for a mutant to reach each of them.
        var renderer = new PdfRenderer(options => options.Limit(limits => limits.CapNodes(5_000).CapBoxDepth(40).CapPages(5).CapDocumentLength(MostRead)));
        var original = await File.ReadAllBytesAsync(Path.Combine(Root, source), TestContext.Current.CancellationToken);

        foreach (var seed in Campaign.Seeds)
        {
            var mutant = Mutation.Of(original, Breaks, new Random(seed), repeats: true);
            var text = Encoding.UTF8.GetString(mutant);

            foreach (var (document, form, length) in new (HtmlSource, string, int)[]
            {
                (HtmlSource.FromStream(() => new MemoryStream(mutant)), "a stream", Math.Min(mutant.Length, MostRead)),
                (HtmlSource.FromSections(text, [text]), "sections", 2 * Math.Min(text.Length, MostRead)),
            })
            {
                await RenderAsync(renderer, document, length, $"{source} with seed {seed}, as {form}");
            }
        }
    }

    private static async Task RenderAsync(PdfRenderer renderer, HtmlSource document, int length, string mutant)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var used = ThreadCpuTime.Used;
        var render = renderer.RenderAsync(document, Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        // What is counted is this thread's.
        render.IsCompleted.Should().BeTrue("{0} waits for nothing", mutant);

        try
        {
            (await render).PageCount.Should().BeInRange(1, 5, "of {0}", mutant);
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.IAssertionException)
        {
            throw new InvalidOperationException($"{mutant} threw.", exception);
        }

        // A line of words of one letter takes 2 KB for each character until M12.2 lays lines out; what must not be is more than in proportion.
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan((32L << 20) + (4_096L * length), "of {0}", mutant);
        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5), "of {0}", mutant);
    }
}
