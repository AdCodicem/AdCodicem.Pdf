using System.Reflection;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document generated page by page (ADR 72): its structure, what it says of itself, its refusals, and what it holds in memory.</summary>
public class PdfGeneratorTests
{
    private static readonly PdfDocumentInformation Described = PdfDocumentInformation.CreateBuilder()
        .Titled("Été & <co>")
        .WrittenBy("A; B")
        .About("Accounts")
        .IndexedUnder("due, owed")
        .CreatedWith("Word")
        .ProducedBy("AdCodicem")
        .CreatedOn(new DateTimeOffset(2026, 12, 29, 8, 30, 0, TimeSpan.FromHours(1)))
        .ModifiedOn(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero))
        .Build();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    [InlineData(PdfOutputVersion.Pdf17, false)]
    [InlineData(PdfOutputVersion.Pdf20, true)]
    [InlineData(PdfOutputVersion.Pdf20, false)]
    public void A_generated_document_is_sound_and_has_the_pages_added(PdfOutputVersion version, bool compress)
    {
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                document.AddPage(PdfPageSize.A4).DrawText("One", 72, 700, GeneratedText.Helvetica);
                document.AddPage(PdfPageSize.Letter.Landscape()).DrawText("Two", 72, 500, GeneratedText.Helvetica);
                document.AddPage(PdfPageSize.A5);
            },
            new PdfGenerationOptions { Version = version, Compress = compress });

        using var read = new PdfReader().Open(file);
        read.Diagnostics.Should().BeEmpty();
        read.Version.ToString().Should().Be(version == PdfOutputVersion.Pdf20 ? "2.0" : "1.7");
        read.Pages.Select(page => (page.MediaBox.Width, page.MediaBox.Height)).Should().Equal((595.276, 841.89), (792, 612), (419.528, 595.276));
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();
        Encoding.Latin1.GetString(file).Contains("/FlateDecode", StringComparison.Ordinal).Should().Be(compress);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(1025)]
    public void Any_number_of_pages_stands_in_a_balanced_tree_in_their_order(int count)
    {
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                for (var i = 0; i < count; i++)
                {
                    document.AddPage(new PdfPageSize(100 + i, 100));
                }
            },
            PdfGenerationOptions.Default);

        using var read = new PdfReader().Open(file);
        read.Pages.Count.Should().Be(count);
        read.Pages.Select(page => page.MediaBox.Width).Should().Equal(Enumerable.Range(100, count).Select(width => (double)width));
        read.Diagnostics.Should().BeEmpty();
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();

        var depth = 0;

        for (var node = read.Pages[(PdfPageIndex)0].Dictionary; node.GetDictionary(PdfName.Parent) is { } parent; node = parent)
        {
            parent.GetArray(PdfName.Kids).Should().NotBeNull().And.Subject.As<PdfArray>().Count.Should().BeInRange(1, 32);
            depth++;
        }

        depth.Should().Be(count switch { <= 32 => 1, <= 1024 => 2, _ => 3 });
    }

    [Fact]
    public async Task The_same_calls_give_the_same_bytes_and_the_asynchronous_ones_too()
    {
        var synchronous = GeneratedText.Generate(Draw, PdfGenerationOptions.Default).File;

        GeneratedText.Generate(Draw, PdfGenerationOptions.Default).File.Should().Equal(synchronous);

        using var refusing = new AsynchronousStream();
        var written = new PdfGenerator().Begin(refusing);
        DrawFirst(await written.AddPageAsync(PdfPageSize.A4, Token));
        var reference = AddForm(written);
        (await written.AddPageAsync(PdfPageSize.A4, Token)).Content.DrawForm(reference);
        refusing.Length.Should().BePositive("a page finished is given to the stream");
        (await written.FinishAsync(cancellationToken: Token)).Diagnostics.Should().BeEmpty();
        refusing.ToArray().Should().Equal(synchronous);

        static void Draw(IPdfDocumentWriter document)
        {
            DrawFirst(document.AddPage(PdfPageSize.A4));
            var form = AddForm(document);
            document.AddPage(PdfPageSize.A4).Content.DrawForm(form);
        }

        // Long enough, compressed, for more than the writer holds before it gives any.
        static void DrawFirst(IPdfPageWriter page) => page.DrawText(new string(new Random(1).GetItems<char>("abcdefghijklmnopqrstuvwxyz0123456789", 100_000)), 10, 10, GeneratedText.Helvetica);

        static PdfFormReference AddForm(IPdfDocumentWriter document)
        {
            var form = new PdfFormWriter(new PdfRectangle(0, 0, 10, 10));
            form.Content.Rectangle(0, 0, 5, 5).Fill();
            return document.AddForm(form);
        }
    }

    [Fact]
    public async Task A_first_page_writes_nothing_to_a_stream_that_takes_asynchronous_writes_only()
    {
        using var refusing = new AsynchronousStream();
        var document = new PdfGenerator().Begin(refusing);
        document.AddPage(PdfPageSize.A4).DrawText("One page", 10, 10, GeneratedText.Helvetica);

        await document.FinishAsync(cancellationToken: Token);

        refusing.Length.Should().BePositive();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_form_is_compressed_as_the_pages_are(bool compress)
    {
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                var form = new PdfFormWriter(new PdfRectangle(0, 0, 100, 100));

                for (var i = 0; i < 50; i++)
                {
                    form.Content.Rectangle(i, 0, 1, 77).Fill();
                }

                document.AddPage(PdfPageSize.A4).Content.DrawForm(document.AddForm(form));
            },
            new PdfGenerationOptions { Compress = compress });

        file.AsSpan().IndexOf("49 0 1 77 re"u8).Should().Match(at => at >= 0 != compress);
        using var read = new PdfReader().Open(file);
        read.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Resources).GetDictionary(PdfName.Get("XObject")).Should().HaveCount(1);
    }

    [Fact]
    public async Task A_call_made_before_the_task_of_the_last_completes_is_refused()
    {
        using var slow = new SlowStream();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(slow);
        document.AddPage(PdfPageSize.A4).DrawText(new string('a', 100_000), 0, 0, GeneratedText.Helvetica);

        var pending = document.AddPageAsync(PdfPageSize.A4, Token).AsTask();
        pending.IsCompleted.Should().BeFalse();
        FluentActions.Invoking(() => document.AddForm(new PdfFormWriter(PdfRectangle.A4))).Should().Throw<InvalidOperationException>().WithMessage("*await its task*");
        FluentActions.Invoking(() => document.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("*await its task*");

        slow.Resume.SetResult();
        await pending;
        document.Finish(cancellationToken: Token);
        using var read = new PdfReader().Open(slow.ToArray());
        read.Pages.Should().HaveCount(2);
        read.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_form_added_after_a_page_is_written_at_once_and_one_added_before_is_held()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(output);

        document.AddForm(Heavy());
        output.Length.Should().Be(0);
        document.AddPage(PdfPageSize.A4);

        // The form is larger than the buffer in front of the stream, where lighter objects wait.
        var before = output.Length;
        before.Should().BePositive();
        document.AddForm(Heavy());
        output.Length.Should().BeGreaterThan(before);
    }

    [Fact]
    public async Task What_was_held_is_given_once_whatever_comes_after()
    {
        using var mixed = new MemoryStream();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(mixed);
        document.AddForm(Heavy());
        document.AddPage(PdfPageSize.A4);
        await document.AddPageAsync(PdfPageSize.A4, Token);
        document.Finish(cancellationToken: Token);

        mixed.ToArray().Should().Equal(GeneratedText.Generate(all =>
        {
            all.AddForm(Heavy());
            all.AddPage(PdfPageSize.A4);
            all.AddPage(PdfPageSize.A4);
        }).File);
    }

    [Fact]
    public async Task A_call_made_before_the_document_is_given_whole_is_refused()
    {
        using var slow = new SlowStream();
        var document = new PdfGenerator().Begin(slow);
        document.AddPage(PdfPageSize.A4);

        var pending = document.FinishAsync(cancellationToken: Token).AsTask();
        pending.IsCompleted.Should().BeFalse();
        FluentActions.Invoking(() => document.AddForm(new PdfFormWriter(PdfRectangle.A4))).Should().Throw<InvalidOperationException>().WithMessage("*await its task*");

        slow.Resume.SetResult();
        await pending;
        FluentActions.Invoking(() => document.AddForm(new PdfFormWriter(PdfRectangle.A4))).Should().Throw<InvalidOperationException>().WithMessage("*finished*");
    }

    [Fact]
    public void A_page_whose_document_failed_refuses_what_is_drawn_on_it()
    {
        using var full = new FailingStream();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(full);
        var page = document.AddPage(PdfPageSize.A4);

        FluentActions.Invoking(() => document.AddForm(Heavy())).Should().Throw<IOException>();
        FluentActions.Invoking(() => page.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The page is finished.");
    }

    [Fact]
    public void An_object_of_another_document_is_refused_even_where_this_one_has_its_number()
    {
        PdfFormReference? other = null;
        GeneratedText.Generate(document =>
        {
            other = document.AddForm(new PdfFormWriter(PdfRectangle.A4));
            document.AddPage(PdfPageSize.A4);
        });

        GeneratedText.Generate(document =>
        {
            document.AddForm(new PdfFormWriter(PdfRectangle.A4)).Reference.Id.Should().Be(other!.Reference.Id);
            var form = new PdfFormWriter(PdfRectangle.A4);
            form.Content.DrawForm(other);
            FluentActions.Invoking(() => document.AddForm(form)).Should().Throw<ArgumentException>();
            document.AddPage(PdfPageSize.A4);
        });
    }

    [Fact]
    public void A_rectangle_past_the_numbers_of_a_file_is_refused_whichever_edge()
    {
        GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);

            foreach (var bad in new[] { -1e300, 1e300 })
            {
                foreach (var rectangle in new[] { new PdfRectangle(bad, 0, 9, 9), new(0, bad, 9, 9), new(0, 0, bad, 9), new(0, 0, 9, bad) })
                {
                    FluentActions.Invoking(() => page.DrawText("", rectangle, GeneratedText.Helvetica)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("rectangle");
                }
            }
        });
    }

    [Fact]
    public async Task The_two_ways_to_write_may_be_mixed()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);

        document.AddPage(PdfPageSize.A4).DrawText("1", 10, 10, GeneratedText.Helvetica);
        output.Length.Should().Be(0, "nothing is given before a page is finished");
        (await document.AddPageAsync(PdfPageSize.A4, Token)).DrawText("2", 10, 10, GeneratedText.Helvetica);
        document.AddPage(PdfPageSize.A4).DrawText("3", 10, 10, GeneratedText.Helvetica);
        (await document.AddPageAsync(PdfPageSize.A4, Token)).DrawText("4", 10, 10, GeneratedText.Helvetica);
        document.Finish(cancellationToken: Token);

        output.ToArray().Should().Equal(GeneratedText.Generate(
            all =>
            {
                for (var i = 1; i < 5; i++)
                {
                    all.AddPage(PdfPageSize.A4).DrawText($"{i}", 10, 10, GeneratedText.Helvetica);
                }
            },
            PdfGenerationOptions.Default).File);
    }

    [Fact]
    public void A_document_says_of_itself_what_the_options_say()
    {
        var id = new PdfDocumentId("0123456789abcdef"u8, "fedcba9876543210"u8);
        var options = PdfGenerationOptions.CreateBuilder().DescribedBy(information => information.Titled("Été")).SetDocumentId(id).Build();

        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), options).File);
        using var silent = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4)).File);

        read.Trailer.GetDictionary(PdfName.Info)!.GetText(PdfName.Get("Title")).Should().Be("Été");
        read.Trailer.GetArray(PdfName.Get("ID"))!.Select(part => ((PdfString)part).Bytes.ToArray()).Should().BeEquivalentTo([id.Permanent.ToArray(), id.Changing.ToArray()], order => order.WithStrictOrdering());
        silent.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
        silent.Trailer.GetArray(PdfName.Get("ID"))!.Count.Should().Be(2, "an identifier is derived from the bytes");
    }

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void A_document_asks_of_a_viewer_what_the_options_give(PdfOutputVersion version)
    {
        var preferences = PdfViewerPreferences.CreateBuilder().PrintUnscaled().ShowDocumentTitle().PrintCopies(2).Build();
        using var read = new PdfReader().Open(GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4), new PdfGenerationOptions { Version = version, ViewerPreferences = preferences }).File);

        read.ViewerPreferences.Should().Be(preferences);
        read.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Nothing_asked_of_a_viewer_is_not_written()
    {
        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), PdfGenerationOptions.Default).File);

        read.Catalog!.ContainsKey(PdfName.Get("ViewerPreferences")).Should().BeFalse();
        FluentActions.Invoking(() => new PdfGenerationOptions { ViewerPreferences = null! }).Should().Throw<ArgumentNullException>().WithParameterName("ViewerPreferences");
    }

    [Fact]
    public void An_information_that_says_nothing_is_not_written()
    {
        var options = new PdfGenerationOptions { Information = new PdfDocumentInformation() };

        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), options).File);

        read.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
        read.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
    }

    /// <summary>
    /// XMP leads in 2.0, which keeps the two dates of the dictionary alone, and is in step with it in 1.7 (ADR 40): a save of the same
    /// version finds nothing to bring in step or to move, and our own validation nothing to say.
    /// </summary>
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true, "Title Author Subject Keywords Creator Producer CreationDate ModDate")]
    [InlineData(PdfOutputVersion.Pdf17, false, "Title Author Subject Keywords Creator Producer CreationDate ModDate")]
    [InlineData(PdfOutputVersion.Pdf20, true, "CreationDate ModDate")]
    [InlineData(PdfOutputVersion.Pdf20, false, "CreationDate ModDate")]
    public async Task What_a_document_says_of_itself_is_in_xmp_and_as_its_version_has_it_in_the_dictionary(PdfOutputVersion version, bool compress, string kept)
    {
        var options = new PdfGenerationOptions { Version = version, Compress = compress, Information = Described };

        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), options);

        report.Diagnostics.Should().BeEmpty();
        using var read = new PdfReader().Open(file);
        read.Trailer.GetDictionary(PdfName.Info)!.Select(entry => entry.Key.Value).Should().Equal(kept.Split(' '));
        var metadata = read.Catalog!.Get(PdfName.Metadata).Should().BeOfType<PdfStream>().Subject;
        metadata.Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse("a reader that knows no PDF finds the packet by its text");
        var packet = XmpPacketReader.Read(metadata.Data.GetBytes().Span, out _);
        XmpPropertyInfo.All.Select(property => packet!.ValueOf(property.Property)).Should().Equal(
            "Été & <co>", "A; B", "Accounts", "due, owed", "Word", "AdCodicem", null, "2026-12-29T08:30:00+01:00", "2026-12-29T09:00:00Z");
        read.Save(new MemoryStream(), new PdfSaveOptions(), cancellationToken: Token).Diagnostics.Should().BeEmpty();
        new PdfValidator().Validate(read, cancellationToken: Token).Findings.Should().BeEmpty();

        using var asynchronous = new MemoryStream();
        using var document = new PdfGenerator(options).Begin(asynchronous);
        await document.AddPageAsync(PdfPageSize.A4, Token);
        await document.FinishAsync(cancellationToken: Token);
        asynchronous.ToArray().Should().Equal(file);
    }

    /// <summary>What says nothing is in no packet: an empty text is kept in the dictionary of a 1.7 document alone.</summary>
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    [InlineData(PdfOutputVersion.Pdf20, false)]
    public void An_empty_title_makes_no_packet(PdfOutputVersion version, bool kept)
    {
        var options = new PdfGenerationOptions { Version = version, Information = new PdfDocumentInformation { Title = string.Empty } };

        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), options).File);

        read.Trailer.ContainsKey(PdfName.Info).Should().Be(kept);
        read.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
    }

    [Fact]
    public void A_form_is_written_once_and_drawn_by_any_page_and_any_form()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var inner = new PdfFormWriter(new PdfRectangle(0, 0, 10, 10));
            inner.Content.Rectangle(0, 0, 10, 10).Fill();
            var first = document.AddForm(inner);
            first.Reference.Resolve().Should().Be(PdfNull.Instance, "a document under way keeps nothing it wrote");
            var outer = new PdfFormWriter(new PdfRectangle(0, 0, 20, 20));
            outer.Content.DrawForm(first);
            document.AddPage(PdfPageSize.A4).Content.DrawForm(first);
            var second = document.AddForm(outer);
            document.AddPage(PdfPageSize.A4).Content.DrawForm(second);
        });

        using var read = new PdfReader().Open(file);
        var one = Form(read.Pages[(PdfPageIndex)0].Dictionary);
        var two = Form(read.Pages[(PdfPageIndex)1].Dictionary);
        Form(two.Dictionary).Should().BeSameAs(one);
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();

        static PdfStream Form(PdfDictionary holder) =>
            holder.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X1")).Should().BeOfType<PdfStream>().Subject;
    }

    [Fact]
    public void Content_that_draws_an_object_of_another_document_is_refused()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        var other = new PdfGenerator().Begin(new MemoryStream());
        var foreign = other.AddForm(new PdfFormWriter(new PdfRectangle(0, 0, 10, 10)));
        var form = new PdfFormWriter(new PdfRectangle(0, 0, 10, 10));
        form.Content.DrawForm(foreign);

        FluentActions.Invoking(() => document.AddForm(form)).Should().Throw<ArgumentException>().WithParameterName("form").WithMessage("*which this document did not give*");
        FluentActions.Invoking(() => document.AddForm(new PdfRectangle(0, 0, 10, 10), drawn => drawn.Content.DrawForm(foreign)))
            .Should().Throw<ArgumentException>().WithParameterName("draw").WithMessage("*which this document did not give*");
        document.AddPage(PdfPageSize.A4).Content.DrawForm(foreign);
        FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4)).Should().Throw<ArgumentException>().WithMessage("*which this document did not give*");
        FluentActions.Invoking(() => document.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("The document failed earlier*");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void Content_that_names_an_object_never_given_is_refused()
    {
        var never = new PdfGenerator().Begin(Stream.Null);
        var given = never.AddForm(new PdfFormWriter(new PdfRectangle(0, 0, 10, 10)));
        never.AddPage(PdfPageSize.A4).Content.DrawForm(new PdfFormReference(new PdfReference(new PdfObjectId(given.Reference.Id.Number + 1, 0), given.Reference.Source)));

        FluentActions.Invoking(() => never.Finish(cancellationToken: Token)).Should().Throw<ArgumentException>().WithMessage("*which this document did not give*");
    }

    [Fact]
    public void A_document_names_its_own_objects_as_they_are_and_none_within_another()
    {
        var document = new GeneratedDocument(Stream.Null, PdfGenerationOptions.Default);
        var id = new PdfObjectId(3, 0);

        document.MapNothing(id).Should().Be(id);
        document.TryMap(id, out var mapped).Should().BeTrue();
        mapped.Should().Be(id);
        FluentActions.Invoking(() => document.MapStream(new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(new byte[1]))))
            .Should().Throw<ArgumentException>().WithMessage("*holds a stream*");
    }

    [Fact]
    public void A_form_is_drawn_as_a_page_is_and_shown_by_any_page()
    {
        var (file, report) = GeneratedText.Generate(document =>
        {
            var letterhead = document.AddForm(new PdfRectangle(0, 0, 595, 60), form =>
            {
                form.DrawText("ACME", 40, 24, GeneratedText.Helvetica);
                form.DrawText("Two words", new PdfRectangle(40, 0, 70, 24), GeneratedText.Helvetica).Remaining.Length.Should().Be(0);
                form.Content.Rectangle(0, 0, 595, 1).Fill();
            });

            for (var i = 0; i < 2; i++)
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.Content.DrawForm(letterhead);
                page.DrawText("Body", 72, 700, GeneratedText.Helvetica);
            }
        });

        report.Diagnostics.Should().BeEmpty();
        using var read = new PdfReader().Open(file);
        var first = Resources(read.Pages[(PdfPageIndex)0].Dictionary);
        var second = Resources(read.Pages[(PdfPageIndex)1].Dictionary);
        var form = first.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X1")).Should().BeOfType<PdfStream>().Subject;
        second.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X1")).Should().BeSameAs(form);
        Font(Resources(form.Dictionary)).Should().BeSameAs(Font(first)).And.BeSameAs(Font(second), "a font is written once, whatever draws with it");
        FormLines(file).Should().Contain(["(ACME) Tj", "(Two ) Tj", "(words) Tj", "0 0 595 1 re"]);
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();

        static PdfDictionary Resources(PdfDictionary holder) => holder.GetDictionary(PdfName.Resources)!;
        static PdfDictionary Font(PdfDictionary resources) => resources.GetDictionary(PdfName.Get("Font"))!.GetDictionary(PdfName.Get("F1"))!;
    }

    /// <summary>It is at its place in the file once filled, whatever was written after the pages that show it.</summary>
    [Fact]
    public void A_form_that_is_reserved_is_shown_before_it_is_drawn()
    {
        var (file, report) = GeneratedText.Generate(document =>
        {
            var form = document.ReserveForm(new PdfRectangle(0, 0, 100, 20));

            for (var i = 0; i < 2; i++)
            {
                document.AddPage(PdfPageSize.A4).Content.DrawForm(form.Form);
            }

            form.Fill(drawn => drawn.DrawText("2 pages", 1, 2, GeneratedText.Helvetica));
            FluentActions.Invoking(() => form.Fill(_ => Assert.Fail("A form that is filled is not drawn."))).Should().Throw<InvalidOperationException>().WithMessage("*filled already*");
        });

        report.Diagnostics.Should().BeEmpty();
        using var read = new PdfReader().Open(file);
        FormLines(file).Should().Contain("(2 pages) Tj");
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_form_that_was_not_drawn_is_still_to_be()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        var box = new PdfRectangle(0, 0, 100, 20);
        var (form, other) = (document.ReserveForm(box), document.ReserveForm(box));
        var foreign = new PdfGenerator().Begin(new MemoryStream()).AddForm(new PdfFormWriter(box));
        document.AddPage(PdfPageSize.A4).Content.DrawForm(form.Form);

        FluentActions.Invoking(() => document.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("*are not filled: 2 *");
        FluentActions.Invoking(() => form.Fill(Fail)).Should().Throw<TimeoutException>();
        FluentActions.Invoking(() => form.Fill(drawn => drawn.Content.DrawForm(foreign))).Should().Throw<ArgumentException>().WithParameterName("draw");
        FluentActions.Invoking(() => form.Fill((Action<IPdfCanvas>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.ReserveForm(new PdfRectangle(0, 0, 0, 20))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => other.Fill(_ => other.Fill(_ => { }))).Should().Throw<InvalidOperationException>().WithMessage("*filled already*");
        FluentActions.Invoking(() => document.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("*are not filled: 1 *");
        form.Fill(_ => { });
        document.Finish(cancellationToken: Token);

        FluentActions.Invoking(() => document.ReserveForm(box)).Should().Throw<InvalidOperationException>().WithMessage("*finished*");
        using var read = new PdfReader().Open(output.ToArray());
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();

        static void Fail(IPdfCanvas canvas) => throw new TimeoutException();
    }

    /// <summary>Whichever of the forms is drawn last, and by whatever it is that it comes to draw itself.</summary>
    [Fact]
    public void A_form_that_would_draw_itself_is_refused_and_is_still_to_be_drawn()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        var box = new PdfRectangle(0, 0, 100, 20);
        var (form, other) = (document.ReserveForm(box), document.ReserveForm(box));
        document.AddPage(PdfPageSize.A4).Content.DrawForm(form.Form);
        var inner = document.AddForm(box, drawn => drawn.Content.DrawForm(form.Form).DrawForm(form.Form));
        var outer = document.AddForm(box, drawn => drawn.Content.DrawForm(inner));
        other.Fill(drawn => drawn.Content.DrawForm(outer).DrawForm(inner));
        var plain = document.AddForm(box, drawn => drawn.DrawText("plain", 0, 0, GeneratedText.Helvetica));
        var last = document.ReserveForm(box);

        foreach (var drawn in new[] { form.Form, inner, outer, other.Form })
        {
            FluentActions.Invoking(() => form.Fill(canvas => canvas.Content.DrawForm(drawn))).Should().Throw<ArgumentException>().WithParameterName("draw").WithMessage("*draws itself*");
        }

        form.Fill(drawn => drawn.Content.DrawForm(plain).DrawForm(last.Form));
        FluentActions.Invoking(() => last.Fill(drawn => drawn.Content.DrawForm(other.Form))).Should().Throw<ArgumentException>().WithMessage("*draws itself*");
        last.Fill(drawn => drawn.Content.DrawForm(plain));
        document.Finish(cancellationToken: Token);

        using var read = new PdfReader().Open(output.ToArray());
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();
    }

    [Fact]
    public void The_text_of_a_form_undoes_what_was_set_where_it_is_shown()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var form = document.AddForm(new PdfRectangle(0, 0, 100, 20), form => form.DrawText("a", 1, 2, GeneratedText.Helvetica));
            document.AddPage(PdfPageSize.A4).Content.SetFillColor(PdfColor.White).SetCharacterSpacing(9).SetTextRise(4).DrawForm(form);
        });

        FormLines(file).Should().Equal("q", "0 g", "/F1 10 Tf", "0 Tc", "0 Tw", "100 Tz", "0 Tr", "0 Ts", "BT", "1 2 Td", "(a) Tj", "ET", "Q");
    }

    [Fact]
    public void A_character_a_form_misses_is_a_box_or_a_refusal_as_on_a_page()
    {
        var (file, report) = GeneratedText.Generate(document =>
        {
            var form = document.AddForm(new PdfRectangle(0, 0, 100, 20), form => form.DrawText("\u4E2D", 0, 0, GeneratedText.Helvetica));
            document.AddPage(PdfPageSize.A4).Content.DrawForm(form);
        });

        FormLines(file).Should().Contain("/Span <</ActualText <FEFF4E2D>>> BDC");
        report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Code.Should().Be(PdfDiagnosticCode.TextCodePointNotCovered);

        using var output = new MemoryStream();
        var refusing = new PdfGenerator(options => options.RefuseMissingCharacters().StoreUncompressed()).Begin(output);
        refusing.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => refusing.AddForm(new PdfRectangle(0, 0, 100, 20), form => form.DrawText("\u4E2D", 0, 0, GeneratedText.Helvetica)))
            .Should().Throw<ArgumentException>().WithMessage("*U+4E2D*");

        // The form is left out, and nothing else.
        refusing.Finish(cancellationToken: Token);
        output.ToArray().AsSpan().IndexOf("/Form"u8).Should().Be(-1);
        using var read = new PdfReader().Open(output.ToArray());
        read.Pages.Should().ContainSingle();
        read.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_form_takes_no_call_once_it_is_drawn_or_given_up()
    {
        var document = new PdfGenerator().Begin(Stream.Null);
        IPdfCanvas? kept = null;
        var box = new PdfRectangle(0, 0, 9, 9);

        document.AddForm(box, form => kept = form);
        FluentActions.Invoking(() => kept!.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The form is finished.");
        FluentActions.Invoking(() => kept!.Content.Save()).Should().Throw<InvalidOperationException>();

        FluentActions.Invoking(() => document.AddForm(box, Fail)).Should().Throw<TimeoutException>();
        FluentActions.Invoking(() => kept!.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The form is finished.");

        FluentActions.Invoking(() => document.AddForm(box, form => form.Content.Save())).Should().Throw<InvalidOperationException>().WithMessage("*Restore answers each Save*");
        FluentActions.Invoking(() => document.AddForm(box, Fail)).Should().Throw<TimeoutException>();
        FluentActions.Invoking(() => kept!.Content).Should().Throw<InvalidOperationException>().WithMessage("The form is finished.");
        document.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => document.AddForm(box, form =>
        {
            document.Finish(cancellationToken: Token);
            form.DrawText("a", 0, 0, GeneratedText.Helvetica);
        })).Should().ThrowExactly<InvalidOperationException>().WithMessage("The document is finished.");
        var other = new PdfGenerator().Begin(Stream.Null);
        other.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => other.AddForm(box, _ => other.Finish(cancellationToken: Token))).Should().Throw<InvalidOperationException>().WithMessage("The document is finished.");
        FluentActions.Invoking(() => document.AddForm(box, _ => Assert.Fail("The form of a finished document is not drawn."))).Should().Throw<InvalidOperationException>().WithMessage("The document is finished.");

        void Fail(IPdfCanvas form)
        {
            kept = form;
            throw new TimeoutException();
        }
    }

    [Fact]
    public void A_form_may_be_drawn_with_forms_added_while_it_is_and_a_page_be_drawn_on_meanwhile()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            var outer = document.AddForm(new PdfRectangle(0, 0, 100, 20), form =>
            {
                form.DrawText("outer", 0, 0, GeneratedText.Helvetica);
                form.Content.DrawForm(document.AddForm(new PdfRectangle(0, 0, 50, 20), inner => inner.DrawText("inner", 0, 0, GeneratedText.Helvetica)));
                page.DrawText("page", 0, 0, GeneratedText.Helvetica);
            });
            page.Content.DrawForm(outer);
        });

        GeneratedText.Content(file).Should().Contain("(page) Tj");
        FormLines(file).Should().Contain("(outer) Tj").And.NotContain("(page) Tj");
        using var read = new PdfReader().Open(file);
        new PdfValidator().Validate(read).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_form_is_drawn_by_a_lambda_of_one_call_or_of_a_block_and_by_a_method()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var box = new PdfRectangle(0, 0, 100, 20);
            var forms = new[]
            {
                document.AddForm(box, form => form.DrawText("call", 0, 0, GeneratedText.Helvetica)),
                document.AddForm(box, form => { form.DrawText("block", 0, 0, GeneratedText.Helvetica); }),
                document.AddForm(box, Draw),
            };
            var page = document.AddPage(PdfPageSize.A4);
            Array.ForEach(forms, form => page.Content.DrawForm(form));
        });

        using var read = new PdfReader().Open(file);
        read.Pages.Should().ContainSingle();
        read.Diagnostics.Should().BeEmpty();

        static void Draw(IPdfCanvas form) => form.DrawText("method", 0, 0, GeneratedText.Helvetica);
    }

    // Marked so that what it calls compiles: nothing else that calls it does.
    [Fact]
    [Obsolete("Calls what the compiler refuses.")]
    public void A_drawing_that_awaits_is_refused_as_it_compiles()
    {
        var document = new PdfGenerator().Begin(Stream.Null);

        FluentActions.Invoking(() => document.AddForm(PdfRectangle.A4, async form => await Task.Yield())).Should().Throw<NotSupportedException>().WithMessage("*await the data before*");
        FluentActions.Invoking(() => document.AddForm(PdfRectangle.A4, Draw)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => document.ReserveForm(PdfRectangle.A4).Fill(Draw)).Should().Throw<NotSupportedException>().WithMessage("*await the data before*");
        typeof(IPdfDocumentWriter).GetMethod(nameof(IPdfDocumentWriter.AddForm), [typeof(PdfRectangle), typeof(Func<IPdfCanvas, Task>)])!
            .GetCustomAttribute<ObsoleteAttribute>()!.IsError.Should().BeTrue();
        typeof(PdfReservedForm).GetMethod(nameof(PdfReservedForm.Fill), [typeof(Func<IPdfCanvas, Task>)])!.GetCustomAttribute<ObsoleteAttribute>()!.IsError.Should().BeTrue();

        static async Task Draw(IPdfCanvas form) => await Task.Yield();
    }

    [Fact]
    public void A_form_s_box_and_drawing_are_held_to_what_a_form_takes()
    {
        var document = new PdfGenerator().Begin(Stream.Null);

        FluentActions.Invoking(() => document.AddForm(PdfRectangle.A4, (Action<IPdfCanvas>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("draw");
        FluentActions.Invoking(() => document.AddForm(default, _ => { })).Should().Throw<ArgumentException>().WithParameterName("box");
        FluentActions.Invoking(() => document.AddForm(new PdfRectangle(0, 0, 1e300, 9), _ => { })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("box");
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData(null)]
    public void A_document_says_the_language_the_options_give(string? language)
    {
        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4), new PdfGenerationOptions { Language = language is null ? null : (PdfLanguage)language }).File);

        read.Catalog!.ContainsKey(PdfName.Lang).Should().Be(language is not null);
        var said = read.Catalog!.Get(PdfName.Lang) is PdfString tag ? tag.ToText() : null;
        said.Should().Be(language);
    }

    [Theory]
    [InlineData("fr-FR", true)]
    [InlineData("en", true)]
    [InlineData(null, false)]
    public void A_text_says_the_language_its_style_gives_the_document_s_included(string? language, bool said)
    {
        // A page may leave for a document in another language, whose catalog is no longer this one's.
        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, GeneratedText.Helvetica with { Language = language is null ? null : (PdfLanguage)language }),
            new PdfGenerationOptions { Compress = false, Language = (PdfLanguage)"fr-FR" });

        GeneratedText.Content(file).Any(line => line.Contains("/Lang", StringComparison.Ordinal)).Should().Be(said);
        GeneratedText.Content(file).Contains("EMC").Should().Be(said);
    }

    [Fact]
    public void Content_left_open_keeps_the_page_until_it_is_closed()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        var page = document.AddPage(PdfPageSize.A4);
        page.Content.Save();

        FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4)).Should().Throw<InvalidOperationException>().WithMessage("*Restore answers each Save*");
        page.Content.Restore();
        document.Finish(cancellationToken: Token);

        using var read = new PdfReader().Open(output.ToArray());
        read.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_page_finished_refuses_every_call()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        var page = document.AddPage(PdfPageSize.A4);
        var untouched = document.AddPage(PdfPageSize.A4);
        document.Finish(cancellationToken: Token);

        foreach (var finished in new[] { page, untouched })
        {
            finished.Size.Should().Be(PdfPageSize.A4);
            FluentActions.Invoking(() => finished.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The page is finished.");
            FluentActions.Invoking(() => finished.DrawText("a", new PdfRectangle(0, 0, 9, 9), GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The page is finished.");
            FluentActions.Invoking(() => finished.Content.Save()).Should().Throw<InvalidOperationException>();
        }
    }

    [Fact]
    public void Content_the_caller_finishes_finishes_the_page()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.Content.Rectangle(0, 0, 1, 1).Fill();
            page.Content.Finish();
            FluentActions.Invoking(() => page.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The page is finished.");
        });

        GeneratedText.Content(file).Should().Equal("0 0 1 1 re", "f");
    }

    [Fact]
    public async Task A_document_finished_or_without_a_page_refuses_to_be_written()
    {
        var empty = new PdfGenerator().Begin(Stream.Null);
        FluentActions.Invoking(() => empty.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("The document has no page*");
        await FluentActions.Awaiting(() => empty.FinishAsync(cancellationToken: Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();

        empty.AddPage(PdfPageSize.A4);
        empty.Finish(cancellationToken: Token);

        FluentActions.Invoking(() => empty.AddPage(PdfPageSize.A4)).Should().Throw<InvalidOperationException>().WithMessage("The document is finished.");
        FluentActions.Invoking(() => empty.AddForm(new PdfFormWriter(new PdfRectangle(0, 0, 1, 1)))).Should().Throw<InvalidOperationException>().WithMessage("The document is finished.");
        FluentActions.Invoking(() => empty.Finish(cancellationToken: Token)).Should().Throw<InvalidOperationException>().WithMessage("The document is finished.");
        await FluentActions.Awaiting(() => empty.AddPageAsync(PdfPageSize.A4, Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
    }

    /// <summary>The document is left with a page under way, a form given and a font drawn with, none of it finished.</summary>
    [Fact]
    public async Task A_document_disposed_of_gives_the_stream_nothing_more_and_refuses_every_call()
    {
        using var output = new MemoryStream();
        var document = new PdfGenerator().Begin(output);
        document.AddForm(Heavy());
        document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, GeneratedText.Helvetica);
        var page = document.AddPage(PdfPageSize.A4);
        page.DrawText("\u0416", 0, 0, GeneratedText.Helvetica);
        var given = output.Length;

        document.Dispose();
        document.Dispose();

        output.Length.Should().Be(given);
        output.CanWrite.Should().BeTrue("the stream is the caller's");
        FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.AddForm(new PdfFormWriter(PdfRectangle.A4))).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.AddForm(PdfRectangle.A4, _ => { })).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.Finish(cancellationToken: Token)).Should().Throw<ObjectDisposedException>();
        await FluentActions.Awaiting(() => document.AddPageAsync(PdfPageSize.A4, Token).AsTask()).Should().ThrowAsync<ObjectDisposedException>();
        await FluentActions.Awaiting(() => document.FinishAsync(cancellationToken: Token).AsTask()).Should().ThrowAsync<ObjectDisposedException>();
        FluentActions.Invoking(() => page.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>().WithMessage("The page is finished.");
    }

    [Fact]
    public void A_document_finished_is_whole_once_disposed_of()
    {
        using var output = new MemoryStream();

        using (var document = new PdfGenerator().Begin(output))
        {
            document.AddPage(PdfPageSize.A4);
            document.Finish(cancellationToken: Token);
        }

        using var read = new PdfReader().Open(output.ToArray());
        read.Pages.Should().ContainSingle();
        read.Diagnostics.Should().BeEmpty();
    }

    /// <summary>What a task gives the stream stays its own.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_document_disposed_of_while_a_task_is_under_way_does_not_stop_it(bool finishes)
    {
        using var slow = new SlowStream();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(slow);
        document.AddPage(PdfPageSize.A4).DrawText(new string('a', 100_000), 0, 0, GeneratedText.Helvetica);
        var pending = finishes ? document.FinishAsync(cancellationToken: Token).AsTask() : (Task)document.AddPageAsync(PdfPageSize.A4, Token).AsTask();
        pending.IsCompleted.Should().BeFalse();

        document.Dispose();
        FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4)).Should().Throw<ObjectDisposedException>();
        slow.Resume.SetResult();

        if (finishes)
        {
            await pending;
            using var read = new PdfReader().Open(slow.ToArray());
            read.Pages.Should().ContainSingle();
        }
        else
        {
            await FluentActions.Awaiting(() => pending).Should().ThrowAsync<ObjectDisposedException>();
        }
    }

    [Fact]
    public void Nothing_missing_is_taken_and_a_stream_that_does_not_write_is_refused()
    {
        var generator = new PdfGenerator();
        var document = generator.Begin(Stream.Null);
        var page = document.AddPage(PdfPageSize.A4);
        using var readOnly = new MemoryStream([], writable: false);

        FluentActions.Invoking(() => generator.Begin(null!)).Should().Throw<ArgumentNullException>().WithParameterName("output");
        FluentActions.Invoking(() => generator.Begin(readOnly)).Should().Throw<ArgumentException>().WithParameterName("output");
        FluentActions.Invoking(() => document.AddPage(null!)).Should().Throw<ArgumentNullException>().WithParameterName("size");
        FluentActions.Invoking(() => document.AddPageAsync(null!, Token).AsTask().GetAwaiter().GetResult()).Should().Throw<ArgumentNullException>().WithParameterName("size");
        FluentActions.Invoking(() => document.AddForm(null!)).Should().Throw<ArgumentNullException>().WithParameterName("form");
        FluentActions.Invoking(() => page.DrawText(null!, 0, 0, GeneratedText.Helvetica)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => page.DrawText("a", 0, 0, (PdfTextStyle)null!)).Should().Throw<ArgumentNullException>().WithParameterName("style");
        FluentActions.Invoking(() => page.DrawText((string)null!, PdfRectangle.A4, GeneratedText.Helvetica)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => page.DrawText("a", PdfRectangle.A4, (PdfTextStyle)null!)).Should().Throw<ArgumentNullException>().WithParameterName("style");
        FluentActions.Invoking(() => page.DrawText("a", double.NaN, 0, GeneratedText.Helvetica)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("x");
        FluentActions.Invoking(() => page.DrawText("a", 0, double.NaN, GeneratedText.Helvetica)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("y");
        FluentActions.Invoking(() => page.DrawText("a", new PdfRectangle(0, 0, 1, 1e39), GeneratedText.Helvetica)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("rectangle");
        FluentActions.Invoking(() => page.DrawText("a", new PdfRectangle(5, 0, 5, 9), GeneratedText.Helvetica)).Should().Throw<ArgumentException>().WithParameterName("rectangle");
    }

    [Fact]
    public async Task A_stream_that_fails_or_a_token_canceled_ends_the_document()
    {
        var failing = new PdfGenerator().Begin(new FailingStream());
        var page = failing.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => failing.Finish(cancellationToken: Token)).Should().Throw<IOException>();
        FluentActions.Invoking(() => failing.AddPage(PdfPageSize.A4)).Should().Throw<InvalidOperationException>().WithMessage("The document failed earlier*");
        FluentActions.Invoking(() => page.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>();

        var ending = new PdfGenerator().Begin(new FailingStream());
        await ending.AddPageAsync(PdfPageSize.A4, Token);
        await FluentActions.Awaiting(() => ending.FinishAsync(cancellationToken: Token).AsTask()).Should().ThrowAsync<IOException>();

        // More than the writer holds before it gives any.
        var heavy = new string('a', 100_000);
        var plain = new PdfGenerator(options => options.StoreUncompressed());
        var next = plain.Begin(new FailingStream());
        next.AddPage(PdfPageSize.A4).DrawText(heavy, 0, 0, GeneratedText.Helvetica);
        FluentActions.Invoking(() => next.AddPage(PdfPageSize.A4)).Should().Throw<IOException>();

        var held = plain.Begin(new FailingStream());
        page = await held.AddPageAsync(PdfPageSize.A4, Token);
        page.DrawText(heavy, 0, 0, GeneratedText.Helvetica);
        await FluentActions.Awaiting(() => held.AddPageAsync(PdfPageSize.A4, Token).AsTask()).Should().ThrowAsync<IOException>();
        FluentActions.Invoking(() => page.DrawText("a", 0, 0, GeneratedText.Helvetica)).Should().Throw<InvalidOperationException>();

        // A token canceled before anything is written leaves the document as it was.
        using var output = new MemoryStream();
        var canceled = new PdfGenerator().Begin(output);
        canceled.AddPage(PdfPageSize.A4);
        FluentActions.Invoking(() => canceled.Finish(cancellationToken: new CancellationToken(true))).Should().Throw<OperationCanceledException>();
        await FluentActions.Awaiting(() => canceled.AddPageAsync(PdfPageSize.A4, new CancellationToken(true)).AsTask()).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => canceled.FinishAsync(cancellationToken: new CancellationToken(true)).AsTask()).Should().ThrowAsync<OperationCanceledException>();
        canceled.Finish(cancellationToken: Token);
        output.Length.Should().BePositive();
    }

    [Fact]
    public void Finishing_reports_how_far_it_has_gone()
    {
        var reports = new List<PdfProgress>();
        var document = new PdfGenerator().Begin(Stream.Null);
        document.AddPage(PdfPageSize.A4);
        document.AddPage(PdfPageSize.A4);

        document.Finish(new Recorder(reports), Token);

        reports.Should().NotBeEmpty().And.OnlyContain(report => report.Stage == PdfProgressStage.Writing && report.Total == 2);
        reports[^1].Completed.Should().Be(2);
    }

    [Fact]
    public void A_standard_font_is_reported_where_the_output_wants_it_embedded()
    {
        Report(new PdfGenerationOptions()).Should().BeEmpty();
        Report(new PdfGenerationOptions { Version = PdfOutputVersion.Pdf20 }).Should().ContainSingle()
            .Which.Should().Match<PdfOperationDiagnostic>(entry => entry.Diagnostic.Code == PdfDiagnosticCode.TextStandardFontNotEmbedded
                && entry.Diagnostic.Severity == PdfDiagnosticSeverity.Warning && entry.Diagnostic.Message.Contains("Helvetica"));
        Report(new PdfGenerationOptions { Target = ConformanceTarget.PdfA2u }).Should().ContainSingle()
            .Which.Should().Match<PdfOperationDiagnostic>(entry => entry.Diagnostic.Code == PdfDiagnosticCode.TextStandardFontNotEmbedded
                && entry.Diagnostic.Severity == PdfDiagnosticSeverity.ConformanceLoss);

        static IReadOnlyList<PdfOperationDiagnostic> Report(PdfGenerationOptions options) =>
            GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, GeneratedText.Helvetica), options).Report.Diagnostics;
    }

    [Theory]
    [InlineData("Helvetica", 32, "WinAnsiEncoding")]
    [InlineData("Helvetica-Oblique", 96, "WinAnsiEncoding")]
    [InlineData("Times-Roman", 34, "WinAnsiEncoding")]
    [InlineData("Courier-BoldOblique", 99, "WinAnsiEncoding")]
    [InlineData("Symbol", 4, null)]
    [InlineData("ZapfDingbats", 4, null)]
    public void A_font_s_dictionary_gives_the_widths_of_the_codes_shown_and_a_descriptor(string name, int flags, string? encoding)
    {
        var text = name switch { "Symbol" => "αβ", "ZapfDingbats" => "✓✔", _ => "AZ" };
        var style = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Create(name)).Build();

        using var read = new PdfReader().Open(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, style)).File);

        var font = read.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.GetDictionary(PdfName.Get("F1"))!;
        font.GetName(PdfName.Subtype).Should().Be(PdfName.Get("Type1"));
        font.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be(name);
        font.GetName(PdfName.Get("Encoding"))?.Value.Should().Be(encoding);
        var (first, last) = (font.GetInteger(PdfName.Get("FirstChar")), font.GetInteger(PdfName.Get("LastChar")));
        font.GetArray(PdfName.Get("Widths"))!.Count.Should().Be((int)(last - first + 1)!);
        var descriptor = font.GetDictionary(PdfName.Get("FontDescriptor"))!;
        descriptor.GetName(PdfName.Get("FontName"))!.Value.Should().Be(name);
        descriptor.GetInteger(PdfName.Get("Flags")).Should().Be(flags);
        descriptor.ContainsKey(PdfName.Get("CapHeight")).Should().Be(encoding is not null);
        descriptor.GetArray(PdfName.Get("FontBBox"))!.Count.Should().Be(4);
    }

    [Fact]
    public void A_font_is_written_once_and_only_where_something_is_drawn_with_it()
    {
        var times = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.TimesRoman).Build();

        var (file, _) = GeneratedText.Generate(document =>
        {
            for (var i = 0; i < 3; i++)
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.DrawText("a", 0, 0, GeneratedText.Helvetica);
                page.DrawText("b", 0, 0, GeneratedText.Helvetica);
                page.DrawText("", 0, 0, times);
                page.DrawText("\u200D", 0, 0, times);
            }
        });

        var written = Encoding.Latin1.GetString(file);
        written.Split("/Type /Font\n").Length.Should().BeLessThanOrEqualTo(2);
        written.Should().Contain("/BaseFont /Helvetica").And.NotContain("Times");
    }

    [Fact]
    public void Memory_follows_the_heaviest_page_and_not_their_number()
    {
        var document = new PdfGenerator().Begin(Stream.Null);
        var pages = Enumerable.Range(0, 200).Select(_ => Draw(document)).ToList();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // Counted object by object: the process's memory is every test's.
        pages.Count(page => page.IsAlive).Should().BeLessThanOrEqualTo(1, "only the last page is still to be written");
        document.Finish(cancellationToken: Token);

        // In a method of its own, so that no local of the test keeps the page.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Draw(IPdfDocumentWriter document)
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.DrawText("A page", 72, 700, GeneratedText.Helvetica);
            return new WeakReference(page.Content);
        }
    }

    /// <summary>Gives the lines of the first form of a file's first page, stored uncompressed.</summary>
    private static string[] FormLines(byte[] file)
    {
        using var read = new PdfReader().Open(file);
        var form = read.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X1"));
        return System.Text.Encoding.Latin1.GetString(form.Should().BeOfType<PdfStream>().Subject.GetRawBytes().Span).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void A_page_s_size_has_bounds_and_lies_down_once()
    {
        PdfPageSize.A4.Landscape().Should().Be(new PdfPageSize(841.89, 595.276));
        PdfPageSize.A4.Landscape().Landscape().Should().Be(PdfPageSize.A4.Landscape());
        PdfPageSize.Letter.ToString().Should().Be("612 x 792");
        new PdfPageSize(3, 14_400).Height.Should().Be(14_400);
        new[] { PdfPageSize.A3, PdfPageSize.A5, PdfPageSize.Legal }.Should().OnlyContain(size => size.Width < size.Height);
        FluentActions.Invoking(() => new PdfPageSize(2.9, 100)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
        FluentActions.Invoking(() => new PdfPageSize(100, 14_401)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("height");
        FluentActions.Invoking(() => new PdfPageSize(double.NaN, 100)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
    }

    /// <summary>A form larger than what the writer gathers before it gives anything.</summary>
    private static PdfFormWriter Heavy()
    {
        var form = new PdfFormWriter(PdfRectangle.A4);

        for (var i = 0; i < 10_000; i++)
        {
            form.Content.Rectangle(i, 0, 1, 1).Fill();
        }

        return form;
    }

    /// <summary>A stream that refuses synchronous writes, as an HTTP response's does.</summary>
    private sealed class AsynchronousStream : MemoryStream
    {
        private bool _asynchronous;

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _asynchronous.Should().BeTrue("this stream takes asynchronous writes only");
            base.Write(buffer.ToArray(), 0, buffer.Length);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _asynchronous = true;
            Write(buffer.Span);
            _asynchronous = false;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A stream whose asynchronous writes wait to be let go.</summary>
    private sealed class SlowStream : MemoryStream
    {
        public TaskCompletionSource Resume { get; } = new();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Resume.Task;
            await base.WriteAsync(buffer, cancellationToken);
        }
    }

    /// <summary>A disk that is full.</summary>
    private sealed class FailingStream : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("The disk is full.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("The disk is full.");
    }

    private sealed class Recorder(List<PdfProgress> reports) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => reports.Add(value);
    }
}
