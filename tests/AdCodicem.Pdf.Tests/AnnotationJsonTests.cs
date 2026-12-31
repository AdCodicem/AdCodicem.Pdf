using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using Json.Schema;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document's annotations as JSON, held to <c>docs/website/static/schemas/annotations-1.json</c>.</summary>
public sealed class AnnotationJsonTests
{
    /// <summary>The schema, built once: the schema registry refuses a second registration of its URI.</summary>
    private static readonly Lazy<JsonSchema> Schema = new(() => JsonSchema.FromText(File.ReadAllText(
        Path.Combine(Corpus.Root, "..", "..", "docs", "website", "static", "schemas", "annotations-1.json"))));

    [Fact]
    public void Annotations_are_written_as_their_schema_describes()
    {
        using var document = Open("/Annots [30 0 R 31 0 R]", file => file
            .WithObject(30, "<< /Subtype /Highlight /Rect [10 20 110 40] /NM (h1) /T (Me Martin) /Subj (Clause 4) /Contents (À voir) /M (D:20261231130000Z) /CreationDate (D:20261231120000Z) /C [1 1 0] /CA 0.5 /F 132 /QuadPoints [10 40 110 40 10 20 110 20] >>")
            .WithObject(31, "<< /Subtype /Text /IRT 30 0 R /T (Me Durand) /Contents (Agreed) /M (D:20270101) /State (Accepted) >>"));

        var json = document.Annotations.ToJson();

        json.Should().Be("""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json",
              "version": 1,
              "annotations": [
                {
                  "page": 1,
                  "type": "Highlight",
                  "object": {
                    "number": 30,
                    "generation": 0
                  },
                  "name": "h1",
                  "area": [
                    10,
                    20,
                    110,
                    40
                  ],
                  "by": "Me Martin",
                  "about": "Clause 4",
                  "saying": "À voir",
                  "at": "2026-12-31T12:00:00+00:00",
                  "modified": "2026-12-31T13:00:00+00:00",
                  "color": [
                    1,
                    1,
                    0
                  ],
                  "opacity": 0.5,
                  "flags": [
                    "Print",
                    "Locked"
                  ],
                  "appearance": false,
                  "quads": [
                    [
                      [
                        10,
                        40
                      ],
                      [
                        110,
                        40
                      ],
                      [
                        10,
                        20
                      ],
                      [
                        110,
                        20
                      ]
                    ]
                  ],
                  "replies": [
                    {
                      "page": 1,
                      "type": "Text",
                      "object": {
                        "number": 31,
                        "generation": 0
                      },
                      "by": "Me Durand",
                      "saying": "Agreed",
                      "at": "2027-01-01T00:00:00+00:00",
                      "state": "Accepted",
                      "flags": [],
                      "appearance": false,
                      "icon": "Note",
                      "open": false
                    }
                  ]
                }
              ]
            }
            """.ReplaceLineEndings("\n"));
        Follows(json);
    }

    [Theory]
    [InlineData("/Subtype /Text /Open true /Name /Key", """{"icon":"Key","open":true}""")]
    [InlineData("/Subtype /Caret /Sy /P", """{"paragraph":true}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /CL [1 2 3 4] /LE /Circle", """{"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"Circle"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Rect [10 20 110 80] /RD [1 2 3 4] /CL [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None","textArea":[11,22,107,76]}""")]
    [InlineData("/Subtype /FreeText /Rect [10 20 110 80] /RD [1 2 3 4] /CL [0 841.92 9 9] /LE /Circle", """{"area":[10,20,110,80],"typewritten":false}""")]
    [InlineData("/Subtype /FreeText /Rect [10 20 110 80] /RD [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Rect [10 20 110 80] /RD [50 2 50 4] /CL [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Rect [10 20 110 80] /RD [1 30 3 30] /CL [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Rect [10 20 110 80] /RD [1 2 3 -4] /CL [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Rect [10 20 110 80] /RD [1 2 3] /CL [1 2 3 4]", """{"area":[10,20,110,80],"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /RD [1 2 3 4] /CL [1 2 3 4]", """{"typewritten":false,"callout":[[1,2],[3,4]],"calloutEnding":"None"}""")]
    [InlineData("/Subtype /FreeText /IT /FreeTextTypewriter", """{"typewritten":true}""")]
    [InlineData("/Subtype /Square /IC [0.5]", """{"lineWidth":1,"fill":[0.5]}""")]
    [InlineData("/Subtype /Circle /IC [0 0 0 1] /BS << /W 2.5 >>", """{"lineWidth":2.5,"fill":[0,0,0,1]}""")]
    [InlineData("/Subtype /Circle /BS << /W 0 >>", """{"lineWidth":0}""")]
    [InlineData("/Subtype /Line /L [1 2 3 4] /LE [/None /Butt] /LL 6 /Cap true", """{"lineWidth":1,"points":[[1,2],[3,4]],"endings":["None","Butt"],"captioned":true,"leaders":6}""")]
    [InlineData("/Subtype /Line /L [1 2 3] /LE [/None /Butt]", """{"lineWidth":1,"captioned":false,"leaders":0}""")]
    [InlineData("/Subtype /Polygon /Vertices [1 2 3 4 5 6]", """{"lineWidth":1,"points":[[1,2],[3,4],[5,6]]}""")]
    [InlineData("/Subtype /PolyLine /Vertices [1 2 3 4]", """{"lineWidth":1,"points":[[1,2],[3,4]],"endings":["None","None"]}""")]
    [InlineData("/Subtype /Ink /InkList [[1 2] [3 4 5 6]]", """{"lineWidth":1,"strokes":[[[1,2]],[[3,4],[5,6]]]}""")]
    [InlineData("/Subtype /Stamp /Name /Final", """{"stamp":"Final"}""")]
    [InlineData("/Subtype /FileAttachment /FS (a.txt)", """{"icon":"PushPin","file":"a.txt"}""")]
    [InlineData("/Subtype /Redact /OverlayText (gone)", """{"overlay":"gone"}""")]
    [InlineData("/Subtype /Link /OC << /Name (L) >>", """{"layer":"L"}""")]
    [InlineData("/Subtype /Link /Dest [10 0 R /XYZ 5 6 1.5]", """{"target":{"page":1,"fit":"XYZ","left":5,"top":6,"zoom":1.5}}""")]
    [InlineData("/Subtype /Link /A << /S /GoTo /D (chapter) >>", """{"target":{"destination":"chapter"}}""")]
    [InlineData("/Subtype /Link /A << /S /GoToR /F (other.pdf) /D [2 /Fit] >>", """{"target":{"file":"other.pdf","page":3}}""")]
    [InlineData("/Subtype /Link /A << /S /URI /URI (https://example.com/) >>", """{"target":{"uri":"https://example.com/"}}""")]
    [InlineData("/Subtype /Link /A << /S /Launch /F (a.exe) >>", """{"target":{"action":"Launch"}}""")]
    [InlineData("/Subtype /Link /Dest 99 0 R", "{}")]
    [InlineData("/Subtype /Link /A << /S /GoTo /D [99 0 R /Fit] >>", """{"target":{"action":"GoTo"}}""")]
    [InlineData("/Subtype /Link /A << /URI (a) >>", """{"target":{"action":""}}""")]
    [InlineData("/Subtype /Link /A << /S /GoToE /T << /R /C /N (a.pdf) >> /D (chapter) >>", """{"target":{"attachment":"a.pdf","destination":"chapter"}}""")]
    [InlineData("/Subtype /Link /A << /S /GoTo /D <FEFFD8000061> >>", """{"target":{"destination":"\uFFFDa"}}""")]
    [InlineData("/Subtype /Link /A << /S /GoTo /D [10 0 R /XYZ 10 null 1.5] >>", """{"target":{"page":1,"fit":"XYZ","left":10,"zoom":1.5}}""")]
    [InlineData("/Subtype /Link /A << /S /GoToR /F (other.pdf) /D (annex) >>", """{"target":{"file":"other.pdf","destination":"annex"}}""")]
    [InlineData("/Subtype /Popup /Parent 40 0 R", """{"parent":{"number":40,"generation":0},"open":false}""")]
    [InlineData("/Subtype /Popup", """{"open":false}""")]
    [InlineData("/Subtype /Widget", "{}")]
    [InlineData("/Subtype /Highlight /RC (<p>Rich</p>) /IRT 40 0 R /RT /Group", """{"richText":"Rich","groupedWith":{"number":40,"generation":0}}""")]
    [InlineData("/Subtype /Text /State (Accepted)", """{"icon":"Note","open":false}""")]
    [InlineData("/Subtype /Highlight /IRT 40 0 R", """{"repliesTo":{"number":40,"generation":0}}""")]
    public void What_a_kind_of_annotation_has_of_its_own_is_written(string entries, string own)
    {
        using var document = Open($"/Annots [<< {entries} >>]");

        var json = document.Annotations.ToJson();

        Follows(json);
        var written = JsonNode.Parse(json)!["annotations"]![0]!.AsObject();
        foreach (var common in (string[])["page", "type", "flags", "appearance"])
        {
            written.Remove(common).Should().BeTrue();
        }

        JsonNode.DeepEquals(written, JsonNode.Parse(own)).Should().BeTrue(written.ToJsonString());
    }

    [Fact]
    public void Replies_in_a_circle_or_deeper_than_sixteen_levels_are_listed_on_their_own()
    {
        // 30 answers 31, which answers 30; 40 begins a thread of twenty.
        using var document = Open($"/Annots [{string.Join(' ', Enumerable.Range(30, 2).Concat(Enumerable.Range(40, 20)).Select(number => $"{number} 0 R"))} 40 0 R]", file =>
        {
            _ = file.WithObject(30, "<< /Subtype /Text /IRT 31 0 R >>").WithObject(31, "<< /Subtype /Text /IRT 30 0 R >>").WithObject(40, "<< /Subtype /Text /IRT 40 0 R >>");

            for (var number = 41; number < 60; number++)
            {
                _ = file.WithObject(number, $"<< /Subtype /Text /IRT {number - 1} 0 R >>");
            }
        });

        var json = document.Annotations.ToJson();

        Follows(json);
        var heads = JsonNode.Parse(json)!["annotations"]!.AsArray();
        heads.Select(head => (Number(head!["object"]!), head["repliesTo"] is { } answered ? Number(answered) : 0, Depth(head))).Should().Equal((40, 40, 16), (30, 31, 2), (56, 55, 4));
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.AnnotationEntryIgnored);

        static int Number(JsonNode id) => id["number"]!.GetValue<int>();
        static int Depth(JsonNode annotation) => 1 + (annotation["replies"] is { } replies ? replies.AsArray().Max(reply => Depth(reply!)) : 0);
    }

    [Fact]
    public void What_is_written_is_the_same_in_every_culture_and_never_too_deep_for_a_reader_of_json()
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            using var document = Open("/Annots [<< /Subtype /Ink /InkList [[1.5 2]] /M (D:2026) /Contents <FEFFD800> >>]");
            var json = document.Annotations.ToJson();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            document.Annotations.ToJson().Should().Be(json);
            Follows(json);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Many_annotations_are_written_on_one_line_and_flushed_as_they_are()
    {
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Link >>", 10_001))}]");

        var json = document.Annotations.ToJson();

        json.Should().NotContain("\n").And.NotContain("isComplete");
        Follows(json);
        var output = new Written();
        using var writer = new Utf8JsonWriter(output);
        document.Annotations.WriteJson(writer);
        output.Count.Should().BeGreaterThan(2);
    }

    [Fact]
    public void Where_a_link_leads_is_written_whole_and_piece_by_piece_however_long_it_is()
    {
        var uri = new string('a', 1 << 20) + new string('b', 1 << 20) + "c";
        using var document = Open($"/Annots [<< /Subtype /Link /A << /S /URI /URI ({uri}) >> >>]");

        JsonNode.Parse(document.Annotations.ToJson())!["annotations"]![0]!["target"]!["uri"]!.GetValue<string>().Should().Be(uri);
        var output = new Written();
        using var writer = new Utf8JsonWriter(output);
        document.Annotations.WriteJson(writer);
        output.Count.Should().BeGreaterThanOrEqualTo(3, "it is given to the output as it goes");
    }

    [Fact]
    public void A_writer_is_needed_and_an_encrypted_document_gives_no_json()
    {
        using var document = Open("");
        using var encrypted = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));
        using var writer = new Utf8JsonWriter(Stream.Null);

        FluentActions.Invoking(() => document.Annotations.WriteJson(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => encrypted.Annotations.WriteJson(writer)).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => encrypted.Annotations.ToJson()).Should().Throw<PdfEncryptedException>();
        Follows(document.Annotations.ToJson());
    }

    internal static void Follows(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        Schema.Value.Evaluate(parsed.RootElement).IsValid.Should().BeTrue(json.Length < 5000 ? json : "the JSON follows its schema");
    }

    private static PdfDocument Open(string page, Action<TestPdfBuilder>? more = null) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], more: more));

    private sealed class Written : Stream
    {
        public int Count { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Count++;

        public override void Write(ReadOnlySpan<byte> buffer) => Count++;
    }
}
