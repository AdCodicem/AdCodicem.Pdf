using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's portfolio as a value (#1121): what <see cref="PdfDocument.Portfolio"/> reads of a collection.</summary>
public sealed class PortfolioTests
{
    private static readonly byte[] Data = Encoding.ASCII.GetBytes("data");

    [Theory]
    [InlineData("")]
    [InlineData("/Collection null")]
    [InlineData("/Collection 99 0 R")]
    [InlineData("/Collection [1 2]")]
    public void A_document_without_a_collection_is_no_portfolio(string entry)
    {
        using var document = Open(new PortfolioFile { Collection = null!, Catalog = entry }.Stored("a.txt", Data));

        document.Portfolio.Should().BeNull();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_empty_collection_lists_its_members_in_the_order_of_their_keys()
    {
        using var document = Open(new PortfolioFile().Stored("b.txt", Data, "/F (b.txt)").Stored("a.txt", Data));

        var portfolio = document.Portfolio!;

        portfolio.Members.Select(member => member.Attachment.Key).Should().Equal(document.Attachments.Select(attachment => attachment.Key));
        portfolio.Members.Should().OnlyContain(member => member.Folder == null && member.Values.Count == 0);
        portfolio.Fields.Should().BeEmpty();
        portfolio.Sort.Should().BeEmpty();
        portfolio.Folders.Should().BeEmpty();
        portfolio.InitialMember.Should().BeNull();
        portfolio.View.Should().Be(PdfPortfolioView.Details);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/D", PdfPortfolioView.Details)]
    [InlineData("/T", PdfPortfolioView.Tiles)]
    [InlineData("/H", PdfPortfolioView.Hidden)]
    [InlineData("/C", PdfPortfolioView.Navigator)]
    [InlineData("/Other", PdfPortfolioView.Details)]
    [InlineData("(T)", PdfPortfolioView.Details)]
    public void The_view_is_read_and_one_the_format_does_not_define_is_the_details(string view, PdfPortfolioView expected)
    {
        using var document = Open(new PortfolioFile { Collection = $"/View {view}" });

        document.Portfolio!.View.Should().Be(expected);
    }

    [Fact]
    public void The_fields_are_in_their_order_with_what_the_schema_says_of_each()
    {
        using var document = Open(new PortfolioFile
        {
            Collection = """
                /Schema << /Type /CollectionSchema
                  /Late << /Subtype /S /N (Late) >>
                  /Second << /Subtype /N /N (Amount) /O 2 /V false /E true >>
                  /First << /Subtype /D /O 1 >>
                  /Huge << /Subtype /S /N () /O 1e30 >>
                  /NoField 12 >>
                """,
        });

        document.Portfolio!.Fields.Should().Equal(
            new PdfPortfolioField("First", "First", PdfPortfolioFieldType.Date) { Order = 1 },
            new PdfPortfolioField("Second", "Amount", PdfPortfolioFieldType.Number) { Order = 2, IsVisible = false, IsEditable = true },
            new PdfPortfolioField("Late", "Late", PdfPortfolioFieldType.Text),
            new PdfPortfolioField("Huge", "Huge", PdfPortfolioFieldType.Text));
    }

    [Fact]
    public void A_field_s_values_are_read_by_its_type()
    {
        using var document = Open(new PortfolioFile
        {
            Collection = """
                /Schema << /T << /Subtype /S >> /N << /Subtype /N >> /D << /Subtype /D >> /X << /Subtype /S >>
                  /F << /Subtype /F >> /Desc << /Subtype /Desc >> /M << /Subtype /ModDate >> /C << /Subtype /CreationDate >>
                  /S << /Subtype /Size >> /Z << /Subtype /CompressedSize >> >>
                """,
        }
            .Stored(
                "a.txt",
                Data,
                "/F (file.txt) /Desc (A file) /CI << /T << /D (text) /P (No. ) >> /N << /D 12.5 /P (EUR ) >> /D (D:20260417100000Z) /X [1] /F (ignored) >>",
                "/Params << /Size 4 /ModDate (D:20260102) /CreationDate (D:20260101) >>")
            .Stored("b.txt", Data, "/CI << /T /Name /N 3 /D (no date) /X << /P (alone) >> >>"));

        var members = document.Portfolio!.Members;

        members[0].Values.Should().BeEquivalentTo(new Dictionary<string, PdfPortfolioValue>
        {
            ["T"] = new PdfPortfolioText("text") { Prefix = "No. " },
            ["N"] = new PdfPortfolioNumber(12.5) { Prefix = "EUR " },
            ["D"] = new PdfPortfolioDate(new DateTimeOffset(2026, 4, 17, 10, 0, 0, TimeSpan.Zero)),
            ["F"] = new PdfPortfolioText("file.txt"),
            ["Desc"] = new PdfPortfolioText("A file"),
            ["M"] = new PdfPortfolioDate(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero)),
            ["C"] = new PdfPortfolioDate(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            ["S"] = new PdfPortfolioNumber(4),
            ["Z"] = new PdfPortfolioNumber(4),
        }, options => options.PreferringRuntimeMemberTypes());
        members[1].Values["T"].Should().Be(new PdfPortfolioText("Name"));
        members[1].Values["N"].Should().Be(new PdfPortfolioNumber(3));
        members[1].Values["D"].Should().Be(new PdfPortfolioText("no date"), "a date that is none stays the text the file gives");
        members[1].Values.Should().NotContainKeys("X", "M", "C", "S", "Desc");
    }

    [Fact]
    public void A_value_of_its_own_object_serves_every_member_that_names_it_as_the_type_of_each_field_reads_it()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << /T << /Subtype /S >> /D << /Subtype /D >> >>" }
            .WithObject(500, "(D:20260417)")
            .WithObject(501, "<< /T 500 0 R /D 500 0 R >>")
            .Stored("a.txt", Data, "/CI 501 0 R")
            .Stored("b.txt", Data, "/CI 501 0 R"));

        foreach (var member in document.Portfolio!.Members)
        {
            member.Values["T"].Should().Be(new PdfPortfolioText("D:20260417"));
            member.Values["D"].Should().BeOfType<PdfPortfolioDate>();
        }
    }

    [Theory]
    [InlineData("/S /N", "one three two none")]
    [InlineData("/S /N /A false", "two three one none")]
    [InlineData("/S /N /A [false]", "two three one none")]
    [InlineData("/S [/T /N]", "three one two none")]
    [InlineData("/S [/T /N] /A [false false]", "two one three none")]
    [InlineData("/S [/T /N] /A [false]", "one two three none")]
    [InlineData("/S [/T /T /Unknown 4 /N] /A false", "two one three none")]
    [InlineData("/S (N)", "none one three two")]
    [InlineData("/S /Unknown", "none one three two")]
    public void Members_are_sorted_as_the_portfolio_says_and_one_without_a_value_comes_last(string sort, string expected)
    {
        using var document = Open(new PortfolioFile { Collection = $"/Schema << /N << /Subtype /N >> /T << /Subtype /S >> >> /Sort << {sort} >>" }
            .Stored("none", Data)
            .Stored("one", Data, "/CI << /N 1 /T (b) >>")
            .Stored("three", Data, "/CI << /N 2 /T (A) >>")
            .Stored("two", Data, "/CI << /N 10 /T (B) >>"));

        string.Join(' ', document.Portfolio!.Members.Select(member => member.Attachment.Key)).Should().Be(expected);
    }

    [Fact]
    public void Values_of_several_kinds_under_one_field_sort_numbers_then_dates_then_texts()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << /D << /Subtype /D >> >> /Sort << /S /D >>" }
            .Stored("a", Data, "/CI << /D (soon) >>")
            .Stored("b", Data, "/CI << /D (D:20260102) >>")
            .Stored("c", Data, "/CI << /D (D:20250102) >>")
            .Stored("d", Data, "/CI << /D 7 >>"));

        document.Portfolio!.Members.Select(member => member.Attachment.Key).Should().Equal("d", "c", "b", "a");
    }

    [Fact]
    public void The_sort_lists_the_fields_it_names_with_the_direction_of_each()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << /N << /Subtype /N >> /T << /Subtype /S >> >> /Sort << /S [/T /N] /A [false true] >>" });

        var portfolio = document.Portfolio!;

        portfolio.Sort.Should().Equal(new PdfPortfolioSort(portfolio.Fields[1], Ascending: false), new PdfPortfolioSort(portfolio.Fields[0], Ascending: true));
    }

    [Fact]
    public void Folders_are_a_tree_and_each_holds_the_members_its_identifier_prefixes()
    {
        using var document = Open(Folders()
            .Stored("<2>deep.txt", Data)
            .Stored("<1>first.txt", Data)
            .Stored("<3>beside.txt", Data)
            .Stored("<0>top.txt", Data)
            .Stored("<9>lost.txt", Data)
            .Stored("<x>odd.txt", Data)
            .Stored("root.txt", Data));

        var portfolio = document.Portfolio!;

        portfolio.Folders.Select(folder => folder.Name).Should().Equal("Alpha", "beta");
        portfolio.Folders[0].Description.Should().Be("The first");
        portfolio.Folders[0].Folders.Should().ContainSingle().Which.Name.Should().Be("Inner");
        portfolio.Folders[0].Members.Should().ContainSingle().Which.ToString().Should().Be("first.txt");
        portfolio.Folders[0].Folders[0].Members.Should().ContainSingle().Which.Folder!.ToString().Should().Be("Inner");
        portfolio.Members.Select(member => member.ToString()).Should().EndWith(["first.txt", "deep.txt", "beside.txt"], "a folder's members follow those of no folder, and its folders its members")
            .And.BeEquivalentTo("top.txt", "lost.txt", "<x>odd.txt", "root.txt", "first.txt", "deep.txt", "beside.txt");
        portfolio.Members.Where(member => member.FolderMissing).Should().ContainSingle().Which.ToString().Should().Be("lost.txt");
        portfolio.Members.Single(member => member.ToString() == "top.txt").Folder.Should().BeNull("the top folder is the portfolio itself");
    }

    [Fact]
    public void Without_folders_a_key_that_starts_like_a_prefix_is_a_file_s_name()
    {
        using var document = Open(new PortfolioFile().Stored("<1>first.txt", Data));

        document.Portfolio!.Members[0].ToString().Should().Be("<1>first.txt");
    }

    [Fact]
    public void Folders_that_loop_or_are_met_again_are_read_once()
    {
        using var document = Open(new PortfolioFile { Collection = "/Folders 300 0 R" }
            .WithObject(300, "<< /ID 0 /Child 301 0 R >>")
            .WithObject(301, "<< /ID 1 /Name (One) /Child 300 0 R /Next 302 0 R >>")
            .WithObject(302, "<< /ID 1 /Name (Two) /Child 301 0 R /Next 302 0 R >>")
            .Stored("<1>a.txt", Data));

        var portfolio = document.Portfolio!;

        portfolio.Folders.Select(folder => folder.Name).Should().Contain(["One", "Two"]);
        Count(portfolio.Folders).Should().BeLessThanOrEqualTo(3);
        portfolio.Members[0].Folder!.Name.Should().Be("One", "the first folder to take an identifier keeps it");

        static int Count(IReadOnlyList<PdfPortfolioFolder> folders) => folders.Sum(folder => 1 + Count(folder.Folders));
    }

    [Theory]
    [InlineData("(<1>first.txt)", "first.txt")]
    [InlineData("(root.txt)", "root.txt")]
    [InlineData("(first.txt)", "first.txt")]
    [InlineData("(absent.txt)", null)]
    [InlineData("/root.txt", null)]
    public void The_member_shown_first_is_the_one_the_portfolio_names_with_its_folder_or_without(string initial, string? expected)
    {
        var file = Folders();
        file.Collection += $" /D {initial}";
        using var document = Open(file.Stored("<1>first.txt", Data).Stored("root.txt", Data));

        document.Portfolio!.InitialMember?.ToString().Should().Be(expected);
    }

    [Fact]
    public void A_portfolio_is_read_again_only_once_its_document_changed()
    {
        using var document = Open(new PortfolioFile().Stored("a.txt", Data));
        var read = document.Portfolio;

        document.Portfolio.Should().BeSameAs(read);
        document.Attachments.Remove(document.Attachments.First());
        document.Portfolio!.Members.Should().BeEmpty();
    }

    [Fact]
    public void A_disposed_document_gives_no_portfolio()
    {
        var document = Open(new PortfolioFile());
        document.Dispose();

        document.Invoking(closed => closed.Portfolio).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData("/Schema << /T << /Subtype /S >> >>")]
    [InlineData("/Folders << /ID 0 /Child 300 0 R >>")]
    public void Past_its_guard_a_portfolio_is_read_up_to_there_and_lists_every_member(string collection)
    {
        var file = new PortfolioFile { Collection = collection }
            .WithObject(300, "<< /ID 1 /Name (One) /Next 301 0 R >>")
            .WithObject(301, "<< /ID 2 /Name (Two) /Next 302 0 R >>")
            .WithObject(302, "<< /ID 3 /Name (Three) >>")
            .Stored("<1>a.txt", Data, $"/CI << /T ({new string('a', 300)}) >>")
            .Stored("<3>b.txt", Data, $"/CI << /T ({new string('b', 300)}) >>")
            .Build();
        var limits = PdfReaderLimits.Default with { MaxPortfolioLength = 300 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        var portfolio = document.Portfolio!;

        portfolio.Members.Should().HaveCount(2);
        portfolio.Members.Should().NotContain(member => member.FolderMissing, "a folder the guard left out is not one the file lacks");
        document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(diagnostic =>
            diagnostic.Code == PdfDiagnosticCode.LimitPortfolio && diagnostic.Message.Contains("PdfReaderLimits.MaxPortfolioLength"));

        using var strict = new PdfReader(new PdfReaderOptions { Limits = limits, ThrowOnLimit = true }).Open(file);
        strict.Invoking(read => read.Portfolio).Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxPortfolioLength));

        using var whole = new PdfReader().Open(file);
        _ = whole.Portfolio;
        whole.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Each_field_and_each_text_counts_toward_the_guard()
    {
        // A field weighs 128 characters beside its key; a folder as much beside its name.
        var fields = string.Concat(Enumerable.Range(0, 10).Select(i => $"/F{i} << /Subtype /S >> "));
        Read($"/Schema << {fields} >>", 130 * 4).Fields.Should().HaveCount(4);
        Read($"/Folders << /ID 0 /Child << /ID 1 /Name ({new string('n', 1000)}) >> >>", 1127).Folders.Should().BeEmpty();
        Read($"/Folders << /ID 0 /Child << /ID 1 /Name ({new string('n', 1000)}) >> >>", 1128).Folders.Should().ContainSingle();

        static PdfPortfolio Read(string collection, int bound)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxPortfolioLength = bound } })
                .Open(new PortfolioFile { Collection = collection }.Build());
            return document.Portfolio!;
        }
    }

    [Fact]
    public void What_a_portfolio_holds_is_weighed_whole_where_it_reaches_the_guard_exactly()
    {
        // The first text brings it to the guard, which it does not pass; the second is weighed before it is left out.
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxPortfolioLength = 1000 } }).Open(
            new PortfolioFile { Collection = "/Schema << /A << /Subtype /S >> /B << /Subtype /S >> >>" }
                .Stored("a.txt", Data, $"/CI << /A ({new string('a', 710)}) /B ({new string('b', 40_960)}) >>").Build());

        document.Portfolio!.Weight.Should().Be(1000 + 40_960 + 128 + 710, "the first value is weighed again as the member's");
    }

    [Fact]
    public void Folders_that_loop_are_read_once_each_whatever_the_reader_keeps()
    {
        var loop = new PortfolioFile { Collection = "/Folders 300 0 R" }.WithObject(300, "<< /ID 0 /Child 2000 0 R >>");

        for (var i = 2000; i < 3000; i++)
        {
            loop.WithObject(i, $"<< /ID {i} /Name (n{i}) /Next {(i == 2999 ? 2000 : i + 1)} 0 R >>");
        }

        using var forgetful = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(loop.Build());
        forgetful.Portfolio!.Folders.Should().HaveCount(1000);
        forgetful.Diagnostics.Should().BeEmpty();

        // The top folder, met again below itself, holds a folder read already.
        using var own = Open(new PortfolioFile { Collection = "/Folders 300 0 R" }.WithObject(300, "<< /ID 0 /Name (Top) /Child << /ID 1 /Name (One) /Next 300 0 R >> >>"));
        own.Portfolio!.Folders.Select(folder => (folder.Name, folder.Folders.Count)).Should().BeEquivalentTo([("One", 0), ("Top", 0)]);
    }

    [Fact]
    public void Reading_the_members_stops_where_the_operation_that_asks_for_them_is_canceled()
    {
        using var document = Open(new PortfolioFile().Stored("a.txt", Data));
        document.Attachments.Count.Should().Be(1, "they are listed already");
        document.Reader.BeginOperation(new AdCodicem.Pdf.IO.OperationMonitor(null, new CancellationToken(canceled: true)));

        document.Invoking(read => read.Portfolio).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void One_text_many_members_share_counts_for_each()
    {
        var file = new PortfolioFile { Collection = "/Schema << /T << /Subtype /S >> >>" }.WithObject(500, $"({new string('a', 10_000)})");

        for (var i = 0; i < 100; i++)
        {
            file.Stored($"m{i:000}", Data, "/CI << /T 500 0 R >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxPortfolioLength = 100_000 } }).Open(file.Build());

        document.Portfolio!.Members.Count(member => member.Values.Count > 0).Should().BeInRange(1, 9);
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitPortfolio);
    }

    [Fact]
    public void Fields_no_member_gives_a_value_for_and_a_sort_by_them_count_for_each_member()
    {
        var schema = string.Concat(Enumerable.Range(0, 100).Select(i => $"/F{i} << /Subtype /S >> "));
        var sort = string.Concat(Enumerable.Range(0, 100).Select(i => $"/F{i} "));
        var file = new PortfolioFile { Collection = $"/Schema << {schema} >> /Sort << /S [{sort}] >>" };

        for (var i = 0; i < 50; i++)
        {
            file.Stored($"m{i:000}", Data, i == 7 ? "/CI << /F0 (first) >>" : string.Empty);
        }

        var bytes = file.Build();

        // The schema weighs 13 K, looking the fields up 80 K, and the sort 80 K more.
        Read(80_000).Reported.Should().Be(1, "the look-ups pass the bound");
        Read(120_000).Should().Be((1, "m000"), "the sort alone passes it, and the members stay in the order of their keys");
        Read(200_000).Should().Be((0, "m007"));

        (int Reported, string? First) Read(int bound)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxPortfolioLength = bound } }).Open(bytes);
            var portfolio = document.Portfolio!;
            portfolio.Members.Should().HaveCount(50);
            return (document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitPortfolio), portfolio.Members[0].Attachment.Key);
        }
    }

    private static PortfolioFile Folders() => new PortfolioFile { Collection = "/Folders << /ID 0 /Name (Top) /Child 300 0 R >>" }
        .WithObject(300, "<< /ID 3 /Name (beta) /Next 301 0 R >>")
        .WithObject(301, "<< /ID 1 /Name (Alpha) /Desc (The first) /Child 302 0 R >>")
        .WithObject(302, "<< /ID 2 /Name (Inner) >>");

    private static PdfDocument Open(PortfolioFile file) => new PdfReader().Open(file.Build());
}
