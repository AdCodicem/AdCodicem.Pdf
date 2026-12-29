using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's twelfth slice: a page written as a form XObject, whose content stands alone and which shows the page upright at the origin.</summary>
public class PageFormTests
{
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfName Group = PdfName.Get("Group");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");

    [Fact]
    public void A_single_stream_keeps_the_bytes_the_file_encodes_it_with()
    {
        var encoded = Deflated("q 1 0 0 rg 0 0 10 10 re f Q");

        var written = Write(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode /DL 27", encoded), "/Contents 10 0 R");

        written.Form.Data.GetBytes().ToArray().Should().Equal(encoded);
        written.Form.Dictionary.Get(PdfName.Filter).Should().Be(PdfName.FlateDecode);
        written.Form.Dictionary.Get(PdfName.Get("DL")).Should().Be(PdfInteger.Create(27));
        written.Form.Dictionary.Get(PdfName.Type).Should().Be(PdfName.XObject);
        written.Form.Dictionary.Get(PdfName.Subtype).Should().Be(PdfName.Get("Form"));
        written.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Contents [10 0 R]")]
    [InlineData("/Contents [null 10 0 R 99 0 R 4 (a)]")]
    [InlineData("/Contents 11 0 R")]
    public void An_array_of_one_stream_keeps_its_bytes_too(string contents)
    {
        var encoded = Deflated("q Q");

        var written = Write(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", encoded).WithObject(11, "[10 0 R]"), contents);

        written.Form.Data.GetBytes().ToArray().Should().Equal(encoded);
        written.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Several_streams_are_joined_compressed_once_and_reported()
    {
        var written = Write(
            new TestPdfBuilder().Stream(10, "", "q 1 0 0 1 72").Stream(11, "/Filter /FlateDecode", Deflated("720 cm")).Stream(12, "", "Q"),
            "/Contents [10 0 R 11 0 R 12 0 R]");

        written.Content.Should().Be("q 1 0 0 1 72\n720 cm\nQ\n\n");
        written.Form.Dictionary.Get(PdfName.Filter).Should().Be(PdfName.FlateDecode);
        written.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.ContentsJoined && entry.PageIndex == PdfPageIndex.Create(0) && entry.Part == 3);
    }

    [Theory]
    [InlineData("0 0 9 9 re f Q Q", "q\nq\n0 0 9 9 re f Q Q\n", PdfOperationCodes.ContentBalanced)]
    [InlineData("q q 0 0 9 9 re f", "q q 0 0 9 9 re f\nQ\nQ\n", PdfOperationCodes.ContentBalanced)]
    [InlineData("Q q", "q\nQ q\nQ\n", PdfOperationCodes.ContentBalanced)]
    [InlineData("BT (a) Tj", "BT (a) Tj\nET\n", PdfOperationCodes.ContentClosed)]
    [InlineData("/P BMC", "/P BMC\nEMC\n", PdfOperationCodes.ContentClosed)]
    [InlineData("/P BMC BT /S BMC /T BMC EMC (a) Tj", "/P BMC BT /S BMC /T BMC EMC (a) Tj\nEMC\nET\nEMC\n", PdfOperationCodes.ContentClosed)]
    [InlineData("BT /S BMC ET", "BT /S BMC ET\nEMC\n", PdfOperationCodes.ContentClosed)]
    [InlineData("BT /S BMC ET BT", "BT /S BMC ET BT\nET\nEMC\n", PdfOperationCodes.ContentClosed)]
    [InlineData("/P BMC BT EMC", "/P BMC BT EMC\nET\n", PdfOperationCodes.ContentClosed)]
    [InlineData("q BT", "q BT\nET\nQ\n", PdfOperationCodes.ContentBalanced, PdfOperationCodes.ContentClosed)]
    public void Content_that_does_not_stand_alone_is_given_what_it_lacks(string content, string expected, params string[] codes)
    {
        var written = Write(new TestPdfBuilder().Stream(10, "", content), "/Contents 10 0 R");

        written.Content.Should().Be(expected);
        written.Entries.Select(entry => entry.Code.Value).Should().Equal(codes);
        PdfContentBalance.Of(Encoding.Latin1.GetBytes(written.Content), new PdfDiagnostics()).StandsAlone.Should().BeTrue();
    }

    [Fact]
    public void A_stream_that_does_not_decode_is_used_as_it_is_and_reported()
    {
        var written = Write(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", "no deflate data"), "/Contents 10 0 R");

        Encoding.Latin1.GetString(written.Form.Data.GetBytes().Span).Should().Be("no deflate data");
        written.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
    }

    [Theory]
    [InlineData("/Filter /FlateDecode", "no deflate data")]
    [InlineData("/Filter /Unknown", "0 0 1 rg")]
    [InlineData("/Filter /DCTDecode", "0 0 1 rg")]
    public void Of_several_streams_one_that_does_not_decode_is_left_out_and_reported(string filter, string data)
    {
        var written = Write(new TestPdfBuilder().Stream(10, "", "q").Stream(11, filter, data).Stream(12, "", "Q"), "/Contents [10 0 R 11 0 R 12 0 R]");

        written.Content.Should().Be("q\n\nQ\n\n");
        written.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.ContentsJoined, PdfOperationCode.ContentUnverified);
    }

    [Fact]
    public void Of_a_stream_cut_short_among_several_what_decodes_is_kept_and_reported()
    {
        var whole = Deflated(string.Concat(Enumerable.Range(0, 400).Select(i => $"{i} 0 m ")));
        var written = Write(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", whole[..(whole.Length / 2)]).Stream(11, "", "q Q"), "/Contents [10 0 R 11 0 R]");

        written.Content.Should().StartWith("0 0 m 1 0 m ").And.EndWith("q Q\n\n");
        written.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.ContentsJoined, PdfOperationCode.ContentUnverified);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Contents []")]
    [InlineData("/Contents 99 0 R")]
    [InlineData("/Contents (a)")]
    public void A_page_without_content_is_no_form_but_has_its_size(string contents)
    {
        var written = Write(new TestPdfBuilder(), contents);

        written.Page.Target.Should().BeNull();
        (written.Page.Width, written.Page.Height).Should().Be((200d, 100d));
    }

    [Theory]
    [InlineData("", "", 200, 100, 0, 0)]
    [InlineData("/Rotate 90", "0 -1 1 0 0 200", 100, 200, 0, 200)]
    [InlineData("/Rotate 180", "-1 0 0 -1 200 100", 200, 100, 200, 100)]
    [InlineData("/Rotate -90", "0 1 -1 0 100 0", 100, 200, 100, 0)]
    [InlineData("/CropBox [10 20 110 80]", "1 0 0 1 -10 -20", 100, 60, -10, -20)]
    [InlineData("/CropBox [10 20 110 80] /Rotate 90", "0 -1 1 0 -20 110", 60, 100, -20, 110)]
    [InlineData("/CropBox [10 20 110 80] /Rotate 180", "-1 0 0 -1 110 80", 100, 60, 110, 80)]
    [InlineData("/CropBox [10 20 110 80] /Rotate 270", "0 1 -1 0 80 -10", 60, 100, 80, -10)]
    [InlineData("/UserUnit 2 /CropBox [10 20 110 80] /Rotate 90", "0 -2 2 0 -40 220", 120, 200, -40, 220)]
    public void The_form_shows_the_page_upright_at_the_origin(string entries, string matrix, double width, double height, double originX, double originY)
    {
        var written = Write(new TestPdfBuilder().Stream(10, "", "q Q"), $"/Contents 10 0 R {entries}");

        (written.Page.Width, written.Page.Height).Should().Be((width, height));
        written.Page.Matrix.Apply(0, 0).Should().Be((originX, originY));
        written.Page.Matrix.Apply(written.Source.CropBox).Should().Be(new PdfRectangle(0, 0, width, height));
        string.Join(' ', written.Form.Dictionary.GetArray(Matrix)?.Select(element => element.ToString()) ?? []).Should().Be(matrix);
        BoxOf(written.Form).Should().Be(written.Source.CropBox);
    }

    [Fact]
    public void The_resources_a_page_inherits_are_the_forms()
    {
        var written = Write(new TestPdfBuilder().Stream(10, "", "/G gs").WithObject(12, "<< /ca 0.5 >>"), "/Contents 10 0 R", "/Resources << /ExtGState << /G 12 0 R >> >>");

        written.Form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.GetDictionary(PdfName.Get("G"))!
            .GetNumber(PdfName.Get("ca")).Should().Be(0.5);
        Write(new TestPdfBuilder().Stream(10, "", "q Q"), "/Contents 10 0 R").Form.Dictionary.GetDictionary(PdfName.Resources).Should().BeEmpty();
    }

    [Fact]
    public void Resources_the_content_does_not_name_are_left_behind_where_the_copy_leaves_them()
    {
        var file = new TestPdfBuilder().Stream(10, "", "/G gs").WithObject(12, "<< /ca 0.5 >>").WithObject(13, "<< /ca 0.25 >>");
        const string Node = "/Resources << /ExtGState << /G 12 0 R /H 13 0 R >> >>";

        var written = WriteAll(file, ["/Contents 10 0 R"], Node, PdfReaderOptions.Default, prune: true);

        States(written.Forms[0]).Should().Equal(PdfName.Get("G"));
        States(WriteAll(file, ["/Contents 10 0 R"], Node, PdfReaderOptions.Default).Forms[0]).Should().Equal(PdfName.Get("G"), PdfName.Get("H"));

        static IEnumerable<PdfName> States(PdfStream form) =>
            form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.Select(entry => entry.Key);
    }

    [Fact]
    public void A_pages_group_is_the_forms_isolated_and_its_files_and_metadata_follow()
    {
        var written = Write(
            new TestPdfBuilder().Stream(10, "", "q Q").WithObject(12, "<< /S /Transparency /CS /DeviceRGB >>").WithObject(13, "[<< /Type /Filespec /F (a) >>]").Stream(14, "/Type /Metadata", "<x/>"),
            "/Contents 10 0 R /Group 12 0 R /AF 13 0 R /Metadata 14 0 R /Annots [] /StructParents 4");

        var group = written.Form.Dictionary.GetDictionary(Group)!;
        group.Get(PdfName.Get("CS")).Should().Be(PdfName.Get("DeviceRGB"));
        group.Get(PdfName.Get("I")).Should().Be(PdfBoolean.True);
        written.Form.Dictionary.GetArray(PdfName.Get("AF")).Should().ContainSingle();
        written.Form.Dictionary.Get(PdfName.Get("Metadata")).Should().BeOfType<PdfStream>();
        written.Form.Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        written.Form.Dictionary.ContainsKey(PdfName.Get("StructParents")).Should().BeFalse();
    }

    [Theory]
    [InlineData("10 0 R")]
    [InlineData("[10 0 R 10 0 R]")]
    public void Pages_that_share_unbalanced_content_are_each_given_it_balanced(string contents)
    {
        var written = WriteAll(new TestPdfBuilder().Stream(10, "", "q"), [$"/Contents {contents}", $"/Contents {contents}"], "", PdfReaderOptions.Default);

        written.Forms[0].Decode().ToArray().Should().Equal(written.Forms[1].Decode().ToArray());
        written.Entries.Where(entry => entry.Code == PdfOperationCode.ContentBalanced).Select(entry => entry.PageIndex!.Value.Value).Should().Equal(0, 1);
    }

    [Theory]
    [InlineData("10 0 R", "q Q", "a stream copied for each page")]
    [InlineData("[10 0 R 10 0 R]", "q Q", "a stream an array names twice")]
    [InlineData("11 0 R", "q Q", "an array pages share")]
    public void Content_named_again_and_again_is_refused_past_the_guard(string contents, string content, string because)
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 20_000 };
        var file = new TestPdfBuilder().Stream(10, "", content).WithObject(11, "[" + string.Concat(Enumerable.Repeat("null ", 100)) + "]");
        var pages = Enumerable.Repeat($"/Contents {contents}", 40).ToArray();

        FluentActions.Invoking(() => WriteAll(file, pages, "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>(because).Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxContentCheckLength));
        FluentActions.Invoking(() => WriteAll(file, pages[..5], "", PdfReaderOptions.Default with { Limits = limits })).Should().NotThrow();
    }

    [Fact]
    public void What_a_shared_stream_decodes_to_counts_each_time_it_is_decoded_again()
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 };
        var file = new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", Deflated("q" + new string(' ', 400_000)));

        FluentActions.Invoking(() => WriteAll(file, [.. Enumerable.Repeat("/Contents 10 0 R", 4)], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxContentCheckLength));
    }

    [Theory]
    [InlineData("/Contents {0} 0 R", 200_000, 1, true)]
    [InlineData("/Contents [{0} 0 R {0} 0 R]", 200_000, 1, true)]
    [InlineData("/Contents {0} 0 R", 200_000, 64, false)]
    [InlineData("/Contents {0} 0 R", 10_000_000, 1, false)]
    public void Streams_met_once_that_decode_to_more_than_content_does_are_refused_past_the_guard(string contents, int most, int unlike, bool refused)
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = most };
        var file = new TestPdfBuilder();
        var pages = new string[10];

        for (var i = 0; i < pages.Length; i++)
        {
            // Spaces decode to a thousand times what is read; with one byte in so many at random, to less than sixty-four times.
            var random = new Random(i);
            var content = string.Create(100_000, 0, (text, _) =>
            {
                for (var at = 0; at < text.Length; at++)
                {
                    text[at] = unlike > 1 && at % unlike == 0 ? (char)random.Next('0', '9' + 1) : ' ';
                }
            });
            _ = file.Stream(10 + i, "/Filter /FlateDecode", Deflated(content));
            pages[i] = string.Format(System.Globalization.CultureInfo.InvariantCulture, contents, 10 + i);
        }

        var writing = FluentActions.Invoking(() => WriteAll(file, pages, "", PdfReaderOptions.Default with { Limits = limits }));

        if (refused)
        {
            writing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxContentCheckLength));
        }
        else
        {
            writing.Should().NotThrow();
        }
    }

    [Fact]
    public void Content_of_tens_of_megabytes_met_once_is_no_reason_to_refuse()
    {
        // Sixty-four times its length is more than an int holds.
        var written = Write(new TestPdfBuilder().Stream(10, "", new string(' ', 1 << 25)), "/Contents 10 0 R");

        written.Form.Data.Length.Should().Be(1 << 25);
        written.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Streams_a_byte_short_of_the_bound_once_joined_are_joined()
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 102 };
        var file = new TestPdfBuilder().Stream(10, "", new string(' ', 50)).Stream(11, "", new string(' ', 50));

        FluentActions.Invoking(() => WriteAll(file, ["/Contents [10 0 R 11 0 R]"], "", PdfReaderOptions.Default with { Limits = limits })).Should().NotThrow();
    }

    [Theory]
    [InlineData(1027, true)]
    [InlineData(1028, false)]
    public void The_guard_is_reached_at_the_byte_it_names(int most, bool refused)
    {
        // The second page weighs the stream's three bytes, and the kilobyte any stream does.
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = most };
        var writing = FluentActions.Invoking(
            () => WriteAll(new TestPdfBuilder().Stream(10, "", "q Q"), ["/Contents 10 0 R", "/Contents 10 0 R"], "", PdfReaderOptions.Default with { Limits = limits }));

        if (refused)
        {
            writing.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            writing.Should().NotThrow();
        }
    }

    [Fact]
    public void Content_that_decodes_to_little_buys_no_room_for_what_decodes_to_much()
    {
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 200_000 };
        var file = new TestPdfBuilder().Stream(9, "", new string(' ', 100_000));

        for (var i = 10; i < 20; i++)
        {
            _ = file.Stream(i, "/Filter /FlateDecode", Deflated(new string(' ', 100_000)));
        }

        FluentActions.Invoking(() => WriteAll(file, [.. Enumerable.Range(9, 11).Select(i => $"/Contents {i} 0 R")], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void Content_read_again_counts_whole_whatever_its_length()
    {
        // A byte in thirty-two is a digit at random, so that it decodes to less than sixty-four times its length.
        var random = new Random(1);
        var content = string.Concat(Enumerable.Range(0, 3_000).Select(_ => (char)random.Next('0', '9' + 1) + new string(' ', 31)));
        var file = new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", Deflated(content));
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 };

        FluentActions.Invoking(() => WriteAll(file, [$"/Contents [{string.Join(' ', Enumerable.Repeat("10 0 R", 20))}]"], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_single_stream_a_guard_cuts_is_copied_whole_and_said_not_to_be_checked()
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 40 };
        var encoded = Deflated(new string(' ', 50));

        var written = WriteAll(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", encoded), ["/Contents 10 0 R"], "", PdfReaderOptions.Default with { Limits = limits });

        written.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
        written.Forms[0].Data.GetBytes().ToArray().Should().Equal(encoded);
    }

    [Fact]
    public void Streams_one_of_which_is_read_cut_are_not_joined_and_the_guard_is_named()
    {
        var limits = PdfReaderLimits.Default with { MaxStreamLength = 40 };
        var file = new TestPdfBuilder().Stream(10, "", "q" + new string(' ', 50)).Stream(11, "", "Q");

        FluentActions.Invoking(() => WriteAll(file, ["/Contents [10 0 R 11 0 R]"], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxStreamLength));
    }

    [Theory]
    [InlineData(int.MaxValue - 1, true)]
    [InlineData(int.MaxValue, false)]
    public void The_guard_at_its_most_bounds_nothing(int most, bool refused)
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = most } };
        using var document = (PdfDocument)new PdfReader(options).Open(
            new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>").BuildClassic(1));
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);
        var forms = new PageForms(copier, document.Reader.Guard, []);
        forms.Read(new PdfObjectId(11), 9).Should().BeFalse("what is read for the first time is not weighed");

        var again = FluentActions.Invoking(() => forms.Read(new PdfObjectId(11), int.MaxValue));

        if (refused)
        {
            again.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            again.Should().NotThrow().Which.Should().BeTrue();
        }
    }

    [Fact]
    public void What_is_read_again_of_damaged_data_counts()
    {
        // Where data that ends inside its checksum ends is learned from a second reading, which weighs as much as the first.
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_300_000 };
        var contents = $"/Contents [{string.Join(' ', Enumerable.Repeat("10 0 R", 10))}]";
        var whole = Deflated(new string(' ', 100_000));

        FluentActions.Invoking(() => WriteAll(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", whole), [contents], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().NotThrow();
        FluentActions.Invoking(() => WriteAll(new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", whole[..^2]), [contents], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_transparency_group_pages_share_is_written_once()
    {
        var file = new TestPdfBuilder().Stream(10, "", "q Q").WithObject(12, $"<< /S /Transparency /CS /DeviceRGB /Junk ({new string('j', 50_000)}) >>");

        var written = WriteAll(file, [.. Enumerable.Repeat("/Contents 10 0 R /Group 12 0 R", 20)], "", PdfReaderOptions.Default);

        written.Forms.Should().HaveCount(20);
        written.Forms.Select(form => (form.Dictionary.GetRaw(Group) as PdfReference)?.Id).Distinct().Should().ContainSingle().Which.Should().NotBeNull();
        written.Forms.Should().OnlyContain(form => form.Dictionary.GetDictionary(Group)!.Get(PdfName.Get("I")) == PdfBoolean.True);
    }

    [Theory]
    [InlineData(40, "a stream a guard cuts")]
    [InlineData(70, "streams too long once joined")]
    [InlineData(101, "streams that reach the bound once joined")]
    public void Content_a_guard_cuts_is_never_joined_short(int most, string because)
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = most };
        var file = new TestPdfBuilder().Stream(10, "/Filter /FlateDecode", Deflated(new string(' ', 50))).Stream(11, "/Filter /FlateDecode", Deflated(new string(' ', 50)));

        FluentActions.Invoking(() => WriteAll(file, ["/Contents [10 0 R 11 0 R]"], "", PdfReaderOptions.Default with { Limits = limits }))
            .Should().Throw<PdfLimitExceededException>(because).Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxDecodedStreamLength));
    }

    [Fact]
    public void Filters_past_the_guard_are_refused_among_several_streams_and_kept_for_one_alone()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 } };
        var file = new TestPdfBuilder().Stream(10, "/Filter [/ASCIIHexDecode /ASCIIHexDecode]", "3731>").Stream(11, "", "Q");

        FluentActions.Invoking(() => WriteAll(file, ["/Contents [10 0 R 11 0 R]"], "", options))
            .Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxFilterChainLength));
        WriteAll(file, ["/Contents 10 0 R"], "", options).Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
    }

    private static Written Write(TestPdfBuilder file, string page, string pages = "")
    {
        var written = WriteAll(file, [page], pages, PdfReaderOptions.Default);
        return new Written(written.Pages[0], written.Sources[0], written.Forms.Count > 0 ? written.Forms[0] : null!, written.Entries);
    }

    /// <summary>Writes each page of a file as a form, and reads the forms back.</summary>
    private static (List<PageForm> Pages, List<PdfPage> Sources, List<PdfStream> Forms, List<PdfOperationEntry> Entries) WriteAll(
        TestPdfBuilder file, string[] pages, string node, PdfReaderOptions options, bool prune = false)
    {
        file.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Count {pages.Length} /MediaBox [0 0 200 100] {node} /Kids [{string.Concat(pages.Select((_, i) => $"{i + 100} 0 R "))}] >>");

        for (var i = 0; i < pages.Length; i++)
        {
            file.WithObject(i + 100, $"<< /Type /Page /Parent 2 0 R {pages[i]} >>");
        }

        using var document = (PdfDocument)new PdfReader(options).Open(file.BuildClassic(1));
        var output = new MemoryStream();
        var entries = new List<PdfOperationEntry>();
        var written = new List<PageForm>();

        using (var writer = new PdfWriter(output, "1.7"))
        {
            using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);

            if (prune)
            {
                copier.Prune(entries);
            }

            var forms = new PageForms(copier, document.Reader.Guard, entries, part: 3);
            var buffer = new byte[4096];
            var root = new PdfDictionary(1);
            var array = new PdfArray();

            foreach (var page in document.Pages)
            {
                var form = forms.Write(page, buffer);
                written.Add(form);
                copier.Settle(buffer, flush: false, default).AsTask().GetAwaiter().GetResult();

                if (form.Target is { } target)
                {
                    array.Add(target.Reference);
                }
            }

            root.Set(PdfName.Type, PdfName.Catalog);
            root.Set(PdfName.Get("Forms"), array);
            var trailer = new PdfDictionary(1);
            trailer.Set(PdfName.Root, PdfObjectCopier.Own(copier.WriteDirect(root, buffer)));
            writer.Finish(trailer);
        }

        var read = (PdfDocument)new PdfReader().Open(output.ToArray());
        return (written, [.. document.Pages], [.. read.Catalog!.GetArray(PdfName.Get("Forms"))!.Select(form => (PdfStream)form.Resolve())], entries);
    }

    private static PdfRectangle BoxOf(PdfStream form)
    {
        var box = form.Dictionary.GetArray(BBox)!.Select(Number).ToArray();
        return new PdfRectangle(box[0], box[1], box[2], box[3]);
    }

    private static double Number(PdfObject value) => value is PdfInteger integer ? integer.Value : ((PdfReal)value).Value;

    private static byte[] Deflated(string text)
    {
        using var compressed = new MemoryStream();

        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(Encoding.Latin1.GetBytes(text));
        }

        return compressed.ToArray();
    }

    private sealed record Written(PageForm Page, PdfPage Source, PdfStream Form, List<PdfOperationEntry> Entries)
    {
        public string Content => Encoding.Latin1.GetString(Form.Decode().Span);
    }
}
