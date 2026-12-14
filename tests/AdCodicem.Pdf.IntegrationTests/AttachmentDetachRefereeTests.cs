using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's eighth slice held to poppler: the bytes of every file pdfdetach saves from a committed document whose manifest names
/// files, or from a document the library wrote with files at each level, are the bytes the library reads, file for file.
/// </summary>
/// <remarks>
/// pdfdetach sees the <c>/EmbeddedFiles</c> name tree and the pages' <c>FileAttachment</c> annotations, not the files an
/// <c>/AF</c> array alone holds: those are the ones compared, as a multiset of SHA-256 digests, since pdfdetach and the library
/// may give them in another order. Each file is saved under its number into a path of the container's own, never under the
/// name the document gives it. The documents are judged in one run of the container, a script over the list of them.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class AttachmentDetachRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Script = """
        while IFS= read -r path; do
          count=$(pdfdetach -list "$path" 2>/dev/null | sed -n '1s/^\([0-9][0-9]*\) embedded files$/\1/p')
          digests=""
          number=1
          while [ "$number" -le "${count:-0}" ]; do
            rm -f /tmp/detached
            if pdfdetach -save "$number" -o /tmp/detached "$path" > /dev/null 2>&1; then
              digests="$digests $(sha256sum /tmp/detached | cut -c1-64)"
            fi
            number=$((number + 1))
          done
          echo "$path|${count:-x}|$digests"
        done < "$1"
        """;

    [Fact]
    public async Task Every_file_pdfdetach_saves_is_read_byte_for_byte()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var expected = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var paths = new List<string>();

        foreach (var path in AttachmentDocuments.Committed.Concat(AttachmentDocuments.Written(output, "attachments-poppler", token)))
        {
            using var document = AttachmentDocuments.Open(path, token);
            var digests = new List<string>();

            foreach (var attachment in document.Attachments)
            {
                var seen = (attachment.Level == PdfAttachmentLevel.Document && attachment.Key is not null)
                    || (attachment.Level == PdfAttachmentLevel.Page && !attachment.IsAssociated);

                if (seen && attachment.HasContent)
                {
                    digests.Add(AttachmentDocuments.Digest(attachment));
                }
            }

            if (digests.Count > 0)
            {
                digests.Sort(StringComparer.Ordinal);
                expected.Add(referee.Map(path), digests);
                paths.Add(referee.Map(path));
            }
        }

        var listed = output.PathOf("attachments-poppler-list.txt");
        await File.WriteAllTextAsync(listed, string.Join('\n', paths) + "\n", token);
        var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Script, "judge", referee.Map(listed));
        exitCode.Should().Be(0, stderr);

        var faults = new List<string>();
        var judged = 0;

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('|');
            var saved = fields[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
            judged++;

            if (!saved.SequenceEqual(expected[fields[0]]))
            {
                faults.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{fields[0]}: pdfdetach lists {fields[1]} files and saves {saved.Count}, the library reads {expected[fields[0]].Count}; digests differ"));
            }
        }

        judged.Should().Be(paths.Count, "each document is judged");
        faults.Should().BeEmpty();
        paths.Should().HaveCountGreaterThanOrEqualTo(14, "the twelve committed documents pdfdetach sees files in, and the two written");
    }
}
