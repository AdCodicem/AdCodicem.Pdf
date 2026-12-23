using System.Security.Cryptography;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's eighth slice on the corpus: every document lists the files its manifest names, at whatever level it holds them,
/// and each file's bytes read whole, as long as the size and the MD5 its writer recorded say.
/// </summary>
/// <remarks>
/// The manifest's <c>expect.attachments</c> is what pikepdf lists: a file's key in the <c>/EmbeddedFiles</c> name tree, or
/// its file name for one held elsewhere. Each file's level, MIME type, relationship and bytes are held to pikepdf and
/// pdfdetach by the integration suite's <c>AttachmentRefereeTests</c>.
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Security",
    "CA5351:Do Not Use Broken Cryptographic Algorithms",
    Justification = "The BCL's MD5 checks the /CheckSum a third-party writer recorded; /CheckSum is a checksum, not security.")]
public sealed class CorpusAttachmentTests
{
    /// <summary>The documents whose files can be listed: encrypted ones wait for M16, which reads what encryption hides.</summary>
    public static TheoryData<string> Listed => Theory(Corpus.PathsWhere(document => document.Expect.CatalogRecoverable && !document.Expect.Encrypted));

    [Theory]
    [MemberData(nameof(Listed))]
    public void Every_attachment_is_listed_and_read_as_referees_see_it(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_attachment_is_listed_and_read_as_referees_see_it)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        var attachments = document.Attachments.ToList();
        var filterReports = FilterReports(document);

        attachments.Select(attachment => attachment.Key ?? attachment.FileName).Distinct(StringComparer.Ordinal)
            .Should().BeEquivalentTo(entry.Expect.Attachments ?? [], $"{entry.Name}: the files the manifest names");

        foreach (var attachment in attachments.Where(attachment => attachment.HasContent))
        {
            using var read = attachment.OpenRead();
            using var copy = new MemoryStream();
            read.CopyTo(copy);

            if (attachment.Size is { } size)
            {
                copy.Length.Should().Be(size, $"{entry.Name}, {attachment}: the size its writer recorded");
            }

            if (attachment.CheckSum.Length == 16)
            {
                MD5.HashData(copy.ToArray()).Should().Equal(attachment.CheckSum.ToArray(), $"{entry.Name}, {attachment}: the MD5 its writer recorded");
            }
        }

        FilterReports(document).Should().Be(filterReports, $"{entry.Name}: every file decodes whole");
    }

    [Fact]
    public void Attachments_survive_a_merge()
    {
        // A portfolio is merged by its cover alone (M06): its members are reported, not carried.
        var entries = Corpus.Documents
            .Where(document => document.Origin != "remote" && !document.Features.Contains("portfolio") && document.Expect.Attachments is { Length: > 0 } && document.Expect.Pages is > 0
                && document.Expect.CatalogRecoverable && !document.Expect.Encrypted && !document.Expect.IsUnsupportedIn(nameof(Attachments_survive_a_merge)))
            .ToArray();
        var documents = new List<PdfDocument>();

        try
        {
            var expected = new List<(string Identity, bool Keyed, bool Associated)>();

            foreach (var entry in entries)
            {
                var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(entry.File));
                documents.Add(document);
                expected.AddRange(document.Attachments.Select(attachment => (Identity(attachment), attachment.Key is not null, attachment.IsAssociated)));
            }

            var output = new MemoryStream();
            var result = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))],
                output,
                null,
                default);

            using var merged = new PdfReader().Open(output.ToArray());
            var attachments = merged.Attachments.ToList();
            var written = attachments.Select(attachment => (Identity: Identity(attachment), Keyed: attachment.Key is not null, Associated: attachment.IsAssociated)).ToList();

            // Two file specifications alike, as a tree and an /AF may name, are one object once copied: one listed file.
            entries.Should().HaveCountGreaterThanOrEqualTo(10, "the committed documents with files");
            written.Select(file => file.Identity).Distinct().Should().BeEquivalentTo(
                expected.Select(file => file.Identity).Distinct(), "every file survives, with its level, names, relationship and bytes");
            written.Count(file => file.Keyed).Should().Be(expected.Count(file => file.Keyed), "every key of every tree is kept");
            written.Where(file => file.Associated).Select(file => file.Identity).Distinct().Should().BeEquivalentTo(
                expected.Where(file => file.Associated).Select(file => file.Identity).Distinct(), "every associated file stays associated");

            var invoices = attachments.Where(attachment => attachment.Level == PdfAttachmentLevel.Document && attachment.FileName == "factur-x.xml").ToList();
            invoices.Should().HaveCountGreaterThanOrEqualTo(2);
            invoices.Select(attachment => attachment.Key).Should().OnlyHaveUniqueItems().And.Contain(["factur-x.xml", "factur-x.xml~2"]);
            result.Report.Count(PdfOperationCode.AttachmentKeyRenamed).Should().Be(attachments.Count(attachment => attachment.Key?.Contains('~', StringComparison.Ordinal) == true));
            result.Report.Count(PdfOperationCode.AssociatedFilesCombined).Should().Be(1, "several parts have document-level associated files");
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    /// <summary>What a merge keeps of a file: its level, names, MIME type, relationship and bytes; its key and page may change.</summary>
    private static string Identity(PdfAttachment attachment)
    {
        var digest = string.Empty;

        if (attachment.HasContent)
        {
            using var read = attachment.OpenRead();
            digest = Convert.ToHexString(SHA256.HashData(read));
        }

        return string.Join(
            '|',
            attachment.Level,
            attachment.Annotation is null ? "-" : "annotation",
            attachment.FileName,
            attachment.Description,
            attachment.MimeType,
            attachment.Relationship?.Value,
            digest);
    }

    private static int FilterReports(PdfDocument document) =>
        document.Diagnostics.Count(diagnostic => diagnostic.Code.Value.StartsWith("filter.", StringComparison.Ordinal));

    private static TheoryData<string> Theory(IReadOnlyList<string> paths)
    {
        var data = new TheoryData<string>();

        foreach (var path in paths)
        {
            data.Add(path);
        }

        return data;
    }
}
