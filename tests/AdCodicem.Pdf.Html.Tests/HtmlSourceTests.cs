using System.Text;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a document is read from, and in which encoding.</summary>
public sealed class HtmlSourceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("adcodicem-html").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_file_is_read_in_the_encoding_it_says()
    {
        var path = Path.Combine(_folder, "invoice.html");
        await File.WriteAllBytesAsync(path, [.. "<meta charset=windows-1252><p>"u8, 0xC9, (byte)'t', 0xE9, (byte)' ', 0x80], TestContext.Current.CancellationToken);

        var rendered = await Rendered.Of(HtmlSource.FromFile(path));

        rendered.Lines().Should().Equal("Été €");
    }

    [Fact]
    public async Task A_file_that_is_not_there_fails_the_render()
    {
        var rendering = async () => await Rendered.Of(HtmlSource.FromFile(Path.Combine(_folder, "none.html")));

        await rendering.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    public async Task A_stream_is_opened_once_for_a_pass_and_disposed()
    {
        var opened = new List<MemoryStream>();

        var rendered = await Rendered.Of(HtmlSource.FromStream(() =>
        {
            opened.Add(new MemoryStream("<meta charset=utf-8><p>Été"u8.ToArray()));
            return opened[^1];
        }));

        rendered.Lines().Should().Equal("Été");
        opened.Should().ContainSingle().Which.CanRead.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_encoding_a_caller_names_wins_over_the_one_a_document_says_but_for_a_byte_order_mark(bool marked)
    {
        byte[] html = [.. marked ? Encoding.UTF8.Preamble : [], .. marked ? "<meta charset=utf-8>Été"u8 : Encoding.Latin1.GetBytes("<meta charset=utf-8>Été")];

        var rendered = await Rendered.Of(HtmlSource.FromStream(() => new MemoryStream(html), Encoding.Latin1));

        rendered.Lines().Should().Equal("Été");
    }

    /// <summary>Opening what is far away holds no thread, and ends with the render.</summary>
    [Fact]
    public async Task A_render_is_canceled_while_its_source_opens()
    {
        using var cancellation = new CancellationTokenSource();
        var source = HtmlSource.FromStream(async token =>
        {
            await cancellation.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return new MemoryStream();
        });
        using var output = new MemoryStream();

        var rendering = async () => await new PdfRenderer().RenderAsync(source, output, cancellationToken: cancellation.Token);

        await rendering.Should().ThrowAsync<OperationCanceledException>();
        output.Length.Should().Be(0);
    }

    [Fact]
    public async Task A_source_whose_opening_is_awaited_is_read_and_closed()
    {
        var stream = new MemoryStream("<p>a"u8.ToArray());

        var rendered = await Rendered.Of(HtmlSource.FromStream(async token =>
        {
            await Task.Yield();
            token.CanBeCanceled.Should().BeTrue();
            return stream;
        }));

        rendered.Lines().Should().Equal("a");
        stream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task A_source_that_gives_no_opening_gives_no_stream() =>
        await FluentActions.Awaiting(() => Rendered.Of(HtmlSource.FromStream(Task<Stream> (CancellationToken _) => null!))).Should().ThrowAsync<InvalidOperationException>().WithMessage("*gave no stream*");

    [Fact]
    public async Task A_function_that_gives_no_stream_fails_the_render()
    {
        var rendering = async () => await Rendered.Of(HtmlSource.FromStream(() => null!));

        await rendering.Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Sections_are_read_one_after_the_other_each_from_a_line_of_its_own()
    {
        var read = new List<int>();

        var rendered = await Rendered.Of(HtmlSource.FromSections("<html lang=fr><title>Ledger</title><body class=ledger>", Sections()));

        rendered.Lines().Should().Equal("1", "a", "2", "3");

        IEnumerable<string> Sections()
        {
            read.Add(1);
            yield return "1<p>a</p>";
            read.Add(2);
            yield return "<b>2</b>";
            yield return "3";
        }
    }

    [Fact]
    public async Task Sections_past_the_last_page_are_not_read()
    {
        var read = 0;

        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, Endless()), options => options.Limit(limits => limits.CapPages(2)));

        rendered.Result.PageCount.Should().Be(2);
        read.Should().BeInRange(57, 64, "twenty-eight paragraphs go on a page, and no more are read ahead than it has");

        IEnumerable<string> Endless()
        {
            while (true)
            {
                read++;
                yield return "<p>a</p>";
            }
        }
    }

    [Fact]
    public async Task A_place_in_a_section_names_it()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections("<script>1</script>", ["<p>a", "<p>b\n<script>2</script>"]));

        rendered.Result.Report.Findings.Select(finding => $"{finding.Location}").Should().Equal("head:1:1", "section 2:2:1");
    }

    [Fact]
    public async Task A_section_that_is_null_fails_the_render()
    {
        var rendering = async () => await Rendered.Of(HtmlSource.FromSections(string.Empty, ["a", null!]));

        (await rendering.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("Section 2 *");
    }

    [Fact]
    public async Task A_section_is_in_the_body_of_the_document_its_head_starts()
    {
        var reader = new DocumentReader(new LimitGuard(PdfRenderOptions.Default, new RenderFindings(1)));
        var source = HtmlSource.FromSections("<!doctype html><html lang=fr class=dark><body class=print dir=rtl>", ToAsync(["<p>a</p>", "<html class=own><body id=b><p>c</p>"]));
        List<string> found = [];

        await foreach (var part in reader.ReadAsync(source, TestContext.Current.CancellationToken))
        {
            var body = part.Nodes[0].ParentElement;
            found.Add($"{body?.ParentElement?.GetAttribute("lang")} {body?.ParentElement?.ClassName} {body?.ClassName} {body?.Id} {body?.GetAttribute("dir")}");
        }

        found.Skip(1).Should().Equal("fr dark print  rtl", "fr dark print b rtl");
    }

    /// <summary>The parser takes names no script may give: what is left of a template in a tag, or a quote too many.</summary>
    [Fact]
    public async Task The_attributes_of_a_head_may_have_any_name_and_value_the_parser_takes()
    {
        var reader = new DocumentReader(new LimitGuard(PdfRenderOptions.Default, new RenderFindings(1)));
        var source = HtmlSource.FromSections("<html xmlns:v=urn:x {{y}}><body class=\"a\"\" 1x=2 =z=3 title='&#13;&amp;lt;\"'>", ToAsync(["<p>a</p>"]));
        List<string> found = [];

        await foreach (var part in reader.ReadAsync(source, TestContext.Current.CancellationToken))
        {
            var body = part.Nodes.FirstOrDefault()?.ParentElement;

            if (body is null)
            {
                continue;
            }

            found.Add(string.Join(' ', body.ParentElement!.Attributes.Concat(body.Attributes).Select(attribute => $"{attribute.Name}={attribute.Value}")));
        }

        found[^1].Should().Be("xmlns:v=urn:x {{y}}= class=a \"= 1x=2 =z=3 title=\r&lt;\"");
    }

    private static async IAsyncEnumerable<string> ToAsync(string[] sections)
    {
        foreach (var section in sections)
        {
            await Task.Yield();
            yield return section;
        }
    }
}
