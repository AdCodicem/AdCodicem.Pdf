using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The corpus manifest is held to its JSON schema, <c>tests/corpus/manifest.schema.json</c>, and the schema to
/// what reads the manifest: the model in <c>Corpus.cs</c>, and the codes and rule identifiers of the library.
/// </summary>
/// <remarks>
/// The model refuses what it does not know inside <c>expect</c> and <c>readerLimits</c>, and
/// <c>fetch_remote.py</c> checks the remote entries it downloads; the schema covers every entry, at every level,
/// fetched or not, and gives an editor the same rules as the tests. It cannot see across entries — a file
/// listed twice, an archive pinned two ways —: those stay with the code.
/// </remarks>
public partial class CorpusManifestSchemaTests
{
    private static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(SchemaPath)));

    private static readonly Lazy<JsonObject> SchemaDocument = new(() => JsonNode.Parse(File.ReadAllText(SchemaPath))!.AsObject());

    private static string SchemaPath => Path.Combine(Corpus.Root, "manifest.schema.json");

    [Fact]
    public void The_manifest_follows_its_schema()
    {
        var problems = Problems(File.ReadAllText(Path.Combine(Corpus.Root, "manifest.json")));

        problems.Should().BeEmpty("tests/corpus/manifest.json must follow tests/corpus/manifest.schema.json");
    }

    [Fact]
    public void A_private_manifest_follows_the_same_schema()
    {
        var path = Path.Combine(Corpus.Root, "private.json");
        Assert.SkipUnless(File.Exists(path), "No private manifest here: tests/corpus/private.json is ignored by git.");

        Problems(File.ReadAllText(path)).Should().BeEmpty("private.json has the manifest's format");
    }

    [Fact]
    public void The_manifest_names_its_schema_so_that_an_editor_applies_it()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));

        manifest.RootElement.GetProperty("$schema").GetString().Should().Be("./manifest.schema.json");
    }

    [Theory]
    [MemberData(nameof(AcceptedEntries))]
    public void The_schema_accepts(string entry)
    {
        Problems(Manifest(Accepted[entry]())).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(RefusedEntries))]
    public void The_schema_refuses(string entry)
    {
        // Each case is one mistake away from a sound entry, and must fail on the keyword that names that mistake:
        // a case refused for some other reason would leave its own rule untested.
        var (build, keyword) = Refused[entry];

        Problems(Manifest(build())).Should().Contain(
            problem => problem.Contains($": {keyword}: ", StringComparison.Ordinal), $"the schema refuses {entry} under '{keyword}'");
    }

    [Theory]
    [InlineData("committed")]
    [InlineData("remote")]
    [InlineData("copied")]
    [InlineData("derived")]
    [InlineData("signed")]
    public void A_refused_entry_reports_its_one_mistake_and_nothing_the_schema_only_evaluated(string shape)
    {
        // An empty title is the one mistake: a failed if, a not that holds and a oneOf branch that fails while another holds
        // refuse nothing, and listing them would let a refused case pass on a rule it never broke (#710).
        Func<JsonObject> sound = shape switch
        {
            "committed" => Committed,
            "remote" => Remote,
            "copied" => Copied,
            "derived" => Derived,
            _ => Signed,
        };

        Problems(Manifest(sound().With(entry => entry["title"] = ""))).Should().ContainSingle()
            .Which.Should().StartWith("/documents/0/title: minLength: ");
    }

    [Fact]
    public void A_branch_of_an_anyOf_that_holds_refuses_nothing_beside_the_rule_that_does()
    {
        // The file's anyOf holds on its first branch, its not fails: the private/ branch's pattern refuses nothing.
        Problems(Manifest(Committed().With(entry => entry["file"] = "documents/../remote/x/a.pdf"))).Should().ContainSingle()
            .Which.Should().StartWith("/documents/0/file: not: ");
    }

    [Theory]
    [MemberData(nameof(RefusedManifests))]
    public void The_schema_refuses_a_manifest_with(string manifest)
    {
        var (json, keyword) = RefusedWholes[manifest];

        Problems(json).Should().Contain(
            problem => problem.Contains($": {keyword}: ", StringComparison.Ordinal), $"the schema refuses a manifest with {manifest}");
    }

    [Theory]
    [InlineData("file")]
    [InlineData("title")]
    [InlineData("useCase")]
    [InlineData("producer")]
    [InlineData("origin")]
    [InlineData("license")]
    [InlineData("features")]
    [InlineData("expect")]
    public void An_entry_cannot_leave_out(string key)
    {
        // The model gives each of these a default, so the schema is the only thing that notices one left out.
        Problems(Manifest(Committed().With(entry => entry.Remove(key)))).Should().Contain(
            problem => problem.Contains(": required: ", StringComparison.Ordinal), $"an entry needs '{key}'");
    }

    [Theory]
    [InlineData("clean")]
    [InlineData("indexRebuilt")]
    [InlineData("requiredDiagnostics")]
    [InlineData("refereeCheckSucceeds")]
    public void A_committed_or_remote_entry_cannot_leave_out_the_expectation(string key)
    {
        Problems(Manifest(Committed().With(entry => entry["expect"]!.AsObject().Remove(key)))).Should().Contain(
            problem => problem.Contains(": required: ", StringComparison.Ordinal), $"an expectation needs '{key}'");
    }

    [Fact]
    public void The_schema_describes_the_expectations_the_model_reads_and_no_other()
    {
        Properties("expectation").Should().BeEquivalentTo(ModelProperties(typeof(CorpusExpectation)));
    }

    [Theory]
    [InlineData("signature", typeof(CorpusSignature))]
    [InlineData("fieldLock", typeof(CorpusFieldLock))]
    [InlineData("signatureDisagreement", typeof(CorpusSignatureDisagreement))]
    [InlineData("revisionsDisagreement", typeof(CorpusRevisionsDisagreement))]
    [InlineData("derivation", typeof(CorpusDerivation))]
    public void The_schema_describes_what_the_model_reads_of_pyhanko_s_verdicts_and_derivations(string definition, Type model)
    {
        Properties(definition).Should().BeEquivalentTo(ModelProperties(model));
    }

    [Theory]
    [InlineData("imageExpectation", typeof(CorpusImage))]
    [InlineData("imageFrame", typeof(CorpusImageFrame))]
    [InlineData("invoiceExpectation", typeof(CorpusInvoice))]
    [InlineData("exchangeExpectation", typeof(CorpusExchange))]
    [InlineData("exchangeField", typeof(CorpusExchangeField))]
    [InlineData("messageExpectation", typeof(CorpusMessage))]
    [InlineData("messageAttachment", typeof(CorpusMessageAttachment))]
    [InlineData("docxExpectation", typeof(CorpusDocx))]
    [InlineData("docxHeading", typeof(CorpusDocxHeading))]
    [InlineData("docxTable", typeof(CorpusDocxTable))]
    public void The_schema_describes_what_the_model_reads_of_the_other_formats(string definition, Type model)
    {
        Properties(definition).Should().BeEquivalentTo(ModelProperties(model));
    }

    [Fact]
    public void The_schema_admits_the_formats_the_model_knows_and_no_other()
    {
        var formats = Definition("document")["properties"]!["format"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>());

        formats.Should().BeEquivalentTo(Corpus.Extensions.Keys);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_file_of_each_format_has_that_format_s_extensions_and_no_other_wherever_it_lives(string format)
    {
        foreach (var (owner, extensions) in Corpus.Extensions)
        {
            foreach (var extension in extensions)
            {
                foreach (var sound in new[]
                {
                    Sample(format).With(entry => entry["file"] = $"documents/scan/a-file{extension}"),
                    Sample(format).With(entry => entry["file"] = $"vendor/somewhere/a-file{extension}"),
                    Sample(format).With(entry => entry["file"] = $"private/Pièces 2026/Un fichier{extension}"),
                    AsRemote(Sample(format), $"remote/somewhere/a-file{extension}"),
                })
                {
                    var problems = Problems(Manifest(sound));

                    if (owner == format)
                    {
                        problems.Should().BeEmpty($"{sound["file"]} is a file of format {format}");
                    }
                    else
                    {
                        problems.Should().ContainSingle($"{sound["file"]} is no file of format {format}").Which.Should().StartWith("/documents/0/file: pattern: ");
                    }
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_file_of_each_format_carries_its_own_expectation_block_alone(string format)
    {
        var own = Sample(format)["expect"]!.AsObject();

        foreach (var other in Corpus.Extensions.Keys)
        {
            foreach (var (name, value) in Sample(other)["expect"]!.AsObject().Where(field => !own.ContainsKey(field.Key)))
            {
                Problems(Manifest(Sample(format).With(entry => entry["expect"]![name] = value!.DeepClone())))
                    .Should().NotBeEmpty($"'{name}' says nothing of a file of format {format}");
            }
        }

        Problems(Manifest(Sample(format).With(entry => entry["expect"] = new JsonObject())))
            .Should().Contain(problem => problem.Contains("/expect: required: ", StringComparison.Ordinal), $"nothing would be asserted of a file of format {format}");
    }

    [Fact]
    public void The_model_reads_each_format_and_gives_the_pdf_tests_the_pdf_files_alone()
    {
        var samples = Corpus.Extensions.Keys.Select(Sample).ToArray<JsonNode>();
        using var manifest = new MemoryStream(Encoding.UTF8.GetBytes(new JsonObject { ["documents"] = new JsonArray(samples) }.ToJsonString()));

        var files = Corpus.Parse(manifest);

        files.Select(file => file.Format).Should().Equal(Corpus.Extensions.Keys, "an entry that names no format is a PDF");
        Corpus.PdfAmong(files).Should().ContainSingle().Which.File.Should().Be("documents/invoice/an-invoice.pdf");
        var expect = files.ToDictionary(file => file.Format, file => file.Expect);
        expect["tiff"].Image!.Frames!.Should().ContainSingle().Which.Orientation.Should().Be(6);
        expect["xml"].Invoice!.Accepted.Should().BeTrue();
        expect["xfdf"].Exchange!.Fields.Select(field => field.Value?.ValueKind).Should().Equal(JsonValueKind.String, JsonValueKind.Array, null);
        expect["msg"].Message!.Attachments.Select(attachment => attachment.Name).Should().Equal("piece-1.pdf", null);
        expect["docx"].Docx!.Tables.Should().ContainSingle().Which.Columns.Should().Be(3);
    }

    [Fact]
    public void The_pdf_tests_read_every_pdf_of_the_manifest_and_no_other_file()
    {
        // Read raw, so that a mistake of the model's filter does not hide itself: what the PDF tests read is what their
        // file names say is a PDF, fetched or committed.
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));
        var pdfs = manifest.RootElement.GetProperty("documents").EnumerateArray()
            .Select(entry => entry.GetProperty("file").GetString()!)
            .Where(file => file.EndsWith(".pdf", StringComparison.Ordinal) && File.Exists(Corpus.PathOf(file)));

        Corpus.Paths.Where(file => !file.StartsWith("private/", StringComparison.Ordinal)).Should().Equal(pdfs);
    }

    [Fact]
    public void Every_committed_document_carries_pyhanko_s_revisions_and_each_signature_closes_one_of_them()
    {
        // build_corpus.py --committed-only writes one or the other for every committed entry (M04): a document left
        // without either would be held to nothing by the revision tests.
        foreach (var document in Corpus.Documents.Where(document =>
            document.Origin != "remote" && !document.File.StartsWith("private/", StringComparison.Ordinal)))
        {
            (document.Expect.Revisions is not null || document.Expect.RevisionsNotCounted is not null).Should().BeTrue(
                $"{document.File} needs pyHanko's revisions, or the reason pyHanko counts none");
        }

        // What the schema cannot compare across fields: a disagreement differs from pyHanko's value, and a signature closes
        // one of the document's revisions.
        foreach (var document in Corpus.Documents.Where(document => document.Expect.Revisions is not null))
        {
            var expect = document.Expect;
            expect.RevisionsDisagreement?.Revisions.Should().NotBe(expect.Revisions!.Value, $"{document.File} disagrees with pyHanko");

            foreach (var signature in expect.Signatures ?? [])
            {
                signature.Revision?.Should().BeLessThan(expect.Revisions!.Value, $"{document.File}: {signature.Field} closes a revision pyHanko counts");
                signature.ExpectedRevision?.Should().BeLessThan(expect.ExpectedRevisions!.Value, $"{document.File}: {signature.Field} closes a revision of the library's");
                if (signature.Disagreement?.Revision is { } revision)
                {
                    revision.Should().NotBe(signature.Revision!.Value, $"{document.File}: {signature.Field} disagrees with pyHanko");
                }

                if (signature.Disagreement?.ModificationLevel is { } level)
                {
                    level.Should().NotBe(signature.ModificationLevel, $"{document.File}: {signature.Field} disagrees with pyHanko");
                }

                if (signature.Disagreement?.Coverage is { } coverage)
                {
                    coverage.Should().NotBe(signature.Coverage, $"{document.File}: {signature.Field} disagrees with pyHanko");
                }
            }
        }
    }

    [Fact]
    public void Every_derived_document_names_a_source_of_the_corpus_and_a_transformation_the_corpus_build_defines()
    {
        // What the schema cannot see across entries and files: the source is an entry, and the transformation a
        // function of the script that writes the variant, or of the modules it makes the image files and the annotations with.
        var script = File.ReadAllText(Path.Combine(Corpus.Root, "build", "build_corpus.py"))
            + File.ReadAllText(Path.Combine(Corpus.Root, "build", "corpus_images.py"))
            + File.ReadAllText(Path.Combine(Corpus.Root, "build", "corpus_annotations.py"));
        var files = Corpus.Files.Select(document => document.File).ToHashSet(StringComparer.Ordinal);

        foreach (var document in Corpus.Files.Where(document => document.DerivedFrom is not null))
        {
            var derivation = document.DerivedFrom!;
            files.Should().Contain(derivation.File, $"{document.File} is derived from a document of the corpus");
            derivation.File.Should().NotBe(document.File, $"{document.File} is derived from another document");
            script.Should().Contain($"\ndef {derivation.Transformation}(", $"{document.File} names a function of build_corpus.py, corpus_images.py or corpus_annotations.py");
        }
    }

    [Fact]
    public void Every_pdf_a_word_document_names_is_an_entry_of_the_manifest()
    {
        // Read whole, so that a remote PDF this machine did not fetch is found.
        using var manifest = File.OpenRead(Path.Combine(Corpus.Root, "manifest.json"));
        var files = Corpus.Parse(manifest);
        var pdfs = Corpus.PdfAmong(files).Select(document => document.File).ToHashSet(StringComparer.Ordinal);

        files.Where(document => document.Expect.Docx?.WordPdf is { } pdf && !pdfs.Contains(pdf)).Select(document => document.File)
            .Should().BeEmpty("the PDF Word made of a DOCX is an entry of its own");
    }

    [Fact]
    public void The_schema_describes_every_reader_limit_and_each_must_raise_its_default()
    {
        Properties("readerLimits").Should().BeEquivalentTo(ModelProperties(typeof(CorpusReaderLimits)));
        Properties("readerLimits").Should().BeEquivalentTo(
            ModelProperties(typeof(PdfReaderLimits)), "every guard of PdfReaderLimits can be raised from the manifest");

        foreach (var property in typeof(PdfReaderLimits).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            var minimum = Definition("readerLimits")["properties"]?[name]?["exclusiveMinimum"];

            minimum.Should().NotBeNull($"readerLimits.{name} must be above PdfReaderLimits.Default.{property.Name}");
            minimum!.GetValue<long>().Should().Be(
                Convert.ToInt64(property.GetValue(PdfReaderLimits.Default), CultureInfo.InvariantCulture),
                $"{name} must raise PdfReaderLimits.Default.{property.Name}");
        }
    }

    [Fact]
    public void The_schema_describes_the_entries_the_model_reads_beside_their_provenance()
    {
        // The model leaves provenance to the scripts and to the tests that read the manifest raw.
        string[] provenance = ["builtBy", "source"];

        Properties("document").Should().BeEquivalentTo(ModelProperties(typeof(CorpusDocument)).Concat(provenance));
    }

    [Fact]
    public void The_schema_admits_the_library_s_diagnostic_codes_and_rule_identifiers_and_no_other()
    {
        var expectation = Definition("expectation")["properties"]!;

        Enumeration(expectation["requiredDiagnostics"]!).Should().BeEquivalentTo([.. PdfDiagnosticCode.KnownValues.Select(code => code.Value)]);
        Enumeration(expectation["findings"]!).Should().BeEquivalentTo([.. PdfValidationRuleId.KnownValues.Select(id => id.Value)]);
    }

    [Fact]
    public void Every_test_a_skip_names_is_an_acceptance_test_of_the_suite()
    {
        // A name the schema's pattern accepts but no test has would skip nothing, and a renamed test would quietly
        // start holding the document to what its reason excuses: both are caught here. The referee checks of the
        // integration suite, which this one does not reference, are read from their sources.
        var tests = typeof(CorpusManifestSchemaTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttribute<FactAttribute>() is not null)
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);
        var integration = Path.Combine(FeatureTables.RepositoryRoot, "tests", "AdCodicem.Pdf.IntegrationTests");

        foreach (var source in Directory.EnumerateFiles(integration, "*.cs"))
        {
            foreach (Match match in RefereeTest().Matches(File.ReadAllText(source)))
            {
                tests.Add(match.Groups[1].Value);
            }
        }

        foreach (var document in Corpus.Files)
        {
            foreach (var test in document.Expect.UnsupportedTests ?? [])
            {
                tests.Should().Contain(test, $"{document.File} skips {test}, which the suite must have");
            }
        }
    }

    public static TheoryData<string> Formats => [.. Corpus.Extensions.Keys];

    public static TheoryData<string> AcceptedEntries => [.. Accepted.Keys];

    public static TheoryData<string> RefusedEntries => [.. Refused.Keys];

    public static TheoryData<string> RefusedManifests => [.. RefusedWholes.Keys];

    /// <summary>Entries the schema must accept, each a small variation on a sound one.</summary>
    private static readonly Dictionary<string, Func<JsonObject>> Accepted = new()
    {
        ["a committed document"] = Committed,
        ["a remote document"] = Remote,
        ["a remote document taken out of an archive"] = () => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("10.22000-53/data/dataset/Test_Corpus/T04_002_eof-missing.pdf")),
        ["a remote document fetched from the project's copy at a commit"] = Copied,
        ["a remote document fetched from a release of the project's copy"] = () => Copied().With(entry =>
            entry["source"]!["url"] = "https://github.com/AdCodicem/AdCodicem.Pdf.Corpus/releases/download/usgs-pp1/report.pdf"),
        ["an archive fetched from the project's copy"] = () => Copied().With(entry =>
            entry["source"]!["archive"] = Archive("10.22000-53/data/dataset/Test_Corpus/T04_002_eof-missing.pdf")),
        ["a committed document taken out of an archive, its member named after the URL"] = () => Committed().With(entry =>
            entry["source"] = Source("https://pdfa.org/files/reference.zip (member PDFUA-Ref-2-02_Invoice.pdf)", bytes: null)),
        ["a private document, named as its owner likes"] = () => Committed().With(entry =>
            entry["file"] = "private/Contrats 2026/Contrat signé.pdf"),
        ["a private document without the referee's verdict, which no script writes for it"] = () => Committed().With(entry =>
        {
            entry["file"] = "private/contracts/a-contract.pdf";
            entry["expect"]!.AsObject().Remove("refereeCheckSucceeds");
        }),
        ["an encrypted document and its password"] = () => Committed().With(entry =>
        {
            entry["expect"]!["encrypted"] = true;
            entry["expect"]!["password"] = "";
        }),
        ["a document read under a raised limit"] = () => Committed().With(entry =>
            entry["readerLimits"] = new JsonObject { ["maxDecodedStreamLength"] = 536870912 }),
        ["a damaged document with its diagnostics and findings"] = () => Committed().With(entry =>
        {
            entry["expect"]!["clean"] = false;
            entry["expect"]!["requiredDiagnostics"] = new JsonArray("xref.rebuilt");
            entry["expect"]!["findings"] = new JsonArray("file.eof-missing");
        }),
        ["a document the library cannot meet yet"] = () => Committed().With(entry => entry["expect"]!["unsupported"] = "M02: why, and what will."),
        ["a document an issue will answer"] = () => Committed().With(entry => entry["expect"]!["unsupported"] = "#47: why, and what will."),
        ["a document skipped by the tests its reason concerns"] = () => Committed().With(entry =>
        {
            entry["expect"]!["unsupported"] = "#47: why, and what will.";
            entry["expect"]!["unsupportedTests"] = new JsonArray("Opening_does_not_read_the_content_of");
        }),
        ["a document with no page count to expect"] = () => Committed().With(entry => entry["expect"]!["pages"] = null),
        ["a document without a catalog"] = () => Committed().With(entry =>
        {
            entry["expect"]!["catalogRecoverable"] = false;
            entry["expect"]!["pages"] = null;
        }),
        ["an image derived from a scan"] = () => Derived().With(entry =>
        {
            entry["file"] = "documents/scan/a-scan.tif";
            entry["format"] = "tiff";
            entry["expect"] = Sample("tiff")["expect"]!.DeepClone();
        }),
        ["a page derived from an image"] = () => Derived().With(entry => entry["derivedFrom"]!["file"] = "documents/scan/a-scan.tif"),
        ["a file of another format the library cannot read yet"] = () => Sample("jp2").With(entry =>
        {
            entry["expect"]!["unsupported"] = "M07: slice 9 reads it.";
            entry["expect"]!["unsupportedTests"] = new JsonArray("Every_jpeg_2000_becomes_a_page_without_re_encoding");
        }),
        ["an image that states neither resolution nor orientation"] = () => Sample("png").With(entry =>
        {
            Frame(entry).Remove("resolution");
            Frame(entry).Remove("orientation");
        }),
        ["an image Pillow cannot read, and why"] = () => Sample("png").With(entry =>
            entry["expect"]!["image"] = new JsonObject { ["notRead"] = "UnidentifiedImageError: cannot identify image file" }),
        ["an orientation of 0, which some writers give"] = () => Sample("jpeg").With(entry => Frame(entry)["orientation"] = 0),
        ["a TIFF of two frames"] = () => Sample("tiff").With(AddFrame),
        ["an invoice KoSIT has no scenario for"] = () => Sample("xml").With(entry =>
        {
            entry["expect"]!["invoice"]!.AsObject().Remove("accepted");
            entry["expect"]!["invoice"]!["notJudged"] = "No scenario matches ZUGFeRD 1.";
        }),
        ["a derived document and its source"] = Derived,
        ["a derived document whose source is not in the corpus, which another script writes"] = () => Derived().With(entry =>
        {
            entry["builtBy"] = "build_word.ps1";
            entry.Remove("derivedFrom");
        }),
        ["pyHanko's revisions and signatures"] = Signed,
        ["a revision count the library takes otherwise, and why"] = () => Signed().With(entry =>
        {
            entry["expect"]!["revisionsDisagreement"] = new JsonObject { ["revisions"] = 1, ["reason"] = "A linearized pair." };
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["revision"] = 0, ["reason"] = "A linearized pair." };
        }),
        ["a level pyHanko cannot judge, and the library's"] = () => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!["modificationLevel"] = "SUSPICIOUS";
            entry["expect"]!["signatures"]![0]!["modificationNote"] = "There are unexplained xrefs in revision 2.";
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["modificationLevel"] = "ANNOTATIONS", ["reason"] = "A referee's limit." };
        }),
        ["a signature that closes no revision and whose changes the library does not analyze"] = () => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!["coverage"] = "UNCLEAR";
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject
            {
                ["closesNone"] = true,
                ["notAnalyzed"] = true,
                ["reason"] = "A malformed coverage.",
            };
        }),
        ["a linearized pair and a level pyHanko cannot judge on one signature"] = () => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject
            {
                ["revision"] = 0,
                ["modificationLevel"] = "ANNOTATIONS",
                ["reason"] = "A linearized pair; a referee's limit.",
            };
        }),
        ["a file pyHanko cannot read"] = () => Committed().With(entry =>
        {
            entry["expect"]!["revisionsNotCounted"] = "pyHanko cannot read the file: PdfReadError: startxref not found";
            entry["expect"]!["signaturesNotListed"] = "pyHanko cannot read the file: PdfReadError: startxref not found";
        }),
        ["a signature whose value is no dictionary"] = () => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(new JsonObject
            {
                ["field"] = "Signature1",
                ["kind"] = "approval",
                ["referee"] = "pyhanko",
                ["notEvaluated"] = "its /V is no dictionary: NullObject",
            })),
        ["a catalog pyHanko cannot read"] = () => Committed().With(entry =>
        {
            entry["expect"]!["revisions"] = 2;
            entry["expect"]!["signaturesNotListed"] = "pyHanko cannot read the catalog: PdfKeyNotAvailableError: Authentication failed";
        }),
        ["a certification with its permissions"] = () => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!["kind"] = "certification";
            entry["expect"]!["signatures"]![0]!["docMdp"] = 1;
            entry["expect"]!["signatures"]![0]!["fieldMdp"] = new JsonObject { ["action"] = "INCLUDE", ["fields"] = new JsonArray("Signature1") };
        }),
        ["a suspicious modification and pyHanko's message"] = () => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!["modificationLevel"] = "SUSPICIOUS";
            entry["expect"]!["signatures"]![0]!["modificationNote"] = "Update clobbers or reuses Reference(idnum=48, generation=0) in an unexpected way.";
        }),
        ["a signature pyHanko cannot read"] = () => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(new JsonObject
            {
                ["field"] = "Signature1",
                ["kind"] = "approval",
                ["referee"] = "pyhanko",
                ["revision"] = 0,
                ["notEvaluated"] = "pyHanko cannot read the signature: ValueError: …",
            })),
        ["usage rights, covered as the file's %%EOF markers say"] = () => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights())),
        ["usage rights with no byte range"] = () => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights().With(signature =>
            {
                signature.Remove("byteRange");
                signature.Remove("coverage");
                signature.Remove("modificationLevel");
                signature["notEvaluated"] = "no /ByteRange of integers: nothing to cover";
            }))),
    };

    /// <summary>
    /// Entries the schema must refuse, each one mistake away from a sound one, with the keyword that names the
    /// mistake.
    /// </summary>
    private static readonly Dictionary<string, (Func<JsonObject> Entry, string Keyword)> Refused = new()
    {
        // Keys nobody reads.
        ["an unknown key on an entry"] = (() => Committed().With(entry => entry["feature"] = new JsonArray("xref-table")), "additionalProperties"),
        ["an unknown expectation"] = (() => Committed().With(entry => entry["expect"]!["finding"] = new JsonArray()), "additionalProperties"),
        ["an unknown key in a source"] = (() => Remote().With(entry => entry["source"]!["hash"] = Hash), "additionalProperties"),
        ["an unknown key in an archive"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive["path"] = "a.pdf")), "additionalProperties"),
        ["an unknown reader limit"] = (() => Committed().With(entry =>
            entry["readerLimits"] = new JsonObject { ["maxObjectLenght"] = 99999999 }), "additionalProperties"),

        // Values the library does not know.
        ["a diagnostic code the reader does not have"] = (() => Committed().With(entry =>
            entry["expect"]!["requiredDiagnostics"] = new JsonArray("xref.rebuild")), "enum"),
        ["a finding no rule reports"] = (() => Committed().With(entry => entry["expect"]!["findings"] = new JsonArray("file.eof")), "enum"),
        ["a use case outside the categories"] = (() => Committed().With(entry => entry["useCase"] = "letter"), "enum"),
        ["an origin outside the four"] = (() => Committed().With(entry => entry["origin"] = "vendored"), "enum"),
        ["a script that builds nothing"] = (() => Committed().With(entry => entry["builtBy"] = "make_corpus.py"), "enum"),
        ["a conformance level that is not one"] = (() => Committed().With(entry => entry["expect"]!["claimsConformance"] = "PDF/A"), "pattern"),

        // Lists.
        ["a diagnostic code listed twice"] = (() => Committed().With(entry =>
            entry["expect"]!["requiredDiagnostics"] = new JsonArray("xref.rebuilt", "xref.rebuilt")), "uniqueItems"),
        ["a finding declared twice"] = (() => Committed().With(entry =>
            entry["expect"]!["findings"] = new JsonArray("file.eof-missing", "file.eof-missing")), "uniqueItems"),
        ["a feature listed twice"] = (() => Committed().With(entry => entry["features"] = new JsonArray("xref-table", "xref-table")), "uniqueItems"),
        ["no feature"] = (() => Committed().With(entry => entry["features"] = new JsonArray()), "minItems"),
        ["a feature with a space"] = (() => Committed().With(entry => entry["features"] = new JsonArray("xref table")), "pattern"),
        ["a feature with a no-break space"] = (() => Committed().With(entry => entry["features"] = new JsonArray("xref\u00a0table")), "pattern"),
        ["a feature ending in a line feed"] = (() => Committed().With(entry => entry["features"] = new JsonArray("xref-table\n")), "pattern"),

        // Plain values.
        ["an empty title"] = (() => Committed().With(entry => entry["title"] = ""), "minLength"),
        ["a negative page count"] = (() => Committed().With(entry => entry["expect"]!["pages"] = -1), "minimum"),
        ["catalogRecoverable set to true"] = (() => Committed().With(entry => entry["expect"]!["catalogRecoverable"] = true), "const"),
        ["a page count for a file without a catalog"] = (() => Committed().With(entry =>
            entry["expect"]!["catalogRecoverable"] = false), "type"),
        ["a conformance verdict without the claim it judges"] = (() => Committed().With(entry =>
            entry["expect"]!["conformanceValid"] = true), "dependentRequired"),
        ["a password without encryption"] = (() => Committed().With(entry => entry["expect"]!["password"] = "secret"), "dependentRequired"),
        ["an unsupported reason naming no milestone"] = (() => Committed().With(entry =>
            entry["expect"]!["unsupported"] = "the reader does not do this yet"), "pattern"),
        ["an unsupported reason naming a former debt row"] = (() => Committed().With(entry =>
            entry["expect"]!["unsupported"] = "T24: the debt table is now issues"), "pattern"),
        ["tests to skip without the reason"] = (() => Committed().With(entry =>
            entry["expect"]!["unsupportedTests"] = new JsonArray("Opening_does_not_read_the_content_of")), "dependentRequired"),
        ["an empty list of tests to skip"] = (() => Committed().With(entry =>
        {
            entry["expect"]!["unsupported"] = "#47: why, and what will.";
            entry["expect"]!["unsupportedTests"] = new JsonArray();
        }), "minItems"),
        ["a test to skip named twice"] = (() => Committed().With(entry =>
        {
            entry["expect"]!["unsupported"] = "#47: why, and what will.";
            entry["expect"]!["unsupportedTests"] = new JsonArray("Opening_does_not_read_the_content_of", "Opening_does_not_read_the_content_of");
        }), "uniqueItems"),
        ["a test to skip named by its class"] = (() => Committed().With(entry =>
        {
            entry["expect"]!["unsupported"] = "#47: why, and what will.";
            entry["expect"]!["unsupportedTests"] = new JsonArray("CorpusReadingTests.Opening_does_not_read_the_content_of");
        }), "pattern"),

        // Derivations.
        ["a derivation on a document that is not derived"] = (() => Derived().With(entry => entry["origin"] = "generated"), "const"),
        ["a derivation another script writes"] = (() => Derived().With(entry => entry["builtBy"] = "build_word.ps1"), "const"),
        ["a derived document without its source"] = (() => Derived().With(entry => entry.Remove("derivedFrom")), "required"),
        ["a derivation without its transformation"] = (() => Derived().With(entry =>
            entry["derivedFrom"]!.AsObject().Remove("transformation")), "required"),
        ["a transformation that names no function"] = (() => Derived().With(entry =>
            entry["derivedFrom"]!["transformation"] = "cut the tail"), "pattern"),
        ["a derivation from a remote document"] = (() => Derived().With(entry =>
            entry["derivedFrom"]!["file"] = "remote/somewhere/a-document.pdf"), "pattern"),
        ["an unknown key in a derivation"] = (() => Derived().With(entry => entry["derivedFrom"]!["by"] = "hand"), "additionalProperties"),

        // pyHanko's revisions and signatures.
        ["no revision"] = (() => Signed().With(entry => entry["expect"]!["revisions"] = 0), "minimum"),
        ["a revision count beside the reason there is none"] = (() => Signed().With(entry =>
            entry["expect"]!["revisionsNotCounted"] = "pyHanko cannot read the file."), "not"),
        ["signatures of a file pyHanko cannot read"] = (() => Signed().With(entry =>
        {
            entry["expect"]!.AsObject().Remove("revisions");
            entry["expect"]!["revisionsNotCounted"] = "pyHanko cannot read the file.";
        }), "required"),
        ["a file pyHanko cannot read, and no word on its signatures"] = (() => Committed().With(entry =>
            entry["expect"]!["revisionsNotCounted"] = "pyHanko cannot read the file."), "required"),
        ["signatures beside the reason they are not listed"] = (() => Signed().With(entry =>
            entry["expect"]!["signaturesNotListed"] = "pyHanko cannot read the catalog."), "not"),
        ["a revision disagreement without pyHanko's count"] = (() => Committed().With(entry =>
            entry["expect"]!["revisionsDisagreement"] = new JsonObject { ["revisions"] = 1, ["reason"] = "A linearized pair." }), "dependentRequired"),
        ["a revision disagreement without its reason"] = (() => Signed().With(entry =>
            entry["expect"]!["revisionsDisagreement"] = new JsonObject { ["revisions"] = 1 }), "required"),
        ["an empty list of signatures"] = (() => Signed().With(entry => entry["expect"]!["signatures"] = new JsonArray()), "minItems"),
        ["an unknown key in a signature"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!["valid"] = true), "additionalProperties"),
        ["a signature without its kind"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!.AsObject().Remove("kind")), "required"),
        ["a kind outside the four"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!["kind"] = "seal"), "enum"),
        ["a coverage pyHanko does not name"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!["coverage"] = "WHOLE_FILE"), "enum"),
        ["a modification level pyHanko does not name"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["modificationLevel"] = "FORM_FILL"), "enum"),
        ["a DocMDP permission of 4"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!["docMdp"] = 4), "enum"),
        ["a field lock without its action"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["fieldMdp"] = new JsonObject { ["fields"] = new JsonArray("Signature1") }), "required"),
        ["an approval signature without its field"] = (() => Signed().With(entry => entry["expect"]!["signatures"]![0]!["field"] = null), "type"),
        ["an evaluated signature without its revision"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!.AsObject().Remove("revision")), "required"),
        ["an approval signature judged by the file's markers"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["referee"] = "eof-positions"), "const"),
        ["usage rights in a field"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights().With(signature => signature["field"] = "UR3"))), "type"),
        ["usage rights judged by pyHanko"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights().With(signature => signature["referee"] = "pyhanko"))), "const"),
        ["usage rights without their /Perms key"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights().With(signature => signature.Remove("permsKey")))), "required"),
        ["a coverage beside the reason there is none"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["notEvaluated"] = "pyHanko cannot read the signature."), "oneOf"),
        ["neither a coverage nor the reason there is none"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!.AsObject().Remove("coverage")), "oneOf"),
        ["a coverage with neither a modification level nor the reason there is none"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!.AsObject().Remove("modificationLevel")), "oneOf"),
        ["a modification level beside the reason there is none"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["notAnalyzed"] = "pyHanko's difference analysis fails."), "not"),
        ["a modification note on a level that is not suspicious"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["modificationNote"] = "Something."), "const"),
        ["a modification note without a level"] = (() => Signed().With(entry =>
        {
            entry["expect"]!["signatures"]![0]!.AsObject().Remove("modificationLevel");
            entry["expect"]!["signatures"]![0]!["notAnalyzed"] = "pyHanko's difference analysis fails.";
            entry["expect"]!["signatures"]![0]!["modificationNote"] = "Something.";
        }), "dependentRequired"),
        ["permissions of a signature pyHanko cannot read"] = (() => Signed().With(entry =>
        {
            var signature = entry["expect"]!["signatures"]![0]!.AsObject();
            signature.Remove("coverage");
            signature.Remove("modificationLevel");
            signature["notEvaluated"] = "pyHanko cannot read the signature.";
            signature["docMdp"] = 2;
        }), "not"),
        ["a signature disagreement without pyHanko's revision"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"] = new JsonArray(UsageRights().With(signature =>
                signature["disagreement"] = new JsonObject { ["revision"] = 0, ["reason"] = "A linearized pair." }))), "required"),
        ["a signature disagreement on the level without pyHanko's level"] = (() => Signed().With(entry =>
        {
            var signature = entry["expect"]!["signatures"]![0]!.AsObject();
            signature.Remove("modificationLevel");
            signature["notAnalyzed"] = "pyHanko's difference analysis fails.";
            signature["disagreement"] = new JsonObject { ["modificationLevel"] = "ANNOTATIONS", ["reason"] = "A referee's limit." };
        }), "required"),
        ["a revision beside no revision"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["revision"] = 0, ["closesNone"] = true, ["reason"] = "Both." }), "not"),
        ["a level beside no level"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["modificationLevel"] = "OTHER", ["notAnalyzed"] = true, ["reason"] = "Both." }), "not"),
        ["no revision said false"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["closesNone"] = false, ["reason"] = "False." }), "const"),
        ["a signature disagreement that names nothing"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["reason"] = "A reason for nothing." }), "minProperties"),
        ["a signature disagreement on a level pyHanko does not name"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["modificationLevel"] = "SUSPICIOUS", ["reason"] = "Not a level." }), "enum"),
        ["a signature disagreement without its reason"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["disagreement"] = new JsonObject { ["revision"] = 0 }), "required"),
        ["a byte range holding a real"] = (() => Signed().With(entry =>
            entry["expect"]!["signatures"]![0]!["byteRange"] = new JsonArray(0, 10.5, 20, 30)), "type"),

        // Reader limits.
        ["a reader limit that does not raise its default"] = (() => Committed().With(entry =>
            entry["readerLimits"] = new JsonObject { ["maxObjectLength"] = 16777216 }), "exclusiveMinimum"),
        ["no reader limit in readerLimits"] = (() => Committed().With(entry => entry["readerLimits"] = new JsonObject()), "minProperties"),
        ["a raised reader limit beside a skip"] = (() => Committed().With(entry =>
        {
            entry["readerLimits"] = new JsonObject { ["maxDecodedStreamLength"] = 536870912 };
            entry["expect"]!["unsupported"] = "M23: read it whole.";
        }), "not"),

        // Paths.
        ["a file outside the corpus folders"] = (() => Committed().With(entry => entry["file"] = "elsewhere/document.pdf"), "pattern"),
        ["a corpus file that is not a PDF"] = (() => Committed().With(entry => entry["file"] = "documents/invoice/an-invoice.txt"), "pattern"),
        ["a corpus path in capitals"] = (() => Committed().With(entry => entry["file"] = "documents/Invoice/An-Invoice.PDF"), "pattern"),
        ["a private file that is not a PDF"] = (() => Committed().With(entry => entry["file"] = "private/contracts/a-contract.docx"), "pattern"),
        ["a path through a dot segment"] = (() => Committed().With(entry => entry["file"] = "documents/../remote/x/a.pdf"), "not"),
        ["a path with an empty segment"] = (() => Committed().With(entry => entry["file"] = "documents//an-invoice.pdf"), "not"),
        ["a private path climbing out"] = (() => Committed().With(entry => entry["file"] = "private/../../elsewhere.pdf"), "not"),

        // Formats.
        ["a format the manifest does not know"] = (() => Sample("png").With(entry => entry["format"] = "gif"), "enum"),
        ["a PDF under the format of an image"] = (() => Sample("png").With(entry => entry["file"] = "documents/scan/a-file.pdf"), "pattern"),
        ["an image under no format"] = (() => Committed().With(entry => entry["file"] = "documents/scan/a-file.png"), "pattern"),
        ["a reader limit on a file that is not a PDF"] = (() => Sample("png").With(entry =>
            entry["readerLimits"] = new JsonObject { ["maxDecodedStreamLength"] = 536870912 }), "not"),
        ["an image of no frame"] = (() => Sample("tiff").With(entry => entry["expect"]!["image"]!["frames"] = new JsonArray()), "minItems"),
        ["a second image in a format that holds one"] = (() => Sample("jpeg").With(AddFrame), "maxItems"),
        ["an image neither read nor said unreadable"] = (() => Sample("png").With(entry => entry["expect"]!["image"] = new JsonObject()), "oneOf"),
        ["an image read and said unreadable"] = (() => Sample("png").With(entry => entry["expect"]!["image"]!["notRead"] = "An error."), "oneOf"),
        ["a file that is an extension alone"] = (() => Sample("png").With(entry => entry["file"] = "documents/scan/.png"), "pattern"),
        ["a remote PDF that is an extension alone"] = (() => Remote().With(entry => entry["file"] = "remote/somewhere/.pdf"), "pattern"),
        ["an image without its height"] = (() => Sample("png").With(entry => Frame(entry).Remove("height")), "required"),
        ["an image of no width"] = (() => Sample("png").With(entry => Frame(entry)["width"] = 0), "minimum"),
        ["an orientation of 9"] = (() => Sample("jpeg").With(entry => Frame(entry)["orientation"] = 9), "maximum"),
        ["a resolution of zero"] = (() => Sample("jpeg").With(entry => Frame(entry)["resolution"] = new JsonArray(0, 72)), "exclusiveMinimum"),
        ["a resolution on one axis"] = (() => Sample("jpeg").With(entry => Frame(entry)["resolution"] = new JsonArray(72)), "minItems"),
        ["an unknown key on a frame"] = (() => Sample("jpeg").With(entry => Frame(entry)["dpi"] = 72), "additionalProperties"),
        ["an invoice in another syntax"] = (() => Sample("xml").With(entry => entry["expect"]!["invoice"]!["syntax"] = "edifact"), "enum"),
        ["an invoice with neither a verdict nor the reason there is none"] = (() => Sample("xml").With(entry =>
            entry["expect"]!["invoice"]!.AsObject().Remove("accepted")), "oneOf"),
        ["an invoice with a verdict beside the reason there is none"] = (() => Sample("xml").With(entry =>
            entry["expect"]!["invoice"]!["notJudged"] = "No scenario matches."), "oneOf"),
        ["an exchanged field without its value"] = (() => Sample("fdf").With(entry =>
            entry["expect"]!["exchange"]!["fields"]![0]!.AsObject().Remove("value")), "required"),
        ["a message without its attachments, none included"] = (() => Sample("eml").With(entry =>
            entry["expect"]!["message"]!.AsObject().Remove("attachments")), "required"),
        ["an attachment whose SHA-256 is in capitals"] = (() => Sample("eml").With(entry =>
            entry["expect"]!["message"]!["attachments"]![0]!["sha256"] = Hash.ToUpperInvariant()), "pattern"),
        ["a heading at level 0"] = (() => Sample("docx").With(entry => entry["expect"]!["docx"]!["headings"]![0]!["level"] = 0), "minimum"),
        ["a Word PDF that is not a PDF"] = (() => Sample("docx").With(entry =>
            entry["expect"]!["docx"]!["wordPdf"] = "documents/report/a-report.docx"), "pattern"),
        ["a Word PDF through a dot segment"] = (() => Sample("docx").With(entry =>
            entry["expect"]!["docx"]!["wordPdf"] = "documents/../a-report.pdf"), "not"),

        // Remote documents.
        ["a remote document without a source"] = (() => Remote().With(entry => entry.Remove("source")), "required"),
        ["a remote document without its size"] = (() => Remote().With(entry => entry["source"]!.AsObject().Remove("bytes")), "required"),
        ["a remote document outside remote/"] = (() => Remote().With(entry => entry["file"] = "vendor/somewhere/document.pdf"), "pattern"),
        ["a remote document not under remote/ and its source"] = (() => Remote().With(entry => entry["file"] = "remote/document.pdf"), "pattern"),
        ["a remote name with two dots in a row"] = (() => Remote().With(entry => entry["file"] = "remote/somewhere/a..b.pdf"), "not"),
        ["a committed document in remote/"] = (() => Committed().With(entry => entry["file"] = "remote/somewhere/document.pdf"), "not"),
        ["a remote URL with a member named after it"] = (() => Remote().With(entry =>
            entry["source"]!["url"] = "https://example.org/archive.zip (member document.pdf)"), "pattern"),

        // The project's copies.
        ["a copy without its publisher"] = (() => Copied().With(entry => entry["source"]!.AsObject().Remove("publisher")), "dependentRequired"),
        ["a publisher without a copy"] = (() => Copied().With(entry => entry["source"]!.AsObject().Remove("copy")), "dependentRequired"),
        ["a copy served from elsewhere"] = (() => Copied().With(entry => entry["source"]!["url"] = "https://example.org/a-document.pdf"), "pattern"),
        ["a copy served from a branch rather than a commit"] = (() => Copied().With(entry =>
            entry["source"]!["url"] = "https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf.Corpus/main/somewhere/a-document.pdf"), "pattern"),
        ["a copy without its review date"] = (() => Copied().With(entry => entry["source"]!["copy"]!.AsObject().Remove("reviewed")), "required"),
        ["a copy review dated in another format"] = (() => Copied().With(entry => entry["source"]!["copy"]!["reviewed"] = "27/10/2026"), "pattern"),
        ["a copy without its terms"] = (() => Copied().With(entry => entry["source"]!["copy"]!["terms"] = ""), "minLength"),
        ["a copy review with an unknown key"] = (() => Copied().With(entry => entry["source"]!["copy"]!["by"] = "someone"), "additionalProperties"),

        // Sources.
        ["a source without its retrieval date"] = (() => Committed().With(entry =>
            entry["source"] = Source("https://example.org/a.pdf", bytes: null).With(source => source.Remove("retrieved"))), "required"),
        ["a source that is not a web address"] = (() => Committed().With(entry =>
            entry["source"] = Source("ftp://example.org/a.pdf", bytes: null)), "pattern"),
        ["a SHA-256 in capitals"] = (() => Remote().With(entry => entry["source"]!["sha256"] = Hash.ToUpperInvariant()), "pattern"),
        ["a SHA-256 ending in a line feed"] = (() => Remote().With(entry => entry["source"]!["sha256"] = Hash + "\n"), "pattern"),
        ["a SHA-256 given as a number"] = (() => Remote().With(entry => entry["source"]!["sha256"] = 5), "type"),
        ["a retrieval date in another format"] = (() => Remote().With(entry => entry["source"]!["retrieved"] = "26/09/2026"), "pattern"),

        // Archives.
        ["an archive without its SHA-256"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive.Remove("sha256"))), "required"),
        ["an archive without its size"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive.Remove("bytes"))), "required"),
        ["an archive without its member"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive.Remove("member"))), "required"),
        ["an archive SHA-256 in capitals"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive["sha256"] = Hash.ToUpperInvariant())), "pattern"),
        ["an archive of no bytes"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a.pdf").With(archive => archive["bytes"] = 0)), "minimum"),
        ["an archive member that climbs out"] = (() => Remote().With(entry => entry["source"]!["archive"] = Archive("../escape.pdf")), "pattern"),
        ["an archive member that climbs out further in"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a/../../escape.pdf")), "pattern"),
        ["an archive member given as an absolute path"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("/etc/document.pdf")), "pattern"),
        ["an archive member with an empty segment"] = (() => Remote().With(entry => entry["source"]!["archive"] = Archive("a//b.pdf")), "pattern"),
        ["an archive member through a dot segment"] = (() => Remote().With(entry => entry["source"]!["archive"] = Archive("./a.pdf")), "pattern"),
        ["an archive member with a backslash"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("..\\escape.pdf")), "pattern"),
        ["an archive member with a control character"] = (() => Remote().With(entry =>
            entry["source"]!["archive"] = Archive("a\u0001b.pdf")), "pattern"),
    };

    /// <summary>Whole manifests the schema must refuse, with the keyword that names the mistake.</summary>
    private static readonly Dictionary<string, (string Json, string Keyword)> RefusedWholes = new()
    {
        ["an unknown top-level key"] = ("""{"$schema":"./manifest.schema.json","document":[],"documents":[]}""", "additionalProperties"),
        ["no documents"] = ("""{"$schema":"./manifest.schema.json","producers":{}}""", "required"),
        ["a producer version that is not text"] = ("""{"producers":{"qpdf":12},"documents":[]}""", "type"),
    };

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static JsonObject Committed() => new()
    {
        ["file"] = "documents/invoice/an-invoice.pdf",
        ["title"] = "An invoice",
        ["useCase"] = "invoice",
        ["producer"] = "A producer 1.0",
        ["origin"] = "generated",
        ["license"] = "MIT (our own source)",
        ["features"] = new JsonArray("xref-table"),
        ["expect"] = new JsonObject
        {
            ["pages"] = 1,
            ["clean"] = true,
            ["indexRebuilt"] = false,
            ["requiredDiagnostics"] = new JsonArray(),
            ["refereeCheckSucceeds"] = true,
        },
    };

    /// <summary>A sound committed entry of <paramref name="format"/>, its own expectation block in <c>expect</c>.</summary>
    private static JsonObject Sample(string format)
    {
        if (format == Corpus.Pdf)
        {
            return Committed();
        }

        var (block, value) = format switch
        {
            "jpeg" or "png" or "tiff" or "jp2" => ("image", """
                {"frames":[{"width":640,"height":480,"mode":"RGB","resolution":[299.9994,300],"orientation":6}]}
                """),
            "xml" => ("invoice", """{"syntax":"cii","profile":"urn:cen.eu:en16931:2017","accepted":true}"""),
            "fdf" or "xfdf" => ("exchange", """
                {"fields":[{"name":"nom","value":"Dupont"},{"name":"options","value":["a","b"]},{"name":"date","value":null}]}
                """),
            "eml" or "msg" => ("message", $$"""
                {"headers":{"Subject":"Pièces"},"bodyContains":["Bonjour"],
                 "attachments":[{"name":"piece-1.pdf","sha256":"{{Hash}}"},{"name":null,"sha256":"{{Hash}}"}]}
                """),
            "docx" => ("docx", """
                {"headings":[{"level":1,"text":"Rapport"}],"tables":[{"rows":4,"columns":3}],"wordPdf":"documents/report/a-report.pdf"}
                """),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "A format of the manifest needs a sample here."),
        };

        return Committed().With(entry =>
        {
            entry["file"] = $"documents/scan/a-file{Corpus.Extensions[format][0]}";
            entry["format"] = format;
            entry["expect"] = new JsonObject { [block] = JsonNode.Parse(value) };
        });
    }

    private static void AddFrame(JsonObject entry) => entry["expect"]!["image"]!["frames"]!.AsArray().Add(Frame(entry).DeepClone());

    private static JsonObject Frame(JsonObject entry) => entry["expect"]!["image"]!["frames"]![0]!.AsObject();

    /// <summary><paramref name="sample"/> as a remote entry whose file is <paramref name="file"/>.</summary>
    private static JsonObject AsRemote(JsonObject sample, string file) => sample.With(entry =>
    {
        entry["file"] = file;
        entry["origin"] = "remote";
        entry["license"] = "Usable, not redistributable";
        entry["source"] = Source("https://example.org/a-file", bytes: 1024);
    });

    private static JsonObject Derived() => Committed().With(entry =>
    {
        entry["file"] = "documents/damaged/an-invoice-truncated.pdf";
        entry["builtBy"] = "build_corpus.py";
        entry["origin"] = "derived";
        entry["license"] = "MIT (derived from our own document)";
        entry["derivedFrom"] = new JsonObject { ["file"] = "documents/invoice/an-invoice.pdf", ["transformation"] = "damage_truncate" };
    });

    private static JsonObject Signed() => Committed().With(entry =>
    {
        entry["expect"]!["revisions"] = 2;
        entry["expect"]!["signatures"] = new JsonArray(new JsonObject
        {
            ["field"] = "Signature1",
            ["kind"] = "approval",
            ["referee"] = "pyhanko",
            ["revision"] = 1,
            ["byteRange"] = new JsonArray(0, 100, 200, 50),
            ["coverage"] = "ENTIRE_FILE",
            ["modificationLevel"] = "NONE",
        });
    });

    private static JsonObject UsageRights() => new()
    {
        ["field"] = null,
        ["kind"] = "usage-rights",
        ["permsKey"] = "UR3",
        ["referee"] = "eof-positions",
        ["byteRange"] = new JsonArray(0, 100, 200, 50),
        ["coverage"] = "ENTIRE_FILE",
        ["modificationLevel"] = "NONE",
    };

    private static JsonObject Remote() => Committed().With(entry =>
    {
        entry["file"] = "remote/somewhere/a-document.pdf";
        entry["origin"] = "remote";
        entry["license"] = "Usable, not redistributable";
        entry["source"] = Source("https://example.org/a-document.pdf", bytes: 1024);
    });

    private static JsonObject Copied() => Remote().With(entry =>
    {
        entry["license"] = "CC BY-SA 4.0: ShareAlike would reach every derivative the corpus makes";
        entry["source"]!["publisher"] = entry["source"]!["url"]!.GetValue<string>();
        entry["source"]!["url"] =
            "https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf.Corpus/0123456789abcdef0123456789abcdef01234567/somewhere/a-document.pdf";
        entry["source"]!["copy"] = new JsonObject { ["reviewed"] = "2026-10-27", ["terms"] = "Stated for this file in the set's REUSE.toml." };
    });

    private static JsonObject Source(string url, int? bytes)
    {
        var source = new JsonObject { ["url"] = url, ["sha256"] = Hash, ["retrieved"] = "2026-09-26" };

        if (bytes is { } size)
        {
            source["bytes"] = size;
        }

        return source;
    }

    private static JsonObject Archive(string member) => new() { ["sha256"] = Hash, ["bytes"] = 613888, ["member"] = member };

    private static string Manifest(JsonObject entry) =>
        new JsonObject { ["$schema"] = "./manifest.schema.json", ["documents"] = new JsonArray(entry) }.ToJsonString();

    /// <summary>
    /// What the schema finds wrong with a manifest, one line per failed keyword and instance location: only the failures
    /// that make it invalid.
    /// </summary>
    /// <remarks>
    /// The evaluation also reports a failed <c>if</c>, a subschema a <c>not</c> wants to fail, and a branch of an
    /// <c>anyOf</c> or <c>oneOf</c> that holds anyway: none of those refuses anything, and a case that matched one of them
    /// would pass whatever rule refused its entry (#710). So the walk goes down only through the subschemas that refuse
    /// (<see cref="Refuses"/>), and the keywords that only gather their subschemas' failures are left out.
    /// </remarks>
    private static List<string> Problems(string manifest)
    {
        using var document = JsonDocument.Parse(manifest);
        var results = Schema.Value.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Hierarchical });
        var problems = new List<string>();
        if (!results.IsValid)
        {
            Collect(results, problems);
        }

        return problems;
    }

    private static void Collect(EvaluationResults node, List<string> problems)
    {
        // A keyword that only gathers its subschemas' failures adds nothing they do not say, nor does a false schema's
        // empty one under additionalProperties.
        foreach (var error in node.Errors ?? new Dictionary<string, string>())
        {
            if (error.Key is not ("" or "properties" or "items" or "allOf" or "then" or "else" or "$ref"))
            {
                problems.Add($"{node.InstanceLocation}: {error.Key}: {error.Value}");
            }
        }

        foreach (var child in node.Details ?? [])
        {
            if (Refuses(child, node))
            {
                Collect(child, problems);
            }
        }
    }

    /// <summary>
    /// Whether a failing subschema refuses anything: not an <c>if</c>, not what a <c>not</c> wants to fail, and a branch of
    /// an <c>anyOf</c> or a <c>oneOf</c> only where that keyword itself fails.
    /// </summary>
    private static bool Refuses(EvaluationResults child, EvaluationResults parent)
    {
        var path = child.EvaluationPath.ToString().Split('/');
        var keyword = path[^1];
        if (child.IsValid || keyword is "if" or "not")
        {
            return false;
        }

        var combinator = path.Length > 1 && int.TryParse(keyword, CultureInfo.InvariantCulture, out _) ? path[^2] : null;
        return combinator is not ("anyOf" or "oneOf") || (parent.Errors?.ContainsKey(combinator) ?? false);
    }

    private static JsonObject Definition(string name) => SchemaDocument.Value["$defs"]![name]!.AsObject();

    private static List<string> Properties(string definition) =>
        [.. Definition(definition)["properties"]!.AsObject().Select(property => property.Key)];

    /// <summary>The manifest keys a model type reads: its public properties, camel-cased as the loader reads them.</summary>
    private static List<string> ModelProperties(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))];

    private static List<string> Enumeration(JsonNode array) =>
        [.. array["items"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>())];

    /// <summary>A test method of the integration suite: <c>[Fact]</c> or <c>[Theory]</c>, then its other attributes, then its name.</summary>
    [GeneratedRegex(@"\[(?:Fact|Theory)\b[^\]]*\]\s*(?:\[[^\]]*\]\s*)*public\s+(?:async\s+Task|void)\s+([A-Za-z0-9_]+)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex RefereeTest();
}

/// <summary>Small edits on a manifest entry, so that each case reads as the one mistake it makes.</summary>
internal static class ManifestEntryEdits
{
    public static JsonObject With(this JsonObject entry, Action<JsonObject> edit)
    {
        edit(entry);
        return entry;
    }
}
