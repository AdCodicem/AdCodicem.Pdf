using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What the search for the resources a page uses weighs against <see cref="PdfReaderLimits.MaxContentCheckLength"/>, and that
/// it reads nothing once the bound is spent.
/// </summary>
public class ResourceUsageBoundTests
{
    private const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";

    /// <summary>
    /// The least bound within which each document is searched whole. Each step is weighed, so that a step weighed no more, or
    /// weighed twice, moves it: change a figure only with the cost it follows from.
    /// </summary>
    [Theory]
    [InlineData("a name", 3_861, "/A 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>", Font)]
    [InlineData("an array of filters", 7_909, "/F Do", "/XObject << /F 5 0 R >>", "<< /Subtype /Form /BBox [0 0 1 1] /Filter [/ASCIIHexDecode /ASCIIHexDecode] /Length 5 >>\nstream\n3E3E>\nendstream")]
    [InlineData("a direct value", 4_150, "/A gs", "/ExtGState << /A << /Font [5 0 R 1] /X (abc) >> >> /Vendor [1 2 3]", Font)]
    [InlineData("glyphs", 11_081, "/T 1 Tf", "/Font << /T 5 0 R >>", "<< /Type /Font /Subtype /Type3 /CharProcs << /a 6 0 R /b 6 0 R /c 6 0 R >> >>", "S:q Q")]
    [InlineData("a form drawn and painted with", 7_568, "/F Do /F scn", "/XObject << /F 5 0 R >> /Pattern << /F 5 0 R >>", "F:q Q")]
    [InlineData("names that reach further, fewer than the entries", 7_969, "/F Do", "/Font << /A 6 0 R /B 6 0 R /C 6 0 R /D 6 0 R /E 6 0 R /G 6 0 R >> /XObject << /F 5 0 R >>", "F:/A 1 Tf", Font)]
    [InlineData("names that reach further, more than the entries", 7_749, "/F Do", "/Font << /A 6 0 R >> /XObject << /F 5 0 R >>", "F:/A 1 Tf /B 1 Tf /C 1 Tf /D 1 Tf /E 1 Tf /G 1 Tf", Font)]
    public void Each_step_of_the_search_is_weighed(string step, int least, string content, string resources, params string[] objects)
    {
        Least(Bodies(content, resources, "", objects)).Should().Be(least, step);
    }

    [Theory]
    [InlineData("annotations and appearances", 7_179, "/Annots [6 0 R 6 0 R 7 0 R]", "<< /Subtype /Stamp /Rect [0 0 1 1] /DA (/A 1 Tf) /AP << /N 5 0 R /D 5 0 R >> >>", "<< /Subtype /Stamp /Rect [0 0 1 1] >>")]
    [InlineData("content in pieces", 8_083, "/Contents [6 0 R 6 0 R 6 0 R]", "S:/A 1 Tf", "null")]
    public void Each_step_of_a_page_s_own_entries_is_weighed(string step, int least, string entries, string sixth, string seventh)
    {
        Least(Bodies(entries.StartsWith("/Contents", StringComparison.Ordinal) ? null : "q Q", "/Font << /A 8 0 R /B 8 0 R >>", entries, "F:q Q", sixth, seventh, Font)).Should().Be(least, step);
    }

    /// <summary>
    /// The first of many values takes more than the bound: none after it is read by the search, so that each is read as many
    /// times as by a copy that looks for nothing, the cache holding too few for one read to hide another.
    /// </summary>
    [Theory]
    [InlineData("forms")]
    [InlineData("annotations")]
    [InlineData("pieces")]
    [InlineData("glyphs")]
    [InlineData("appearances")]
    [InlineData("categories")]
    public void Nothing_is_read_once_the_bound_is_spent(string shape)
    {
        const int Many = 200;
        const int First = 10;
        var wide = new string(' ', 50_000);
        var entries = string.Concat(Enumerable.Range(0, 5_000).Select(i => string.Create(CultureInfo.InvariantCulture, $"/S{i} 1 ")));
        var references = string.Join(' ', Enumerable.Range(0, Many).Select(i => $"{First + i} 0 R"));
        var named = string.Concat(Enumerable.Range(0, Many).Select(i => string.Create(CultureInfo.InvariantCulture, $"/N{i} {First + i} 0 R ")));
        var (content, resources, page, first, other) = shape switch
        {
            "forms" => (string.Concat(Enumerable.Range(0, Many).Select(i => string.Create(CultureInfo.InvariantCulture, $"/N{i} Do "))), $"/XObject << {named} >>", "", $"F:{wide}", "F:q Q"),
            "annotations" => ("q Q", "", $"/Annots [{references}]", $"<< /Subtype /Stamp /Rect [0 0 1 1] /DA ({wide}) /AP << >> >>", "<< /Subtype /Stamp /Rect [0 0 1 1] /AP << >> >>"),
            "pieces" => (null, "", $"/Contents [{references}]", $"S:{wide}", "S:q Q"),
            "glyphs" => ("/T 1 Tf", $"/Font << /T << /Subtype /Type3 /CharProcs << {named} >> >> >>", "", $"S:{wide}", "S:q Q"),
            "appearances" => ("q Q", "", $"/Annots [<< /Subtype /Stamp /Rect [0 0 1 1] /AP << /N << {entries} >> {named} >> >>]", "F:q Q", "F:q Q"),
            _ => ("q Q", $"/ExtGState << {entries} >> /Pattern 11 0 R /Shading 12 0 R /XObject 13 0 R /Font 14 0 R /Properties 15 0 R /Vendor [{string.Join(' ', Enumerable.Range(16, Many - 6).Select(i => $"{i} 0 R"))}]", "", "null", "<< /A 1 >>"),
        };
        var objects = new string[First - 5 + Many];
        Array.Fill(objects, other);
        Array.Fill(objects, "null", 0, First - 5);
        objects[First - 5] = first;
        var bodies = Bodies(content, resources, page, objects);

        var (searched, stopped) = Reads(new PdfSaveOptions());
        var (copied, _) = Reads(new PdfSaveOptions { PruneResources = false });

        stopped.Should().Be(1);
        searched.Should().Be(copied);

        (long Reads, int Stops) Reads(PdfSaveOptions options)
        {
            using var source = new OffsetCountingSource(bodies.BuildClassic(rootNumber: 1));
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 16, Limits = new PdfReaderLimits { MaxContentCheckLength = 40_000 } }).Open(source, ownsSource: false);
            var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], options).Report;
            var reads = 0L;

            for (var i = 1; i < Many; i++)
            {
                document.Reader.Index.TryGet(First + i, out var entry).Should().BeTrue();
                reads += source.Reads.GetValueOrDefault(entry.Offset - 1);
            }

            return (reads, report.Count(PdfOperationCode.ResourcesKept));
        }
    }

    [Fact]
    public void Content_is_not_decoded_past_the_bound()
    {
        const int Length = 1_000_000;
        var file = Bodies(null, "/Font << /A 5 0 R >>", "/Contents 6 0 R", Font, "S:" + new string(' ', Length)).BuildClassic(rootNumber: 1);

        (Read(prune: true) - Read(prune: false)).Should().BeLessThan(Length / 2, "the copy alone reads the stream");

        long Read(bool prune)
        {
            using var source = new OffsetCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 40_000 } }).Open(source, ownsSource: false);
            _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], new PdfSaveOptions { PruneResources = prune });
            return source.BytesRead;
        }
    }

    [Fact]
    public void Content_whose_decoding_spends_the_bound_is_not_reported_as_damaged_too()
    {
        // Two hundred kilobytes from a few hundred, then damage.
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(new byte[200_000]);
            zlib.Flush();
        }

        byte[] data = [.. output.ToArray().AsSpan(0, (int)output.Length / 2), .. Enumerable.Repeat((byte)0xFF, 50)];
        using var document = Open(Bodies(null, "/Font << /A 5 0 R >>", "/Contents 6 0 R", Font).Stream(6, "/Filter /FlateDecode", data), 20_000);

        var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report;

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.Message.Should().Contain("MaxContentCheckLength");
    }

    [Fact]
    public void The_filters_of_content_met_past_the_bound_are_not_read_ahead_of_the_copy()
    {
        // The filters and the fonts each hold a name of their own damaged: the copy meets the fonts first.
        using var document = Open(Bodies(null, "/Font 7 0 R", "/Contents 6 0 R", Font, "<< /Length 4 /Filter 8 0 R >>\nstream\n2F41\nendstream", "<< /A 5 0 R /Bad#zz 1 >>", "[/ASCIIHexDecode << /Worse#zz 1 >>]"), 1);

        _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        document.Diagnostics.Select(entry => entry.Message).Where(message => message.Contains("#23zz", StringComparison.Ordinal)).Should().SatisfyRespectively(
            first => first.Should().Contain("Bad"),
            second => second.Should().Contain("Worse"));
    }

    [Fact]
    public void Names_are_not_read_past_the_bound()
    {
        // Ten thousand names too long for the buffer on the stack, each a string once read: the first alone fit in the bound.
        const int Names = 10_000;
        const int Length = 1_000;
        var data = string.Concat(Enumerable.Repeat("/" + new string('x', Length - 1), Names));
        using var document = Open(Bodies(null, "/Font << /A 5 0 R >>", "/Contents 6 0 R", Font, "S:" + data), data.Length + 10_000);
        var output = new MemoryStream(2 * data.Length);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var report = document.Pages.Extract(output, [(PdfPageIndex)0]).Report;

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(1);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan((3L * data.Length) / 2, "the names left would take twice what the data does");
    }

    /// <summary>Content in pieces that each cut a name: every resource is kept, listed again for none of them.</summary>
    [Collection(TimingCollection.Name)]
    public class Budgets
    {
        [Fact]
        public void Pieces_that_each_cut_a_name_list_what_is_kept_once()
        {
            var names = string.Concat(Enumerable.Range(0, 100_000).Select(i => string.Create(CultureInfo.InvariantCulture, $"/F{i} 5 0 R ")));
            var pieces = string.Concat(Enumerable.Repeat("6 0 R ", 20_000));

            var whole = Time("a b");
            var cut = Time("a/b");

            cut.Should().BeLessThan((3 * whole) + TimeSpan.FromSeconds(1));

            TimeSpan Time(string piece)
            {
                using var document = Open(Bodies(null, $"/Font << {names} >>", $"/Contents [{pieces}]", Font, "S:" + piece), null);
                var started = Stopwatch.GetTimestamp();
                _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);
                return Stopwatch.GetElapsedTime(started);
            }
        }
    }

    [Fact]
    public void The_readers_tables_of_objects_far_apart_end_the_search_though_it_met_none_of_them()
    {
        var pieces = string.Concat(Enumerable.Range(1, 2_000).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i * 64} 0 R ")));
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 2_000 * 80 } })
            .Open(Bodies(null, "/Font << /A 5 0 R >>", $"/Contents [{pieces}]", Font).BuildClassic(rootNumber: 1));

        var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report;

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.Message.Should().Contain("PdfReaderLimits.MaxResourceSearchMemory");
    }

    /// <summary>A stop is reported once wherever the bound falls, though what the search was reading then cannot be read either.</summary>
    [Theory]
    [InlineData("/T 1 Tf", "/Font << /T 5 0 R /B 5 0 R >>", "<< /Type /Font /Subtype /Type3 /CharProcs << /a 6 0 R >> /Resources << /Font << /A 5 0 R >> >> >>", "1")]
    [InlineData("/F Do", "/XObject << /F 5 0 R /G 5 0 R >>", "X:/Fields", "1")]
    public void The_end_of_the_search_is_reported_once_wherever_the_bound_falls(string content, string resources, params string[] objects)
    {
        var bodies = Bodies(content, resources, "", objects);

        for (var bound = 1; bound < 9_000; bound += 8)
        {
            using var document = Open(bodies, bound);

            var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report;

            report.Count(PdfOperationCode.ResourcesKept).Should().Be(1, $"the bound is {bound}");
        }
    }

    [Fact]
    public void Each_page_whose_content_cannot_be_read_is_reported_once_where_it_has_resources()
    {
        const string Unread = "/Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents [6 0 R 6 0 R]";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>")
            .WithObject(3, $"<< {Unread} /Resources << /Font << /A 7 0 R >> >> >>")
            .WithObject(4, $"<< {Unread} /Resources << /Font << >> /ProcSet [/PDF] >> >>")
            .WithObject(5, $"<< {Unread} /Resources << /Font << /A 7 0 R >> >> >>")
            .WithObject(6, "(no stream)")
            .WithObject(7, Font);
        using var document = Open(builder, null);

        var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)2]).Report;

        report.Entries.Where(entry => entry.Code == PdfOperationCode.ResourcesKept).Select(entry => entry.PageIndex).Should().Equal((PdfPageIndex)0, (PdfPageIndex)2);
    }

    [Fact]
    public void Content_at_the_end_of_the_longest_chain_a_reader_follows_is_read()
    {
        var links = Enumerable.Range(6, 31).Select(i => $"{i + 1} 0 R");
        using var document = Open(Bodies(null, "/Font << /A 5 0 R /B 5 0 R >>", "/Contents 6 0 R", [Font, .. links, "S:/A 1 Tf"]), null);

        Kept(document).Should().Be("A");
    }

    [Fact]
    public void A_color_space_as_deep_as_is_followed_keeps_the_one_it_ends_at()
    {
        var space = string.Concat(Enumerable.Repeat("[/Indexed ", 7)) + "/A" + string.Concat(Enumerable.Repeat(" 1 <00>]", 7));
        using var document = Open(Bodies("/S cs", $"/ColorSpace << /S {space} /A /DeviceRGB /B /DeviceRGB >>", ""), null);

        Kept(document, "ColorSpace").Should().Be("S A");
    }

    private static string Kept(PdfDocument document, string category = "Font")
    {
        var output = new MemoryStream();
        var report = document.Pages.Extract(output, [(PdfPageIndex)0]).Report;
        report.Count(PdfOperationCode.ResourcesKept).Should().Be(0);
        using var extracted = new PdfReader().Open(output.ToArray());
        return string.Join(' ', extracted.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.Get(category))?.Select(entry => entry.Key.Value) ?? []);
    }

    private static long Least(TestPdfBuilder bodies)
    {
        var (low, high) = (0, 1_000_000);

        while (high - low > 1)
        {
            var bound = (low + high) / 2;
            using var document = Open(bodies, bound);

            if (document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report.Count(PdfOperationCode.ResourcesKept) == 0)
            {
                high = bound;
            }
            else
            {
                low = bound;
            }
        }

        return high;
    }

    private static PdfDocument Open(TestPdfBuilder bodies, int? bound) =>
        new PdfReader(new PdfReaderOptions { Limits = bound is { } given ? new PdfReaderLimits { MaxContentCheckLength = given } : new PdfReaderLimits() }).Open(bodies.BuildClassic(rootNumber: 1));

    /// <summary>
    /// A page of object 3 whose content, where given, is object 4, and <paramref name="objects"/> from 5: <c>S:</c> starts a stream's
    /// data, <c>F:</c> a form's, and <c>X:</c> a form's that decodes with a filter no reader knows.
    /// </summary>
    private static TestPdfBuilder Bodies(string? content, string resources, string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {(content is null ? "" : "/Contents 4 0 R")} /Resources << {resources} >> {entries} >>")
            .WithObject(4, Written("S:" + content));

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(5 + i, Written(objects[i]));
        }

        return builder;

        static string Written(string body) => body[..Math.Min(2, body.Length)] switch
        {
            "S:" => Stream("", body[2..]),
            "F:" => Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", body[2..]),
            "X:" => Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Filter /Unknown", body[2..]),
            _ => body,
        };

        static string Stream(string entries, string data) => $"<< {entries} /Length {Encoding.Latin1.GetByteCount(data)} >>\nstream\n{data}\nendstream";
    }
}
