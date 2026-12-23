using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's acceptance through the assembly service (its eleventh slice): pages extracted alone, moved or turned keep what they
/// inherited, every document's pages extracted one by one and joined back show what they showed, annotations keep their
/// popups and active content is carried and reported, only a document's latest revision is copied, and the largest and the
/// most hostile remote documents are merged within their budgets.
/// </summary>
/// <remarks>
/// What qpdf and pdftotext say of the same documents is the integration suite's <c>InheritedPageRefereeTests</c>,
/// <c>PageCopyRefereeTests</c> and <c>LatestRevisionRefereeTests</c>.
/// </remarks>
public partial class CorpusAssemblyTests
{
    private static readonly PdfName Annots = PdfName.Get("Annots");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Parent = PdfName.Get("Parent");
    private static readonly PdfName Rotate = PdfName.Get("Rotate");
    private static readonly PdfName MediaBox = PdfName.Get("MediaBox");

    public static TheoryData<string> Inheriting => [.. AssemblyRoundTrips.Inheriting];

    [Theory]
    [MemberData(nameof(Inheriting))]
    public void Extracted_pages_keep_what_they_inherited(string file)
    {
        var token = TestContext.Current.CancellationToken;
        var options = CorpusReadingTests.OptionsFor(Corpus.Get(file));
        using var source = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token);

        foreach (var edit in AssemblyRoundTrips.EditInherited(Corpus.PathOf(file), options, token))
        {
            using var written = new PdfReader(options).Open(edit.Written);
            written.Pages.Count.Should().Be(edit.SourcePages.Length, $"{file}: {edit.Name}");

            for (var page = 0; page < edit.SourcePages.Length; page++)
            {
                var (before, after) = (source.Pages[(PdfPageIndex)edit.SourcePages[page]], written.Pages[(PdfPageIndex)page]);
                var turned = edit.Turned && page == 0;
                Differences(before, after, rotation: !turned, pruned: edit.Extracted).Should().BeEmpty($"{file}, {edit.Name}: page {page}");

                if (edit.Extracted)
                {
                    after.Dictionary.ContainsKey(MediaBox).Should().BeTrue($"{file}, {edit.Name}: its media box is its own");
                    after.Dictionary.ContainsKey(PdfName.Resources).Should().BeTrue($"{file}, {edit.Name}: its resources are its own");
                }

                if (turned)
                {
                    after.Rotate.Value.Should().Be((before.Rotate.Value + 90) % 360, $"{file}: {edit.Name}");
                    Keys(after.Dictionary).Should().BeEquivalentTo(
                        Keys(before.Dictionary).Append(Rotate.Value).Distinct(), $"{file}, {edit.Name}: a turn writes the page's own /Rotate alone");
                }
            }
        }
    }

    /// <summary>
    /// The committed documents with pages and a catalog to read: every page is extracted alone, so a remote document of
    /// thousands of pages would spend the nightly job's time bound on writing thousands of one-page documents.
    /// </summary>
    public static TheoryData<string> Committed => [.. Corpus.PathsWhere(document =>
        document.Origin != "remote" && document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Committed))]
    public void Extracting_and_rejoining_every_page_changes_nothing_visible(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Extracting_and_rejoining_every_page_changes_nothing_visible)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false };
        var joined = AssemblyRoundTrips.ExtractAndRejoin(Corpus.PathOf(file), options, TestContext.Current.CancellationToken);
        using var document = new PdfReader(options).Open(Corpus.PathOf(file));
        using var rejoined = new PdfReader(options).Open(joined);

        rejoined.Pages.Count.Should().Be(document.Pages.Count, $"{entry.Name}: every page comes back");

        for (var page = 0; page < document.Pages.Count; page++)
        {
            var (before, after) = (document.Pages[(PdfPageIndex)page], rejoined.Pages[(PdfPageIndex)page]);
            Differences(before, after, pruned: true).Should().BeEmpty($"{entry.Name}, page {page}");
            Contents(after).Should().Equal(Contents(before), $"{entry.Name}, page {page}: its content is copied as it was");
        }
    }

    [Fact]
    public void Annotations_keep_their_popups_and_active_content_is_carried()
    {
        const string Annotated = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf";
        const string Movie = "vendor/opf-format-corpus/pdfmaker9-word-distiller-embedded-quicktime.pdf";
        var token = TestContext.Current.CancellationToken;
        var assembler = new PdfAssembler();
        var output = new MemoryStream();

        var report = assembler.Write(
            assembler.Analyze([PdfAssemblyPart.FromFile(Corpus.PathOf(Annotated)), PdfAssemblyPart.FromFile(Corpus.PathOf(Movie))], cancellationToken: token),
            output,
            cancellationToken: token);
        using var merged = new PdfReader().Open(output.ToArray());
        using var annotated = new PdfReader().Open(Corpus.PathOf(Annotated));

        // Each markup's popup is on its page, and names it as its parent.
        var annotations = Annotations(merged.Pages[(PdfPageIndex)0]);
        var markups = annotations.Where(annotation => annotation.Value.ContainsKey(Popup)).ToList();
        markups.Select(markup => markup.Value.GetName(PdfName.Subtype)!.Value).Should().BeEquivalentTo(["Text", "Highlight"]);

        foreach (var (id, markup) in markups)
        {
            var popup = ((PdfReference)markup.GetRaw(Popup)!).Id;
            annotations.Should().ContainKey(popup, "the popup is listed on its markup's page");
            ((PdfReference)annotations[popup].GetRaw(Parent)!).Id.Should().Be(id, "the popup's parent is its markup");
        }

        // The named appearances come with their part, and the movie with its screen annotation and the rendition that plays it.
        NameTreeKeys(annotated, "AP").Should().NotBeEmpty();
        NameTreeKeys(merged, "AP").Should().Equal(NameTreeKeys(annotated, "AP"), "the named appearances are merged");

        var (screenId, screen) = Annotations(merged.Pages[(PdfPageIndex)1]).Single(annotation => annotation.Value.GetName(PdfName.Subtype)?.Value == "Screen");
        var rendition = screen.GetDictionary(PdfName.Get("A"))!;
        rendition.GetName(PdfName.Get("S"))!.Value.Should().Be("Rendition");
        ((PdfReference)rendition.GetRaw(PdfName.Get("AN"))!).Id.Should().Be(screenId, "the rendition plays the screen annotation it was copied with");

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ActiveContentCarried)
            .Which.Part.Should().Be(1, "the movie is reported where it is carried, never played");
    }

    /// <summary>The committed document an update removed text from, and the remote one saved nine times over.</summary>
    public static TheoryData<string> Updated => [.. Corpus.PathsWhere(document =>
        document.File is "vendor/us-federal/illustrator-irs-pub1-english.pdf" or "remote/us-states/powerbi-pdfium-acrobat-covid-dashboard-nine-updates.pdf")];

    [Theory]
    [MemberData(nameof(Updated))]
    public void Only_the_latest_revision_is_carried(string file)
    {
        var token = TestContext.Current.CancellationToken;
        var options = CorpusReadingTests.OptionsFor(Corpus.Get(file));
        using var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token);
        var latest = Streams(document);
        var earlier = new HashSet<string>(StringComparer.Ordinal);
        var history = document.GetRevisions(cancellationToken: token);

        foreach (var revision in history.Revisions.Take(history.Revisions.Count - 1))
        {
            using var view = revision.Open();
            earlier.UnionWith(Streams(view));
        }

        earlier.ExceptWith(latest);
        earlier.Should().NotBeEmpty($"{file}: an earlier revision reaches streams the latest does not");

        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = options });
        var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(Corpus.PathOf(file))], cancellationToken: token), output, cancellationToken: token);
        using var merged = new PdfReader().Open(output.ToArray());

        merged.Pages.Count.Should().Be(document.Pages.Count);
        Streams(merged).Should().NotIntersectWith(earlier, $"{file}: nothing only an earlier revision reaches is copied");
    }

    /// <summary>
    /// M06's acceptance on the largest remote document, the United States Code's Title 42 (9,302 pages, 37.6 MB, signed):
    /// twenty pages extracted from its start, middle and end, the retained heap measured inside the write at every tenth of
    /// the output. A nested class, so that it runs alone in the <see cref="TimingCollection"/>: it measures the heap of the
    /// whole process, which a test running beside it would move.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class LargestDocument
    {
        /// <summary>
        /// The most the retained heap may stand above what it was before the write: about twice the 11.6 MB measured on
        /// 2026-12-15, the index of the document's 9,302 pages and the reader's caches — the same for four pages, twenty or two
        /// hundred, from a file of 37.6 MB. Bounded from above only: memory the process lets go of during the write can only
        /// lower the measure (<see cref="TimingCollection"/>).
        /// </summary>
        private const long Ceiling = 24L * 1024 * 1024;

        /// <summary>The checkpoints inside the write: every tenth of the output.</summary>
        private static readonly int[] Tenths = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

        /// <summary>The remote United States Code, Title 42, once fetched.</summary>
        public static TheoryData<string> Largest => [.. Corpus.PathsWhere(document => document.File == "remote/govinfo/us-code-2023-title42.pdf")];

        [Theory(SkipTestWithoutData = true)]
        [MemberData(nameof(Largest))]
        public void Extracting_from_the_largest_document_holds_its_budget(string file)
        {
            var assembler = new PdfAssembler(new PdfAssemblyOptions
            {
                ReaderOptions = CorpusReadingTests.OptionsFor(Corpus.Get(file)),
                CertifiedParts = PdfCertifiedPartPolicy.Insist,
            });

            var (peak, report, written) = Extract(assembler, file, 5);
            TestContext.Current.TestOutputHelper?.WriteLine($"{file}: 20 pages extracted, the retained heap at most {peak:N0} B over what it was before the write.");

            using var document = new PdfReader().Open(written);
            document.Pages.Count.Should().Be(20);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Should().ContainSingle()
                .Which.Message.Should().Contain("USGPOSignature");
            report.Contains(PdfOperationCode.CertificationVoided).Should().BeTrue("the caller insisted on copying a certified document");
            peak.Should().BeLessThan(Ceiling, "the write holds the document's page index and a page at a time, not the document");
        }

        /// <summary>
        /// Extracts <paramref name="each"/> pages from the start, the middle and the end of <paramref name="file"/>'s, and
        /// gives the highest retained heap the write stood at over the heap before it, its report and its bytes.
        /// </summary>
        private static (long Peak, PdfOperationReport Report, byte[] Written) Extract(PdfAssembler assembler, string file, int each)
        {
            var token = TestContext.Current.CancellationToken;
            var part = PdfAssemblyPart.FromFile(Corpus.PathOf(file), new PdfAssemblyPartOptions
            {
                Pages =
                [
                    new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(each - 1)),
                    new PdfPageRange((PdfPageIndex)3100, (PdfPageIndex)(3100 + each - 1)),
                    new PdfPageRange((PdfPageIndex)6200, (PdfPageIndex)(6200 + each - 1)),
                    new PdfPageRange((PdfPageIndex)(9302 - each), (PdfPageIndex)9301),
                ],
            });
            var plan = assembler.Analyze([part], cancellationToken: token);
            var written = new MemoryStream();
            var clock = Stopwatch.StartNew();
            var report = assembler.Write(plan, written, cancellationToken: token);
            clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "the corpus's budget for one operation on a document (#193)");

            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(written.Length, Tenths);
            _ = assembler.Write(plan, output, cancellationToken: token);
            output.Checkpoints.Should().HaveCount(Tenths.Length);
            return (output.Checkpoints.Max() - before, report, written.ToArray());
        }
    }

    /// <summary>The remote EU DSS document whose signature widget is its own parent, once fetched.</summary>
    public static TheoryData<string> SelfParent => [.. Corpus.PathsWhere(document => document.File == "remote/eu-dss/dss-signed-widget-self-parent-startxref-past-eof.pdf")];

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(SelfParent))]
    public void Hostile_field_trees_end_in_a_report(string file)
    {
        var token = TestContext.Current.CancellationToken;
        var path = Corpus.PathOf(file);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = CorpusReadingTests.OptionsFor(Corpus.Get(file)) });
        var output = new MemoryStream();
        var clock = Stopwatch.StartNew();

        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(path), PdfAssemblyPart.FromFile(path)], cancellationToken: token), output, cancellationToken: token);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "a widget that is its own parent ends the walk");
        using var merged = new PdfReader().Open(output.ToArray());
        merged.Pages.Count.Should().Be(2);

        for (var page = 0; page < 2; page++)
        {
            var widget = (PdfReference)merged.Pages[(PdfPageIndex)page].Dictionary.GetArray(Annots)![0];
            var field = (PdfReference)((PdfDictionary)widget.Resolve()).GetRaw(Parent)!;
            field.Id.Should().NotBe(widget.Id, $"page {page}: a walk up from the widget leaves it");
            ((PdfDictionary)field.Resolve()).ContainsKey(Parent).Should().BeFalse($"page {page}: and ends at its field");
        }

        report.Entries.Where(entry => entry.Code == PdfOperationCode.FieldTreeRepaired).Should().SatisfyRespectively(
            first => (first.Part, first.Message).Should().Be((0, Repaired)),
            second => (second.Part, second.Message).Should().Be((1, Repaired)));
        report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => entry.Part).Should().Equal(0, 1);
    }

    /// <summary>What the self-parent widget's part reports: its one link that names another parent than its field.</summary>
    private const string Repaired =
        "The form's field tree was repaired: 1 link of it names a field met already, or a parent other than the field that lists it. Each field is written once, under the field that lists it first.";


    /// <summary>What differs between two pages' boxes, rotation, user unit and resources, as the library resolves them.</summary>
    private static List<string> Differences(PdfPage before, PdfPage after, bool rotation = true, bool pruned = false)
    {
        // An extraction leaves behind the resources no content names (M07, slice 2): those the page's own names are there.
        var content = pruned ? Written(before) : null;
        var differences = new List<string>();
        Expect(differences, "media box", before.MediaBox, after.MediaBox);
        Expect(differences, "crop box", before.CropBox, after.CropBox);
        Expect(differences, "bleed box", before.BleedBox, after.BleedBox);
        Expect(differences, "trim box", before.TrimBox, after.TrimBox);
        Expect(differences, "art box", before.ArtBox, after.ArtBox);
        Expect(differences, "user unit", before.UserUnit, after.UserUnit);

        if (rotation)
        {
            Expect(differences, "rotation", before.Rotate, after.Rotate);
        }

        // A page with no resources shows what one with an empty dictionary does: a copy writes the entry ISO 32000 requires.
        if (!pruned)
        {
            Expect(differences, "resource categories", string.Join(' ', Present(before.Resources)), string.Join(' ', Present(after.Resources)));
        }

        if (before.Resources is { } resources)
        {
            foreach (var (category, names) in resources)
            {
                // A name whose object the file lacks names nothing, and a copy writes no entry for it.
                var (expected, actual) = (Present(names.AsDictionary()), Present(after.Resources?.GetDictionary(category)));

                if (content is not null)
                {
                    _ = expected.RemoveAll(name => !actual.Contains(name) && !Regex.IsMatch(content, $@"/{Regex.Escape(name)}(?![^\s()<>\[\]{{}}/%])"));
                }

                if (!expected.SequenceEqual(actual))
                {
                    differences.Add($"/{category.Value}: {string.Join(' ', expected)}, then {string.Join(' ', actual)}");
                }
            }
        }

        return differences;
    }

    /// <summary>A page's content, decoded as far as it is.</summary>
    private static string Written(PdfPage page) => string.Join('\n', (page.Dictionary.Get(PdfName.Contents) switch
    {
        PdfArray pieces => pieces.Select(piece => piece.Resolve()),
        { } one => [one],
        null => [],
    }).OfType<PdfStream>().Select(piece => System.Text.Encoding.Latin1.GetString(piece.Decode().Span)));

    private static void Expect<T>(List<string> differences, string what, T before, T after)
    {
        if (!EqualityComparer<T>.Default.Equals(before, after))
        {
            differences.Add($"{what}: {before}, then {after}");
        }
    }

    /// <summary>A dictionary's keys, in order; none for no dictionary.</summary>
    private static List<string> Keys(PdfDictionary? dictionary)
    {
        var keys = new List<string>();

        if (dictionary is null)
        {
            return keys;
        }

        foreach (var (key, _) in dictionary)
        {
            keys.Add(key.Value);
        }

        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    /// <summary>The keys of a dictionary whose values are something, in order; none for no dictionary.</summary>
    private static List<string> Present(PdfDictionary? dictionary)
    {
        var keys = new List<string>();

        if (dictionary is null)
        {
            return keys;
        }

        foreach (var (key, value) in dictionary)
        {
            if (value.Resolve() is not PdfNull)
            {
                keys.Add(key.Value);
            }
        }

        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    /// <summary>The SHA-256 of each content stream of <paramref name="page"/>, as written, in order.</summary>
    private static List<string> Contents(PdfPage page)
    {
        var hashes = new List<string>();

        switch (page.Dictionary.Get(PdfName.Get("Contents")))
        {
            case PdfStream stream:
                hashes.Add(Convert.ToHexString(SHA256.HashData(stream.GetRawBytes().Span)));
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    hashes.Add(array.Resolved(i) is PdfStream part ? Convert.ToHexString(SHA256.HashData(part.GetRawBytes().Span)) : "none");
                }

                break;
        }

        return hashes;
    }

    /// <summary>The annotations <paramref name="page"/> lists, by the object each is.</summary>
    private static Dictionary<PdfObjectId, PdfDictionary> Annotations(PdfPage page)
    {
        var annotations = new Dictionary<PdfObjectId, PdfDictionary>();

        foreach (var annotation in page.Dictionary.GetArray(Annots) ?? [])
        {
            if (annotation is PdfReference reference && reference.Resolve() is PdfDictionary dictionary)
            {
                annotations[reference.Id] = dictionary;
            }
        }

        return annotations;
    }

    /// <summary>The keys of the catalog's <c>/Names</c> tree <paramref name="tree"/>, leaves and kids walked, in order.</summary>
    private static List<string> NameTreeKeys(PdfDocument document, string tree)
    {
        var keys = new List<string>();
        var pending = new Stack<PdfDictionary>();

        if (document.Catalog?.GetDictionary(PdfName.Get("Names"))?.GetDictionary(PdfName.Get(tree)) is { } root)
        {
            pending.Push(root);
        }

        while (pending.TryPop(out var node))
        {
            if (node.GetArray(PdfName.Get("Names")) is { } names)
            {
                for (var i = 0; i < names.Count; i += 2)
                {
                    keys.Add(((PdfString)names.Resolved(i)).ToText());
                }
            }

            foreach (var kid in node.GetArray(PdfName.Kids) ?? [])
            {
                if (kid.Resolve() is PdfDictionary child)
                {
                    pending.Push(child);
                }
            }
        }

        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    /// <summary>The SHA-256 of every stream the trailer of <paramref name="document"/> reaches, its data as written.</summary>
    private static HashSet<string> Streams(PdfDocument document)
    {
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObject>();
        pending.Push(document.Trailer);

        while (pending.TryPop(out var value))
        {
            switch (value)
            {
                case PdfReference reference:
                    if (visited.Add(reference.Id))
                    {
                        pending.Push(document.GetObject(reference.Id));
                    }

                    break;
                case PdfStream stream:
                    _ = hashes.Add(Convert.ToHexString(SHA256.HashData(stream.GetRawBytes().Span)));
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        pending.Push(entry);
                    }

                    break;
                case PdfArray array:
                    foreach (var item in array)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }

        return hashes;
    }
}
