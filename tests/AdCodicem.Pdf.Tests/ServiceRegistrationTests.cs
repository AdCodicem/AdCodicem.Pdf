using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.DependencyInjection;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The registration of the services for dependency injection (ADR 64): what each method registers, with which options,
/// and how it meets <c>Microsoft.Extensions.Options</c>.
/// </summary>
public class ServiceRegistrationTests
{
    [Fact]
    public void Every_service_is_registered_as_a_singleton_with_its_default_options()
    {
        using var provider = new ServiceCollection().AddAdCodicemPdf().BuildServiceProvider();

        var reader = provider.GetRequiredService<IPdfReader>();
        var validator = provider.GetRequiredService<IPdfValidator>();
        var repairer = provider.GetRequiredService<IPdfRepairer>();
        var assembler = provider.GetRequiredService<IPdfAssembler>();
        var splitter = provider.GetRequiredService<IPdfSplitter>();
        var imposer = provider.GetRequiredService<IPdfImposer>();

        reader.Should().BeOfType<PdfReader>().And.BeSameAs(provider.GetRequiredService<IPdfReader>());
        validator.Should().BeOfType<PdfValidator>().And.BeSameAs(provider.GetRequiredService<IPdfValidator>());
        repairer.Should().BeOfType<PdfRepairer>().And.BeSameAs(provider.GetRequiredService<IPdfRepairer>());
        assembler.Should().BeOfType<PdfAssembler>().And.BeSameAs(provider.GetRequiredService<IPdfAssembler>());
        splitter.Should().BeOfType<PdfSplitter>().And.BeSameAs(provider.GetRequiredService<IPdfSplitter>());
        imposer.Should().BeOfType<PdfImposer>().And.BeSameAs(provider.GetRequiredService<IPdfImposer>());
        reader.Options.Should().Be(PdfReaderOptions.Default);
        validator.Options.Should().Be(PdfValidatorOptions.Default);
        repairer.Options.Should().Be(PdfRepairOptions.Default);
        assembler.Options.Should().Be(PdfAssemblyOptions.Default);
        splitter.Options.Should().Be(PdfSplitOptions.Default);
        provider.GetRequiredService<IPdfUnpacker>().Should().BeOfType<PdfUnpacker>().And.BeSameAs(provider.GetRequiredService<IPdfUnpacker>());
        provider.GetRequiredService<IPdfUnpacker>().Options.Should().Be(PdfUnpackOptions.Default);
        provider.GetRequiredService<IPdfGenerator>().Should().BeOfType<PdfGenerator>().And.BeSameAs(provider.GetRequiredService<IPdfGenerator>());
        provider.GetRequiredService<IPdfGenerator>().Options.Should().Be(PdfGenerationOptions.Default);
        provider.GetRequiredService<IPdfStamper>().Should().BeOfType<PdfStamper>().And.BeSameAs(provider.GetRequiredService<IPdfStamper>());
        provider.GetRequiredService<IPdfAnnotator>().Should().BeOfType<PdfAnnotator>().And.BeSameAs(provider.GetRequiredService<IPdfAnnotator>());
        provider.GetRequiredService<IPdfStamper>().Options.Should().Be(PdfStampOptions.Default);
        provider.GetRequiredService<IPdfAnnotator>().Options.Should().Be(PdfAnnotatorOptions.Default);
        provider.GetRequiredService<IPdfFontRegistry>().Should().BeOfType<PdfFontRegistry>().And.BeSameAs(provider.GetRequiredService<IPdfFontRegistry>());
        provider.GetRequiredService<IPdfFontRegistry>().Options.Should().Be(PdfFontRegistryOptions.Default);
    }

    [Fact]
    public void The_registered_fonts_are_those_every_call_added()
    {
        using var provider = new ServiceCollection()
            .AddPdfFontRegistry(new PdfFontRegistryOptions { EmbedRestrictedFonts = true })
            .AddPdfFontRegistry(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)))
            .AddAdCodicemPdf(pdf => pdf.ConfigureFonts(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.Stix))))
            .BuildServiceProvider();

        var registry = provider.GetRequiredService<IPdfFontRegistry>();

        registry.Faces.Select(face => face.PostScriptName).Should().Equal("NotoSans-Regular", "STIX-Regular");
        registry.Options.EmbedRestrictedFonts.Should().BeTrue();
    }

    [Fact]
    public void The_registered_generator_draws_with_the_registered_fonts_and_with_the_librarys_own_without_them()
    {
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").Build();
        using var alone = new ServiceCollection().AddPdfGenerator().BuildServiceProvider();
        using var provider = new ServiceCollection().AddPdfGenerator().AddPdfFontRegistry(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin))).BuildServiceProvider();
        using var output = new MemoryStream();

        var document = provider.GetRequiredService<IPdfGenerator>().Begin(output);
        document.AddPage(PdfPageSize.A4).DrawText("Été", 72, 700, style);
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        ShownText.Of(output.ToArray()).Should().ContainSingle().Which.Text.Should().Be("Été");
        output.SetLength(0);
        document = alone.GetRequiredService<IPdfGenerator>().Begin(output);
        document.AddPage(PdfPageSize.A4).DrawText("Été", 72, 700, style);
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        ShownText.Of(output.ToArray()).Should().ContainSingle().Which.Font.Should().StartWith("Liberation");
    }

    [Fact]
    public void The_registered_assembler_makes_one_document_of_two()
    {
        using var provider = new ServiceCollection().AddAdCodicemPdf().BuildServiceProvider();
        var assembler = provider.GetRequiredService<IPdfAssembler>();
        using var output = new MemoryStream();

        var plan = assembler.Analyze([PdfAssemblyPart.FromStream(Sound), PdfAssemblyPart.FromStream(Sound)], cancellationToken: TestContext.Current.CancellationToken);
        assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);

        using var document = provider.GetRequiredService<IPdfReader>().Open(output.ToArray());
        document.Pages.Count.Should().Be(2);

        static Stream Sound() => new MemoryStream(PdfTemplate.Build(PdfTemplate.Sound));
    }

    [Fact]
    public void The_registered_reader_opens_a_document_and_the_validator_validates_it()
    {
        using var provider = new ServiceCollection().AddAdCodicemPdf().BuildServiceProvider();

        using var document = provider.GetRequiredService<IPdfReader>().Open(PdfTemplate.Build(PdfTemplate.Sound));
        var report = provider.GetRequiredService<IPdfValidator>().Validate(document);

        report.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void The_builder_changes_each_service_s_options_each_change_applying_to_the_previous_one()
    {
        PdfStampOptions? configured = null;
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(pdf => pdf
                .ConfigureReader(reader => reader.ThrowOnLimit())
                .ConfigureReader(reader => reader.KeepDiagnostics(reader.Build().ThrowOnLimit ? 7 : 0))
                .ConfigureValidator(validator => validator.SkipContent())
                .ConfigureRepairer(repairer => repairer.Rebuild())
                .ConfigureAssembler(assembler => assembler.KeepStructure())
                .ConfigureSplitter(splitter => splitter.NameFiles("{index}"))
                .ConfigureImposer(imposer => imposer.AsBooklet())
                .ConfigureUnpacker(unpacker => unpacker.KeepCoverPages())
                .ConfigureGenerator(generator => generator.InLanguage((PdfLanguage)"fr-FR"))
                .ConfigureStamper(stamper => configured = stamper.Build())
                .ConfigureAnnotator(annotator => annotator.RemoveBrokenClaims()))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(new PdfReaderOptions { ThrowOnLimit = true, DiagnosticCapacity = 7 });
        provider.GetRequiredService<IPdfValidator>().Options.Should().Be(new PdfValidatorOptions { IncludeContentRules = false });
        provider.GetRequiredService<IPdfRepairer>().Options.Should().Be(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        provider.GetRequiredService<IPdfAssembler>().Options.Should().Be(new PdfAssemblyOptions { Structure = PdfStructurePolicy.Keep });
        provider.GetRequiredService<IPdfUnpacker>().Options.Should().Be(new PdfUnpackOptions { CoverPages = PdfCoverPagePolicy.Keep });
        provider.GetRequiredService<IPdfSplitter>().Options.Should().Be(new PdfSplitOptions { FileNames = "{index}" });
        provider.GetRequiredService<IPdfImposer>().Options.Should().Be(new PdfImpositionOptions { Layout = PdfImpositionLayout.Booklet });
        provider.GetRequiredService<IPdfGenerator>().Options.Should().Be(new PdfGenerationOptions { Language = (PdfLanguage)"fr-FR" });
        provider.GetRequiredService<IPdfStamper>().Options.Should().BeSameAs(configured);
        provider.GetRequiredService<IPdfAnnotator>().Options.Should().Be(new PdfAnnotatorOptions { Conformance = PdfConformancePolicy.RemoveBrokenClaims });
    }

    [Fact]
    public void The_registered_stamper_draws_with_the_registered_fonts()
    {
        using var alone = new ServiceCollection().AddPdfStamper(new PdfStampOptions()).BuildServiceProvider();
        using var provider = new ServiceCollection().AddPdfStamper(_ => { }).AddPdfFontRegistry(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin))).BuildServiceProvider();

        FontOf(alone).Should().NotContain("NotoSans");
        FontOf(provider).Should().Contain("NotoSans");

        static string FontOf(IServiceProvider services)
        {
            using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound));
            services.GetRequiredService<IPdfStamper>().Stamp(document, PdfStamp.CreateBuilder().Line("Seen {page}").Build());
            var output = new MemoryStream();
            _ = document.Save(output);
            using var saved = new PdfReader().Open(output.ToArray());
            return StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!.Get(PdfName.Get("AdcF1")).AsDictionary()!.Get(PdfName.Get("BaseFont"))!.ToString()!;
        }
    }

    [Fact]
    public void The_registered_annotator_has_the_options_given_and_draws_with_the_registered_fonts()
    {
        var removing = PdfAnnotatorOptions.CreateBuilder().RemoveBrokenClaims().Build();
        using var alone = new ServiceCollection().AddPdfAnnotator(removing).BuildServiceProvider();
        using var provider = new ServiceCollection().AddPdfAnnotator(options => options.RemoveBrokenClaims())
            .AddPdfFontRegistry(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin))).BuildServiceProvider();

        alone.GetRequiredService<IPdfAnnotator>().Options.Should().Be(removing);
        provider.GetRequiredService<IPdfAnnotator>().Options.Should().Be(removing);
        FontsOf(alone).Should().NotContain("NotoSans");
        FontsOf(provider).Should().Contain("NotoSans");

        static string FontsOf(IServiceProvider services)
        {
            using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound));
            services.GetRequiredService<IPdfAnnotator>().Add(document, (PdfPageIndex)0, PdfFreeText.In(new PdfRectangle(10, 10, 100, 40), "Seen"));
            var output = new MemoryStream();
            _ = document.Save(output);
            using var saved = new PdfReader().Open(output.ToArray());
            var annotation = saved.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Annots")).AsArray()![0].AsDictionary()!;
            var drawn = ((PdfStream)annotation.Get(PdfName.Get("AP")).AsDictionary()!.Get(PdfName.Get("N"))!).Dictionary;
            var fonts = drawn.Get(PdfName.Resources).AsDictionary()!.Get(PdfName.Font).AsDictionary()!;
            return string.Join(' ', fonts.Select(font => font.Value.AsDictionary()!.Get(PdfName.Get("BaseFont"))));
        }
    }

    [Fact]
    public void The_builder_gives_its_service_collection_to_a_package_that_extends_the_library()
    {
        var services = new ServiceCollection();
        IServiceCollection? given = null;

        services.AddAdCodicemPdf(pdf => given = pdf.Services);

        given.Should().BeSameAs(services);
    }

    [Fact]
    public void Each_service_is_registered_alone_with_the_options_it_is_given()
    {
        var readerOptions = new PdfReaderOptions { ObjectCacheCapacity = 100 };
        var validatorOptions = new PdfValidatorOptions { FindingCapacity = 5 };
        var repairOptions = new PdfRepairOptions { AllowInvalidatingSignatures = true };
        var unpackOptions = new PdfUnpackOptions { MaxMembers = 5 };
        var assemblyOptions = new PdfAssemblyOptions { FieldCollisions = PdfFieldCollisionPolicy.Nest };
        var splitOptions = new PdfSplitOptions { Strategy = PdfSplitStrategy.ByLabels() };
        var impositionOptions = new PdfImpositionOptions { Borders = true };

        using var provider = new ServiceCollection()
            .AddPdfReader(readerOptions)
            .AddPdfValidator(validatorOptions)
            .AddPdfRepairer(repairOptions)
            .AddPdfAssembler(assemblyOptions)
            .AddPdfSplitter(splitOptions)
            .AddPdfImposer(impositionOptions)
            .AddPdfUnpacker(unpackOptions)
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().BeSameAs(readerOptions);
        provider.GetRequiredService<IPdfValidator>().Options.Should().BeSameAs(validatorOptions);
        provider.GetRequiredService<IPdfRepairer>().Options.Should().BeSameAs(repairOptions);
        provider.GetRequiredService<IPdfAssembler>().Options.Should().BeSameAs(assemblyOptions);
        provider.GetRequiredService<IPdfUnpacker>().Options.Should().BeSameAs(unpackOptions);
        provider.GetRequiredService<IPdfSplitter>().Options.Should().BeSameAs(splitOptions);
        provider.GetRequiredService<IPdfImposer>().Options.Should().BeSameAs(impositionOptions);
    }

    [Fact]
    public void One_service_registered_alone_registers_no_other()
    {
        using var provider = new ServiceCollection().AddPdfValidator().BuildServiceProvider();
        using var assembler = new ServiceCollection().AddPdfAssembler().BuildServiceProvider();
        using var unpacker = new ServiceCollection().AddPdfUnpacker().BuildServiceProvider();

        provider.GetService<IPdfValidator>().Should().NotBeNull();
        provider.GetService<IPdfReader>().Should().BeNull();
        provider.GetService<IPdfRepairer>().Should().BeNull();
        provider.GetService<IPdfAssembler>().Should().BeNull();
        assembler.GetService<IPdfAssembler>().Should().NotBeNull();
        assembler.GetService<IPdfReader>().Should().BeNull();
        assembler.GetService<IPdfUnpacker>().Should().BeNull();
        unpacker.GetService<IPdfUnpacker>().Should().NotBeNull();
        unpacker.GetService<IPdfAssembler>().Should().BeNull("an unpacker assembles by itself");
    }

    [Fact]
    public void Options_registered_later_win_and_a_registration_without_options_keeps_those_before_it()
    {
        var first = new PdfReaderOptions { ThrowOnLimit = true };
        var second = new PdfReaderOptions { ThrowOnEncrypted = false };

        using var provider = new ServiceCollection()
            .AddPdfReader(first)
            .AddPdfReader(second)
            .AddPdfReader()
            .AddAdCodicemPdf()
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().BeSameAs(second);
    }

    [Fact]
    public void A_service_registered_before_is_kept_and_one_registered_after_replaces_the_library_s()
    {
        var before = Substitute.For<IPdfValidator>();
        var after = Substitute.For<IPdfRepairer>();
        var services = new ServiceCollection();
        services.AddSingleton(before);
        services.AddAdCodicemPdf();
        services.AddSingleton(after);

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IPdfValidator>().Should().BeSameAs(before);
        provider.GetRequiredService<IPdfRepairer>().Should().BeSameAs(after);
    }

    [Fact]
    public void The_options_a_service_is_built_with_are_those_the_options_pattern_gives_under_every_name()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(pdf => pdf.ConfigureValidator(validator => validator.KeepFindings(3)))
            .BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<PdfValidatorOptions>>().Value;

        provider.GetRequiredService<IPdfValidator>().Options.Should().BeSameAs(options);
        options.FindingCapacity.Should().Be(3);
        provider.GetRequiredService<IOptionsMonitor<PdfValidatorOptions>>().Get("another").Should().Be(options);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<PdfValidatorOptions>>().Value.Should().Be(options);
    }

    [Fact]
    public void The_validations_registered_for_the_options_apply_after_every_change()
    {
        var services = new ServiceCollection()
            .AddAdCodicemPdf(pdf => pdf.ConfigureReader(reader => reader.WithoutLimits()));
        services.AddOptions<PdfReaderOptions>()
            .Validate(options => options.Limits != PdfReaderLimits.Unbounded, "This application reads untrusted files.")
            .Validate(options => options.ThrowOnLimit, "This application refuses a file past the limits.");
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IPdfReader>());

        exception.OptionsType.Should().Be<PdfReaderOptions>();
        exception.Failures.Should().Equal("This application reads untrusted files.", "This application refuses a file past the limits.");
    }

    [Fact]
    public void Options_whose_validations_pass_are_given_unchanged()
    {
        var services = new ServiceCollection().AddPdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        services.AddOptions<PdfRepairOptions>().Validate(options => options.Mode == PdfRepairMode.Rebuild);
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IPdfRepairer>().Options.Mode.Should().Be(PdfRepairMode.Rebuild);
    }

    [Fact]
    public void Options_configured_in_place_are_refused_rather_than_ignored()
    {
        var configured = new ServiceCollection().AddPdfReader();
        configured.Configure<PdfReaderOptions>(_ => { });
        var postConfigured = new ServiceCollection().AddPdfValidator();
        postConfigured.PostConfigure<PdfValidatorOptions>(_ => { });
        using var first = configured.BuildServiceProvider();
        using var second = postConfigured.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => first.GetRequiredService<IPdfReader>())
            .Message.Should().Contain(nameof(PdfReaderOptions)).And.Contain("AddAdCodicemPdf");
        Assert.Throws<InvalidOperationException>(() => second.GetRequiredService<IPdfValidator>())
            .Message.Should().Contain(nameof(PdfValidatorOptions));
    }

    [Fact]
    public async Task Options_held_to_a_policy_fail_at_startup_rather_than_at_the_first_document()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(pdf => pdf.ConfigureReader(reader => reader.WithoutLimits()))
            .AddOptions<PdfReaderOptions>()
            .Validate(options => options.Limits != PdfReaderLimits.Unbounded, "This application reads untrusted files.")
            .ValidateOnStart()
            .Services.BuildServiceProvider();

        var startup = provider.GetRequiredService<IAsyncStartupValidator>();

        (await Assert.ThrowsAsync<OptionsValidationException>(() => startup.ValidateAsync(TestContext.Current.CancellationToken)))
            .Message.Should().Contain("This application reads untrusted files.");
    }

    [Fact]
    public async Task A_misspelled_key_fails_at_startup_when_the_options_are_validated_then()
    {
        using var provider = new ServiceCollection()
            .AddPdfReader(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["ThrowOnLimits"] = "true" })
                .Build())
            .AddOptions<PdfReaderOptions>().ValidateOnStart()
            .Services.BuildServiceProvider();

        var startup = provider.GetRequiredService<IAsyncStartupValidator>();

        (await Assert.ThrowsAsync<InvalidOperationException>(() => startup.ValidateAsync(TestContext.Current.CancellationToken)))
            .Message.Should().StartWith("'ThrowOnLimits' is not an option of PdfReaderOptions");
    }

    [Fact]
    public void Each_service_registered_alone_takes_a_callback_that_starts_from_the_options_registered_before()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Limits:MaxNestingDepth"] = "50", ["Limits:MaxStreamLength"] = "1000" })
            .Build();

        using var provider = new ServiceCollection()
            .AddPdfReader(configuration)
            .AddPdfReader(reader => reader.ThrowOnLimit().Limit(limits => limits.CapStreamLength(2000)))
            .AddPdfValidator(new PdfValidatorOptions { FindingCapacity = 5 })
            .AddPdfValidator(validator => validator.SkipContent())
            .AddPdfRepairer(repairer => repairer.Rebuild())
            .AddPdfAssembler(assembler => assembler.NestFields())
            .AddPdfSplitter(splitter => splitter.LeaveFilesOut())
            .AddPdfImposer(imposer => imposer.DrawBorders())
            .AddPdfUnpacker(new PdfUnpackOptions { MaxMembers = 5 })
            .AddPdfUnpacker(unpacker => unpacker.KeepCoverPages())
            .AddPdfGenerator(new PdfGenerationOptions { Compress = false })
            .AddPdfGenerator(generator => generator.WritePdf20())
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(
            new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxNestingDepth = 50, MaxStreamLength = 2000 } });
        provider.GetRequiredService<IPdfValidator>().Options.Should().Be(new PdfValidatorOptions { FindingCapacity = 5, IncludeContentRules = false });
        provider.GetRequiredService<IPdfRepairer>().Options.Should().Be(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        provider.GetRequiredService<IPdfAssembler>().Options.Should().Be(new PdfAssemblyOptions { FieldCollisions = PdfFieldCollisionPolicy.Nest });
        provider.GetRequiredService<IPdfUnpacker>().Options.Should().Be(new PdfUnpackOptions { MaxMembers = 5, CoverPages = PdfCoverPagePolicy.Keep });
        provider.GetRequiredService<IPdfSplitter>().Options.Should().Be(new PdfSplitOptions { Attachments = PdfSplitAttachments.None });
        provider.GetRequiredService<IPdfImposer>().Options.Should().Be(new PdfImpositionOptions { Borders = true });
        provider.GetRequiredService<IPdfGenerator>().Options.Should().Be(new PdfGenerationOptions { Compress = false, Version = PdfOutputVersion.Pdf20 });
    }

    [Fact]
    public void A_value_a_callback_gives_that_the_options_refuse_fails_when_the_options_are_built()
    {
        using var provider = new ServiceCollection().AddPdfReader(reader => reader.CacheObjects(-1)).BuildServiceProvider();

        FluentActions.Invoking(() => provider.GetRequiredService<IPdfReader>())
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfReaderOptions.ObjectCacheCapacity));
    }

    [Fact]
    public void A_container_that_builds_the_services_by_their_type_uses_the_constructor_that_takes_options()
    {
        var options = new PdfReaderOptions { DiagnosticCapacity = 9 };

        using var defaults = new ServiceCollection()
            .AddSingleton<IPdfReader, PdfReader>()
            .AddSingleton<IPdfValidator, PdfValidator>()
            .AddSingleton<IPdfRepairer, PdfRepairer>()
            .AddSingleton<IPdfAssembler, PdfAssembler>()
            .AddSingleton<IPdfUnpacker, PdfUnpacker>()
            .AddSingleton<IPdfGenerator, PdfGenerator>()
            .AddSingleton<IPdfStamper, PdfStamper>()
            .AddSingleton<IPdfAnnotator, PdfAnnotator>()
            .BuildServiceProvider();
        using var given = new ServiceCollection().AddSingleton(options).AddSingleton<IPdfReader, PdfReader>().BuildServiceProvider();

        defaults.GetRequiredService<IPdfReader>().Options.Should().BeSameAs(PdfReaderOptions.Default);
        defaults.GetRequiredService<IPdfValidator>().Options.Should().BeSameAs(PdfValidatorOptions.Default);
        defaults.GetRequiredService<IPdfRepairer>().Options.Should().BeSameAs(PdfRepairOptions.Default);
        defaults.GetRequiredService<IPdfAssembler>().Options.Should().BeSameAs(PdfAssemblyOptions.Default);
        defaults.GetRequiredService<IPdfUnpacker>().Options.Should().BeSameAs(PdfUnpackOptions.Default);
        defaults.GetRequiredService<IPdfGenerator>().Options.Should().BeSameAs(PdfGenerationOptions.Default);
        defaults.GetRequiredService<IPdfStamper>().Options.Should().BeSameAs(PdfStampOptions.Default);
        defaults.GetRequiredService<IPdfAnnotator>().Options.Should().BeSameAs(PdfAnnotatorOptions.Default);
        given.GetRequiredService<IPdfReader>().Options.Should().BeSameAs(options);
        ActivatorUtilities.CreateInstance<PdfReader>(defaults).Options.Should().BeSameAs(PdfReaderOptions.Default);
        ActivatorUtilities.CreateInstance<PdfReader>(defaults, options).Options.Should().BeSameAs(options);
        ActivatorUtilities.CreateInstance<PdfReader>(defaults, (Action<PdfReaderOptionsBuilder>)(reader => reader.ThrowOnLimit()))
            .Options.ThrowOnLimit.Should().BeTrue();
    }

    [Fact]
    public void The_registration_refuses_null_arguments()
    {
        var services = new ServiceCollection();
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        IServiceCollection none = null!;

        Assert.Throws<ArgumentNullException>(() => none.AddAdCodicemPdf());
        Assert.Throws<ArgumentNullException>(() => none.AddAdCodicemPdf(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(null!, null));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfReader());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfReader(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfReader((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfValidator());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfValidator(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfValidator((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfRepairer());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfRepairer(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfRepairer((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAssembler());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAssembler(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfAssembler((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureReader(null!)));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureValidator(null!)));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureRepairer(null!)));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureAssembler(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfReader(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfReader((Action<PdfReaderOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfValidator(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfValidator((Action<PdfValidatorOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfRepairer(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfRepairer((Action<PdfRepairOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAssembler(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfAssembler((Action<PdfAssemblyOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfUnpacker());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfUnpacker(configuration));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfUnpacker(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfUnpacker((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfUnpacker((Action<PdfUnpackOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureUnpacker(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfStamper());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAnnotator());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfStamper(configuration));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAnnotator(configuration));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfStamper(_ => { }));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfAnnotator(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfStamper((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfAnnotator((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfStamper((Action<PdfStampOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfAnnotator((Action<PdfAnnotatorOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureStamper(null!)));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureAnnotator(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfGenerator());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfGenerator(configuration));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfGenerator(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfGenerator((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfGenerator((Action<PdfGenerationOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureGenerator(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfFontRegistry());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfFontRegistry(configuration));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfFontRegistry(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfFontRegistry((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfFontRegistry((Action<PdfFontRegistryOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureFonts(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfSplitter());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfSplitter(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfSplitter((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureSplitter(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfSplitter(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfSplitter((Action<PdfSplitOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfImposer());
        Assert.Throws<ArgumentNullException>(() => none.AddPdfImposer(configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfImposer((Microsoft.Extensions.Configuration.IConfiguration)null!));
        Assert.Throws<ArgumentNullException>(() => services.AddAdCodicemPdf(pdf => pdf.ConfigureImposer(null!)));
        Assert.Throws<ArgumentNullException>(() => none.AddPdfImposer(_ => { }));
        Assert.Throws<ArgumentNullException>(() => services.AddPdfImposer((Action<PdfImpositionOptionsBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => new PdfOptionsStep<PdfReaderOptions>(null!));
    }

    [Fact]
    public void Reader_options_carry_limits_of_their_own_so_that_binding_them_in_place_leaves_the_defaults_alone()
    {
        var options = new PdfReaderOptions();

        options.Limits.Should().Be(PdfReaderLimits.Default).And.NotBeSameAs(PdfReaderLimits.Default);
        options.Limits.Should().NotBeSameAs(new PdfReaderOptions().Limits);
    }
}
