using System.Text;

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
        read.Should().Be(101, "fifty lines go on a page");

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
}
