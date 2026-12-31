using System.Globalization;
using System.Reflection;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The options set from configuration (ADR 64): every option a section names, and every error a section can hold, reported
/// with the key's path rather than ignored.
/// </summary>
public class OptionsConfigurationTests
{
    [Fact]
    public void Every_reader_option_and_every_limit_is_set_by_the_key_that_names_it()
    {
        // Read from the records themselves, so that an option added later and not bound fails here.
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var expected = new Dictionary<string, object>(StringComparer.Ordinal);
        var next = 1000;
        foreach (var property in InitProperties(typeof(PdfReaderOptions)).Where(property => property.Name != nameof(PdfReaderOptions.Limits)))
        {
            Expect(property, $"Reader:{property.Name}", PdfReaderOptions.Default);
        }

        foreach (var property in InitProperties(typeof(PdfReaderLimits)))
        {
            Expect(property, $"Reader:Limits:{property.Name}", PdfReaderLimits.Default);
        }

        using var provider = new ServiceCollection().AddAdCodicemPdf(Configuration(values)).BuildServiceProvider();
        var options = provider.GetRequiredService<IPdfReader>().Options;

        foreach (var (path, value) in expected)
        {
            var name = path[(path.LastIndexOf(':') + 1)..];
            var owner = path.StartsWith("Reader:Limits:", StringComparison.Ordinal) ? (object)options.Limits : options;
            owner.GetType().GetProperty(name)!.GetValue(owner).Should().Be(value, path);
        }

        void Expect(PropertyInfo property, string path, object defaults)
        {
            object value = property.PropertyType == typeof(bool) ? !(bool)property.GetValue(defaults)! : next++;
            (property.PropertyType == typeof(int) || property.PropertyType == typeof(bool)).Should().BeTrue($"{path} is bound as a number or a boolean");
            values[path] = Convert.ToString(value, CultureInfo.InvariantCulture);
            expected[path] = value;
        }
    }

    [Fact]
    public void Every_validator_option_is_set_by_the_key_that_names_it_and_a_profile_by_its_name()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new()
            {
                ["Validator:Profile"] = "STRUCTURAL",
                ["Validator:FindingCapacity"] = "12",
                ["Validator:IncludeContentRules"] = "false",
            }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfValidator>().Options.Should().Be(
            new PdfValidatorOptions { Profile = ValidationProfile.Structural, FindingCapacity = 12, IncludeContentRules = false });
        InitProperties(typeof(PdfValidatorOptions)).Select(property => property.Name)
            .Should().BeEquivalentTo(nameof(PdfValidatorOptions.Profile), nameof(PdfValidatorOptions.FindingCapacity), nameof(PdfValidatorOptions.IncludeContentRules));
    }

    [Fact]
    public void Every_profile_the_library_offers_is_named_by_configuration()
    {
        var offered = typeof(ValidationProfile).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(ValidationProfile))
            .Select(property => (ValidationProfile)property.GetValue(null)!);

        foreach (var profile in offered)
        {
            using var provider = new ServiceCollection()
                .AddPdfValidator(Configuration(new() { ["Profile"] = profile.Name }))
                .BuildServiceProvider();

            provider.GetRequiredService<IPdfValidator>().Options.Profile.Should().BeSameAs(profile);
        }
    }

    [Fact]
    public void Every_repair_option_but_the_file_identifier_is_set_by_the_key_that_names_it()
    {
        using var provider = new ServiceCollection()
            .AddPdfRepairer(Configuration(new() { ["mode"] = "rebuild", ["ALLOWINVALIDATINGSIGNATURES"] = "True", ["includeContentRules"] = "false" }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfRepairer>().Options.Should().Be(
            new PdfRepairOptions { Mode = PdfRepairMode.Rebuild, AllowInvalidatingSignatures = true, IncludeContentRules = false });
        InitProperties(typeof(PdfRepairOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfRepairOptions.Mode), nameof(PdfRepairOptions.AllowInvalidatingSignatures), nameof(PdfRepairOptions.DocumentId), nameof(PdfRepairOptions.IncludeContentRules));
        Refusal(services => services.AddPdfRepairer(Configuration(new() { ["DocumentId"] = "00" })))
            .Should().Contain("'DocumentId' is not an option of PdfRepairOptions").And.Contain("Mode, AllowInvalidatingSignatures, IncludeContentRules");
    }

    [Fact]
    public void The_reader_s_options_and_the_policies_of_an_assembly_are_set_by_the_keys_that_name_them()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new()
            {
                ["Assembler:ReaderOptions:ThrowOnLimit"] = "true",
                ["Assembler:ReaderOptions:Limits:MaxObjectLength"] = "4096",
                ["Assembler:SignedParts"] = "attachoriginal",
                ["Assembler:CertifiedParts"] = "Insist",
                ["Assembler:FieldCollisions"] = "Join",
                ["Assembler:Structure"] = "DROP",
            }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfAssembler>().Options.Should().Be(new PdfAssemblyOptions
        {
            ReaderOptions = new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxObjectLength = 4096 } },
            SignedParts = PdfSignedPartPolicy.AttachOriginal,
            CertifiedParts = PdfCertifiedPartPolicy.Insist,
            FieldCollisions = PdfFieldCollisionPolicy.Join,
            Structure = PdfStructurePolicy.Drop,
        });

        // Read from the record itself, so that an option added later is either bound or listed here as code's to set.
        InitProperties(typeof(PdfAssemblyOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfAssemblyOptions.ReaderOptions),
            nameof(PdfAssemblyOptions.SignedParts),
            nameof(PdfAssemblyOptions.CertifiedParts),
            nameof(PdfAssemblyOptions.FieldCollisions),
            nameof(PdfAssemblyOptions.Structure),
            nameof(PdfAssemblyOptions.SaveOptions),
            nameof(PdfAssemblyOptions.PageLabels),
            nameof(PdfAssemblyOptions.PageOrder),
            nameof(PdfAssemblyOptions.PieceLinks),
            nameof(PdfAssemblyOptions.ViewerPreferences),
            nameof(PdfAssemblyOptions.PageMode),
            nameof(PdfAssemblyOptions.PageLayout),
            nameof(PdfAssemblyOptions.OpenAction),
            nameof(PdfAssemblyOptions.Outline),
            nameof(PdfAssemblyOptions.BasePart),
            nameof(PdfAssemblyOptions.Deduplicate),
            nameof(PdfAssemblyOptions.Information),
            nameof(PdfAssemblyOptions.Metadata));
        Refusal(services => services.AddPdfAssembler(Configuration(new() { ["PageMode"] = "UseNone" })))
            .Should().Contain("'PageMode' is not an option of PdfAssemblyOptions")
            .And.Contain("ReaderOptions, SignedParts, CertifiedParts, FieldCollisions, Structure");
    }

    [Fact]
    public void How_a_generator_writes_is_set_by_the_keys_that_name_it()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new()
            {
                ["Generator:Version"] = "pdf20",
                ["Generator:Language"] = "fr-FR",
                ["Generator:Compress"] = "false",
                ["Generator:MissingCharacters"] = "Refuse",
            }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfGenerator>().Options.Should().Be(
            new PdfGenerationOptions { Version = PdfOutputVersion.Pdf20, Language = (PdfLanguage)"fr-FR", Compress = false, MissingCharacters = PdfMissingCharacterPolicy.Refuse });

        // Read from the record itself, so that an option added later is either bound or listed here as code's to set.
        InitProperties(typeof(PdfGenerationOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfGenerationOptions.Version),
            nameof(PdfGenerationOptions.Language),
            nameof(PdfGenerationOptions.Compress),
            nameof(PdfGenerationOptions.MissingCharacters),
            nameof(PdfGenerationOptions.Information),
            nameof(PdfGenerationOptions.ViewerPreferences),
            nameof(PdfGenerationOptions.DocumentId));
        Refusal(services => services.AddPdfGenerator(Configuration(new() { ["DocumentId"] = "00" })))
            .Should().Contain("'DocumentId' is not an option of PdfGenerationOptions").And.Contain("Version, Language, Compress, MissingCharacters");
        Refusal(services => services.AddPdfGenerator(Configuration(new() { ["Language"] = "French, of France" })))
            .Should().Be("'Language' is 'French, of France', which is not a language's BCP 47 tag, such as en or fr-FR.");
    }

    [Fact]
    public void An_annotator_reads_its_keys_and_refuses_another()
    {
        using var provider = new ServiceCollection().AddAdCodicemPdf(Configuration(new() { ["Annotator:Conformance"] = "RemoveBrokenClaims" })).BuildServiceProvider();

        provider.GetRequiredService<IPdfAnnotator>().Options.Should().Be(PdfAnnotatorOptions.CreateBuilder().RemoveBrokenClaims().Build());

        // An option added later is either bound or listed here as code's to set.
        InitProperties(typeof(PdfAnnotatorOptions)).Select(property => property.Name).Should().Equal(nameof(PdfAnnotatorOptions.Conformance));
        Refusal(services => services.AddPdfAnnotator(Configuration(new() { ["Opacity"] = "0.5" })))
            .Should().Contain("'Opacity' is not an option of PdfAnnotatorOptions");
    }

    [Fact]
    public void A_stamper_reads_its_keys_and_refuses_another()
    {
        using var provider = new ServiceCollection().AddAdCodicemPdf(Configuration(new() { ["Stamper:ReplacesMarks"] = "false", ["Stamper:Conformance"] = "RemoveBrokenClaims" })).BuildServiceProvider();

        provider.GetRequiredService<IPdfStamper>().Options.Should().Be(PdfStampOptions.CreateBuilder().RefuseReplacement().RemoveBrokenClaims().Build());

        // An option added later is either bound or listed here as code's to set.
        InitProperties(typeof(PdfStampOptions)).Select(property => property.Name).Should().Equal(nameof(PdfStampOptions.Conformance), nameof(PdfStampOptions.ReplacesMarks));
        Refusal(services => services.AddPdfStamper(Configuration(new() { ["Opacity"] = "0.5" })))
            .Should().Contain("'Opacity' is not an option of PdfStampOptions");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Stamper:Opacity"] = "0.5" })))
            .Should().Contain("Stamper:Opacity");
    }

    [Fact]
    public void How_fonts_are_read_is_set_by_the_keys_that_name_it_and_which_by_code()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new() { ["Fonts:EmbedRestrictedFonts"] = "true", ["Fonts:Limits:MaxFontLength"] = "100000" }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfFontRegistry>().Options.Should().Be(
            new PdfFontRegistryOptions { EmbedRestrictedFonts = true, Limits = new PdfReaderLimits { MaxFontLength = 100_000 } });

        InitProperties(typeof(PdfFontRegistryOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfFontRegistryOptions.EmbedRestrictedFonts),
            nameof(PdfFontRegistryOptions.Limits),
            nameof(PdfFontRegistryOptions.Fonts),
            nameof(PdfFontRegistryOptions.SerifFamilies),
            nameof(PdfFontRegistryOptions.SansSerifFamilies),
            nameof(PdfFontRegistryOptions.MonospaceFamilies),
            nameof(PdfFontRegistryOptions.ScriptFamilies));
        Refusal(services => services.AddPdfFontRegistry(Configuration(new() { ["Fonts:0"] = "a.ttf" })))
            .Should().Contain("'Fonts' is not an option of PdfFontRegistryOptions").And.Contain("EmbedRestrictedFonts, Limits");
    }

    [Fact]
    public void Every_option_of_an_unpacker_is_set_by_the_key_that_names_it()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new()
            {
                ["Unpacker:TitleField"] = "Title",
                ["Unpacker:SignedMembers"] = "refuse",
                ["Unpacker:ImageMembers"] = "MakePages",
                ["Unpacker:CoverPages"] = "Keep",
                ["Unpacker:MaxNestingDepth"] = "2",
                ["Unpacker:MaxMembers"] = "50",
                ["Unpacker:MaxScratchLength"] = "5000000000",
                ["Unpacker:ScratchStorage"] = "scratch",
                ["Unpacker:AssemblyOptions:Structure"] = "Keep",
                ["Unpacker:AssemblyOptions:ReaderOptions:ThrowOnLimit"] = "true",
            }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfUnpacker>().Options.Should().Be(new PdfUnpackOptions
        {
            TitleField = "Title",
            SignedMembers = PdfSignedMemberPolicy.Refuse,
            ImageMembers = PdfImageMemberPolicy.MakePages,
            CoverPages = PdfCoverPagePolicy.Keep,
            MaxNestingDepth = 2,
            MaxMembers = 50,
            MaxScratchLength = 5_000_000_000,
            ScratchStorage = PdfScratchStorage.In("scratch"),
            AssemblyOptions = new PdfAssemblyOptions { Structure = PdfStructurePolicy.Keep, ReaderOptions = new PdfReaderOptions { ThrowOnLimit = true } },
        });
        Refusal(services => services.AddPdfUnpacker(Configuration(new() { ["Other"] = "1" })))
            .Should().Contain(string.Join(", ", InitProperties(typeof(PdfUnpackOptions)).Select(property => property.Name)));
    }

    [Fact]
    public void The_settings_the_reference_shows_set_what_it_says()
    {
        const string json = """
            {
              "AdCodicem": {
                "Pdf": {
                  "Reader": { "ThrowOnLimit": true, "Limits": { "MaxStreamLength": 536870912 } },
                  "Validator": { "IncludeContentRules": false }
                }
              },
              "Logging": { "LogLevel": { "Default": "Information" } }
            }
            """;
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        using var provider = new ServiceCollection().AddAdCodicemPdf(configuration.GetSection("AdCodicem:Pdf")).BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(
            new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxStreamLength = 536870912 } });
        provider.GetRequiredService<IPdfValidator>().Options.Should().Be(new PdfValidatorOptions { IncludeContentRules = false });
        provider.GetRequiredService<IPdfRepairer>().Options.Should().Be(PdfRepairOptions.Default);
    }

    [Fact]
    public void The_settings_the_guide_shows_set_what_it_says()
    {
        var guide = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", "docs", "website", "docs", "guides", "register-the-services.md"));
        var start = guide.IndexOf("```json\n", StringComparison.Ordinal) + "```json\n".Length;
        var json = guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        using var provider = new ServiceCollection().AddAdCodicemPdf(configuration.GetSection("AdCodicem:Pdf")).BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(
            new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxStreamLength = 536870912 } });
        provider.GetRequiredService<IPdfValidator>().Options.Should().Be(
            new PdfValidatorOptions { Profile = ValidationProfile.Structural, IncludeContentRules = false });
        provider.GetRequiredService<IPdfRepairer>().Options.Should().Be(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        provider.GetRequiredService<IPdfAssembler>().Options.Should().Be(new PdfAssemblyOptions
        {
            FieldCollisions = PdfFieldCollisionPolicy.Nest,
            ReaderOptions = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = 536870912 } },
        });
    }

    [Fact]
    public void A_section_another_package_reads_is_left_to_it()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(Configuration(new() { ["Html:Fonts"] = "embedded", ["Reader:ThrowOnLimit"] = "true" }))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.ThrowOnLimit.Should().BeTrue();
    }

    [Fact]
    public void The_builder_s_changes_apply_after_the_configuration()
    {
        using var provider = new ServiceCollection()
            .AddAdCodicemPdf(
                Configuration(new() { ["Reader:DiagnosticCapacity"] = "5", ["Reader:ThrowOnLimit"] = "true" }),
                pdf => pdf.ConfigureReader(reader => reader.KeepDiagnostics(reader.Build().DiagnosticCapacity * 2)))
            .BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(new PdfReaderOptions { DiagnosticCapacity = 10, ThrowOnLimit = true });
    }

    [Fact]
    public void A_key_with_no_value_leaves_its_option_as_it_was()
    {
        const string json = """{ "ThrowOnLimit": "", "Limits": {}, "DiagnosticCapacity": null }""";
        var configuration = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

        using var provider = new ServiceCollection().AddPdfReader(configuration).BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.Should().Be(PdfReaderOptions.Default);
    }

    [Fact]
    public void The_names_and_the_policies_of_a_split_are_set_by_the_keys_that_name_them()
    {
        var expected = new PdfSplitOptions
        {
            FileNames = "{label}",
            FrontMatter = PdfSplitFrontMatter.FirstPart,
            CrossPartLinks = PdfCrossPartLinks.Drop,
            Attachments = PdfSplitAttachments.EveryPart,
            Separators = PdfSplitSeparators.Keep,
            SignedParts = PdfSignedPartPolicy.AttachOriginal,
            CertifiedParts = PdfCertifiedPartPolicy.Insist,
            Structure = PdfStructurePolicy.Drop,
        };
        Dictionary<string, string?> keys = new()
        {
            ["FileNames"] = "{label}",
            ["FrontMatter"] = "FirstPart",
            ["CrossPartLinks"] = "drop",
            ["Attachments"] = "everypart",
            ["Separators"] = "keep",
            ["SignedParts"] = "AttachOriginal",
            ["CertifiedParts"] = "Insist",
            ["Structure"] = "DROP",
        };

        using var whole = new ServiceCollection().AddAdCodicemPdf(Configuration(keys.ToDictionary(key => "Splitter:" + key.Key, key => key.Value))).BuildServiceProvider();
        using var alone = new ServiceCollection().AddPdfSplitter(Configuration(keys)).BuildServiceProvider();

        whole.GetRequiredService<IPdfSplitter>().Options.Should().Be(expected);
        alone.GetRequiredService<IPdfSplitter>().Options.Should().Be(expected);
        InitProperties(typeof(PdfSplitOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfSplitOptions.FileNames),
            nameof(PdfSplitOptions.FrontMatter),
            nameof(PdfSplitOptions.CrossPartLinks),
            nameof(PdfSplitOptions.Attachments),
            nameof(PdfSplitOptions.Separators),
            nameof(PdfSplitOptions.SignedParts),
            nameof(PdfSplitOptions.CertifiedParts),
            nameof(PdfSplitOptions.Structure),
            nameof(PdfSplitOptions.Strategy),
            nameof(PdfSplitOptions.PageLabels),
            nameof(PdfSplitOptions.SaveOptions));
        Refusal(services => services.AddPdfSplitter(Configuration(new() { ["Strategy"] = "ByLabels" })))
            .Should().Contain("'Strategy' is not an option of PdfSplitOptions").And.Contain("FileNames, FrontMatter, CrossPartLinks, Attachments, Separators, SignedParts, CertifiedParts, Structure");
        Refusal(services => services.AddPdfSplitter(Configuration(new() { ["FileNames"] = "{name}" }))).Should().Contain("{name}");
    }

    [Fact]
    public void The_imposers_distances_borders_and_turning_come_from_configuration_and_the_rest_from_code()
    {
        var expected = new PdfImpositionOptions { Margin = 14.17, CellSpacing = 6, Borders = true, TurnPages = false, FlattenAnnotations = true };
        Dictionary<string, string?> keys = new() { ["Margin"] = "14.17", ["CellSpacing"] = "6", ["Borders"] = "true", ["turnpages"] = "False", ["FlattenAnnotations"] = "true" };

        using var whole = new ServiceCollection().AddAdCodicemPdf(Configuration(keys.ToDictionary(key => "Imposer:" + key.Key, key => key.Value))).BuildServiceProvider();
        using var alone = new ServiceCollection().AddPdfImposer(Configuration(keys)).BuildServiceProvider();

        whole.GetRequiredService<IPdfImposer>().Options.Should().Be(expected);
        alone.GetRequiredService<IPdfImposer>().Options.Should().Be(expected);
        InitProperties(typeof(PdfImpositionOptions)).Select(property => property.Name).Should().BeEquivalentTo(
            nameof(PdfImpositionOptions.Margin),
            nameof(PdfImpositionOptions.CellSpacing),
            nameof(PdfImpositionOptions.Borders),
            nameof(PdfImpositionOptions.TurnPages),
            nameof(PdfImpositionOptions.FlattenAnnotations),
            nameof(PdfImpositionOptions.Layout),
            nameof(PdfImpositionOptions.Sheet),
            nameof(PdfImpositionOptions.SaveOptions));
        Refusal(services => services.AddPdfImposer(Configuration(new() { ["Layout"] = "Booklet" }))).Should().Contain("'Layout' is not an option of PdfImpositionOptions");
        Refusal(services => services.AddPdfImposer(Configuration(new() { ["Margin"] = "14,17 pt" }))).Should().Contain("'Margin' is '14,17 pt'");
        Refusal(services => services.AddPdfImposer(Configuration(new() { ["Margin"] = "-1" }))).Should().Contain("14,400");
    }

    [Fact]
    public void A_key_the_options_do_not_have_is_refused_with_its_path_and_the_keys_there_are()
    {
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Reader:ThrowOnLimits"] = "true" })))
            .Should().Contain("'Reader:ThrowOnLimits' is not an option of PdfReaderOptions")
            .And.Contain("ObjectCacheCapacity, DiagnosticCapacity, ThrowOnEncrypted, ThrowOnLimit, Limits");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Reader:Limits:MaxStreams"] = "1" })))
            .Should().Contain("'Reader:Limits:MaxStreams' is not an option of PdfReaderLimits");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Validator:Rules"] = "" })))
            .Should().Contain("'Validator:Rules' is not an option of PdfValidatorOptions");
    }

    [Theory]
    [InlineData("Reader:ObjectCacheCapacity", "many", "'Reader:ObjectCacheCapacity' is 'many', which is not a whole number from -2147483648 to 2147483647.")]
    [InlineData("Reader:Limits:MaxNestingDepth", "1.5", "'Reader:Limits:MaxNestingDepth' is '1.5', which is not a whole number from -2147483648 to 2147483647.")]
    [InlineData("Reader:Limits:MaxStreamLength", "3000000000", "'Reader:Limits:MaxStreamLength' is '3000000000', which is not a whole number from -2147483648 to 2147483647.")]
    [InlineData("Reader:ThrowOnEncrypted", "yes", "'Reader:ThrowOnEncrypted' is 'yes', which is not true or false.")]
    [InlineData("Validator:Profile", "pdfa-3b", "'Validator:Profile' is 'pdfa-3b', which is not the name of a profile: structural.")]
    [InlineData("Repairer:Mode", "Thorough", "'Repairer:Mode' is 'Thorough', which is not one of Conservative, Rebuild.")]
    [InlineData("Repairer:Mode", "7", "'Repairer:Mode' is '7', which is not one of Conservative, Rebuild.")]
    [InlineData("Repairer:Mode", "1", "'Repairer:Mode' is '1', which is not one of Conservative, Rebuild.")]
    [InlineData("Repairer:Mode", "Conservative, Rebuild", "'Repairer:Mode' is 'Conservative, Rebuild', which is not one of Conservative, Rebuild.")]
    [InlineData("Assembler:Structure", "Flatten", "'Assembler:Structure' is 'Flatten', which is not one of Nest, Keep, Drop.")]
    [InlineData("Assembler:ReaderOptions:ThrowOnLimit", "always", "'Assembler:ReaderOptions:ThrowOnLimit' is 'always', which is not true or false.")]
    [InlineData("Unpacker:MaxScratchLength", "8 GB", "'Unpacker:MaxScratchLength' is '8 GB', which is not a whole number from -9223372036854775808 to 9223372036854775807.")]
    public void A_value_that_is_not_of_its_option_s_kind_is_refused_with_its_path(string key, string value, string message)
    {
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { [key] = value }))).Should().Be(message);
    }

    [Fact]
    public void A_value_its_option_refuses_is_reported_with_its_path_and_the_option_s_reason()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
        {
            using var provider = new ServiceCollection()
                .AddAdCodicemPdf(Configuration(new() { ["Reader:Limits:MaxObjectLength"] = "-1" }))
                .BuildServiceProvider();
            provider.GetRequiredService<IPdfReader>();
        });

        exception.Message.Should().StartWith("'Reader:Limits:MaxObjectLength' is refused: ");
        exception.InnerException.Should().BeOfType<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_section_where_a_value_is_expected_and_a_value_where_a_section_is_expected_are_refused()
    {
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Reader:ThrowOnLimit:Always"] = "true" })))
            .Should().Be("'Reader:ThrowOnLimit' takes a value, not a section.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Reader:Limits"] = "Unbounded" })))
            .Should().Be("'Reader:Limits' is a section of options, not a value.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Reader"] = "strict" })))
            .Should().Be("'Reader' is a section of options, not a value.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Validator"] = "strict" })))
            .Should().Be("'Validator' is a section of options, not a value.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Repairer"] = "strict" })))
            .Should().Be("'Repairer' is a section of options, not a value.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Assembler"] = "strict" })))
            .Should().Be("'Assembler' is a section of options, not a value.");
        Refusal(services => services.AddAdCodicemPdf(Configuration(new() { ["Unpacker"] = "strict" })))
            .Should().Be("'Unpacker' is a section of options, not a value.");
    }

    [Fact]
    public void A_section_is_read_when_the_options_are_built()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var services = new ServiceCollection().AddPdfReader(configuration);
        configuration["ThrowOnLimit"] = "true";

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IPdfReader>().Options.ThrowOnLimit.Should().BeTrue();
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static IEnumerable<PropertyInfo> InitProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.SetMethod is not null);

    private static string Refusal(Func<IServiceCollection, IServiceCollection> register)
    {
        using var provider = register(new ServiceCollection()).BuildServiceProvider();
        return Assert.Throws<InvalidOperationException>(() =>
        {
            provider.GetService<IPdfReader>();
            provider.GetService<IPdfValidator>();
            provider.GetService<IPdfRepairer>();
            provider.GetService<IPdfAssembler>();
            provider.GetService<IPdfSplitter>();
            provider.GetService<IPdfImposer>();
            provider.GetService<IPdfUnpacker>();
            provider.GetService<IPdfGenerator>();
            provider.GetService<IPdfStamper>();
            provider.GetService<IPdfAnnotator>();
            provider.GetService<IPdfFontRegistry>();
        }).Message;
    }
}
