using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A number the file names counts toward what new objects are numbered above only within the document's
/// <see cref="PdfReaderLimits.MaxIndexEntries"/> above the highest number its index defines: a huge one — a damaged or hostile
/// file's <c>/Size</c>, or a stray reference — is left out and reported once, so that numbers are left to give (#662), and
/// new numbers skip each number left out, the numbers between given (#667).
/// </summary>
public sealed class NamedNumberBoundTests
{
    private static readonly PdfName Note = PdfName.Get("Note");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    /// <summary>The ways a file names a huge number, each in a file defining objects 1 to 5.</summary>
    public static TheoryData<string> HugeNames { get; } = new()
    {
        "size 2147483647",
        "size 2147483649",
        "size 9223372036854775807",
        "object",
        "trailer",
    };

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void A_huge_number_the_file_names_leaves_numbers_to_give_and_is_reported_once(string shape)
    {
        using var document = new PdfReader().Open(Huge(shape));

        var added = document.AddObject(PdfString.FromText("note"));
        var second = document.AddObject(PdfNull.Instance);

        added.Id.Should().Be(new PdfObjectId(6), "the huge number is left out, and 5 is the highest defined");
        second.Id.Should().Be(new PdfObjectId(7));
        Reports(document.Diagnostics).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void An_update_past_a_huge_number_reopens_with_the_new_object(string shape)
    {
        using var document = new PdfReader().Open(Huge(shape));
        NoteInCatalog(document);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        Reports(document.Diagnostics).Should().Be(1);
        using var updated = new PdfReader().Open(output.ToArray());
        updated.GetObject(6).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
        updated.Catalog!.Get(Note).Should().BeOfType<PdfString>();
    }

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void A_full_rewrite_past_a_huge_number_reopens_with_the_new_object(string shape)
    {
        using var document = new PdfReader().Open(Huge(shape));
        NoteInCatalog(document);

        var output = new MemoryStream();
        document.Save(output);

        Reports(document.Diagnostics).Should().Be(1);
        using var rewritten = new PdfReader().Open(output.ToArray());
        rewritten.WasRepaired.Should().BeFalse();
        rewritten.Catalog!.Get(Note).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
    }

    [Fact]
    public void An_update_that_numbers_its_own_objects_past_a_huge_size_is_not_refused()
    {
        using var document = new PdfReader().Open(Huge("size 2147483649"));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader().Open(output.ToArray());
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(6));
        Reports(document.Diagnostics).Should().Be(1);
    }

    [Theory]
    [InlineData("/Size 26", 26, 0)]
    [InlineData("/Size 27", 6, 1)]
    [InlineData("/Info 25 0 R", 26, 0)]
    [InlineData("/Info 26 0 R", 6, 1)]
    public void A_trailers_number_counts_up_to_the_limit_above_the_highest_defined(string trailer, int expected, int reports)
    {
        // The highest number defined is 5: with 20 index entries, 25 is the highest that counts.
        var text = trailer.StartsWith("/Info", StringComparison.Ordinal)
            ? Text(Small(trailer))
            : Text(Small()).Replace("/Size 6", trailer, StringComparison.Ordinal);
        using var document = new PdfReader(Limited(20)).Open(Encoding.Latin1.GetBytes(text));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Theory]
    [InlineData("[25 0 R]", 26, 0)]
    [InlineData("[26 0 R]", 6, 1)]
    [InlineData("[26 0 R 27 0 R 15 0 R]", 16, 1)]
    [InlineData("[25 0 R 26 0 R]", 27, 1)]
    [InlineData("[25 0 R 26 0 R 30 0 R 1 0 R]", 27, 1)]
    public void A_reference_inside_an_object_counts_up_to_the_limit_above_the_highest_defined(string body, int expected, int reports)
    {
        // A number counted at the window's top and one left out just past it: the first number given skips the one left out.
        using var document = new PdfReader(Limited(20)).Open(Small(extra: body));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Theory]
    [InlineData(24, 25, 0)]
    [InlineData(25, 5, 1)]
    public void The_object_stream_a_compressed_entry_names_counts_up_to_the_limit_above_the_highest_defined(int stream, int expected, int reports)
    {
        // Objects 0 to 3 and object 4 placed in object stream `stream`: the highest number defined is 4.
        using var document = new PdfReader(Limited(20)).Open(CompressedIn(stream));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Fact]
    public void New_numbers_skip_each_number_left_out_and_give_the_numbers_between()
    {
        using var document = new PdfReader(Limited(20)).Open(Small(extra: "[26 0 R 40 0 R 26 0 R 41 0 R]"));

        var given = Add(document, 36);

        given.Should().Equal([.. Enumerable.Range(6, 39).Where(number => number is not (26 or 40 or 41))]);
        document.GetObject(26).Should().BeOfType<PdfNull>();
        document.GetObject(40).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void A_hostile_file_naming_a_number_past_the_window_and_a_huge_size_leaves_every_other_number_to_give()
    {
        // #667: a small file naming 1001 0 R, past a third of its length, and /Size 2147483647 skips those two numbers alone,
        // not the whole range between them.
        var text = Text(Small(extra: "[1001 0 R]")).Replace("/Size 6", "/Size 2147483647", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        var given = Add(document, 1100);

        given.Should().Equal([.. Enumerable.Range(6, 1101).Where(number => number != 1001)]);
        Reports(document.Diagnostics).Should().Be(1);
        Report(document.Diagnostics).Message.Should().Contain("Object number 1001,").And.Contain("(the highest left out is 2147483646)")
            .And.Contain("skip each number left out when they reach it.");
    }

    [Fact]
    public void Numbers_left_out_repeated_many_times_are_kept_once_each()
    {
        var names = string.Join(' ', Enumerable.Repeat("27 0 R 26 0 R", 40));
        using var document = new PdfReader(Limited(20)).Open(Small(extra: $"[{names} 29 0 R]"));

        Add(document, 23).Should().Equal([.. Enumerable.Range(6, 20), 28, 30, 31]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Past_the_limit_on_the_numbers_kept_new_numbers_skip_from_the_last_kept_to_above_the_highest(bool descending)
    {
        // Seventy numbers left out, 26 to 95 in either order, and 200: the twenty least, 26 to 45, are kept one by one, and
        // past them new numbers skip to 201. Gathered past the room, the least are kept: a lower number met later still is,
        // a higher one is not.
        var order = descending ? Enumerable.Range(26, 70).Reverse() : Enumerable.Range(26, 70);
        var names = string.Join(' ', order.Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        using var document = new PdfReader(Limited(20)).Open(Small(extra: $"[{names} 200 0 R]"));

        Add(document, 22).Should().Equal([.. Enumerable.Range(6, 20), 201, 202]);
        Report(document.Diagnostics).Message.Should().Contain("Object number 26,").And.Contain("(the highest left out is 200)")
            .And.EndWith("; more than 20 numbers are left out, and past the last kept, 45, new objects skip to above the highest.");
    }

    [Fact]
    public void An_update_numbers_its_own_objects_between_the_numbers_left_out_once_the_numbers_below_are_spent()
    {
        using var document = new PdfReader(Limited(20)).Open(Small(extra: "[26 0 R 28 0 R]"));
        Add(document, 20);
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("A"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("a"u8.ToArray())));
        catalog.Set(PdfName.Get("B"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("b"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader(Limited(40)).Open(output.ToArray());
        int[] numbers = [((PdfReference)updated.Catalog![PdfName.Get("A")]!).Id.Number, ((PdfReference)updated.Catalog[PdfName.Get("B")]!).Id.Number];
        numbers.Should().BeEquivalentTo([27, 29]);
        updated.GetObject(26).Should().BeOfType<PdfNull>();
        updated.GetObject(28).Should().BeOfType<PdfNull>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_scan_the_guard_cuts_gives_no_number_whatever_throw_on_limit_says(bool throwOnLimit)
    {
        // Objects 20 to 27 lie in turn in object streams 10 and 11, which the scan decodes again past a guard of one pass: it
        // reads 24 and 26 as null, and cannot see the 150 they name. A number given could be 150, which their reference would
        // then read: none is given (#667), and nothing is kept, as when the guard throws. An update scans as AddObject does,
        // and numbers its own objects alike. Within the default guard, 150 is seen, and new numbers start above it.
        (int, string)[] members = [.. Enumerable.Range(20, 8).Select(number => (number, number is 24 or 26 ? "[150 0 R]" : "(x)"))];
        var file = SaveTests.Alternating(members, SaveTests.Catalog(string.Empty), "/Root 1 0 R /Info 2147483647 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 }, ThrowOnLimit = throwOnLimit };

        using (var document = new PdfReader(options).Open(file))
        {
            var refusal = FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<PdfLimitExceededException>().Which;

            refusal.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
            refusal.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectStreamDecodePasses));
            refusal.Message.Should().EndWith("Raise PdfReaderLimits.MaxObjectStreamDecodePasses to read past it.");
            document.Changes!.IsEmpty.Should().BeTrue("nothing is recorded");
            Reports(document.Diagnostics).Should().Be(0, "a scan the guard cut reports nothing, as one it stopped");

            // The next call scans again, and numbers from what it sees: the objects the first read are cached, and the streams
            // decoded once each suffice.
            document.AddObject(PdfNull.Instance).Id.Number.Should().Be(151);
            Reports(document.Diagnostics).Should().Be(1);
        }

        using (var document = new PdfReader(options).Open(file))
        {
            var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
            catalog.Set(PdfName.Get("S"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("s"u8.ToArray())));
            document.SetObject(new PdfObjectId(1), catalog);
            var output = new MemoryStream();

            FluentActions.Invoking(() => document.Save(output, Incremental)).Should().Throw<PdfLimitExceededException>()
                .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes, "the update numbers the stream as AddObject would");
        }

        using var whole = new PdfReader().Open(file);
        whole.AddObject(PdfNull.Instance).Id.Number.Should().Be(151);
        Reports(whole.Diagnostics).Should().Be(1);
    }

    [Fact]
    public void Numbers_taken_together_skip_the_numbers_the_file_names_as_numbers_taken_one_by_one()
    {
        // Numbers 25 and 26 are named past a window of 20: both ways give the same six numbers, past them.
        using var document = new PdfReader(Limited(20)).Open(Small(extra: "[25 0 R 26 0 R]"));
        using var alone = new PdfReader(Limited(20)).Open(Small(extra: "[25 0 R 26 0 R]"));
        var one = Enumerable.Range(0, 6).Select(_ => alone.AddObject(PdfNull.Instance).Id).ToArray();

        document.NumberObjects(6).Should().Equal(one).And.NotContain([new PdfObjectId(25), new PdfObjectId(26)]);
        document.AddObject(PdfNull.Instance).Id.Should().Be(alone.AddObject(PdfNull.Instance).Id);
    }

    [Fact]
    public void Numbers_taken_together_are_refused_whole_by_a_scan_the_guard_cuts()
    {
        // As AddObject: objects 24 and 26, which name 150, read as null past the guard, so that none is given (#667), and
        // nothing is recorded. The next call scans again, and numbers past 150.
        (int, string)[] members = [.. Enumerable.Range(20, 8).Select(number => (number, number is 24 or 26 ? "[150 0 R]" : "(x)"))];
        var file = SaveTests.Alternating(members, SaveTests.Catalog(string.Empty), "/Root 1 0 R /Info 2147483647 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file);

        FluentActions.Invoking(() => document.NumberObjects(2)).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        document.Changes!.IsEmpty.Should().BeTrue("nothing is recorded");
        document.NumberObjects(2).Should().Equal(new PdfObjectId(151), new PdfObjectId(152));
    }

    [Fact]
    public void An_update_numbers_its_own_objects_past_a_number_left_out_next_to_the_window()
    {
        using var document = new PdfReader(Limited(20)).Open(Small(extra: "[25 0 R 26 0 R]"));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader(Limited(20)).Open(output.ToArray());
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(27));
        updated.GetObject(25).Should().BeOfType<PdfNull>();
        updated.GetObject(26).Should().BeOfType<PdfNull>();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_number_counts_up_to_a_third_of_the_files_length(int past, bool counts)
    {
        // qpdf ignores an object number of a third of the file's length or more: a new number stays below it.
        var length = Small(trailer: "/Info 100 0 R").Length;
        var number = (length / 3) + past;
        number.ToString(CultureInfo.InvariantCulture).Length.Should().Be(3, "the file's length does not change with the number");
        using var document = new PdfReader().Open(Small(trailer: $"/Info {number} 0 R"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(counts ? number + 1 : 6);
        Reports(document.Diagnostics).Should().Be(counts ? 0 : 1);
    }

    [Theory]
    [InlineData("size", "named by a trailer's /Size,")]
    [InlineData("trailer", "named by a reference in a trailer,")]
    [InlineData("object", "named by a reference inside object 5,")]
    public void The_report_names_the_least_number_left_out_and_where_the_file_names_it(string shape, string where)
    {
        using var document = new PdfReader().Open(Huge(shape == "size" ? "size 2147483647" : shape));

        document.AddObject(PdfNull.Instance);

        var message = Report(document.Diagnostics).Message;
        message.Should().Contain(shape == "size" ? "Object number 2147483646," : "Object number 2147483647,");
        message.Should().Contain(where);
        message.Should().Contain("PdfReaderLimits.MaxIndexEntries, 8388607,").And.Contain("the index defines, 5, or past a third of the file's length,");
        message.Should().NotContain("highest left out");
    }

    [Fact]
    public void The_report_names_the_least_and_the_highest_number_left_out()
    {
        using var document = new PdfReader(Limited(100)).Open(Small(trailer: "/Info 902 0 R", extra: "[901 0 R << /A 900 0 R >>]"));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 900, named by a reference inside object 5 (the highest left out is 902),");
    }

    [Fact]
    public void The_report_names_a_compressed_entrys_object_stream()
    {
        using var document = new PdfReader(Limited(20)).Open(CompressedIn(200));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 200, named as the object stream of compressed object 4,");
    }

    [Fact]
    public void A_scan_a_guard_stops_reports_nothing()
    {
        var input = Small(trailer: "/Info 2147483647 0 R", extra: "[[[[[[1 0 R]]]]]]");
        var limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 };
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = limits }).Open(input);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<PdfLimitExceededException>();

        Reports(document.Diagnostics).Should().Be(0);
    }

    [Fact]
    public void A_number_the_index_defines_past_the_window_is_named_without_report()
    {
        // Object 500, defined in a file of a few hundred bytes, lies past a third of its length; the catalog names it.
        using var document = new PdfReader().Open(DefinedPastAThird());

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(501);
        Reports(document.Diagnostics).Should().Be(0);
    }

    [Fact]
    public void The_report_names_where_the_least_number_left_out_is_first_named()
    {
        using var document = new PdfReader(Limited(20)).Open(Small(trailer: "/Info 900 0 R", extra: "[900 0 R]"));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 900, named by a reference in a trailer,");
    }

    [Fact]
    public void A_number_above_the_range_left_out_is_not_brought_back_into_it()
    {
        using var document = new PdfReader(Limited(20)).Open(Small(extra: "[26 0 R]"));
        document.SetObject(new PdfObjectId(50), PdfNull.Instance);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(51);
    }

    [Fact]
    public void The_highest_int_the_file_names_is_never_given_when_new_numbers_reach_it()
    {
        // The last number a new object can take is kept among the numbers left out and skipped, which leaves none to give.
        using var document = new PdfReader().Open(Huge("object"));
        document.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Past_the_limit_on_the_numbers_kept_a_single_number_beyond_the_last_kept_is_skipped()
    {
        // Twenty-one numbers left out, 26 to 46: the twenty least are kept, and 46, the last and highest, is skipped alone.
        var names = string.Join(' ', Enumerable.Range(26, 21).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        using var document = new PdfReader(Limited(20)).Open(Small(extra: $"[{names}]"));

        Add(document, 22).Should().Equal([.. Enumerable.Range(6, 20), 47, 48]);
    }

    [Fact]
    public void A_number_left_out_past_the_highest_int_takes_no_room_among_the_numbers_kept()
    {
        // /Size 2147483649 names 2147483648, which no new object can take: the twenty numbers below it, 26 to 45, are all kept
        // one by one, and no number past them is skipped.
        var names = string.Join(' ', Enumerable.Range(26, 20).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var text = Text(Small(extra: $"[{names}]")).Replace("/Size 6", "/Size 2147483649", StringComparison.Ordinal);
        using var document = new PdfReader(Limited(20)).Open(Encoding.Latin1.GetBytes(text));

        Add(document, 22).Should().Equal([.. Enumerable.Range(6, 20), 46, 47]);
        Report(document.Diagnostics).Message.Should().NotContain("past the last kept");
    }

    [Fact]
    public void A_number_left_out_that_comes_once_the_room_is_full_of_as_many_as_the_limit_is_still_kept()
    {
        // Seventeen numbers left out under a limit of sixteen, the least last: the room fills with the sixteen first, and 26 still
        // takes the place of 42, which is skipped past the last kept, 41.
        var names = string.Join(' ', Enumerable.Range(26, 17).Reverse().Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        using var document = new PdfReader(Limited(16)).Open(Small(extra: $"[{names}]"));

        Add(document, 22).Should().Equal([.. Enumerable.Range(6, 20), 43, 44]);
    }

    [Theory]
    [InlineData(5, 100, 600, 105)]
    [InlineData(5, 100, 300, 100)]
    [InlineData(500, 100, 300, 100)]
    public void The_window_is_the_tighter_of_the_limit_above_the_highest_defined_and_a_third_of_the_length(long defined, int limit, long length, long ceiling) =>
        ReferencedNumbers.Ceiling(defined, limit, length).Should().Be(ceiling);

    [Fact]
    public void The_highest_int_named_once_the_room_compacts_to_one_number_is_still_kept()
    {
        // Sixteen copies of 2147483646 fill the room, which keeps one once rid of repeats; 2147483647, met then, is kept too:
        // nothing was dropped yet, and new numbers skip both, leaving none.
        var names = string.Concat(Enumerable.Repeat("2147483646 0 R ", 16)) + "2147483647 0 R";
        using var document = new PdfReader().Open(Small(extra: $"[{names}]"));
        document.SetObject(new PdfObjectId(int.MaxValue - 2), PdfNull.Instance);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>(
            "the two numbers above the caller's are both named");
    }

    [Fact]
    public void Many_distinct_numbers_left_out_are_gathered_in_about_linear_time()
    {
        // A hundred thousand distinct numbers past the window: gathered, sorted once each time the room fills and then grown,
        // they take milliseconds; sorted at every number, they would take minutes.
        var names = string.Join(' ', Enumerable.Range(1_000_000, 100_000).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        using var document = new PdfReader().Open(Small(extra: $"[{names}]"));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(6);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_number_left_out_named_again_and_again_takes_one_place_whatever_the_count()
    {
        // A million references to one number past the window: rid of repeats each time the room fills, it holds a few
        // numbers, not one place a reference. What the scan allocates beyond reading the object is a few kilobytes.
        var names = string.Concat(Enumerable.Repeat("100000000 0 R ", 1_000_000));
        var file = Small(extra: $"[{names}]");
        long read;

        using (var reading = new PdfReader().Open(file))
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = reading.GetObject(5);
            read = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        using var document = new PdfReader().Open(file);
        var start = GC.GetAllocatedBytesForCurrentThread();

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(6);

        (GC.GetAllocatedBytesForCurrentThread() - start - read).Should().BeLessThan(2_000_000, "the numbers left out are kept once each");
    }

    private static void NoteInCatalog(PdfDocument document)
    {
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(Note, document.AddObject(PdfString.FromText("note")));
        document.SetObject(new PdfObjectId(1), catalog);
    }

    private static List<int> Add(PdfDocument document, int count)
    {
        var given = new List<int>(count);

        for (var i = 0; i < count; i++)
        {
            given.Add(document.AddObject(PdfNull.Instance).Id.Number);
        }

        return given;
    }

    private static int Reports(PdfDiagnostics diagnostics)
    {
        var count = 0;

        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.ObjectNumberPastIndex)
            {
                diagnostic.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
                count++;
            }
        }

        return count;
    }

    private static PdfDiagnostic Report(PdfDiagnostics diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.ObjectNumberPastIndex)
            {
                return diagnostic;
            }
        }

        throw new InvalidOperationException("No report.");
    }

    private static PdfReaderOptions Limited(int entries) => new() { Limits = PdfReaderLimits.Default with { MaxIndexEntries = entries } };

    /// <summary>A file defining objects 1 to 5 that names a huge number in the way <paramref name="shape"/> says.</summary>
    private static byte[] Huge(string shape) => shape switch
    {
        "object" => Small(extra: "[2147483647 0 R]"),
        "trailer" => Small(trailer: "/Info 2147483647 0 R"),
        _ => Encoding.Latin1.GetBytes(Text(Small()).Replace("/Size 6", "/Size " + shape["size ".Length..], StringComparison.Ordinal)),
    };

    private static byte[] Small(string? trailer = null, string? extra = null) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Title (Original) >>")
            .WithObject(5, extra ?? "<< /N 5 >>")
            .BuildClassic(1, trailerEntries: trailer);

    /// <summary>Objects 1 to 3 and a cross-reference stream placing object 4 in object stream <paramref name="stream"/>, which nothing defines.</summary>
    private static byte[] CompressedIn(int stream)
    {
        var file = new MemoryStream();
        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
        var offsets = new long[4];
        Write("%PDF-1.5\n");
        offsets[1] = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        offsets[3] = file.Position;
        var rows = new MemoryStream();

        void Row(byte type, long second, int third)
        {
            rows.WriteByte(type);
            rows.Write([(byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third]);
        }

        Row(0, 0, 65_535);
        Row(1, offsets[1], 0);
        Row(1, offsets[2], 0);
        Row(1, offsets[3], 0);
        Row(2, stream, 0);
        Write($"3 0 obj\n<< /Type /XRef /Size 5 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{offsets[3]}\n%%EOF\n");
        return file.ToArray();
    }

    /// <summary>Objects 1, 2 and 500, the catalog naming 500, indexed by a cross-reference stream whose /Index skips to 500.</summary>
    private static byte[] DefinedPastAThird()
    {
        var file = new MemoryStream();
        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.5\n");
        var one = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Extra 500 0 R >>\nendobj\n");
        var two = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var five = file.Position;
        Write("500 0 obj\n<< /N 500 >>\nendobj\n");
        var three = file.Position;
        var rows = new MemoryStream();

        void Row(byte type, long second, int third)
        {
            rows.WriteByte(type);
            rows.Write([(byte)(second >> 8), (byte)second, (byte)third]);
        }

        Row(0, 0, 255);
        Row(1, one, 0);
        Row(1, two, 0);
        Row(1, three, 0);
        Row(1, five, 0);
        Write($"3 0 obj\n<< /Type /XRef /Size 501 /Index [0 4 500 1] /W [1 2 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{three}\n%%EOF\n");
        file.Length.Should().BeLessThan(1500, "object 500 lies past a third of the file's length");
        return file.ToArray();
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);
}
