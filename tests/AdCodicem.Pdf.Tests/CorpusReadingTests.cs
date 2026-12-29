using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The acceptance conditions of M01, run against real documents from real producers.
/// </summary>
/// <remarks>
/// Hand-built files prove the reader handles what we imagined; these prove it handles what Chromium,
/// LibreOffice, ReportLab and qpdf actually emit — and what a damaged one of those looks like. See
/// docs/corpus.md.
/// </remarks>
public class CorpusReadingTests
{
    /// <summary>
    /// The thousand-page journal, the largest document the budgets measure: named by its manifest entry, so that a
    /// document added before it under the same feature does not change what they measure.
    /// </summary>
    internal const string LargestDocument = "documents/stress/reportlab-journal-1000-pages.pdf";

    /// <summary>
    /// The longest any one operation on a corpus document may take — opening it, reading every object, walking its pages,
    /// validating it, refusing it encrypted (#193) —, in the processor time of the thread that runs it, which waiting for
    /// a core does not add to, though contention from elsewhere can add up to about a quarter (#342,
    /// <see cref="ThreadCpuTime"/>). Not a throughput, which is #38's: the slowest document, a 63 MB map, reads in under
    /// 2 s alone and 3 s beside the rest of the suite, so one that takes this is pathological.
    /// </summary>
    private static readonly TimeSpan OperationBudget = TimeSpan.FromSeconds(20);

    /// <summary>How the corpus model reads the manifest: the key <c>readerLimits</c> is its <c>ReaderLimits</c>.</summary>
    private static readonly JsonSerializerOptions ManifestOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Every folder under the one enumerated and every file in them, hidden ones included, matched whatever the case.
    /// </summary>
    private static readonly EnumerationOptions EveryFile = new()
    {
        RecurseSubdirectories = true,
        MatchCasing = MatchCasing.CaseInsensitive,
        AttributesToSkip = 0,
    };

    /// <summary>The folders of the corpus that hold documents, rather than what they are built from.</summary>
    private static readonly string[] DocumentFolders = ["documents", "vendor", "private", "remote"];

    [Fact]
    public void The_corpus_manifest_describes_every_document_present()
    {
        // Every PDF under the corpus root, wherever it lies — documents/, vendor/, the private/ and remote/ folders
        // git ignores, or a folder nobody thought of — and whether its extension is .pdf or .PDF.
        var onDisk = Directory.EnumerateFiles(Corpus.Root, "*.pdf", EveryFile)
            .Select(path => Path.GetRelativePath(Corpus.Root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Order()
            .ToList();

        var described = Corpus.Documents.Select(document => document.File).Order().ToList();

        // A document nobody asserts anything about is not part of the corpus, it is clutter.
        described.Should().Equal(onDisk);
    }

    [Fact]
    public void The_corpus_manifest_describes_every_file_of_another_format_present()
    {
        // In the folders documents live in alone: sources/ holds images and XML of its own, which are inputs. A file there is
        // a document whatever its extension, but for the licenses' texts; and, in the two folders git ignores, for what else
        // the owner of private/ keeps in it and what an interrupted fetch leaves in remote/.
        var onDisk = DocumentFolders
            .Select(folder => Path.Combine(Corpus.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", EveryFile))
            .Select(path => Path.GetRelativePath(Corpus.Root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(file => !file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                && !file.StartsWith("vendor/LICENSES/", StringComparison.Ordinal)
                && (!IsIgnoredByGit(file) || HasAKnownExtension(file)))
            .Order()
            .ToList();

        Corpus.Files.Where(file => file.Format != Corpus.Pdf).Select(file => file.File).Order().Should().Equal(onDisk);

        static bool IsIgnoredByGit(string file) =>
            file.StartsWith("private/", StringComparison.Ordinal) || file.StartsWith("remote/", StringComparison.Ordinal);

        static bool HasAKnownExtension(string file) =>
            Corpus.Extensions.Values.Any(extensions => extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Remote_documents_are_pinned_and_kept_where_git_ignores_them()
    {
        // Read raw: the corpus leaves out the remote entries whose file was not fetched, and those are
        // exactly the ones this main job never sees otherwise.
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));

        foreach (var entry in manifest.RootElement.GetProperty("documents").EnumerateArray())
        {
            var file = entry.GetProperty("file").GetString();
            var remote = entry.TryGetProperty("origin", out var origin) && origin.GetString() == "remote";

            // ADR 32: a remote document is fetched, never committed, and only the bytes that were reviewed
            // are accepted.
            (file?.StartsWith("remote/", StringComparison.Ordinal) ?? false).Should().Be(
                remote, $"{file}: origin \"remote\" and the remote/ folder go together");

            if (remote)
            {
                var source = entry.TryGetProperty("source", out var value) ? value : default;
                Text(source, "url").Should().MatchRegex(@"\Ahttps?://\S+\z", $"{file} is fetched from its source");
                Text(source, "sha256").Should().MatchRegex(@"\A[0-9a-f]{64}\z", $"{file} is pinned to its SHA-256");
                Size(source, "bytes").Should().BePositive($"{file} is pinned to its exact size");
            }
        }
    }

    [Fact]
    public void A_document_taken_from_an_archive_pins_the_archive_and_itself()
    {
        // ADR 33: the archive is pinned by every entry that names it, the same way, and each member is taken
        // once, by a path that stays inside the archive — the fetcher never writes where a member's name says.
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));
        var pins = new Dictionary<string, string>(StringComparer.Ordinal);
        var members = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in manifest.RootElement.GetProperty("documents").EnumerateArray())
        {
            var file = entry.GetProperty("file").GetString();
            var source = entry.TryGetProperty("source", out var value) ? value : default;
            var url = Text(source, "url");

            if (url is null || entry.GetProperty("origin").GetString() != "remote")
            {
                continue;
            }

            var pin = "document";

            if (source.TryGetProperty("archive", out var archive))
            {
                Text(archive, "sha256").Should().MatchRegex(@"\A[0-9a-f]{64}\z", $"{file}: the archive is pinned to its SHA-256");
                Size(archive, "bytes").Should().BePositive($"{file}: the archive is pinned to its exact size");

                var member = Text(archive, "member");
                IsInsideItsArchive(member).Should().BeTrue($"{file}: the member '{member}' stays inside its archive");
                members.Add($"{url} {member}").Should().BeTrue($"{file}: {member} is taken once");

                pin = $"{Text(archive, "sha256")} {Size(archive, "bytes")}";
            }

            // One URL serves one thing: a document, or one archive pinned the same way by every entry.
            pins.TryAdd(url, pin);
            pins[url].Should().Be(pin, $"{file}: {url} is pinned the same way by every entry naming it");
        }
    }

    /// <summary>
    /// The rule fetch_remote.py applies to a member's path, so that both validators accept exactly the same
    /// names: relative, in POSIX form, with no control character and no empty, "." or ".." segment.
    /// </summary>
    private static bool IsInsideItsArchive(string? member) =>
        !string.IsNullOrEmpty(member)
        && member[0] != '/'
        && !member.Contains('\\', StringComparison.Ordinal)
        && !member.Any(character => character < ' ' || character == '\u007f')
        && member.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static long Size(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var size) ? size : 0;

    [Fact]
    public void A_committed_document_weighs_at_most_2_MB()
    {
        // Everyone who clones the repository downloads the committed corpus. Size never turns a document
        // down: over 2 MB it is fetched on demand from its public URL instead (ADR 32). Remote and private
        // documents are never committed, so their weight is nobody's download.
        const long Threshold = 2_000_000;

        var oversized = Corpus.Files
            .Where(document => document.Origin != "remote" && !document.File.StartsWith("private/", StringComparison.Ordinal))
            .Where(document => new FileInfo(Corpus.PathOf(document.File)).Length > Threshold)
            .Select(document => document.File);

        oversized.Should().BeEmpty("a document over 2 MB belongs in the remote corpus, not in the repository");
    }

    [Fact]
    public void The_corpus_covers_several_producers_and_every_use_case()
    {
        Corpus.Documents.Select(document => document.Producer.Split(' ')[0]).Distinct().Count()
            .Should().BeGreaterThanOrEqualTo(3, "the shape of a cross-reference section is a producer's signature");

        var useCases = Corpus.Documents.Select(document => document.UseCase).Distinct().ToList();
        useCases.Should().Contain("invoice");
        useCases.Should().Contain("report");
        useCases.Should().Contain("contract");
        useCases.Should().Contain("form");
        useCases.Should().Contain("scan");
        useCases.Should().Contain("archival");
        useCases.Should().Contain("damaged");
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void Every_corpus_document_opens_as_its_manifest_describes(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Every_corpus_document_opens_as_its_manifest_describes)),
            $"{entry.Name}: {entry.Expect.Unsupported}");

        var bytes = Corpus.Read(file);

        if (entry.Expect.Encrypted)
        {
            // Decryption arrives in M16; until then the refusal must be typed and immediate.
            Timed(entry, "refusing", () => FluentThrow<PdfEncryptedException>(() => new PdfReader(OptionsFor(entry)).Open(bytes)));
            return;
        }

        using var document = Timed(entry, "opening", () => new PdfReader(OptionsFor(entry)).Open(bytes));

        ExpectCatalog(document, entry, $"{entry.Name} has no document catalog");
        document.WasRepaired.Should().Be(entry.Expect.IndexRebuilt, $"{entry.Name}: unexpected rebuild state");

        // Judge the diagnostics on a full read, not on opening: a lying /Length is only discovered when
        // the stream it describes is actually decoded, which is the lazy reader behaving as designed. The
        // page tree is walked too, each page's contents and resources resolved: a reference to an object the
        // file lacks is only followed there.
        Timed(entry, "reading every object of", () => ReadEverything(document));
        var pages = entry.Expect.CatalogRecoverable ? Timed(entry, "walking the pages of", () => CountPages(document)) : 0;

        foreach (var code in entry.Expect.RequiredDiagnostics)
        {
            document.Diagnostics.Contains(PdfDiagnosticCode.Create(code)).Should().BeTrue(
                $"{entry.Name} should report '{code}', reported: {Describe(document.Diagnostics)}");
        }

        if (entry.Expect.Clean)
        {
            // A well-formed document must not need any repair, and must not worry the reader.
            var noise = document.Diagnostics
                .Where(entry => entry.Severity is PdfDiagnosticSeverity.Repair or PdfDiagnosticSeverity.Warning)
                .ToList();

            noise.Should().BeEmpty($"{entry.Name} is well formed but produced {Describe(document.Diagnostics)}");
        }

        if (entry.Expect.Pages is { } expectedPages && entry.Expect.CatalogRecoverable)
        {
            pages.Should().Be(expectedPages, $"{entry.Name}: page count");
        }
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void A_document_holds_each_report_once_however_often_its_streams_are_decoded(string file)
    {
        // Every stream no image filter ends decoded twice into the document's diagnostics, and the document validated, which
        // decodes its object streams again: what each decoding met is held once (#144), as what each parse met is (#55,
        // #119).
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(A_document_holds_each_report_once_however_often_its_streams_are_decoded)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(OptionsFor(entry) with { ThrowOnEncrypted = false, DiagnosticCapacity = int.MaxValue }).Open(
            Corpus.PathOf(entry.File));

        ReadEverything(document);
        ReadEverything(document);
        new PdfValidator().Validate(document);

        document.Diagnostics.Should().OnlyHaveUniqueItems($"{entry.Name} holds each report once: {Describe(document.Diagnostics)}");
    }

    [Fact]
    public void A_damaged_object_stream_s_fault_is_held_once_after_a_full_read_and_a_validation()
    {
        // Object stream 417 of the PDFBox report lost its end to a block of zeros: its data is the 1,302 bytes it declares,
        // which no endstream follows before the next object (#174), and its Flate data ends before them. Reading it serves
        // its objects; reading object 5922 rebuilds the index, which decodes it again; the full read decodes it a third
        // time, and the validator a fourth: its fault was held four times, and is held once (#144).
        const string File = "remote/pdfbox/distiller6-zeroed-object-stream-pdfbox3947.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var document = new PdfReader(OptionsFor(Corpus.Get(File)) with { DiagnosticCapacity = int.MaxValue }).Open(Corpus.PathOf(File));

        ReadEverything(document);
        new PdfValidator().Validate(document);

        document.Diagnostics.Where(d => d.Position == 1670741 && d.Code == PdfDiagnosticCode.FilterFailed).Select(d => d.ToString())
            .Should().Equal("Warning filter.failed at 1670741: A Flate stream ends before its data does; what decoded before the end was kept.");
    }

    [Theory]
    [InlineData("startxref named off by seven bytes")]
    [InlineData("its last 200 bytes cut")]
    public void A_rebuild_of_a_document_that_attaches_a_pdf_written_as_it_is_serves_the_document_s_own_objects(string damage)
    {
        // The BFO PDF/A-2b file attaches a whole PDF as object 10, an embedded file whose direct /Length an endstream
        // confirms, its own objects 1 to 15 written in it as they are. Damaged so that the index is rebuilt, the scan took
        // the attachment's headers, the last definition winning, and served the attachment's objects 1 to 15 in place of the
        // document's: the validator then judged the attachment's font as the document's, and said its /DescendantFonts held
        // an array. The scan delimits the embedded file's data, and takes none of what it holds (#171).
        var file = Damaged(Corpus.Read("vendor/bfo/bfo-pdfa2b-embedded-pdf.pdf"), damage);
        using var sound = new PdfReader().Open(Corpus.PathOf("vendor/bfo/bfo-pdfa2b-embedded-pdf.pdf"));
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();

        foreach (var number in Enumerable.Range(1, 15))
        {
            document.GetObject(number).ToString().Should().Be(sound.GetObject(number).ToString(), $"object {number}");
        }

        new PdfValidator().Validate(document).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong);
    }

    [Theory]
    [InlineData(8_493)]
    [InlineData(100_010)]
    [InlineData(333_093)]
    [InlineData(333_110)]
    [InlineData(333_114)]
    public void A_document_cut_inside_the_pdf_it_attaches_as_it_is_serves_its_own_catalog_and_objects(int cut)
    {
        // The BFO PDF/A-2b file attaches a whole PDF as object 10, its data from byte 8,469, its own objects 1 to 15, trailer,
        // startxref and end-of-file marker written in it as they are, the endstream after them at byte 333,115. Cut inside
        // that data — among its objects, past its startxref, past its marker, inside the endstream —, the file is rebuilt,
        // and the scan took the attachment's headers and its trailer, and served its catalog and objects as the document's.
        // What follows the attachment's header up to the end of the cut file is the attachment's (#512).
        var original = Corpus.Read("vendor/bfo/bfo-pdfa2b-embedded-pdf.pdf");
        using var sound = new PdfReader().Open(original);
        using var document = new PdfReader().Open(original.AsMemory(0, cut));

        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(Enumerable.Range(1, 10));
        document.Diagnostics.Contains(PdfDiagnosticCode.ObjectRedefined).Should().BeFalse();

        foreach (var number in Enumerable.Range(1, 9))
        {
            document.GetObject(number).ToString().Should().Be(sound.GetObject(number).ToString(), $"object {number}");
        }
    }

    [Theory]
    [InlineData("startxref named off by seven bytes")]
    [InlineData("its last 200 bytes cut")]
    public void A_rebuild_of_a_portfolio_whose_attachment_is_written_in_stored_blocks_serves_the_portfolio_s_own_objects(string damage)
    {
        // The Acrobat 9 portfolio's object 3 is an embedded PDF in stored Flate blocks, so that the attachment's headers lie
        // in the file as written, its object stream 31 among them. Damaged so that the index is rebuilt, the scan took them:
        // the attachment's objects replaced the portfolio's catalog 56 and its page 57, and the members of its object
        // stream, ranked where that stream lies, the portfolio's objects 55, 63 and 64, which read as null (#171, #189).
        const string File = "remote/opf-format-corpus/acrobat9-portfolio-signed-3d.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var sound = new PdfReader().Open(Corpus.PathOf(File));
        using var document = new PdfReader().Open(Damaged(Corpus.Read(File), damage));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(56)).AsDictionary().Required().IsOfType(PdfName.Catalog).Should().BeTrue();

        foreach (var number in (int[])[55, 57, 63, 64])
        {
            document.GetObject(number).ToString().Should().Be(sound.GetObject(number).ToString(), $"object {number}");
        }
    }

    [Theory]
    [InlineData("remote/pdfcpu/word2019-diia-test-pades-b-b.pdf", 1)]
    [InlineData("remote/opf-format-corpus/jhove-hul-122-word-dissertation.pdf", 20)]
    public void A_rebuild_takes_an_update_whose_first_header_is_glued_to_the_end_of_file_marker(string file, int number)
    {
        // The update's first header follows %%EOF on its line, with no end of line between: "%%EOF1 0 obj". Damaged so that
        // the index is rebuilt, the scan reads the marker as a comment that ends with itself, and takes the update's
        // definition, as a read of the sound file serves it (#171).
        Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
        using var sound = new PdfReader().Open(Corpus.PathOf(file));
        using var document = new PdfReader().Open(Damaged(Corpus.Read(file), "startxref named off by seven bytes"));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(number).ToString().Should().Be(sound.GetObject(number).ToString());
    }

    [Theory]
    [InlineData("vendor/node-signpdf/skia-chrome74-node-signpdf-reason-contains-trailer.pdf")]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf")]
    public void A_rebuild_takes_no_trailer_keyword_a_string_holds(string file)
    {
        // A signature's /Reason says "truck trailer", and an outline item's /Title "the trailer dictionary": damaged so that
        // the index is rebuilt, the scan took each for a trailer keyword, and noted the token after it. It delimits the
        // object, and takes nothing a string holds (#171).
        using var document = new PdfReader().Open(Damaged(Corpus.Read(file), "startxref named off by seven bytes"));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.SyntaxUnexpectedToken).Should().BeFalse();
    }

    [Fact]
    public void A_rebuild_of_a_document_whose_stream_takes_its_length_from_an_object_stream_reads_it_with_that_length()
    {
        // Ghostscript writes content stream 5's /Length as object 6, in object stream 11, written last. Damaged so that the
        // index is rebuilt, the expansion of the object streams loaded 5, to tell whether it is one, before 11's members were
        // in the index, and reported its length unreadable (#393).
        const string File = "documents/invoice/pdf24-invoice-fr.pdf";
        using var sound = new PdfReader().Open(Corpus.PathOf(File));
        using var document = new PdfReader().Open(Damaged(Corpus.Read(File), "startxref named off by seven bytes"));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.StreamLengthInvalid).Should().BeFalse();

        foreach (var number in Enumerable.Range(1, 18))
        {
            document.GetObject(number).ToString().Should().Be(sound.GetObject(number).ToString(), $"object {number}");
        }
    }

    [Theory]
    [InlineData("vendor/jp-nta/indesign-distiller18-nta-gift-tax-vertical.pdf", "startxref named off by seven bytes")]
    [InlineData("vendor/jp-nta/indesign-distiller18-nta-gift-tax-vertical.pdf", "its last 200 bytes cut")]
    [InlineData("vendor/opf-format-corpus/pdfmaker9-word-distiller-aes128-no-copy.pdf", "startxref named off by seven bytes")]
    [InlineData("vendor/opf-format-corpus/pdfmaker9-word-distiller-aes128-no-copy.pdf", "its last 200 bytes cut")]
    public void A_damaged_copy_of_an_encrypted_document_is_refused_as_encrypted(string file, string damage)
    {
        // Each file keeps its /Encrypt in a cross-reference stream's dictionary. Damaged so that the index is rebuilt, the
        // rebuild merged only the dictionaries trailer keywords introduce, and opened the copy as unencrypted, handing out
        // its encrypted strings and streams: it merges a cross-reference stream's trailer keys too (#154).
        var bytes = Damaged(Corpus.Read(file), damage);

        FluentActions.Invoking(() => new PdfReader().Open(bytes)).Should().Throw<PdfEncryptedException>();
    }

    /// <summary>
    /// Gives <paramref name="file"/> damaged so that opening it rebuilds its index: its last <c>startxref</c> naming an
    /// offset seven bytes past the one it gives, or its last 200 bytes cut.
    /// </summary>
    private static byte[] Damaged(byte[] file, string damage)
    {
        if (damage == "its last 200 bytes cut")
        {
            return file[..^200];
        }

        var text = Encoding.Latin1.GetString(file);
        var keyword = text.LastIndexOf("startxref", StringComparison.Ordinal);
        var start = keyword + "startxref".Length;

        while (text[start] is ' ' or '\r' or '\n')
        {
            start++;
        }

        var end = start;

        while (char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        var offset = long.Parse(text[start..end], CultureInfo.InvariantCulture) + 7;
        return Encoding.Latin1.GetBytes(text[..start] + offset.ToString(CultureInfo.InvariantCulture) + text[end..]);
    }

    [Theory]
    [MemberData(nameof(AllDocuments))]
    public void Every_message_a_document_earns_is_printable_ascii_on_one_line_whatever_the_culture(string file)
    {
        // Persian writes a minus sign, a decimal and a group separator of its own, outside ASCII (#159): a message a
        // host prints or a log keeps reads the same under every culture, and quotes what the file wrote without
        // carrying a byte a terminal takes for a command.
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Every_message_a_document_earns_is_printable_ascii_on_one_line_whatever_the_culture)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        var culture = CultureInfo.CurrentCulture;
        var texts = new List<string>();

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            using var document = new PdfReader(OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(entry.File));
            ReadEverything(document);
            var report = new PdfValidator().Validate(document);

            foreach (var diagnostic in document.Diagnostics)
            {
                texts.Add(diagnostic.Message);
                texts.Add(diagnostic.ToString());
            }

            foreach (var finding in report.Findings)
            {
                texts.Add(finding.Message);
                texts.Add(finding.Remedy ?? string.Empty);
                texts.Add(finding.ToString());
            }

            texts.Add(report.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        texts.Where(text => text.Any(character => character is < ' ' or > '~')).Should().BeEmpty(
            $"{entry.Name}'s messages are printable ASCII on one line");
    }

    [Theory]
    [MemberData(nameof(LargeDocuments))]
    public void Opening_does_not_read_the_content_of(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Opening_does_not_read_the_content_of)),
            $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(entry.Expect.Encrypted, $"{entry.Name}: an encrypted document is refused at opening until M16");

        var source = new CountingSource(Corpus.Read(file));
        var size = source.Length;

        using var document = new PdfReader(OptionsFor(entry)).Open(source, ownsSource: false);
        document.Catalog.Required();

        var readAtOpen = source.BytesRead;

        // Indexing touches the header, the tail and the cross-reference sections — never the page content.
        readAtOpen.Should().BeLessThan(
            size / 4,
            $"{entry.Name}: opening read {readAtOpen} of {size} bytes, so content was read eagerly");
    }

    [Fact]
    public void Reading_every_page_of_the_largest_document_stays_within_its_memory_budget()
    {
        var entry = Corpus.Documents.Single(document => document.File == LargestDocument);
        var bytes = Corpus.Read(entry.File);

        // A first reading pays what any first call does once, the reader's statics and the names it interns, as much
        // as another test did not pay it first: measured after it, the figure is the document's alone (#193).
        using (var first = new PdfReader(OptionsFor(entry)).Open(bytes))
        {
            CountPages(first);
        }

        // Per-thread, not process-wide: the suite runs in parallel and a process-wide counter would
        // measure whatever else happens to be running.
        int pages;
        var before = GC.GetAllocatedBytesForCurrentThread();
        using (var document = new PdfReader(OptionsFor(entry)).Open(bytes))
        {
            pages = CountPages(document);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Asserted outside the measured span: the first assertion of a process pays for itself, and would be counted.
        pages.Should().Be(entry.Expect.Pages!.Value);

        // Indexing a thousand-page document and walking its whole page tree measured 2.4 MB when M01 closed, and
        // 3.2 MB on 2026-10-01, roughly 3.3 KB per page: proportional to the number of objects, not to the weight
        // of the content. Measured after a first reading on 2026-10-02, 3,347,320 bytes against 3,393,544 before it.
        // The budget leaves headroom for producer variation and fails loudly on a regression.
        allocated.Should().BeLessThan(
            4 * 1024 * 1024,
            $"indexing {entry.Name} allocated {allocated / 1024} KB");
    }

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public void Damaged_documents_are_recovered_as_far_as_an_independent_tool_recovers_them(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(
            entry.Expect.IsUnsupportedIn(nameof(Damaged_documents_are_recovered_as_far_as_an_independent_tool_recovers_them)),
            $"{entry.Name}: {entry.Expect.Unsupported}");

        var bytes = Corpus.Read(file);
        using var document = Timed(entry, "opening", () => new PdfReader(OptionsFor(entry)).Open(bytes));

        ExpectCatalog(document, entry, $"{entry.Name}: qpdf recovers a catalog here, so must we");
        Timed(entry, "reading every object of", () => ReadEverything(document));

        // Damage is never silent: the reader says what it worked around, and what it reads without a word — a
        // generation its entry gets wrong, a trailer without /Size — the validator reports (M02).
        var findings = Timed(entry, "validating", () => new PdfValidator().Validate(document)).Findings.Count;
        (document.Diagnostics.Count + findings).Should().BeGreaterThan(0, $"{entry.Name}: damage must never be silent");

        if (entry.Expect.Pages is { } expectedPages && entry.Expect.CatalogRecoverable)
        {
            Timed(entry, "walking the pages of", () => CountPages(document)).Should().Be(expectedPages, $"{entry.Name}: recovered page count");
        }
    }

    [Fact]
    public void A_rebuilt_index_records_the_generations_an_update_wrote()
    {
        // groff's startxref is wrong, and its index rebuilt. An update rewrote objects 45, 64, 65 and 304 under generation 1,
        // and references them so: the rebuilt entries record it, where they once said 0 (#118). qpdf's reconstruction
        // records 45/1, 64/1, 65/1 and 304/1 at the same offsets.
        using var document = new PdfReader().Open(Corpus.Read("vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf"));

        document.WasRepaired.Should().BeTrue();

        foreach (var number in (int[])[45, 64, 65, 304])
        {
            document.Reader.Index.TryGet(number, out var entry).Should().BeTrue();
            entry.Generation.Should().Be(1, $"object {number} is written {number} 1 obj");
        }
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/distiller7-pscript5-census-housing-units-2005.pdf", 14, 484, 3879, 1499)]
    [InlineData("vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf", 211, 1118, 1310, 3804)]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 237, 791, 3067, 2004)]
    public void A_flate_stream_that_turns_corrupt_keeps_what_libz_keeps_and_is_reported_at_the_byte_libz_meets_the_fault_in(
        string file,
        int number,
        int faultAt,
        int encoded,
        int kept)
    {
        // The figures are libz's, not the reader's: the input its inflater had taken and the bytes it had written when
        // it met the fault, "invalid distance too far back" in each — within a block, where the unit tests' streams
        // fault at the start of one. qpdf keeps none of these three streams, so its referee cannot say how much the
        // reader keeps of them: this does, on the corpus CI always has.
        using var document = new PdfReader().Open(Corpus.Read(file));
        var diagnostics = new PdfDiagnostics();

        var decoded = document.GetObject(number).AsStream().Required().Decode(diagnostics);

        decoded.Length.Should().Be(kept);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.FilterFailed);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Message.Should().Be(
            $"A Flate stream is corrupt at byte {faultAt} of its {encoded}; the {kept} bytes decoded before the fault was found were kept.");
    }

    [Fact]
    public void A_raised_reader_limit_raises_a_default_and_replaces_a_skip()
    {
        // Read raw, as the pins are: the only document with raised limits so far is remote, and the main job
        // never sees it otherwise.
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));

        foreach (var entry in manifest.RootElement.GetProperty("documents").EnumerateArray())
        {
            if (!entry.TryGetProperty("readerLimits", out var value))
            {
                continue;
            }

            var file = entry.GetProperty("file").GetString();
            var raised = value.Deserialize<CorpusReaderLimits>(ManifestOptions)!;
            var limits = LimitsFor(raised);

            // ADR 34: a valid document the defaults cannot read whole is read under a raised limit, not
            // skipped, and a limit set to its default, or below, raises nothing.
            entry.GetProperty("expect").TryGetProperty("unsupported", out _).Should().BeFalse(
                $"{file}: a document read under raised limits is read, not skipped");
            Raises(raised.MaxDecodedStreamLength, limits.MaxDecodedStreamLength, PdfReaderLimits.Default.MaxDecodedStreamLength, file);
            Raises(raised.MaxObjectLength, limits.MaxObjectLength, PdfReaderLimits.Default.MaxObjectLength, file);
            Raises(raised.MaxXRefSectionLength, limits.MaxXRefSectionLength, PdfReaderLimits.Default.MaxXRefSectionLength, file);
            Raises(raised.MaxXRefSectionCount, limits.MaxXRefSectionCount, PdfReaderLimits.Default.MaxXRefSectionCount, file);
            Raises(raised.MaxTrailerLength, limits.MaxTrailerLength, PdfReaderLimits.Default.MaxTrailerLength, file);
            Raises(raised.MaxIndexEntries, limits.MaxIndexEntries, PdfReaderLimits.Default.MaxIndexEntries, file);
            Raises(raised.MaxFilterChainLength, limits.MaxFilterChainLength, PdfReaderLimits.Default.MaxFilterChainLength, file);
            Raises(raised.MaxRebuildReadPasses, limits.MaxRebuildReadPasses, PdfReaderLimits.Default.MaxRebuildReadPasses, file);
            Raises(raised.MaxObjectStreamDecodePasses, limits.MaxObjectStreamDecodePasses, PdfReaderLimits.Default.MaxObjectStreamDecodePasses, file);
            Raises(raised.MaxNestingDepth, limits.MaxNestingDepth, PdfReaderLimits.Default.MaxNestingDepth, file);
            Raises(raised.MaxNestedLoads, limits.MaxNestedLoads, PdfReaderLimits.Default.MaxNestedLoads, file);
            Raises(raised.MaxSignatureClassifications, limits.MaxSignatureClassifications, PdfReaderLimits.Default.MaxSignatureClassifications, file);
            Raises(raised.MaxPageLabelLength, limits.MaxPageLabelLength, PdfReaderLimits.Default.MaxPageLabelLength, file);
            Raises(raised.MaxProfileDecodeLength, limits.MaxProfileDecodeLength, PdfReaderLimits.Default.MaxProfileDecodeLength, file);
            Raises(raised.MaxOutlineLength, limits.MaxOutlineLength, PdfReaderLimits.Default.MaxOutlineLength, file);
            Raises(raised.MaxPortfolioLength, limits.MaxPortfolioLength, PdfReaderLimits.Default.MaxPortfolioLength, file);
            Raises(raised.MaxImagePieces, limits.MaxImagePieces, PdfReaderLimits.Default.MaxImagePieces, file);
            Raises(raised.MaxSplitCatalogEntries, limits.MaxSplitCatalogEntries, PdfReaderLimits.Default.MaxSplitCatalogEntries, file);
            Raises(raised.MaxGeometryCopies, limits.MaxGeometryCopies, PdfReaderLimits.Default.MaxGeometryCopies, file);
            Raises(raised.MaxResourceSearchMemory, limits.MaxResourceSearchMemory, PdfReaderLimits.Default.MaxResourceSearchMemory, file);
            Raises(raised.MaxFontLength, limits.MaxFontLength, PdfReaderLimits.Default.MaxFontLength, file);
            Raises(raised.MaxCharstringOperations, limits.MaxCharstringOperations, PdfReaderLimits.Default.MaxCharstringOperations, file);
            limits.Should().NotBe(PdfReaderLimits.Default, $"{file}: readerLimits raises at least one limit");
        }

        static void Raises(int? raised, int applied, int byDefault, string? file)
        {
            if (raised is not null)
            {
                applied.Should().BeGreaterThan(byDefault, $"{file}: a limit in readerLimits raises its default");
            }
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(DocumentsReadUnderRaisedLimits))]
    public void A_document_read_under_raised_limits_reaches_a_default_one(string file)
    {
        // The negative control of readerLimits: under the defaults the document is cut, and says which
        // property to raise, so an override that is no longer needed does not outlive its reason.
        var entry = Corpus.Get(file);
        var raised = LimitsFor(entry.ReaderLimits!);

        using (var document = new PdfReader().Open(Corpus.Read(file)))
        {
            ReadEverything(document);
            var reached = document.Diagnostics.Where(diagnostic => diagnostic.Code.Value.StartsWith("limit.", StringComparison.Ordinal)).ToList();

            reached.Should().NotBeEmpty($"{entry.Name} is read under raised limits, so the defaults must cut it");
            reached.Should().OnlyContain(
                diagnostic => NamesARaisedLimit(diagnostic.Message, raised),
                $"{entry.Name}: each limit reached is one its entry raises");
        }

        // Opened to throw, the same document throws from whichever operation reaches the guard — here the
        // decoding, long after opening succeeded.
        using var strict = new PdfReader(PdfReaderOptions.Default with { ThrowOnLimit = true }).Open(Corpus.Read(file));
        var thrown = FluentActions.Invoking(() => ReadEverything(strict)).Should().Throw<PdfLimitExceededException>().Which;
        NamesARaisedLimit($"PdfReaderLimits.{thrown.LimitName}", raised).Should().BeTrue(
            $"{entry.Name}: {thrown.LimitName} is not among the limits its entry raises");
    }

    public static TheoryData<string> AllDocuments => Theory(Corpus.Paths);

    public static TheoryData<string> DocumentsReadUnderRaisedLimits =>
        Theory(Corpus.PathsWhere(document => document.ReaderLimits is not null));

    /// <summary>
    /// The options a corpus document is opened with: the defaults, with the limits its entry raises.
    /// Encrypted documents still throw, as <see cref="PdfReaderOptions.Default"/> has them.
    /// </summary>
    internal static PdfReaderOptions OptionsFor(CorpusDocument entry) =>
        entry.ReaderLimits is { } raised
            ? PdfReaderOptions.Default with { Limits = LimitsFor(raised) }
            : PdfReaderOptions.Default;

    private static PdfReaderLimits LimitsFor(CorpusReaderLimits raised)
    {
        var limits = PdfReaderLimits.Default;

        return limits with
        {
            MaxDecodedStreamLength = raised.MaxDecodedStreamLength ?? limits.MaxDecodedStreamLength,
            MaxStreamLength = raised.MaxStreamLength ?? limits.MaxStreamLength,
            MaxObjectLength = raised.MaxObjectLength ?? limits.MaxObjectLength,
            MaxXRefSectionLength = raised.MaxXRefSectionLength ?? limits.MaxXRefSectionLength,
            MaxXRefSectionCount = raised.MaxXRefSectionCount ?? limits.MaxXRefSectionCount,
            MaxTrailerLength = raised.MaxTrailerLength ?? limits.MaxTrailerLength,
            MaxIndexEntries = raised.MaxIndexEntries ?? limits.MaxIndexEntries,
            MaxFilterChainLength = raised.MaxFilterChainLength ?? limits.MaxFilterChainLength,
            MaxRebuildReadPasses = raised.MaxRebuildReadPasses ?? limits.MaxRebuildReadPasses,
            MaxObjectStreamDecodePasses = raised.MaxObjectStreamDecodePasses ?? limits.MaxObjectStreamDecodePasses,
            MaxNestingDepth = raised.MaxNestingDepth ?? limits.MaxNestingDepth,
            MaxNestedLoads = raised.MaxNestedLoads ?? limits.MaxNestedLoads,
            MaxContentCheckLength = raised.MaxContentCheckLength ?? limits.MaxContentCheckLength,
            MaxSignatureClassifications = raised.MaxSignatureClassifications ?? limits.MaxSignatureClassifications,
            MaxPageLabelLength = raised.MaxPageLabelLength ?? limits.MaxPageLabelLength,
            MaxProfileDecodeLength = raised.MaxProfileDecodeLength ?? limits.MaxProfileDecodeLength,
            MaxOutlineLength = raised.MaxOutlineLength ?? limits.MaxOutlineLength,
            MaxPortfolioLength = raised.MaxPortfolioLength ?? limits.MaxPortfolioLength,
            MaxImagePieces = raised.MaxImagePieces ?? limits.MaxImagePieces,
            MaxSplitCatalogEntries = raised.MaxSplitCatalogEntries ?? limits.MaxSplitCatalogEntries,
            MaxGeometryCopies = raised.MaxGeometryCopies ?? limits.MaxGeometryCopies,
            MaxResourceSearchMemory = raised.MaxResourceSearchMemory ?? limits.MaxResourceSearchMemory,
            MaxFontLength = raised.MaxFontLength ?? limits.MaxFontLength,
            MaxCharstringOperations = raised.MaxCharstringOperations ?? limits.MaxCharstringOperations,
        };
    }

    private static bool NamesARaisedLimit(string message, PdfReaderLimits raised)
    {
        var defaults = PdfReaderLimits.Default;

        return (raised.MaxDecodedStreamLength != defaults.MaxDecodedStreamLength && message.Contains("PdfReaderLimits.MaxDecodedStreamLength", StringComparison.Ordinal))
            || (raised.MaxStreamLength != defaults.MaxStreamLength && message.Contains("PdfReaderLimits.MaxStreamLength", StringComparison.Ordinal))
            || (raised.MaxObjectLength != defaults.MaxObjectLength && message.Contains("PdfReaderLimits.MaxObjectLength", StringComparison.Ordinal))
            || (raised.MaxXRefSectionLength != defaults.MaxXRefSectionLength && message.Contains("PdfReaderLimits.MaxXRefSectionLength", StringComparison.Ordinal))
            || (raised.MaxXRefSectionCount != defaults.MaxXRefSectionCount && message.Contains("PdfReaderLimits.MaxXRefSectionCount", StringComparison.Ordinal))
            || (raised.MaxTrailerLength != defaults.MaxTrailerLength && message.Contains("PdfReaderLimits.MaxTrailerLength", StringComparison.Ordinal))
            || (raised.MaxIndexEntries != defaults.MaxIndexEntries && message.Contains("PdfReaderLimits.MaxIndexEntries", StringComparison.Ordinal))
            || (raised.MaxFilterChainLength != defaults.MaxFilterChainLength && message.Contains("PdfReaderLimits.MaxFilterChainLength", StringComparison.Ordinal))
            || (raised.MaxRebuildReadPasses != defaults.MaxRebuildReadPasses && message.Contains("PdfReaderLimits.MaxRebuildReadPasses", StringComparison.Ordinal))
            || (raised.MaxObjectStreamDecodePasses != defaults.MaxObjectStreamDecodePasses && message.Contains("PdfReaderLimits.MaxObjectStreamDecodePasses", StringComparison.Ordinal))
            || (raised.MaxNestingDepth != defaults.MaxNestingDepth && message.Contains("PdfReaderLimits.MaxNestingDepth", StringComparison.Ordinal))
            || (raised.MaxNestedLoads != defaults.MaxNestedLoads && message.Contains("PdfReaderLimits.MaxNestedLoads", StringComparison.Ordinal))
            || (raised.MaxSignatureClassifications != defaults.MaxSignatureClassifications && message.Contains("PdfReaderLimits.MaxSignatureClassifications", StringComparison.Ordinal))
            || (raised.MaxPageLabelLength != defaults.MaxPageLabelLength && message.Contains("PdfReaderLimits.MaxPageLabelLength", StringComparison.Ordinal))
            || (raised.MaxProfileDecodeLength != defaults.MaxProfileDecodeLength && message.Contains("PdfReaderLimits.MaxProfileDecodeLength", StringComparison.Ordinal))
            || (raised.MaxOutlineLength != defaults.MaxOutlineLength && message.Contains("PdfReaderLimits.MaxOutlineLength", StringComparison.Ordinal))
            || (raised.MaxPortfolioLength != defaults.MaxPortfolioLength && message.Contains("PdfReaderLimits.MaxPortfolioLength", StringComparison.Ordinal))
            || (raised.MaxImagePieces != defaults.MaxImagePieces && message.Contains("PdfReaderLimits.MaxImagePieces", StringComparison.Ordinal))
            || (raised.MaxSplitCatalogEntries != defaults.MaxSplitCatalogEntries && message.Contains("PdfReaderLimits.MaxSplitCatalogEntries", StringComparison.Ordinal))
            || (raised.MaxGeometryCopies != defaults.MaxGeometryCopies && message.Contains("PdfReaderLimits.MaxGeometryCopies", StringComparison.Ordinal))
            || (raised.MaxResourceSearchMemory != defaults.MaxResourceSearchMemory && message.Contains("PdfReaderLimits.MaxResourceSearchMemory", StringComparison.Ordinal))
            || (raised.MaxFontLength != defaults.MaxFontLength && message.Contains("PdfReaderLimits.MaxFontLength", StringComparison.Ordinal))
            || (raised.MaxCharstringOperations != defaults.MaxCharstringOperations && message.Contains("PdfReaderLimits.MaxCharstringOperations", StringComparison.Ordinal));
    }

    /// <summary>
    /// A catalog where one can be recovered, and none where the file holds none: the reader recovers what
    /// is there and never invents what is not.
    /// </summary>
    private static void ExpectCatalog(PdfDocument document, CorpusDocument entry, string because)
    {
        if (entry.Expect.CatalogRecoverable)
        {
            document.Catalog.Required(because);
        }
        else
        {
            document.Catalog.Should().BeNull($"{entry.Name}: no object in the file is a catalog");
            entry.Expect.Pages.Should().BeNull($"{entry.Name}: a file without a catalog has no page count to expect");
        }
    }

    /// <summary>
    /// Lazy opening is promised for documents whose index can be read as written: rebuilding one means
    /// scanning the whole file, by definition. A cross-reference section the chain names away from its place is
    /// found by that same scan, so a document expected to report one is left out too.
    /// </summary>
    public static TheoryData<string> LargeDocuments =>
        Theory(Corpus.PathsWhere(document =>
            (document.Features.Contains("many-pages") || document.Features.Contains("dct-image"))
            && !document.Expect.IndexRebuilt
            && !document.Expect.Findings.Contains(PdfValidationRuleIds.XRefSectionShifted)
            && !document.Expect.Findings.Contains(PdfValidationRuleIds.XRefSectionUnconfirmed)));

    public static TheoryData<string> DamagedDocuments =>
        Theory(Corpus.PathsWhere(document => !document.Expect.Clean));

    private static TheoryData<string> Theory(IReadOnlyList<string> paths)
    {
        var data = new TheoryData<string>();

        foreach (var path in paths)
        {
            data.Add(path);
        }

        return data;
    }

    /// <summary>
    /// Runs one operation on a corpus document and holds the processor time it takes on this thread to
    /// <see cref="OperationBudget"/>; the file is read before, outside the time it is held to.
    /// </summary>
    private static T Timed<T>(CorpusDocument entry, string operation, Func<T> action)
    {
        var started = ThreadCpuTime.Used;
        var result = action();
        var used = ThreadCpuTime.Used - started;

        used.Should().BeLessThan(OperationBudget, $"{operation} {entry.Name} must not take unbounded time");
        return result;
    }

    /// <inheritdoc cref="Timed{T}(CorpusDocument, string, Func{T})"/>
    private static void Timed(CorpusDocument entry, string operation, Action action) =>
        Timed(entry, operation, () =>
        {
            action();
            return 0;
        });

    /// <summary>
    /// Resolves every object and decodes every stream, so that anything wrong with the file has had the
    /// chance to be noticed. Returns the number of decoded bytes, to keep the work from being elided.
    /// </summary>
    private static long ReadEverything(PdfDocument document)
    {
        long decoded = 0;

        foreach (var number in document.ObjectNumbers.ToList())
        {
            if (document.GetObject(number) is PdfStream stream && !stream.HasImageFilter())
            {
                decoded += stream.Decode(document.Diagnostics).Length;
            }
        }

        return decoded;
    }

    /// <summary>
    /// Counts the pages as the library's walk of the page tree counts them — each null or missing kid a page with
    /// nothing on it, as qpdf does (M02) —, and resolves each page's contents and resources, which exercises reference
    /// resolution and inherited structure across every producer in the corpus. The page API is M06's.
    /// </summary>
    private static int CountPages(PdfDocument document)
    {
        var walk = PageTreeWalk.Run(document);

        foreach (var (number, _) in walk.PageIndexes)
        {
            if (document.GetObject(number).AsDictionary() is { } page)
            {
                ResolvePageEntries(page);
            }
        }

        return walk.PageCount;
    }

    private static void ResolvePageEntries(PdfDictionary page)
    {
        _ = page.GetDictionary(PdfName.Resources);

        if (page.GetArray(PdfName.Contents) is { } contents)
        {
            for (var index = 0; index < contents.Count; index++)
            {
                _ = contents.Resolved(index);
            }
        }
        else
        {
            _ = page.Get(PdfName.Contents);
        }
    }

    private static string Describe(PdfDiagnostics diagnostics) =>
        diagnostics.Count == 0 ? "no diagnostics" : string.Join("; ", diagnostics.Select(entry => entry.ToString()));
}
