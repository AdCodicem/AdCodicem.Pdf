using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>Where the bounds of a save that writes marks lie: what weighs, what does not, and what is written once.</summary>
public sealed class StampWeightTests
{
    private const string Unmeasured = "/Contents 5 0 R";

    [Theory]
    [InlineData(64, 0)]
    [InlineData(65, 1)]
    public void A_few_states_left_open_are_answered_whatever_the_limit(int open, int unverified)
    {
        var result = Stamped(1, 1000, _ => Unmeasured, builder => builder.Stream(5, "", string.Concat(Enumerable.Repeat("Q ", open))));

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(unverified);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void Content_read_again_weighs_from_the_first_byte_past_the_limit(int more, int unverified)
    {
        // Pages that take turns: the third reads again what the first did, and passes the limit by a byte or not.
        const int Limit = 10_000;
        var content = new string(' ', Limit - 2048 + more);
        var result = Stamped(4, Limit, page => $"/Contents {5 + (page % 2)} 0 R", builder => builder.Stream(5, "", content).Stream(6, "", content));

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(unverified);
    }

    [Fact]
    public void The_limit_is_reported_once_however_many_pages_come_after()
    {
        var result = Stamped(20, 5000, _ => Unmeasured, builder => builder.Stream(5, "", string.Concat(Enumerable.Repeat("Q ", 100))));

        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(1);
        result.Diagnostics.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void A_limit_lifted_bounds_nothing()
    {
        PageContentScan.Most(new PdfLimitGuard(PdfReaderLimits.Default with { MaxContentCheckLength = int.MaxValue }, throwOnLimit: false)).Should().Be(long.MaxValue);
        PageContentScan.Most(new PdfLimitGuard(PdfReaderLimits.Default with { MaxContentCheckLength = 7 }, throwOnLimit: false)).Should().Be(7);
    }

    [Fact]
    public void Content_that_deflates_well_is_the_files_own()
    {
        // Some forty times smaller deflated, as a page of rules and figures may be.
        var line = "0 0 m 100 200 l S\n1 0 0 1 12.5 700 Tm\n";
        var content = Deflated(string.Concat(Enumerable.Range(0, 4000).Select(i => i % 5 == 0 ? string.Create(CultureInfo.InvariantCulture, $"{i * 7919 % 10_007} w\n") : line)));
        content.Length.Should().BeInRange(1500, 6000);

        Stamped(20, 50_000, page => $"/Contents {100 + page} 0 R", builder =>
        {
            for (var page = 0; page < 20; page++)
            {
                _ = builder.Stream(100 + page, "/Filter /FlateDecode", content);
            }
        }).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(0);
    }

    [Fact]
    public void Many_small_streams_of_a_page_are_the_files_own() =>
        Stamped(10, 300_000, page => $"/Contents [{string.Concat(Enumerable.Range(1000 + (100 * page), 100).Select(stream => $"{stream} 0 R "))}]", builder =>
        {
            for (var stream = 1000; stream < 2000; stream++)
            {
                _ = builder.Stream(stream, "", "q Q");
            }
        }).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(0);

    [Fact]
    public void What_a_stream_weighs_counts_it_as_read_before_though_it_was_loaded_again()
    {
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] >>").Stream(5, "", new string(' ', 10_000));

        for (var number = 10; number < 110; number++)
        {
            _ = builder.WithObject(number, $"({new string('a', 20_000)})");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        document.Reader.CountReloads();
        var read = new HashSet<PdfContentSequence.StreamPlace>();
        var first = document.GetObject(new PdfObjectId(5, 0));

        WeightOf(first).Should().BeNegative("the file holds what is read for the first time");
        WeightOf(new PdfArray([.. Enumerable.Range(0, 200).Select(i => new PdfReference(new PdfObjectId(10 + (i % 100)), document.ObjectSource))]))
            .Should().BeGreaterThan(1_000_000, "each string is loaded again in its turn");
        var again = document.GetObject(new PdfObjectId(5, 0));
        again.Should().NotBeSameAs(first);
        WeightOf(again).Should().BeGreaterThan(10_000);

        long WeightOf(PdfObject contents)
        {
            _ = PdfContentSequence.JoinAndMeasure(contents, document.Reader.Guard, document.Reader, new PdfDiagnostics(), read, out _, out var weight);
            return weight;
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void A_limit_a_page_reaches_alone_is_named_once(int pages)
    {
        var result = Stamped(pages, 1_000_000, page => $"/Contents [{(page == 0 ? "5 0 R" : "6 0 R 7 0 R 6 0 R")}]", builder => builder.Stream(6, "", new string(' ', 600_000)).Stream(7, "", new string(' ', 600_000)));

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(pages - 1);
        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(1);
    }

    [Fact]
    public void What_is_wrong_in_a_content_itself_is_no_diagnostic_of_the_save()
    {
        var result = Stamped(1, 1_000_000, _ => "/Contents 6 0 R", builder => builder.Stream(6, "", "BT <41"));

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(1);
        result.Diagnostics.Select(diagnostic => diagnostic.Code).Should().BeSubsetOf([PdfDiagnosticCode.WriteUnreferencedDropped]);
    }

    [Theory]
    [InlineData(2_000_000, true)]
    [InlineData(10_000_000, false)]
    public void What_an_object_that_only_refers_to_a_stream_loads_again_weighs_once(int limit, bool refused)
    {
        // Pages with a reference of their own to one of the streams they go round.
        const int Objects = 100;
        const int Pages = 5 * Objects;

        Refuses(Pages, limit, page => $"/Contents {1000 + page} 0 R", builder =>
        {
            for (var number = 100; number < 100 + Objects; number++)
            {
                _ = builder.Stream(number, $"/Junk [{string.Concat(Enumerable.Repeat("0 ", 1000))}]", "q Q");
            }

            for (var page = 0; page < Pages; page++)
            {
                _ = builder.WithObject(1000 + page, $"{100 + (page % Objects)} 0 R");
            }
        }, cache: 64).Should().Be(refused);
    }

    [Theory]
    [InlineData("/Contents {0} 0 R", "<< /Junk [{1}] /Length 3 >>\nstream\nq Q\nendstream", false)]
    [InlineData("/Contents {0} 0 R", "[ 5 0 R %{1}\n]", true)]
    [InlineData("/Contents 5 0 R /Resources {0} 0 R", "<< /Foo 1 %{1}\n >>", true)]
    [InlineData("/Contents 5 0 R /Resources << /ColorSpace {0} 0 R >>", "<< /C1 1 %{1}\n >>", true)]
    public void What_is_loaded_again_for_pages_weighs_or_is_not_loaded(string entries, string value, bool refused)
    {
        // Pages that go round more objects than the reader keeps, each long to parse.
        const int Objects = 100;
        var junk = new string('0', 2000);
        bool refuses;

        try
        {
            using var saved = Save(
                5 * Objects,
                PdfReaderLimits.Default with { MaxContentCheckLength = 2_000_000 },
                page => entries.Replace("{0}", string.Create(CultureInfo.InvariantCulture, $"{100 + (page % Objects)}"), StringComparison.Ordinal),
                builder =>
                {
                    for (var number = 100; number < 100 + Objects; number++)
                    {
                        _ = builder.WithObject(number, value.Replace("{1}", junk, StringComparison.Ordinal));
                    }
                },
                out var result,
                cache: 64);
            result.Report.Count(PdfOperationCode.ContentUnverified).Should().BePositive("past the limit, no content is loaded");
            refuses = false;
        }
        catch (PdfLimitExceededException)
        {
            refuses = true;
        }

        refuses.Should().Be(refused);
    }

    [Theory]
    [InlineData(70, false)]
    [InlineData(69, true)]
    public void Resources_written_weigh_up_to_the_limit(int limit, bool refused) => Refuses(1, limit, "/Resources << /Foo 1 >>", _ => { }).Should().Be(refused);

    [Fact]
    public void Names_and_text_inside_resources_weigh()
    {
        var text = new string('n', 1000);

        Refuses(40, 10_000, "/Resources 6 0 R", builder => builder.WithObject(6, $"<< /Foo /{text} >>")).Should().BeTrue();
        Refuses(40, 10_000, "/Resources 6 0 R", builder => builder.WithObject(6, $"<< /Foo << /{text} 1 >> >>")).Should().BeTrue();
        Refuses(40, 10_000, "/Resources 6 0 R", builder => builder.WithObject(6, "<< /Foo /n >>")).Should().BeFalse();
    }

    [Fact]
    public void A_list_of_streams_pages_share_weighs_by_its_length_and_by_what_it_holds()
    {
        Refuses(40, 2_000_000, "/Contents 6 0 R", builder => builder.WithObject(6, $"[ {string.Concat(Enumerable.Repeat("5 0 R ", 1000))} ]")).Should().BeTrue();
        Refuses(40, 1_000_000, "/Contents 6 0 R", builder => builder.WithObject(6, $"[ ({new string('a', 200_000)}) ]")).Should().BeTrue();
        Refuses(40, 2_000_000, $"/Contents [ {string.Concat(Enumerable.Repeat("5 0 R ", 1000))} ]", _ => { }).Should().BeFalse("each page has its own in the file");
    }

    [Fact]
    public void A_small_category_pages_share_is_read_for_nothing()
    {
        var spaces = string.Concat(Enumerable.Range(1, PageResources.Small).Select(space => string.Create(CultureInfo.InvariantCulture, $"/C{space} [/CalGray] ")));

        // What each page has of its own weighs 26, and 42 in the record of what it had.
        Refuses(40, 40 * (26 + 42), "/Resources << /ColorSpace 6 0 R >>", builder => builder.WithObject(6, $"<< {spaces} >>")).Should().BeFalse();
    }

    [Theory]
    [InlineData(PageResources.Small, 1, true)]
    [InlineData(PageResources.Small + 1, 1, false)]
    [InlineData(1, PageResources.SmallSize - 32, true)]
    [InlineData(1, PageResources.SmallSize - 31, false)]
    public void Resources_small_enough_stay_in_the_page_and_the_others_are_written_once(int count, int length, bool inPage)
    {
        var text = string.Concat(Enumerable.Repeat($"({new string('a', length)}) ", count));
        using var saved = Save(2, PdfReaderLimits.Default, _ => "/Resources 6 0 R", builder => builder.WithObject(6, $"<< /Foo [{text}] >>"), out _);
        var values = Enumerable.Range(0, 2).Select(page => StampedPage.Of(saved, page).Resources.GetRaw(PdfName.Get("Foo"))!).ToArray();

        if (inPage)
        {
            values.Should().AllBeOfType<PdfArray>();
        }
        else
        {
            values.Should().AllBeOfType<PdfReference>();
            ((PdfReference)values[0]).Id.Should().Be(((PdfReference)values[1]).Id);
        }
    }

    [Fact]
    public void What_is_remembered_of_a_large_dictionary_is_bounded()
    {
        const int Ways = 9;
        var fonts = string.Concat(Enumerable.Range(1, 100).Select(font => string.Create(CultureInfo.InvariantCulture, $"/F{font} 7 0 R ")));

        // Nine ways to add to one dictionary, in turn, each forgotten when its turn comes again.
        using var saved = Save(2 * Ways, PdfReaderLimits.Default, page => $"/Resources << /XObject 6 0 R >> /Contents {20 + (page % Ways)} 0 R", builder =>
        {
            _ = builder.WithObject(6, $"<< {fonts} >>").Stream(7, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "");

            for (var way = 0; way < Ways; way++)
            {
                _ = builder.Stream(20 + way, "", $"/AdcX{way + 1} Do");
            }
        }, out _);

        Enumerable.Range(0, 2 * Ways)
            .Select(page => ((PdfReference)StampedPage.Of(saved, page).Resources.GetRaw(PdfName.XObject)!).Id)
            .Distinct().Should().HaveCount(2 * Ways);
    }

    [Fact]
    public void What_leads_again_to_the_content_just_read_weighs()
    {
        // Pages that go round references of their own, each long to parse, to a reference to one small stream.
        const int Objects = 100;

        Stamped(5 * Objects, 2_000_000, page => $"/Contents {100 + (page % Objects)} 0 R", builder =>
        {
            for (var number = 100; number < 100 + Objects; number++)
            {
                _ = builder.WithObject(number, $"{number + 1000} 0 R").WithObject(number + 1000, $"5 0 R %{new string('0', 2000)}\n");
            }
        }, cache: 64).Report.Count(PdfOperationCode.ContentUnverified).Should().BePositive();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_save_refused_no_longer_counts(PdfSaveMode mode)
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10 } }).Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Foo 1 >> >>")
            .BuildClassic(1));
        new PdfStamper().Stamp(document, Copy);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode })).Should().Throw<PdfLimitExceededException>();
        document.Reader.CountsReloads.Should().BeFalse();
    }

    [Fact]
    public void What_a_content_stream_names_weighs_when_it_is_loaded_again()
    {
        // Streams of a few bytes, each with parameters of its own that are long to parse, and pages that go round them.
        const int Objects = 100;

        Stamped(5 * Objects, 2_000_000, page => $"/Contents {100 + (page % Objects)} 0 R", builder =>
        {
            for (var number = 100; number < 100 + Objects; number++)
            {
                _ = builder.Stream(number, $"/Filter /FlateDecode /DecodeParms {number + 1000} 0 R", Deflated("q Q"))
                    .WithObject(number + 1000, $"<< /Predictor 1 /Junk [{string.Concat(Enumerable.Repeat("0 ", 1000))}] >>");
            }
        }, cache: 64).Report.Count(PdfOperationCode.ContentUnverified).Should().BePositive();
    }

    [Fact]
    public void A_page_replaced_by_what_is_no_dictionary_is_not_marked()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));
        document.Pages.Count.Should().Be(1);
        document.SetObject(new PdfObjectId(3), PdfNull.Instance);

        FluentActions.Invoking(() => new PdfStamper().Stamp(document, Copy)).Should().Throw<InvalidOperationException>().WithMessage("Page 0 is no page object*");
    }

    [Theory]
    [InlineData("1 0 R", "the catalog")]
    [InlineData("8 0 R", "a value that is no dictionary")]
    public void A_kid_that_is_no_page_is_not_marked(string kid, string because)
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /MediaBox [0 0 9 9] >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R {kid}] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(8, "(text)")
            .BuildClassic(1));

        document.Pages.Count.Should().Be(2, because);
        FluentActions.Invoking(() => new PdfStamper().Stamp(document, Copy)).Should().Throw<InvalidOperationException>().WithMessage("Page 1 is no page object*");
    }

    private static PdfStamp Copy => PdfStamp.CreateBuilder().Line("COPY").Build();

    private static bool Refuses(int pages, int limit, string entries, Action<TestPdfBuilder> objects) => Refuses(pages, limit, _ => entries, objects);

    private static bool Refuses(int pages, int limit, Func<int, string> entries, Action<TestPdfBuilder> objects, int? cache = null)
    {
        try
        {
            _ = Stamped(pages, limit, entries, objects, cache);
            return false;
        }
        catch (PdfLimitExceededException)
        {
            return true;
        }
    }

    private static PdfSaveResult Stamped(int pages, int limit, Func<int, string> entries, Action<TestPdfBuilder> objects, int? cache = null)
    {
        Save(pages, PdfReaderLimits.Default with { MaxContentCheckLength = limit }, entries, objects, out var result, cache).Dispose();
        return result;
    }

    private static PdfDocument Save(int pages, PdfReaderLimits limits, Func<int, string> entries, Action<TestPdfBuilder> objects, out PdfSaveResult result, int? cache = null)
    {
        const int First = 5000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(First, pages).Select(page => $"{page} 0 R "))}] /Count {pages} /MediaBox [0 0 200 200] >>")
            .Stream(5, "", "q Q");
        objects(builder);

        for (var page = 0; page < pages; page++)
        {
            _ = builder.WithObject(First + page, $"<< /Type /Page /Parent 2 0 R {entries(page)} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits, ObjectCacheCapacity = cache ?? new PdfReaderOptions().ObjectCacheCapacity }).Open(builder.BuildClassic(1));
        new PdfStamper().Stamp(document, Copy);
        var output = new MemoryStream();
        result = document.Save(output);
        document.Reader.CountsReloads.Should().BeFalse("a save counts for itself alone");
        return new PdfReader().Open(output.ToArray());
    }

    private static byte[] Deflated(string text)
    {
        var output = new MemoryStream();

        using (var flate = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            flate.Write(Encoding.Latin1.GetBytes(text));
        }

        return output.ToArray();
    }
}
