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

    /// <summary>A background each page names beside its own content is decoded twice in all, not once a page.</summary>
    [Theory]
    [InlineData("5 0 R {0} 0 R", 0)]
    [InlineData("{0} 0 R 5 0 R", 0)]
    [InlineData("6 0 R {0} 0 R", 1)]
    [InlineData("{0} 0 R 6 0 R", 0)]
    [InlineData("7 0 R {0} 0 R", 1)]
    [InlineData("8 0 R {0} 0 R", 1)]
    public void A_stream_pages_share_weighs_once_where_the_next_does_not_go_on_in_it(string contents, int unverified)
    {
        var heavy = new string(' ', 100_000);
        var result = Stamped(40, 1_000_000, page => $"/Contents [{string.Format(CultureInfo.InvariantCulture, contents, 100 + page)}]", builder =>
        {
            // The first stands alone; the others end in a text object, in a string, and in an image whose end what follows tells.
            _ = builder.Stream(5, "", heavy + "q Q").Stream(6, "", heavy + "BT").Stream(7, "", heavy + "(a").Stream(8, "", heavy + "BI /F /Fl ID a EI");

            for (var page = 0; page < 40; page++)
            {
                _ = builder.Stream(100 + page, "", "q Q");
            }
        });

        (result.Report.Count(PdfOperationCode.ContentUnverified) > 0 ? 1 : 0).Should().Be(unverified);
    }

    /// <summary>A page's own stream that must be read with the shared ones is read twice, and weighs as once: the file holds it.</summary>
    [Fact]
    public void A_stream_of_the_pages_own_weighs_no_more_beside_a_shared_one()
    {
        const int Pages = 40;
        var own = "BI /F /Fl ID a EI" + new string(' ', 50_000);

        Stamped(Pages, 1_000_000, page => $"/Contents [5 0 R {100 + page} 0 R 5 0 R]", builder =>
        {
            for (var page = 0; page < Pages; page++)
            {
                _ = builder.Stream(100 + page, "", own);
            }
        }).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(0);
    }

    /// <summary>Pages whose streams must be read together do not keep those after them from what is spared.</summary>
    [Fact]
    public void Pages_read_together_do_not_make_the_pages_after_them_weigh()
    {
        const int Pages = 60;

        Stamped(Pages, 1_000_000, page => $"/Contents [5 0 R {100 + page} 0 R 6 0 R]", builder =>
        {
            _ = builder.Stream(6, "", "q Q" + new string(' ', 50_000));

            for (var page = 0; page < Pages; page++)
            {
                _ = builder.Stream(100 + page, "", page < 12 ? "BI /F /Fl ID a EI" : "q Q");
            }
        }).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(0);
    }

    /// <summary>What was read twice is held against all that the pages hold: pages that share something again are spared it.</summary>
    [Theory]
    [InlineData(0, 12, 100_000, 60, 1_000_000)]
    [InlineData(40, 1, 3_000_000, 90, 3_500_000)]
    public void Pages_that_share_after_many_read_together_are_spared_what_they_share(int before, int together, int length, int after, int limit)
    {
        Stamped(before + together + after, limit, page => $"/Contents [5 0 R {100 + page} 0 R 6 0 R]", builder =>
        {
            _ = builder.Stream(6, "", "q Q" + new string(' ', 50_000));

            for (var page = 0; page < before + together + after; page++)
            {
                var own = page < before ? "q Q" + new string(' ', 100_000) : page < before + together ? "BI /F /Fl ID a EI" + new string(' ', length) : "q Q";
                _ = builder.Stream(100 + page, "", own);
            }
        }).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(0);
    }

    /// <summary>A list that names one stream again and again weighs by its length, though the stream is read once.</summary>
    [Fact]
    public void A_stream_a_page_names_again_and_again_weighs_each_time() =>
        Stamped(40, 5_000_000, _ => $"/Contents [{string.Concat(Enumerable.Repeat("5 0 R ", 1000))}]", _ => { })
            .Report.Count(PdfOperationCode.ContentUnverified).Should().BeInRange(30, 38);

    /// <summary>What decoding a page's own stream takes weighs, whatever it gives.</summary>
    [Fact]
    public void A_stream_of_the_pages_own_whose_decoding_passes_the_limit_is_not_all_read()
    {
        var spaces = Deflated(new string(' ', 5_000_000) + "712051>");

        Stamped(2, 1_000_000, page => $"/Contents [5 0 R {100 + page} 0 R 5 0 R]", builder => builder
            .Stream(100, "", "q Q").Stream(101, "/Filter [/FlateDecode /ASCIIHexDecode]", spaces)).Report.Count(PdfOperationCode.ContentUnverified).Should().Be(1);
    }

    /// <summary>A limit a page's own stream reaches is reported though the streams beside it are remembered.</summary>
    [Fact]
    public void A_limit_a_stream_of_the_pages_own_reaches_beside_a_shared_one_is_named_once()
    {
        var limits = PdfReaderLimits.Default with { MaxFilterChainLength = 2 };
        Save(4, limits, page => $"/Contents [5 0 R {100 + page} 0 R 5 0 R]", builder =>
        {
            for (var page = 0; page < 4; page++)
            {
                _ = builder.Stream(100 + page, page % 3 == 0 ? "" : "/Filter [/ASCIIHexDecode /ASCIIHexDecode /ASCIIHexDecode]", "q Q");
            }
        }, out var result).Dispose();

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(2);
        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitFilterChain).Should().Be(1);
    }

    /// <summary>A list too long to go through within the limit is cut, though all it names was read before.</summary>
    [Fact]
    public void A_list_past_the_limit_of_a_stream_read_before_is_cut()
    {
        var result = Stamped(2, 500_000, page => page == 0 ? "/Contents 5 0 R" : $"/Contents [{string.Concat(Enumerable.Repeat("5 0 R ", 1000))}]", _ => { });

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(1);
    }

    /// <summary>
    /// Pages whose own streams are read once, for what they share is known to be read with them or for they share nothing, take nothing from the others; those
    /// whose own streams were read twice, past what may be, do: the pages after them are read together, and weigh.
    /// </summary>
    [Theory]
    [InlineData("{0} 0 R 7 0 R 5 0 R", "q Q", false)]
    [InlineData("{0} 0 R {1} 0 R", "BT", false)]
    [InlineData("5 0 R {0} 0 R 5 0 R", "BT", true)]
    public void Only_streams_read_twice_count_as_such(string contents, string end, bool isReached)
    {
        // The second page and the third hold more than may be read twice, and too little for what the others hold to make up for it.
        const int First = 3;
        const int Pages = First + 60;

        Stamped(Pages, 1_000_000, page => $"/Contents [{(page < First ? string.Format(CultureInfo.InvariantCulture, contents, 100 + page, 200 + page) : $"6 0 R {100 + page} 0 R")}]", builder =>
        {
            _ = builder.Stream(6, "", "q Q" + new string(' ', 50_000)).Stream(7, "", "BT");

            for (var page = 0; page < Pages; page++)
            {
                _ = builder.Stream(100 + page, "", page < First ? new string(' ', page == 0 ? 0 : 900_000) + end : "q Q").Stream(200 + page, "", "ET");
            }
        }).Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(isReached);
    }

    /// <summary>Streams that give together exactly what one may are read apart, and what is shared weighs no more.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, true)]
    public void Streams_are_read_apart_up_to_what_one_may_give(int more, bool isReached)
    {
        const int Shared = 50_000;

        // The shared one, "q Q", and what separates each from what follows it.
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = Shared + 3 + 2 + more, MaxContentCheckLength = 1_000_000 };
        Save(60, limits, page => $"/Contents [6 0 R {100 + page} 0 R]", builder =>
        {
            _ = builder.Stream(6, "", new string(' ', Shared));

            for (var page = 0; page < 60; page++)
            {
                _ = builder.Stream(100 + page, "", "q Q");
            }
        }, out var result).Dispose();

        result.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(isReached);
    }

    /// <summary>A few large dictionaries are held and no more: the others are loaded again, and weigh.</summary>
    [Fact]
    public void Large_dictionaries_used_in_turn_weigh_as_they_are_loaded_again()
    {
        const int Objects = 100;
        var forms = string.Concat(Enumerable.Range(1, 100).Select(form => string.Create(CultureInfo.InvariantCulture, $"/X{form} 8 0 R ")));

        Refuses(4 * Objects, 10_000_000, page => $"/Resources << /XObject {100 + (page % Objects)} 0 R >>", builder =>
        {
            _ = builder.Stream(8, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "");

            for (var number = 100; number < 100 + Objects; number++)
            {
                _ = builder.WithObject(number, $"<< {forms} %{new string('0', 50_000)}\n >>");
            }
        }, cache: 64).Should().BeTrue();
    }

    /// <summary>What a page's own stream leaves open is answered as it is where no stream is shared.</summary>
    [Theory]
    [InlineData("BT")]
    [InlineData("(a")]
    [InlineData("BI /F /Fl ID a")]
    [InlineData("q")]
    public void A_stream_of_the_pages_own_between_shared_ones_is_answered_as_where_none_is_shared(string own)
    {
        const int Pages = 3;
        var (shared, apart) = (Closing(page => $"5 0 R {100 + page} 0 R 5 0 R"), Closing(page => $"{200 + page} 0 R {100 + page} 0 R {300 + page} 0 R"));

        shared.Should().Equal(apart);

        string[] Closing(Func<int, string> contents)
        {
            using var saved = Save(Pages, PdfReaderLimits.Default, page => $"/Contents [{contents(page)}]", builder =>
            {
                for (var page = 0; page < Pages; page++)
                {
                    _ = builder.Stream(100 + page, "", own).Stream(200 + page, "", "q Q").Stream(300 + page, "", "q Q");
                }
            }, out var result);
            return [.. Enumerable.Range(0, Pages).Select(page => StampedPage.Of(saved, page).Suffix), string.Join(' ', result.Report.Entries.Select(entry => entry.Code.Value))];
        }
    }

    /// <summary>Damage in a page's own stream stands though a stream that is whole comes after it.</summary>
    [Fact]
    public void A_mark_goes_under_content_damaged_before_a_shared_stream()
    {
        using var saved = Save(3, PdfReaderLimits.Default, page => $"/Contents [5 0 R {100 + page} 0 R 5 0 R]", builder =>
        {
            var damaged = Deflated("q Q");
            damaged[^1] ^= 0xFF;

            for (var page = 0; page < 3; page++)
            {
                _ = builder.Stream(100 + page, "/Filter /FlateDecode", damaged);
            }
        }, out _);

        Enumerable.Range(0, 3).Select(page => StampedPage.Of(saved, page).Prefix).Should().OnlyContain(prefix => prefix.Contains("Do", StringComparison.Ordinal));
    }

    /// <summary>What is loaded to find that streams must be read together is loaded no more once they are, and weighs all the same.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("7 0 R 5 0 R")]
    [InlineData("5 0 R")]
    public void What_is_loaded_again_for_streams_read_together_weighs(string last)
    {
        var junk = new string('0', 20_000);

        Reaches(100_000_000).Should().BeTrue();
        Reaches(500_000_000).Should().BeFalse("what was loaded again weighs about half of that");

        bool Reaches(int limit) => Stamped(20, limit, page => $"/Contents [{string.Concat(Enumerable.Range(page % 2 == 0 ? 100 : 150, 50).Select(stream => $"{stream} 0 R "))} {last}]", builder =>
        {
            _ = builder.Stream(7, "", "BT");

            for (var number = 100; number < 200; number++)
            {
                _ = builder.Stream(number, $"/Junk 1 %{junk}\n", "q Q");
            }
        }, cache: 64).Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    /// <summary>A reference of another generation names nothing, whatever the page before drew with.</summary>
    [Fact]
    public void A_large_dictionary_is_not_given_to_a_reference_that_names_another_generation()
    {
        var forms = string.Concat(Enumerable.Range(1, 100).Select(form => string.Create(CultureInfo.InvariantCulture, $"/X{form} 8 0 R ")));
        using var saved = Save(3, PdfReaderLimits.Default, page => $"/Resources << /XObject 6 {(page == 1 ? 0 : 1)} R >>", builder => builder
            .WithObject(6, $"<< {forms} >>").Stream(8, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", ""), out _);

        Enumerable.Range(0, 3).Select(page => StampedPage.Of(saved, page).Resources.GetDictionary(PdfName.XObject)!.ContainsKey(PdfName.Get("X1"))).Should().Equal(false, true, false);
    }

    /// <summary>What a page is answered is the same, its streams read together or the shared one remembered.</summary>
    [Theory]
    [InlineData("q", "Q Q q q")]
    [InlineData("Q", "BT /P BMC")]
    [InlineData("/AdcX7 Do", "/AdcX3 Do")]
    [InlineData("q", "(a")]
    public void A_page_whose_shared_stream_was_read_before_is_answered_as_the_first(string shared, string own)
    {
        using var saved = Save(4, PdfReaderLimits.Default, page => $"/Contents [6 0 R {100 + page} 0 R 6 0 R {200 + page} 0 R]", builder =>
        {
            _ = builder.Stream(6, "", shared);

            for (var page = 0; page < 4; page++)
            {
                _ = builder.Stream(100 + page, "", "q Q").Stream(200 + page, "", own);
            }
        }, out var result);

        var pages = Enumerable.Range(0, 4).Select(page => StampedPage.Of(saved, page)).ToArray();
        pages.Select(page => (page.Prefix, page.Suffix)).Distinct().Should().ContainSingle();
        result.Report.Entries.GroupBy(entry => entry.Code).Should().OnlyContain(entries => entries.Count() == 4);
    }

    [Theory]
    [InlineData(100_000, 0)]
    [InlineData(299_000, 1)]
    public void Streams_that_together_pass_what_one_may_give_are_cut(int length, int unverified)
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 300_000 };
        using var saved = Save(3, limits, page => $"/Contents [6 0 R {100 + page} 0 R]", builder =>
        {
            _ = builder.Stream(6, "", new string(' ', length));

            for (var page = 0; page < 3; page++)
            {
                _ = builder.Stream(100 + page, "", new string(' ', 2000));
            }
        }, out var result);

        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(3 * unverified);
    }

    /// <summary>The reader lets go of the object every few pages, and gives it again as another value.</summary>
    [Theory]
    [InlineData("/Resources 6 0 R")]
    [InlineData("/Resources << /XObject 7 0 R >>")]
    public void A_large_dictionary_the_reader_loads_again_is_written_once(string entries)
    {
        const int Pages = 200;
        var forms = string.Concat(Enumerable.Range(1, 100).Select(form => string.Create(CultureInfo.InvariantCulture, $"/X{form} 8 0 R ")));
        using var saved = Save(Pages, PdfReaderLimits.Default, _ => entries, builder => builder
            .WithObject(6, $"<< /XObject << {forms} >> >>").WithObject(7, $"<< {forms} >>").Stream(8, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", ""), out _, cache: 64);

        Enumerable.Range(0, Pages).Select(page => ((PdfReference)StampedPage.Of(saved, page).Resources.GetRaw(PdfName.XObject)!).Id).Distinct().Should().ContainSingle();
    }

    /// <summary>What is held is held once, so that dictionaries used in turn stay.</summary>
    [Fact]
    public void Large_dictionaries_the_reader_loads_again_in_turn_are_each_written_once()
    {
        const int Pages = 420;
        var forms = string.Concat(Enumerable.Range(1, 100).Select(form => string.Create(CultureInfo.InvariantCulture, $"/X{form} 8 0 R ")));
        using var saved = Save(Pages, PdfReaderLimits.Default, page => $"/Resources {10 + (page / 70 % 3)} 0 R", builder => builder
            .WithObject(10, "<< /XObject 20 0 R /Font 21 0 R >>").WithObject(11, "<< /XObject 22 0 R /Font 23 0 R >>").WithObject(12, "<< /XObject 24 0 R >>")
            .WithObject(20, $"<< {forms} >>").WithObject(21, $"<< {forms} >>").WithObject(22, $"<< {forms} >>").WithObject(23, $"<< {forms} >>").WithObject(24, $"<< {forms} >>")
            .Stream(8, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", ""), out _, cache: 64);

        Enumerable.Range(0, Pages).Select(page => ((PdfReference)StampedPage.Of(saved, page).Resources.GetRaw(PdfName.XObject)!).Id).Distinct().Should().HaveCount(3);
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

        FluentActions.Invoking(() => new PdfStamper().Stamp(document, Copy)).Should().Throw<InvalidOperationException>().WithMessage("The page at index 0 is no page object*");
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
        FluentActions.Invoking(() => new PdfStamper().Stamp(document, Copy)).Should().Throw<InvalidOperationException>().WithMessage("The page at index 1 is no page object*");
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
