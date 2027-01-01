using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's eighth slice held to pikepdf: every committed document whose manifest names files, and every document the
/// library writes with files at each level, lists the files pikepdf lists, in the same order, at the same level, under the same key and name, with the same
/// MIME type and relationship, and reads each file's bytes as qpdf decodes them.
/// </summary>
/// <remarks>
/// The documents are listed in one run of the container — the referee's <c>attachments</c> command over a list file —, not
/// one run each: the step's time bound is the project's CPU budget. A document qpdf cannot open is one the referee cannot
/// judge, and is skipped.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public partial class AttachmentRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Every_attachment_is_listed_and_read_as_pikepdf_lists_and_reads_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var paths = new List<string>(AttachmentDocuments.Committed);
        var written = AttachmentDocuments.Written(output, "attachments-pikepdf", token);
        paths.AddRange(written);

        var list = new StringBuilder();

        foreach (var path in paths)
        {
            list.Append(referee.Map(path)).Append('\n');
        }

        var listed = output.PathOf("attachments-pikepdf-list.txt");
        await File.WriteAllTextAsync(listed, list.ToString(), token);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["attachments", referee.Map(listed)]);
        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);
        var documents = answer.RootElement.GetProperty("documents");

        var faults = new List<string>();
        var judged = 0;
        var files = 0;

        foreach (var path in paths)
        {
            var theirs = documents.GetProperty(referee.Map(path));

            if (theirs.TryGetProperty("error", out _))
            {
                continue;
            }

            using var document = AttachmentDocuments.Open(path, token);
            var ours = document.Attachments.ToList();
            var expected = theirs.GetProperty("attachments");
            judged++;
            files += ours.Count;

            if (ours.Count != expected.GetArrayLength())
            {
                faults.Add(string.Create(CultureInfo.InvariantCulture, $"{path}: {ours.Count} files listed, pikepdf lists {expected.GetArrayLength()}"));
                continue;
            }

            for (var index = 0; index < ours.Count; index++)
            {
                var difference = Compare(ours[index], expected[index]);

                if (difference is not null)
                {
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"{path}, file {index}: {difference}"));
                }
            }
        }

        faults.Should().BeEmpty();
        judged.Should().BeGreaterThan(paths.Count / 2, "most documents are ones qpdf opens");
        files.Should().BeGreaterThanOrEqualTo(23, "the corpus's thirteen files and the ten the library wrote");

        foreach (var path in written)
        {
            documents.GetProperty(referee.Map(path)).TryGetProperty("attachments", out _).Should().BeTrue($"qpdf opens {path}, which the library wrote");
        }
    }

    /// <summary>Says how an attachment differs from what pikepdf says of it, or null when it does not.</summary>
    private static string? Compare(PdfAttachment ours, JsonElement theirs)
    {
        var digest = ours.HasContent ? AttachmentDocuments.Digest(ours) : null;
        (string Field, string? Ours, string? Theirs)[] fields =
        [
            ("level", ours.Level.ToString(), theirs.GetProperty("level").GetString()),
            ("page", ours.Page?.Value.ToString(CultureInfo.InvariantCulture), Text(theirs.GetProperty("page"))),
            ("key", ours.Key, theirs.GetProperty("key").GetString()),
            ("file name", ours.FileName, theirs.GetProperty("fileName").GetString()),
            ("MIME type", ours.MimeType?.Value, MediaType(theirs.GetProperty("mimeType").GetString())),
            ("relationship", ours.Relationship?.Value, theirs.GetProperty("relationship").GetString()),
            ("associated", ours.IsAssociated ? "true" : "false", theirs.GetProperty("associated").GetBoolean() ? "true" : "false"),
            ("SHA-256", digest, theirs.GetProperty("sha256").GetString()),
        ];

        foreach (var (field, mine, other) in fields)
        {
            if (!string.Equals(mine, other, StringComparison.Ordinal))
            {
                return $"{field} {mine ?? "none"}, pikepdf says {other ?? "none"}";
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the <c>/Subtype</c> pikepdf reads where RFC 6838, 4.2, takes it for a media type: the library reads another as none, and
    /// reports it. The form is written here on its own rather than asked of the library, which would judge itself.
    /// </summary>
    private static string? MediaType(string? subtype) => subtype is not null && MediaTypeForm().IsMatch(subtype) ? subtype : null;

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,126}/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]{0,126}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MediaTypeForm();

    private static string? Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? null : value.GetInt32().ToString(CultureInfo.InvariantCulture);
}
