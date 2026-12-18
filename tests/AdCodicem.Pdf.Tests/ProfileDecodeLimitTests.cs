using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The review of M06's pair (#1030): one color profile, stored as it is in one PDF/A-2b part and compressed with Flate in the
/// other, is one profile however large, and past <see cref="PdfReaderLimits.MaxProfileDecodeLength"/> the merge reports the
/// guard it reached under the part.
/// </summary>
public class ProfileDecodeLimitTests
{
    private const string Intents = "/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) /DestOutputProfile 5 0 R >>]";

    [Theory]
    [InlineData(1_200_000)]
    [InlineData(9 * 1024 * 1024)]
    public void One_profile_stored_and_compressed_in_two_parts_keeps_the_intent_and_the_claim(int length)
    {
        // 1.2 MB passed the megabyte a profile's encoded data was bounded by, 9 MB the 8 MB it decoded to.
        var profile = Profile(length);

        var (report, merged) = Merge(PdfAssemblyOptions.Default, Part(profile, compressed: false), Part(profile, compressed: true));

        report.Contains(PdfOperationCode.OutputIntentConflict).Should().BeFalse();
        report.Contains(PdfOperationCode.ConformanceClaimRemoved).Should().BeFalse();
        report.Diagnostics.Should().BeEmpty();
        merged.Catalog!.GetArray(PdfName.OutputIntents)!.Count.Should().Be(1);
        Encoding.UTF8.GetString(merged.Catalog.GetStream(PdfName.Metadata)!.Data.GetBytes().Span).Should().Contain("pdfaid:part=\"2\"");
    }

    [Fact]
    public void A_part_whose_profiles_decode_past_its_bound_reports_the_guard_under_the_part()
    {
        var profile = Profile(1_200_000);
        var options = new PdfAssemblyOptions { ReaderOptions = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxProfileDecodeLength = 1024 * 1024 } } };

        var (report, merged) = Merge(options, Part(profile, compressed: false), Part(profile, compressed: true));

        var limit = report.Diagnostics.Should().ContainSingle().Subject;
        limit.Part.Should().Be(1);
        limit.Diagnostic.Code.Should().Be(PdfDiagnosticCode.LimitProfileDecode);
        limit.Diagnostic.Message.Should().Be("The color profiles of a document decode past 1 MB in all: each profile left whose encoding was not decoded yet is compared as encoded, and an output intent that names one may conflict with an intent that names the same profile encoded otherwise. Raise PdfReaderLimits.MaxProfileDecodeLength to read past it.");
        report.Contains(PdfOperationCode.OutputIntentConflict).Should().BeTrue("the profile is compared as encoded");
        report.Contains(PdfOperationCode.ConformanceClaimRemoved).Should().BeTrue();
        merged.Catalog!.GetArray(PdfName.OutputIntents)!.Count.Should().Be(1, "the base's intent is kept");
    }

    [Fact]
    public void A_part_opened_to_throw_at_a_guard_stops_the_merge_at_the_bound()
    {
        var profile = Profile(1_200_000);
        var options = new PdfAssemblyOptions
        {
            ReaderOptions = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxProfileDecodeLength = 1024 * 1024 } },
        };

        FluentActions.Invoking(() => Merge(options, Part(profile, compressed: false), Part(profile, compressed: true)))
            .Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxProfileDecodeLength));
    }

    [Fact]
    public void A_profile_that_alone_decodes_past_what_one_stream_may_reports_that_guard()
    {
        var profile = Profile(1_200_000);
        var options = new PdfAssemblyOptions { ReaderOptions = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 * 1024 } } };

        var (report, _) = Merge(options, Part(profile, compressed: false), Part(profile, compressed: true));

        var limit = report.Diagnostics.Should().ContainSingle().Subject;
        limit.Part.Should().Be(1);
        limit.Diagnostic.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
        limit.Diagnostic.Message.Should().EndWith("Raise PdfReaderLimits.MaxDecodedStreamLength to read past it.");
        report.Contains(PdfOperationCode.OutputIntentConflict).Should().BeTrue();
    }

    /// <summary>A profile of <paramref name="length"/> bytes that compresses as real ones do, to about a third.</summary>
    private static byte[] Profile(int length)
    {
        var bytes = new byte[length];
        var state = 12345u;

        for (var i = 0; i < bytes.Length; i++)
        {
            state = (state * 1103515245) + 12345;
            bytes[i] = (byte)((state >> 16) & 0x0F);
        }

        return bytes;
    }

    /// <summary>A one-page PDF/A-2b document whose output intent names <paramref name="profile"/>, stored or compressed.</summary>
    private static byte[] Part(byte[] profile, bool compressed)
    {
        const string Packet = """
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R {Intents} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(Packet));
        builder.Stream(5, compressed ? "/N 3 /Filter /FlateDecode" : "/N 3", compressed ? Deflate(profile) : profile);
        return builder.BuildClassic(rootNumber: 1);
    }

    private static byte[] Deflate(byte[] bytes)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return output.ToArray();
    }

    private static (PdfOperationReport Report, PdfDocument Merged) Merge(PdfAssemblyOptions options, params byte[][] files)
    {
        var assembler = new PdfAssembler(options);
        var parts = new PdfAssemblyPart[files.Length];

        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            parts[i] = PdfAssemblyPart.FromStream(() => new MemoryStream(file));
        }

        var output = new MemoryStream();
        var report = assembler.Write(assembler.Analyze(parts), output);
        return (report, new PdfReader().Open(output.ToArray()));
    }
}
