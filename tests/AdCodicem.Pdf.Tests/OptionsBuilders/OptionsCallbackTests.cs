using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>
/// The overloads that take a callback over a builder (ADR 69): each calls the member that takes the options, so that a
/// substitute of the interface sees the call it knows.
/// </summary>
public sealed class OptionsCallbackTests
{
    private static readonly PdfSaveOptions Pdf20 = new() { Version = PdfOutputVersion.Pdf20 };

    private readonly IPdfDocument _document = Substitute.For<IPdfDocument>();
    private readonly IPdfPageCollection _pages = Substitute.For<IPdfPageCollection>();
    private readonly IPdfAttachmentCollection _attachments = Substitute.For<IPdfAttachmentCollection>();
    private readonly IProgress<PdfProgress> _progress = Substitute.For<IProgress<PdfProgress>>();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_service_is_built_with_the_options_a_callback_sets()
    {
        new PdfReader(reader => reader.CacheObjects(100)).Options.Should().Be(new PdfReaderOptions { ObjectCacheCapacity = 100 });
        new PdfValidator(validator => validator.KeepFindings(3)).Options.Should().Be(new PdfValidatorOptions { FindingCapacity = 3 });
        new PdfRepairer(repairer => repairer.Rebuild()).Options.Should().Be(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        new PdfAssembler(assembler => assembler.BaseOn(1)).Options.Should().Be(new PdfAssemblyOptions { BasePart = 1 });
        new PdfSplitter(splitter => splitter.SplitByLabels()).Options.Should().Be(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() });
        new PdfImposer(imposer => imposer.AsBooklet()).Options.Should().Be(new PdfImpositionOptions { Layout = PdfImpositionLayout.Booklet });
        new PdfGenerator(generator => generator.WritePdf20()).Options.Should().Be(new PdfGenerationOptions { Version = PdfOutputVersion.Pdf20 });
        new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Options.Should().Be(new PdfAnnotatorOptions { Conformance = PdfConformancePolicy.RemoveBrokenClaims });
        new PdfStamper(_ => { }).Options.Should().Be(PdfStampOptions.Default);
        new PdfFontRegistry(fonts => fonts.EmbedRestrictedFonts()).Options.Should().Be(new PdfFontRegistryOptions { EmbedRestrictedFonts = true });
        FluentActions.Invoking(() => new PdfAssembler(assembler => assembler.CarryXmp(new byte[] { 1 }))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Options_left_null_or_built_in_the_call_are_options_and_no_callback()
    {
        new PdfReader(null).Options.Should().BeSameAs(PdfReaderOptions.Default);
        new PdfReader(new() { ThrowOnLimit = true }).Options.ThrowOnLimit.Should().BeTrue();
        new PdfValidator(new() { FindingCapacity = 3 }).Options.FindingCapacity.Should().Be(3);
        new PdfRepairer(new() { Mode = PdfRepairMode.Rebuild }).Options.Mode.Should().Be(PdfRepairMode.Rebuild);
        new PdfAssembler(new() { BasePart = 1 }).Options.BasePart.Should().Be(1);
        new PdfGenerator(null).Options.Should().BeSameAs(PdfGenerationOptions.Default);
        new PdfGenerator(new() { Compress = false }).Options.Compress.Should().BeFalse();
        new PdfStamper().Options.Should().BeSameAs(PdfStampOptions.Default);
        new PdfFontRegistry(null).Options.Should().BeSameAs(PdfFontRegistryOptions.Default);
        new PdfFontRegistry(new() { EmbedRestrictedFonts = true }).Options.EmbedRestrictedFonts.Should().BeTrue();
        new PdfSplitter(null).Options.Should().BeSameAs(PdfSplitOptions.Default);
        new PdfAnnotator(null).Options.Should().BeSameAs(PdfAnnotatorOptions.Default);
        new PdfAnnotator(null, new()).Options.Should().Be(PdfAnnotatorOptions.Default);
        new PdfStamper(null).Options.Should().BeSameAs(PdfStampOptions.Default);
        new PdfStamper(null, null).Options.Should().BeSameAs(PdfStampOptions.Default);
        new PdfStamper(null, new()).Options.Should().Be(PdfStampOptions.Default);
        new PdfImposer(null).Options.Should().BeSameAs(PdfImpositionOptions.Default);
        new PdfImposer(new() { Margin = 3 }).Options.Margin.Should().Be(3);
        new PdfSplitter(new() { FileNames = "{title}" }).Options.FileNames.Should().Be("{title}");
        PdfAssemblyPart.FromFile("a.pdf", null).Options.Should().BeSameAs(PdfAssemblyPartOptions.Default);
        PdfAssemblyPart.FromStream(() => Stream.Null, null).Options.Should().BeSameAs(PdfAssemblyPartOptions.Default);
        PdfAssemblyPart.FromDocument(_document, new() { Title = "Annex" }).Options.Title.Should().Be("Annex");
        PdfAssemblyPart.FromImage("a.jpg", null, null).Options.Should().BeSameAs(PdfAssemblyPartOptions.Default);
        PdfAssemblyPart.FromImage("a.jpg", null).Options.Should().BeSameAs(PdfAssemblyPartOptions.Default);
        PdfAssemblyPart.FromImage(() => Stream.Null, new(), new() { Title = "Annex" }).Options.Title.Should().Be("Annex");
    }

    [Fact]
    public void A_part_takes_the_options_a_callback_sets()
    {
        var expected = new PdfAssemblyPartOptions { Title = "Annex" };
        Func<Stream> open = () => Stream.Null;

        var file = PdfAssemblyPart.FromFile("a.pdf", part => part.Titled("Annex"));
        var stream = PdfAssemblyPart.FromStream(open, part => part.Titled("Annex"));
        var document = PdfAssemblyPart.FromDocument(_document, part => part.Titled("Annex"));

        (file.Source.Value, file.Options).Should().Be((new PdfFilePath("a.pdf"), expected));
        (stream.Source.Value, stream.Options).Should().Be((new PdfStreamFactory(open), expected));
        (document.Source.Value, document.Options).Should().Be((_document, expected));
    }

    [Fact]
    public void An_image_takes_the_options_each_callback_sets()
    {
        var pages = new PdfImagePageOptions { FallbackResolution = (PdfResolution)300 };
        var expected = new PdfAssemblyPartOptions { Title = "Annex" };
        Func<Stream> open = () => Stream.Null;

        Holds(PdfAssemblyPart.FromImage("a.jpg", image => image.AssumeResolution((PdfResolution)300)), PdfImageSource.FromFile("a.jpg"), pages, PdfAssemblyPartOptions.Default);
        Holds(PdfAssemblyPart.FromImage("a.jpg", options: part => part.Titled("Annex")), PdfImageSource.FromFile("a.jpg"), PdfImagePageOptions.Default, expected);
        Holds(PdfAssemblyPart.FromImage("a.jpg", part => part.Titled("Annex")), PdfImageSource.FromFile("a.jpg"), PdfImagePageOptions.Default, expected);
        Holds(PdfAssemblyPart.FromImage("a.jpg", image => image.AssumeResolution((PdfResolution)300), part => part.Titled("Annex")), PdfImageSource.FromFile("a.jpg"), pages, expected);
        Holds(PdfAssemblyPart.FromImage(open, image => image.AssumeResolution((PdfResolution)300)), PdfImageSource.FromStream(open), pages, PdfAssemblyPartOptions.Default);
        Holds(PdfAssemblyPart.FromImage(open, options: part => part.Titled("Annex")), PdfImageSource.FromStream(open), PdfImagePageOptions.Default, expected);
        Holds(PdfAssemblyPart.FromImage(open, image => image.AssumeResolution((PdfResolution)300), part => part.Titled("Annex")), PdfImageSource.FromStream(open), pages, expected);

        static void Holds(PdfAssemblyPart made, PdfImageSource source, PdfImagePageOptions pages, PdfAssemblyPartOptions options)
        {
            var image = made.Source.Value.Should().BeOfType<PdfImagePart>().Which;
            (image.Source.Value, image.Options, made.Options).Should().Be((source.Value, pages, options));
        }
    }

    [Fact]
    public void An_image_inserted_calls_the_collection_s_own_with_the_options_a_callback_sets()
    {
        var index = (PdfPageIndex)2;
        var source = PdfImageSource.FromFile("a.jpg");

        _pages.InsertImage(index, source, image => image.StripMetadata());

        _pages.Received(1).InsertImage(index, source, new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip });
    }

    [Fact]
    public async Task A_save_calls_the_document_s_own_with_the_options_a_callback_sets()
    {
        using var output = new MemoryStream();

        _document.Save(output, save => save.WritePdf20(), _progress, Token);
        _document.Save("a.pdf", save => save.WritePdf20(), _progress, Token);
        await _document.SaveAsync(output, save => save.WritePdf20(), _progress, Token);
        await _document.SaveAsync("a.pdf", save => save.WritePdf20(), _progress, Token);

        _document.Received(1).Save(output, Pdf20, _progress, Token);
        _document.Received(1).Save("a.pdf", Pdf20, _progress, Token);
        await _document.Received(1).SaveAsync(output, Pdf20, _progress, Token);
        await _document.Received(1).SaveAsync("a.pdf", Pdf20, _progress, Token);
    }

    [Fact]
    public void An_insertion_calls_the_collection_s_own_with_the_options_the_callbacks_set()
    {
        var index = (PdfPageIndex)2;
        var part = new PdfAssemblyPartOptions { Title = "Annex" };
        var policies = new PdfPageInsertOptions { Structure = PdfStructurePolicy.Drop };

        _pages.Insert(index, _document, annex => annex.Titled("Annex"));
        _pages.Insert(index, _document, annex => annex.Titled("Annex"), insertion => insertion.DropStructure());
        _pages.Insert(index, _document, options: insertion => insertion.DropStructure());

        _pages.Received(1).Insert(index, _document, part, null);
        _pages.Received(1).Insert(index, _document, part, policies);
        _pages.Received(1).Insert(index, _document, null, policies);
    }

    [Fact]
    public void An_insertion_s_callback_needs_no_name_when_only_one_builder_has_its_verb()
    {
        var index = (PdfPageIndex)2;

        _pages.Insert(index, _document, insertion => insertion.NestFields());
        _pages.Insert(index, _document, annex => annex.Titled("Annex"));

        _pages.Received(1).Insert(index, _document, null, new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Nest });
        _pages.Received(1).Insert(index, _document, new PdfAssemblyPartOptions { Title = "Annex" }, null);
    }

    [Fact]
    public void An_extraction_writes_the_pages_asked_under_the_options_a_callback_sets()
    {
        // A span is no argument a substitute records: the document itself extracts.
        using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound), cancellationToken: Token);
        document.Pages.AddBlank(new PdfRectangle(0, 0, 123, 45));
        using var output = new MemoryStream();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        var result = document.Pages.Extract(output, [(PdfPageIndex)1], save => save.WritePdf20(), _progress, Token);

        result.Version.Should().Be(PdfVersion.Pdf20);
        _progress.ReceivedWithAnyArgs().Report(default!);
        using var extracted = new PdfReader().Open(output.ToArray(), cancellationToken: Token);
        extracted.Pages.Should().ContainSingle().Which.MediaBox.Should().Be(new PdfRectangle(0, 0, 123, 45));
        FluentActions.Invoking(() => document.Pages.Extract(Stream.Null, [(PdfPageIndex)1], save => save.WritePdf20(), null, canceled.Token))
            .Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void An_attachment_calls_the_collection_s_own_with_the_file_a_callback_describes()
    {
        var page = (PdfPageIndex)1;
        var area = new PdfRectangle(0, 0, 10, 10);
        var annotation = new PdfObjectId(5);
        var replaced = new PdfAttachment(new PdfDictionary(), () => Stream.Null);
        Func<Stream> open = () => Stream.Null;

        _attachments.Add("a.txt", open, file => file.DescribedAs("d"));
        _attachments.Add(page, "a.txt", open, file => file.DescribedAs("d"));
        _attachments.Add(page, area, "a.txt", open, file => file.DescribedAs("d"), PdfAttachmentIcon.Graph);
        _attachments.Add(annotation, "a.txt", open, file => file.DescribedAs("d"));
        _attachments.Replace(replaced, "a.txt", open, file => file.DescribedAs("d"));

        Received(spec => spec == new PdfAttachmentSpec("a.txt", open) { Description = "d" }, PdfAttachmentIcon.Graph);
        _attachments.ClearReceivedCalls();

        using var content = new MemoryStream([7]);
        _attachments.Add("b.txt", content, file => file.DescribedAs("d"));
        _attachments.Add(page, "b.txt", content, file => file.DescribedAs("d"));
        _attachments.Add(page, area, "b.txt", content, file => file.DescribedAs("d"), PdfAttachmentIcon.Tag);
        _attachments.Add(annotation, "b.txt", content, file => file.DescribedAs("d"));
        _attachments.Replace(replaced, "b.txt", content, file => file.DescribedAs("d"));

        Received(spec => spec.FileName == "b.txt" && spec.Description == "d" && FirstByte(spec) == 7, PdfAttachmentIcon.Tag);

        void Received(System.Linq.Expressions.Expression<Predicate<PdfAttachmentSpec>> file, PdfAttachmentIcon? icon)
        {
            _attachments.ReceivedCalls().Should().HaveCount(5);
            _attachments.Received(1).Add(Arg.Is(file));
            _attachments.Received(1).Add(page, Arg.Is(file));
            _attachments.Received(1).Add(page, area, Arg.Is(file), icon);
            _attachments.Received(1).Add(annotation, Arg.Is(file));
            _attachments.Received(1).Replace(replaced, Arg.Is(file));
        }

    }

    private static int FirstByte(PdfAttachmentSpec spec)
    {
        using var stream = spec.Content();
        return stream.ReadByte();
    }

    [Fact]
    public async Task A_callback_left_out_is_refused_and_so_is_what_the_call_extends()
    {
        IPdfDocument noDocument = null!;
        IPdfPageCollection noPages = null!;
        IPdfAttachmentCollection noAttachments = null!;
        Action<PdfSaveOptionsBuilder> noSave = null!;
        Action<PdfAssemblyPartOptionsBuilder> noPart = null!;
        Action<PdfPageInsertOptionsBuilder> noPolicies = null!;
        Action<PdfImagePageOptionsBuilder> noImage = null!;
        Action<PdfAttachmentSpecBuilder> noFile = null!;

        Refuses(() => _ = new PdfReader((Action<PdfReaderOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfValidator((Action<PdfValidatorOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfRepairer((Action<PdfRepairOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfAssembler((Action<PdfAssemblyOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfSplitter((Action<PdfSplitOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfImposer((Action<PdfImpositionOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfAnnotator((Action<PdfAnnotatorOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfAnnotator(new PdfFontRegistry(), (Action<PdfAnnotatorOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfAnnotator((IPdfFontRegistry)null!, _ => { }), "fonts");
        Refuses(() => new PdfAnnotator().Remove(_document, (Action<PdfAnnotationFilterBuilder>)null!), "configure");
        Refuses(() => new PdfAnnotator().DrawMissingAppearances(_document, (Action<PdfAnnotationFilterBuilder>)null!), "configure");
        Refuses(() => new PdfAnnotator().Flatten(_document, (Action<PdfFlattenOptionsBuilder>)null!), "configure");
        Refuses(() => ((IPdfAnnotator)null!).Remove(_document, _ => { }), "annotator");
        Refuses(() => ((IPdfAnnotator)null!).Flatten(_document, _ => { }), "annotator");
        Refuses(() => ((IPdfAnnotator)null!).DrawMissingAppearances(_document, _ => { }), "annotator");
        Refuses(() => _ = new PdfStamper((Action<PdfStampOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfStamper(new PdfFontRegistry(), (Action<PdfStampOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfGenerator((Action<PdfGenerationOptionsBuilder>)null!), "configure");
        Refuses(() => _ = new PdfFontRegistry((Action<PdfFontRegistryOptionsBuilder>)null!), "configure");
        Refuses(() => PdfAssemblyPart.FromFile("a.pdf", noPart), "configure");
        Refuses(() => PdfAssemblyPart.FromStream(() => Stream.Null, noPart), "configure");
        Refuses(() => PdfAssemblyPart.FromDocument(_document, noPart), "configure");
        Refuses(() => PdfAssemblyPart.FromImage("a.jpg", noImage), "imageOptions");
        Refuses(() => PdfAssemblyPart.FromImage("a.jpg", options: noPart), "options");
        Refuses(() => PdfAssemblyPart.FromImage("a.jpg", noImage, _ => { }), "imageOptions");
        Refuses(() => PdfAssemblyPart.FromImage("a.jpg", _ => { }, noPart), "options");
        Refuses(() => PdfAssemblyPart.FromImage(() => Stream.Null, noImage), "imageOptions");
        Refuses(() => PdfAssemblyPart.FromImage(() => Stream.Null, options: noPart), "options");
        Refuses(() => PdfAssemblyPart.FromImage(() => Stream.Null, noImage, _ => { }), "imageOptions");
        Refuses(() => PdfAssemblyPart.FromImage(() => Stream.Null, _ => { }, noPart), "options");
        Refuses(() => _pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromFile("a.jpg"), noImage), "configure");
        Refuses(() => _document.Save(Stream.Null, noSave), "configure");
        Refuses(() => _document.Save("a.pdf", noSave), "configure");
        Refuses(() => _pages.Extract(Stream.Null, [], noSave), "configure");
        Refuses(() => _pages.Insert((PdfPageIndex)0, _document, noPart), "part");
        Refuses(() => _pages.Insert((PdfPageIndex)0, _document, options: noPolicies), "options");
        Refuses(() => _pages.Insert((PdfPageIndex)0, _document, noPart, _ => { }), "part");
        Refuses(() => _pages.Insert((PdfPageIndex)0, _document, _ => { }, noPolicies), "options");
        Refuses(() => _attachments.Add("a.txt", Stream.Null, noFile), "configure");
        await FluentActions.Awaiting(() => _document.SaveAsync(Stream.Null, noSave).AsTask()).Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => _document.SaveAsync("a.pdf", noSave).AsTask()).Should().ThrowAsync<ArgumentNullException>();

        Refuses(() => noDocument.Save(Stream.Null, _ => { }), "document");
        Refuses(() => noPages.Extract(Stream.Null, [], _ => { }), "pages");
        Refuses(() => noPages.Insert((PdfPageIndex)0, _document, part: _ => { }), "pages");
        Refuses(() => noPages.Insert((PdfPageIndex)0, _document, options: _ => { }), "pages");
        Refuses(() => noPages.Insert((PdfPageIndex)0, _document, _ => { }, _ => { }), "pages");
        Refuses(() => noPages.InsertImage((PdfPageIndex)0, PdfImageSource.FromFile("a.jpg"), _ => { }), "pages");
        Refuses(() => noAttachments.Add("a.txt", Stream.Null, _ => { }), "attachments");
    }

    private static void Refuses(Action call, string parameter) => call.Should().Throw<ArgumentNullException>().WithParameterName(parameter);
}
