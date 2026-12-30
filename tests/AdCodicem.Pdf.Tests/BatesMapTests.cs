using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Documents;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The numbers a set of documents was given (M09, slice 8), as a value and as the JSON <c>docs/website/static/schemas/bates-map-1.json</c>
/// describes.
/// </summary>
public sealed class BatesMapTests
{
    /// <summary>The schema, built once: the schema registry refuses a second registration of its URI.</summary>
    private static readonly Lazy<JsonSchema> Schema =
        new(() => JsonSchema.FromText(File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "bates-map-1.json"))));

    private static readonly PdfBatesRange Range = new(PdfBatesNumber.Create(12), 3, "ABC", 6, "-é");

    private static readonly PdfBatesMap Map = new(
    [
        new PdfBatesMapEntry("dépôt.pdf", Range),
        new PdfBatesMapEntry("empty.pdf", new PdfBatesRange(Range.Next, 0, "ABC", 6, "-é")),
        new PdfBatesMapEntry("last.pdf", new PdfBatesRange(PdfBatesNumber.Create(long.MaxValue - 1), 1, "", 19, "")),
    ]);

    [Fact]
    public void A_range_says_its_last_number_and_the_next()
    {
        Range.Last!.Value.Value.Should().Be(14);
        Range.Next.Value.Should().Be(15);
        Range.TextOf(PdfBatesNumber.Create(1_234_567)).Should().Be("ABC1234567-é");
        FluentActions.Invoking(() => Range.TextOf(default(PdfBatesNumber?).GetValueOrDefault())).Should().Throw<ArgumentException>().WithMessage("The value is no Bates number.*").WithParameterName("number");
        Range.ToString().Should().Be("ABC000012-é-ABC000014-é");
    }

    [Fact]
    public void A_range_no_numbering_gives_is_refused()
    {
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, -1, "", 1, "")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("count");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.Create(long.MaxValue), 1, "", 1, "")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("count");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, null!, 1, "")).Should().Throw<ArgumentNullException>().WithParameterName("prefix");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, "", 1, null!)).Should().Throw<ArgumentNullException>().WithParameterName("suffix");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, "a\n", 1, "")).Should().Throw<ArgumentException>().WithParameterName("prefix").WithMessage("*U+000A*");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, "", 1, "\ud800")).Should().Throw<ArgumentException>().WithParameterName("suffix").WithMessage("*surrogate*");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, "", 0, "")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("digits");
        FluentActions.Invoking(() => new PdfBatesRange(PdfBatesNumber.First, 1, "", 20, "")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("digits");
#pragma warning disable VO0010 // The default no code should make, which a caller can.
        FluentActions.Invoking(() => new PdfBatesRange(default, 0, "", 1, "")).Should().Throw<ArgumentException>().WithParameterName("first");
#pragma warning restore VO0010
    }

    [Fact]
    public void A_map_holds_what_it_was_given()
    {
        var entries = new List<PdfBatesMapEntry> { new("a", Range) };
        var map = new PdfBatesMap(entries);
        entries.Clear();
        map.Entries.Should().ContainSingle().Which.Name.Should().Be("a");
        FluentActions.Invoking(() => new PdfBatesMap(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfBatesMap([null!])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfBatesMapEntry(" ", Range)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfBatesMapEntry("a\ud800", Range)).Should().Throw<ArgumentException>().WithMessage("*surrogate*");
        FluentActions.Invoking(() => new PdfBatesMapEntry("a", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => map.WriteJson(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Maps_are_compared_by_what_they_hold()
    {
        var same = new PdfBatesMap([.. Map.Entries]);
        same.Should().Be(Map);
        same.GetHashCode().Should().Be(Map.GetHashCode());
        same.Equals((object)Map).Should().BeTrue();
        same.Equals((object)"map").Should().BeFalse();
        same.Equals(null).Should().BeFalse();
        same.Should().NotBe(new PdfBatesMap(Map.Entries.Take(2)));
        same.Should().NotBe(new PdfBatesMap(Map.Entries.Reverse()));
    }

    [Fact]
    public void A_map_is_written_as_its_schema_describes_and_read_back()
    {
        new PdfBatesMap([Map.Entries[0]]).ToJson().Should().Be("""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/bates-map-1.json",
              "version": 1,
              "documents": [
                {
                  "name": "dépôt.pdf",
                  "first": 12,
                  "last": 14,
                  "count": 3,
                  "next": 15,
                  "prefix": "ABC",
                  "digits": 6,
                  "suffix": "-é"
                }
              ]
            }
            """.ReplaceLineEndings("\n"));

        var json = Encoding.UTF8.GetBytes(Map.ToJson());
        using var document = JsonDocument.Parse(json);
        Schema.Value.Evaluate(document.RootElement).IsValid.Should().BeTrue();
        PdfBatesMap.FromJson(json).Should().Be(Map);
        PdfBatesMap.FromJson([.. Encoding.UTF8.Preamble, .. json]).Should().Be(Map);
        PdfBatesMap.FromJson("""{"version":1,"documents":[],"more":{}}"""u8).Entries.Should().BeEmpty();
    }

    /// <summary>A document of a map, and what of it one row changes.</summary>
    private const string Document = """{"name":"a","first":1,"last":1,"count":1,"next":2,"prefix":"","digits":6,"suffix":""}""";

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"version":"1","documents":[]}""")]
    [InlineData("""{"version":1.5,"documents":[]}""")]
    [InlineData("""{"version":2,"documents":[]}""")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"documents":{}}""")]
    [InlineData("""{"version":1,"version":1,"documents":[]}""")]
    [InlineData("""{"version":1,"documents":[1]}""")]
    [InlineData("""{"version":1,"documents":[],"\ud800":1}""")]
    [InlineData("""{"version":1,"documents":[{"\ud800":1}]}""")]
    public void What_is_no_map_is_refused(string json) =>
        FluentActions.Invoking(() => PdfBatesMap.FromJson(Encoding.UTF8.GetBytes(json))).Should().Throw<JsonException>();

    [Theory]
    [InlineData("\"name\":\"a\",", "")]
    [InlineData("\"name\":\"a\"", "\"name\":\"\"")]
    [InlineData("\"name\":\"a\"", "\"name\":\"\\ud800\"")]
    [InlineData("\"first\":1", "\"first\":0")]
    [InlineData("\"first\":1", "\"first\":\"1\"")]
    [InlineData("\"first\":1", "\"first\":1.5")]
    [InlineData("\"first\":1", "\"first\":9223372036854775807")]
    [InlineData("\"last\":1,", "")]
    [InlineData("\"last\":1", "\"last\":2")]
    [InlineData("\"last\":1", "\"last\":null")]
    [InlineData("\"last\":1,\"count\":1,\"next\":2", "\"last\":1,\"count\":0,\"next\":1")]
    [InlineData("\"last\":1,\"count\":1,\"next\":2", "\"count\":0,\"next\":1")]
    [InlineData("\"last\":1,\"count\":1,\"next\":2", "\"last\":\"\",\"count\":0,\"next\":1")]
    [InlineData("\"count\":1", "\"count\":-1")]
    [InlineData("\"count\":1", "\"count\":4294967297")]
    [InlineData("\"next\":2,", "")]
    [InlineData("\"next\":2", "\"next\":3")]
    [InlineData("\"prefix\":\"\"", "\"prefix\":null")]
    [InlineData("\"digits\":6", "\"digits\":20")]
    [InlineData("\"digits\":6", "\"digits\":4294967302")]
    [InlineData("\"suffix\":\"\"", "\"suffix\":\"\\ud800\"")]
    [InlineData(",\"suffix\":\"\"", "")]
    public void A_document_no_numbering_gives_is_refused_by_its_place(string from, string to)
    {
        PdfBatesMap.FromJson(Encoding.UTF8.GetBytes($$"""{"version":1,"documents":[{{Document}}]}""")).Entries.Should().ContainSingle();
        var changed = Document.Replace(from, to, StringComparison.Ordinal);
        changed.Should().NotBe(Document);
        FluentActions.Invoking(() => PdfBatesMap.FromJson(Encoding.UTF8.GetBytes($$"""{"version":1,"documents":[{{Document}},{{changed}}]}""")))
            .Should().Throw<JsonException>().WithMessage("Document 2 *");
    }

    [Theory]
    [InlineData("\"prefix\":\"\"", "\"prefix\":1", "*its \"prefix\" is missing, or not a text*")]
    [InlineData("\"digits\":6", "\"digits\":\"6\"", "*its \"digits\" is missing, or not a whole number*")]
    public void A_value_of_another_kind_is_refused_by_its_name(string from, string to, string message) =>
        FluentActions.Invoking(() => PdfBatesMap.FromJson(Encoding.UTF8.GetBytes($$"""{"version":1,"documents":[{{Document.Replace(from, to, StringComparison.Ordinal)}}]}""")))
            .Should().Throw<JsonException>().WithMessage(message);
}
