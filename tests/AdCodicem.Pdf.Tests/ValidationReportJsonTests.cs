using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The report's serialized form (M02's sixth slice): the JSON <c>PdfValidationReport.WriteJson</c> writes, against its
/// schema, <c>docs/website/static/schemas/validation-report-1.json</c>, and byte for byte where it must be stable.
/// </summary>
public class ValidationReportJsonTests
{
    /// <summary>The schema, built once: the schema registry refuses a second registration of its URI.</summary>
    internal static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(SchemaPath)));

    private static string SchemaPath => Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "validation-report-1.json");

    public static TheoryData<string> AllDocuments
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.Paths)
            {
                data.Add(path);
            }

            return data;
        }
    }

    [Fact]
    public void A_report_is_written_as_its_schema_describes_byte_for_byte()
    {
        var file = PdfTemplate.SoundWith("/Resources << >>", "/Resources << /XObject << /Im0 9 0 R >> >>");

        Json(Validate(file)).Should().Be(
            """
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json",
              "profile": {
                "name": "structural",
                "version": 1
              },
              "counts": {
                "errors": 0,
                "warnings": 1,
                "information": 0,
                "suppressed": 0
              },
              "rules": [
                "object.reference-missing"
              ],
              "skippedRules": [],
              "findings": [
                {
                  "ruleId": "object.reference-missing",
                  "severity": "warning",
                  "location": {
                    "object": {
                      "number": 3,
                      "generation": 0
                    },
                    "pageIndex": 0
                  },
                  "message": "Object 3 refers to object 9 0 under /Resources/XObject/Im0, which the file lacks: the reference reads as null.",
                  "remedy": "Remove the reference, or add the object it names."
                }
              ]
            }
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_rules_skipped_and_those_counted_past_the_capacity_are_written()
    {
        // A finding the report has no room for, the content rules left out: it is counted, and its rule named.
        var file = PdfTemplate.SoundWith("/Resources << >>", "/Resources << /XObject << /Im0 9 0 R >> >>");
        using var document = new PdfReader().Open(file);
        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = 0, IncludeContentRules = false }).Validate(document);

        using var json = JsonDocument.Parse(Json(report));
        var root = json.RootElement;

        root.GetProperty("counts").GetProperty("suppressed").GetInt32().Should().Be(report.SuppressedCount).And.BePositive();
        root.GetProperty("findings").GetArrayLength().Should().Be(0);
        root.GetProperty("rules").EnumerateArray().Select(rule => rule.GetString()).Should().Equal(PdfValidationRuleIds.ObjectReferenceMissing);
        root.GetProperty("skippedRules").EnumerateArray().Select(rule => rule.GetString()).Should().Equal(ValidationProfile.Structural.ContentRuleIds.Select(id => id.Value));
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void Every_corpus_report_follows_the_schema_and_is_the_same_bytes_each_time(string file)
    {
        var entry = Corpus.Get(file);
        var first = Json(Validate(entry));
        var second = Json(Validate(entry));

        second.Should().Be(first, $"{entry.Name} is validated twice from scratch");
        first.Should().NotContain("\r", "lines end with a line feed whatever the platform");

        using var json = JsonDocument.Parse(first);
        var results = Schema.Value.Evaluate(json.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        results.IsValid.Should().BeTrue(string.Join("; ", (results.Details ?? []).Where(detail => detail.Errors is not null).SelectMany(detail => detail.Errors!.Select(error => $"{detail.InstanceLocation}: {error.Value}"))));
    }

    [Fact]
    public void An_apostrophe_in_a_message_is_written_as_one()
    {
        // A content stream whose Flate checksum disagrees with its data: "A Flate stream's checksum disagrees...".
        using var zlib = new MemoryStream();

        using (var deflate = new System.IO.Compression.ZLibStream(zlib, System.IO.Compression.CompressionLevel.Optimal))
        {
            deflate.Write("BT ET"u8);
        }

        var data = zlib.ToArray();
        data[^1] ^= 0xFF;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> /Contents 4 0 R >>"),
            [4] = file.Object(4, "<< /Filter /FlateDecode /Length " + data.Length + " >>\nstream\n" + Encoding.Latin1.GetString(data) + "\nendstream"),
        };
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var report = Validate(file.Bytes);

        report.Findings.Should().Contain(finding => finding.Message.Contains('\''));
        Json(report).Should().Contain("'").And.NotContain("\\u0027");
    }

    [Fact]
    public void A_writer_of_the_callers_own_writes_with_its_options_and_is_left_open()
    {
        var report = Validate(PdfTemplate.Build(PdfTemplate.Sound));
        using var buffer = new MemoryStream();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            report.WriteJson(writer);
            writer.BytesCommitted.Should().BePositive("the report flushes the writer it is given");
        }

        Encoding.UTF8.GetString(buffer.ToArray()).Should().StartWith("{\"$schema\":\"https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json\",\"profile\":");
        buffer.CanWrite.Should().BeTrue();
    }

    [Fact]
    public void Writing_to_nothing_is_refused()
    {
        var report = Validate(PdfTemplate.Build(PdfTemplate.Sound));

        FluentActions.Invoking(() => report.WriteJson((Stream)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => report.WriteJson((Utf8JsonWriter)null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_schema_admits_every_rule_identifier_and_names_the_uri_the_report_writes()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(SchemaPath));
        var pattern = new System.Text.RegularExpressions.Regex(schema.RootElement.GetProperty("$defs").GetProperty("ruleId").GetProperty("pattern").GetString()!);

        ValidationProfile.Structural.RuleIds.Should().OnlyContain(id => pattern.IsMatch(id.Value));
        MetaSchemas.Draft202012.Evaluate(schema.RootElement).IsValid.Should().BeTrue("the schema is a draft 2020-12 schema");
        schema.RootElement.GetProperty("$id").GetString().Should().Be(ValidationReportJson.SchemaUri);
    }

    private static string Json(PdfValidationReport report)
    {
        using var buffer = new MemoryStream();
        report.WriteJson(buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static PdfValidationReport Validate(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return new PdfValidator().Validate(document);
    }

    private static PdfValidationReport Validate(CorpusDocument entry)
    {
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(entry.File));
        return new PdfValidator().Validate(document);
    }
}
