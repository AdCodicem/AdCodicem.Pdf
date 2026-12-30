using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Pages that say the library marked them and are not as it leaves them, by another program's hand or a hostile one's: nothing of them is
/// taken for a mark, nothing is removed, and a page stamped again is reported.
/// </summary>
public sealed class ForeignMarkTests
{
    private static readonly PdfName Marks = PdfName.Get("ADCP_Marks");
    private static readonly PdfName Contents = PdfName.Contents;
    private static readonly PdfMarkId First = (PdfMarkId)"first";
    private static readonly PdfStamper Stamper = new();

    /// <summary>What is changed in the record, by name.</summary>
    private static readonly Dictionary<string, Action<PdfDictionary>> Records = new()
    {
        ["no part"] = record => record.Remove(PdfName.Get("Part")),
        ["another part"] = record => record.Set(PdfName.Get("Part"), PdfName.Get("Prefix")),
        ["no version"] = record => record.Remove(PdfName.Get("Version")),
        ["a later version"] = record => record.Set(PdfName.Get("Version"), PdfInteger.Create(2)),
        ["no list"] = record => record.Remove(PdfName.Get("Marks")),
        ["a mark that is a number"] = record => record.Set(PdfName.Get("Marks"), new PdfArray([PdfInteger.Create(1)])),
        ["content that is a number"] = record => record.Set(Contents, PdfInteger.Create(1)),
        ["no content of the page's own list"] = record => record.Set(Contents, new PdfArray([PdfNull.Instance])),
        ["more content than there is"] = record => record.Set(Contents, new PdfArray([PdfNull.Instance, PdfNull.Instance])),
        ["no content where there is one"] = record => record.Remove(Contents),
        ["the content twice"] = record => record.Set(Contents, new PdfArray([record.GetRaw(Contents)!, record.GetRaw(Contents)!])),
        ["a matrix of five numbers"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 0, 0, 1, 0)),
        ["a matrix of seven numbers"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 0, 0, 1, 0, 0, 0)),
        ["a matrix that is a number"] = record => record.Set(PdfName.Get("Matrix"), PdfInteger.Create(1)),
        ["a matrix of names"] = record => record.Set(PdfName.Get("Matrix"), new PdfArray([.. Enumerable.Repeat<PdfObject>(PdfName.Font, 6)])),
        ["a matrix no content is written with"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 0, 0, 1, 1e300, 0)),
        ["a skewed matrix"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 1, 0, 1, 0, 0)),
        ["a matrix skewed the other way"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 0, 1, 1, 0, 0)),
        ["a turned matrix that is skewed"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 1, 1, 0, 0, 0)),
        ["a turned matrix skewed the other way"] = record => record.Set(PdfName.Get("Matrix"), Array(0, 1, 1, 1, 0, 0)),
        ["a flat matrix"] = record => record.Set(PdfName.Get("Matrix"), Array(1, 0, 0, 0, 0, 0)),
        ["a flat turned matrix"] = record => record.Set(PdfName.Get("Matrix"), Array(0, 1, 0, 0, 0, 0)),
        ["a matrix too large"] = record => record.Set(PdfName.Get("Matrix"), Array(1.1e9, 0, 0, 1, 0, 0)),
        ["a matrix too small"] = record => record.Set(PdfName.Get("Matrix"), Array(0.9e-9, 0, 0, 1, 0, 0)),
        ["a clip of three numbers"] = record => record.Set(PdfName.Get("Clip"), Array(0, 0, 1)),
        ["a clip of five numbers"] = record => record.Set(PdfName.Get("Clip"), Array(0, 0, 10, 10, 10)),
        ["a mark whose name is a number"] = record => Mark(record).Set(PdfName.Get("Id"), PdfInteger.Create(1)),
        ["a mark of an empty name"] = record => Mark(record).Set(PdfName.Get("Id"), PdfString.FromText("")),
        ["a mark of no depth"] = record => Mark(record).Remove(PdfName.Get("Depth")),
        ["a mark of another depth"] = record => Mark(record).Set(PdfName.Get("Depth"), PdfName.Get("Beside")),
        ["a mark of no stream"] = record => Mark(record).Remove(PdfName.Get("Part")),
        ["a mark of another stream"] = record => Mark(record).Set(PdfName.Get("Part"), PdfName.Get("Middle")),
        ["a mark with no span"] = record => Mark(record).Remove(PdfName.Get("Span")),
        ["a span of one number"] = record => Mark(record).Set(PdfName.Get("Span"), Array(0)),
        ["a span before the stream"] = record => Span(record, -1, 1),
        ["a span of a negative length"] = record => Span(record, 3, -1),
        ["a span past what an array holds"] = record => Span(record, 1L << 31, 0),
        ["a span longer than an array holds"] = record => Span(record, 3, 1L << 31),
        ["a span past the stream"] = record => Span(record, 1_000_000, 0),
        ["a span that ends past the stream"] = record => Span(record, 3, 1_000_000),
        ["the longest span"] = record => Span(record, 3, int.MaxValue),
        ["a span that answers the page's state"] = record => Span(record, 0, 3),
        ["a span that opens what it does not close"] = record => Span(record, 3, 40),
        ["a mark without resources"] = record => Mark(record).Remove(PdfName.Resources),
        ["a mark that names a resource of the page"] = record => Mark(record).Set(PdfName.Resources, Of(PdfName.Font, Of(PdfName.Get("F1"), PdfInteger.Create(1)))),
        ["a mark whose resources are a number"] = record => Mark(record).Set(PdfName.Resources, Of(PdfName.Font, PdfInteger.Create(1))),
        ["two marks at one place"] = record => ((PdfArray)record.Get(PdfName.Get("Marks"))!).Add(Mark(record)),
    };

    /// <summary>What is changed in the page's list of streams, by name.</summary>
    private static readonly Dictionary<string, Func<PdfDocument, PdfArray, PdfArray>> Lists = new()
    {
        ["a stream added after"] = (_, list) => new PdfArray([.. list, list[1]]),
        ["a stream added before"] = (_, list) => new PdfArray([list[1], .. list]),
        ["a stream added between"] = (_, list) => new PdfArray([list[0], list[1], list[1], list[2]]),
        ["no first stream"] = (_, list) => new PdfArray([list[1], list[2]]),
        ["no first stream, two others"] = (_, list) => new PdfArray([list[1], list[1], list[2]]),
        ["the last stream twice"] = (_, list) => new PdfArray([list[2], list[1], list[2]]),
        ["no content between"] = (_, list) => new PdfArray([list[0], list[2]]),
        ["another content between"] = (document, list) => new PdfArray([list[0], document.ReferenceTo(new PdfObjectId(5)), list[2]]),
        ["the last stream alone"] = (_, list) => new PdfArray([list[2]]),
    };

    public static TheoryData<string> RecordNames => [.. Records.Keys];

    public static TheoryData<string> ListNames => [.. Lists.Keys];

    [Theory]
    [MemberData(nameof(RecordNames))]
    public void A_record_that_is_not_the_librarys_is_no_mark(string change) => IsForeign((document, page) =>
    {
        var list = (PdfArray)page.Get(Contents)!;
        ChangeRecord(document, list[^1], Records[change]);

        // The page's content is moved as many times as the record says: what it says of it is what is refused.
        if (change.Contains("matrix", StringComparison.Ordinal))
        {
            Draw(document, list[0], content => content + "1 0 0 1 0 0 cm\n");
        }
        else if (change.Contains("clip", StringComparison.Ordinal))
        {
            Draw(document, list[0], content => content + "0 0 10 10 re W n\n");
        }
    });

    [Theory]
    [MemberData(nameof(ListNames))]
    public void Streams_that_are_not_as_the_library_leaves_them_hold_no_mark(string change) =>
        IsForeign((document, page) => page.Set(Contents, Lists[change](document, (PdfArray)page.Get(Contents)!)));

    /// <summary>A reference said again and again would have a small file say much.</summary>
    [Fact]
    public void What_the_library_writes_in_the_record_is_not_read_elsewhere()
    {
        var marks = PdfName.Get("Marks");
        Elsewhere(record => (record, marks));

        foreach (var key in new[] { "Id", "Depth", "Part", "Span", "Resources" })
        {
            Elsewhere(record => (Mark(record), PdfName.Get(key)));
        }

        Elsewhere(record => ((PdfDictionary)Mark(record).Get(PdfName.Resources)!, PdfName.Font));
        IsForeign((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record =>
            record.Set(marks, new PdfArray([document.AddObject(Mark(record))]))));
        IsForeign((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record =>
            Mark(record).Set(PdfName.Get("Span"), new PdfArray([.. ((PdfArray)Mark(record).Get(PdfName.Get("Span"))!).Select(document.AddObject)]))));

        static void Elsewhere(Func<PdfDictionary, (PdfDictionary Holder, PdfName Key)> find) =>
            IsForeign((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record =>
            {
                Mark(record).Set(PdfName.Resources, ((PdfDictionary)Mark(record).Get(PdfName.Resources)!).Clone());
                var (holder, key) = find(record);
                holder.Set(key, document.AddObject(holder.GetRaw(key)!));
            }));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public void What_another_program_draws_in_the_librarys_streams_is_not_lost(int stream, bool atEnd) => IsForeign((document, page) =>
    {
        const string Drawn = " 1 0 0 rg 5 5 m 50 5 l 50 50 l f\n";
        var list = (PdfArray)page.Get(Contents)!;
        var reference = (PdfReference)list[stream];

        if (!atEnd && stream == 2)
        {
            // What is before the mark moves it.
            ChangeRecord(document, reference, record => Span(record, ((PdfInteger)((PdfArray)Mark(record).Get(PdfName.Get("Span"))!)[0]).Value + Drawn.Length,
                ((PdfInteger)((PdfArray)Mark(record).Get(PdfName.Get("Span"))!)[1]).Value));
        }

        Draw(document, reference, content => atEnd ? content + Drawn : Drawn + content);
    });

    /// <summary>What the record says is the mark's leaves nothing open for what follows.</summary>
    [Theory]
    [InlineData("q\n")]
    [InlineData("Q\n")]
    [InlineData("(open")]
    public void A_mark_that_does_not_stand_alone_is_not_believed(string added) => IsForeign((document, page) =>
    {
        var last = ((PdfArray)page.Get(Contents)!)[^1];
        var length = ((PdfStream)last.Resolve()).Decode().Length;
        ChangeRecord(document, last, record =>
        {
            var start = ((PdfInteger)((PdfArray)Mark(record).Get(PdfName.Get("Span"))!)[0]).Value;
            Span(record, start, length - start + added.Length);
        });
        Draw(document, last, content => content + added);
    });

    [Fact]
    public void A_first_stream_that_does_not_say_it_is_the_librarys_is_not_removed() => IsForeign((document, page) =>
    {
        var first = (PdfReference)((PdfArray)page.Get(Contents)!)[0];
        var stream = (PdfStream)first.Resolve();
        var dictionary = stream.Dictionary.Clone();
        _ = dictionary.Remove(Marks);
        document.SetObject(first.Id, new PdfStream(dictionary, stream.Data));
    });

    [Fact]
    public void Two_streams_around_nothing_are_not_the_librarys() => IsForeign((document, page) =>
    {
        var list = (PdfArray)page.Get(Contents)!;
        ChangeRecord(document, list[^1], record => record.Remove(Contents));
        page.Set(Contents, new PdfArray([list[0], list[^1]]));
    });

    /// <summary>What it decodes to is all there, and its checksum says it is not what was written.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_stream_whose_checksum_disagrees_is_not_believed(int stream) => IsForeign((document, page) =>
    {
        var reference = (PdfReference)((PdfArray)page.Get(Contents)!)[stream];
        var held = (PdfStream)reference.Resolve();
        using var output = new MemoryStream();

        using (var flate = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            flate.Write(held.Decode().Span);
        }

        var data = output.ToArray();
        data[^1] ^= 0xFF;
        var dictionary = held.Dictionary.Clone();
        dictionary.Set(PdfName.Filter, PdfName.Get("FlateDecode"));
        document.SetObject(reference.Id, new PdfStream(dictionary, PdfStreamData.FromMemory(data)));
    });

    /// <summary>The record says where the page's content goes: a move it does not say is another program's.</summary>
    [Theory]
    [InlineData(0, "0.5 0 0 0.5 10 10 cm\n")]
    [InlineData(0, "0 0 10 10 re W n\n")]
    [InlineData(2, "0.5 0 0 0.5 10 10 cm\n")]
    [InlineData(2, "0 0 10 10 re W n\n")]
    public void A_page_another_program_moved_in_the_librarys_streams_is_left_moved(int stream, string moved) =>
        IsForeign((document, page) => Draw(document, ((PdfArray)page.Get(Contents)!)[stream], content => content + moved));

    [Fact]
    public void A_move_the_record_says_and_the_stream_does_not_make_is_not_believed()
    {
        IsForeign((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record => record.Set(PdfName.Get("Matrix"), Array(2, 0, 0, 2, 0, 0))));
        IsForeign((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record => record.Set(PdfName.Get("Clip"), Array(0, 0, 10, 10))));
    }

    /// <summary>What a caller drew has none.</summary>
    [Fact]
    public void A_mark_without_a_name_is_kept_and_not_found()
    {
        using var document = Marked((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record => Mark(record).Remove(PdfName.Get("Id"))));
        Stamper.Find(document).Should().BeEmpty();
        Stamper.Remove(document, First).Should().Be(0);
        Stamper.Stamp(document, Line("second"));
        var (bytes, result) = Save(document);

        result.Report.Count(PdfOperationCode.ForeignMark).Should().Be(0);
        using var saved = new PdfReader().Open(bytes);
        var page = StampedPage.Of(saved);
        ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text).Should().Equal("COPY 1", "COPY 1");
    }

    [Fact]
    public void One_stream_that_is_no_list_can_say_it_and_a_stream_that_does_not_decode()
    {
        IsForeign((document, page) =>
        {
            var last = ((PdfArray)page.Get(Contents)!)[^1];
            page.Set(Contents, last);
        });
        IsForeign((document, page) => Damage(document, ((PdfArray)page.Get(Contents)!)[^1]));
        IsForeign((document, page) => Damage(document, ((PdfArray)page.Get(Contents)!)[0]));
        IsForeign((document, page) =>
        {
            var last = (PdfReference)((PdfArray)page.Get(Contents)!)[^1];
            var stream = (PdfStream)last.Resolve();
            var dictionary = stream.Dictionary.Clone();
            dictionary.Set(Marks, PdfInteger.Create(1));
            document.SetObject(last.Id, new PdfStream(dictionary, stream.Data));
        });

        static void Damage(PdfDocument document, PdfObject reference)
        {
            var id = ((PdfReference)reference).Id;
            var dictionary = ((PdfStream)reference.Resolve()).Dictionary.Clone();
            document.SetObject(id, new PdfStream(dictionary, PdfStreamData.FromMemory("zz"u8.ToArray())));
        }
    }

    [Fact]
    public void A_record_as_the_library_writes_it_is_read_whatever_wrote_it()
    {
        // The same values, written otherwise: what tells ours is what they say.
        using var document = Marked((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record =>
        {
            record.Set(PdfName.Get("Matrix"), Array(0, 1e9, -1e-9, 0, 5, 5));
            record.Set(PdfName.Get("Clip"), Array(0, 0, 10, 10));
            record.Set(Contents, new PdfArray([record.GetRaw(Contents)!]));
            Draw(document, ((PdfArray)page.Get(Contents)!)[0], content => content + "0 1000000000 -0.000000001 0 5 5 cm\n0 0 10 10 re W n\n");
        }));

        Stamper.Find(document).Should().ContainSingle().Which.Id.Should().Be(First);
    }

    [Fact]
    public void A_page_that_says_nothing_is_not_reported()
    {
        using var document = new PdfReader().Open(Page().BuildClassic(1));
        Stamper.Stamp(document, Line("second"));
        Save(document).Result.Report.Count(PdfOperationCode.ForeignMark).Should().Be(0);
    }

    [Fact]
    public void Pages_that_name_the_same_marks_again_and_again_weigh()
    {
        // One marked page's streams, which every other page names.
        const int Pages = 400;
        using var document = Marked((_, _) => { });
        var list = (PdfArray)document.Pages[(PdfPageIndex)0].Dictionary.Get(Contents)!;
        var kids = new PdfArray();
        var root = (PdfReference)document.Catalog!.GetRaw(PdfName.Pages)!;

        for (var page = 0; page < Pages; page++)
        {
            var own = document.Pages[(PdfPageIndex)0].Dictionary.Clone();
            own.Set(Contents, list);
            var id = new PdfObjectId(1000 + page);
            document.SetObject(id, own);
            kids.Add(document.ReferenceTo(id));
        }

        var tree = ((PdfDictionary)root.Resolve()).Clone();
        tree.Set(PdfName.Kids, kids);
        tree.Set(PdfName.Count, PdfInteger.Create(Pages));
        document.SetObject(root.Id, tree);
        var bytes = Save(document).Bytes;

        using var whole = new PdfReader().Open(bytes);
        Stamper.Find(whole).Should().ContainSingle().Which.Pages.Should().HaveCount(Pages);
        using var bounded = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 20_000 } }).Open(bytes);
        FluentActions.Invoking(() => Stamper.Find(bounded)).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");
        var stamp = PdfExhibitStamp.CreateBuilder().Line("{piece}").InsertSeparators().Build();
        FluentActions.Invoking(() => Stamper.Stamp(bounded, stamp, [new PdfPiece(PdfExhibitNumber.Create("1"))])).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");
        bounded.Changes.Should().BeNull();
        FluentActions.Invoking(() => Stamper.Remove(bounded, First)).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => new PdfStamper(options => options.RefuseReplacement()).Stamp(bounded, Line("second"))).Should().Throw<PdfLimitExceededException>();
        bounded.Reader.CountsReloads.Should().BeFalse();
        bounded.Changes.Should().BeNull();
    }

    [Fact]
    public void Reading_a_marked_page_weighs_its_streams_its_record_and_what_they_decode_to()
    {
        using var document = Marked((_, _) => { });
        var list = (PdfArray)document.Pages[(PdfPageIndex)0].Dictionary.Get(Contents)!;
        var record = ((PdfStream)list[^1].Resolve()).Dictionary.GetDictionary(Marks)!;
        var weights = new List<long>();
        var reader = new PageMarkReader(document.Reader, weights.Add);

        reader.Of(list).Should().BeOfType<PageMarkReader.Ours>();
        weights.Should().HaveCount(4).And.AllSatisfy(weight => weight.Should().BeGreaterThanOrEqualTo(0, "the file holds what is read once"));
        weights[..2].Should().Equal(3 * 16, PageResources.WeightOf(record));

        weights.Clear();
        reader.Of(list).Should().BeOfType<PageMarkReader.Ours>();
        weights[..2].Should().Equal(3 * 16, PageResources.WeightOf(record));
        weights[2..].Should().HaveCount(2).And.AllSatisfy(weight => weight.Should().BePositive());
    }

    /// <summary>Streams long to parse, which the pages go round, are loaded again for each once the cache holds them no longer.</summary>
    [Fact]
    public void Streams_loaded_again_for_the_marks_weigh()
    {
        const int Streams = 100;
        const int Pages = 5 * Streams;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(1000, Pages).Select(number => $"{number} 0 R"))}] /Count {Pages} /MediaBox [0 0 200 200] >>")
            .Stream(3, "/ADCP_Marks << /Part /Prefix >>", "q");

        for (var stream = 0; stream < Streams; stream++)
        {
            _ = builder.Stream(100 + stream, $"/Junk [{string.Concat(Enumerable.Repeat("0 ", 1000))}]", "q Q");
        }

        for (var page = 0; page < Pages; page++)
        {
            _ = builder.WithObject(1000 + page, $"<< /Type /Page /Parent 2 0 R /Contents [3 0 R {100 + (page % Streams)} 0 R] >>");
        }

        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 200_000 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits, ObjectCacheCapacity = 64 }).Open(builder.BuildClassic(1));
        FluentActions.Invoking(() => Stamper.Find(document)).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");

        // Each held once is read from the file once.
        using var cached = new PdfReader(new PdfReaderOptions { Limits = limits, ObjectCacheCapacity = 10_000 }).Open(builder.BuildClassic(1));
        Stamper.Find(cached).Should().BeEmpty();
    }

    private static void IsForeign(Action<PdfDocument, PdfDictionary> change)
    {
        using var document = Marked(change);
        var before = Encoding.Latin1.GetString(Save(document).Bytes);

        Stamper.Find(document).Should().BeEmpty();
        Stamper.Remove(document, First).Should().Be(0);
        Encoding.Latin1.GetString(Save(document).Bytes).Should().Be(before, "nothing is removed");

        var had = ((PdfArray?)(document.Pages[(PdfPageIndex)0].Dictionary.Get(Contents) as PdfArray))?.Count ?? 1;
        Stamper.Stamp(document, Line("second"));
        var (bytes, result) = Save(document);
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ForeignMark).Should().ContainSingle().Which
            .Should().Match<PdfOperationEntry>(entry => entry.PageIndex == (PdfPageIndex)0 && entry.Message.StartsWith("The page at index 0 has a stream", StringComparison.Ordinal));

        using var saved = new PdfReader().Open(bytes);
        saved.WasRepaired.Should().BeFalse();
        ((PdfArray)saved.Pages[(PdfPageIndex)0].Dictionary.Get(Contents)!).Count.Should().Be(had + 2, "every stream the page had is between ours");
        Stamper.Find(saved).Should().ContainSingle().Which.Id.Value.Should().Be("second");
        Stamper.Remove(saved, (PdfMarkId)"second").Should().Be(1);
        using var given = new PdfReader().Open(Save(saved).Bytes);
        using var expected = new PdfReader().Open(Encoding.Latin1.GetBytes(before));
        TestSupport.PdfGraphComparer.Compare(expected, given).Should().BeNull("the page is as it was");
    }

    /// <summary>The library writes the entry where the page is a separator alone: false says it is none, as its absence does.</summary>
    [Fact]
    public void A_page_that_says_it_is_no_separator_is_a_page_of_its_piece()
    {
        using var document = Marked((document, page) => ChangeRecord(document, ((PdfArray)page.Get(Contents)!)[^1], record => Mark(record).Set(PdfName.Get("Separator"), PdfBoolean.False)));
        var stamp = PdfExhibitStamp.CreateBuilder().Line("{piece}").KnownAs(First.Value).Build();

        Stamper.Find(document).Should().ContainSingle();
        Stamper.Stamp(document, stamp, [new PdfPiece(PdfExhibitNumber.Create("1"))]).Should().ContainSingle().Which.Pages.Should().Equal((PdfPageIndex)0);
    }

    /// <summary>Gives a document whose page the library marked, and <paramref name="change"/> changed, read from a file.</summary>
    private static PdfDocument Marked(Action<PdfDocument, PdfDictionary> change)
    {
        using var plain = new PdfReader().Open(Page().BuildClassic(1));
        Stamper.Stamp(plain, Line(First.Value));
        using var output = new MemoryStream();
        _ = plain.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        using var marked = new PdfReader().Open(output.ToArray());
        var page = marked.Pages[(PdfPageIndex)0].Dictionary.Clone();
        change(marked, page);
        marked.SetObject(new PdfObjectId(3), page);
        return new PdfReader().Open(Save(marked).Bytes);
    }

    private static void ChangeRecord(PdfDocument document, PdfObject reference, Action<PdfDictionary> change)
    {
        var id = ((PdfReference)reference).Id;
        var stream = (PdfStream)reference.Resolve();
        var dictionary = stream.Dictionary.Clone();
        var record = ((PdfDictionary)dictionary.Get(Marks)!).Clone();
        var mark = Mark(record).Clone();
        record.Set(PdfName.Get("Marks"), new PdfArray([mark]));
        change(record);
        dictionary.Set(Marks, record);
        document.SetObject(id, new PdfStream(dictionary, stream.Data));
    }

    private static void Draw(PdfDocument document, PdfObject reference, Func<string, string> change)
    {
        var stream = (PdfStream)reference.Resolve();
        var dictionary = stream.Dictionary.Clone();
        _ = dictionary.Remove(PdfName.Filter);
        document.SetObject(((PdfReference)reference).Id, new PdfStream(dictionary, PdfStreamData.FromMemory(Encoding.Latin1.GetBytes(change(Encoding.Latin1.GetString(stream.Decode().Span))))));
    }

    private static PdfDictionary Mark(PdfDictionary record) => (PdfDictionary)((PdfArray)record.Get(PdfName.Get("Marks"))!)[0];

    private static void Span(PdfDictionary record, long start, long length) =>
        Mark(record).Set(PdfName.Get("Span"), new PdfArray([PdfInteger.Create(start), PdfInteger.Create(length)]));

    private static PdfArray Array(params double[] values) => new([.. values.Select(value => new PdfReal(value))]);

    private static PdfDictionary Of(PdfName key, PdfObject value)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(key, value);
        return dictionary;
    }

    private static PdfStamp Line(string id) => PdfStamp.CreateBuilder().Line("COPY {page}").KnownAs(id).Build();

    private static TestPdfBuilder Page() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Keep 5 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /ProcSet [/PDF] >> >>")
        .Stream(4, "", "0 0 10 10 re f")
        .Stream(5, "", "0 0 1 1 re f");

    private static (byte[] Bytes, PdfSaveResult Result) Save(PdfDocument document)
    {
        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite });
        return (output.ToArray(), result);
    }
}
