using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every document not encrypted, saved as an incremental update (M03, slice 6): an empty change set writes the file as it
/// is, an edit leaves the file a byte-identical prefix of the output, which reopens without repair and reads the edit; the
/// signed documents keep every signature over the bytes it covered; and the update shapes the acceptance conditions name get
/// a section of their newest's kind, whose <c>/Prev</c> lands on it.
/// </summary>
public sealed class CorpusIncrementalTests
{
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");

    /// <summary>
    /// Whether the trailer's <c>/Root</c> names a catalog object. An update of a document with none writes the edit of
    /// <c>/Info</c> but no packet, which a catalog would have to name, and refuses to raise the version, which only the
    /// catalog's <c>/Version</c> can carry (<see cref="PdfWriteException"/>); the reader rebuilds the index of what it wrote,
    /// as of the original, looking for a catalog.
    /// </summary>
    private static bool HasCatalogObject(PdfDocument document) => document.Catalog is not null;

    public static TheoryData<string> UpdatableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    public static TheoryData<string> SignedDocuments =>
    [
        "vendor/us-federal/itext-govinfo-us-code-certified.pdf",
        "vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf",
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf",
        "vendor/node-signpdf/skia-chrome74-node-signpdf-reason-contains-trailer.pdf",
        "vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf",
        "vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "documents/signed/pyhanko-contract-fr-signed.pdf",
        "documents/signed/pyhanko-contract-certified-p2-filled-countersigned.pdf",
        "documents/signed/pyhanko-contract-certified-p1-dss-doc-timestamp.pdf",
        "documents/signed/pyhanko-contract-certified-p2-annotated.pdf",
        "documents/signed/pyhanko-contract-certified-p3-annotated.pdf",
        "documents/signed/pyhanko-contract-locked-field-changed.pdf",
        "documents/signed/pyhanko-contract-shadow-hide.pdf",
        "documents/signed/pyhanko-contract-shadow-replace-font.pdf",
        "documents/signed/pyhanko-contract-shadow-replace-field.pdf",
        "documents/signed/pyhanko-contract-shadow-hide-and-replace.pdf",
        "documents/signed/pyhanko-contract-incremental-saving-attack.pdf",
        "documents/signed/pyhanko-contract-signature-wrapping.pdf",
        "documents/signed/pyhanko-contract-universal-signature-forgery.pdf",
        "documents/signed/pyhanko-contract-signature-in-object-stream.pdf",
        .. Corpus.RemoteSigned,
    ];

    public static TheoryData<string> UpdateShapes =>
    [
        "documents/invoice/word-invoice-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/us-federal/indesign-irs-pub1-russian.pdf",
        "vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf",
        "vendor/uk-ogl/pdfmaker25-home-office-eia.pdf",
        "vendor/us-federal/illustrator-irs-pub1-english.pdf",
        "vendor/node-signpdf/skia-chrome74-node-signpdf-reason-contains-trailer.pdf",
        "documents/damaged/invoice-junk-prefix.pdf",
        "vendor/pdf-association/handwritten-dual-startxref.pdf",
        "vendor/opf-format-corpus/quartz-word-mac2011-lorem-ipsum.pdf",
    ];

    [Theory]
    [MemberData(nameof(UpdatableDocuments))]
    public void An_update_leaves_the_original_bytes_untouched(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(An_update_leaves_the_original_bytes_untouched)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);

        var unchanged = new MemoryStream();
        var nothing = document.Save(unchanged, Incremental);
        unchanged.ToArray().Should().Equal(input, $"an empty change set writes {entry.Name} as it is");
        nothing.BytesWritten.Should().Be(input.Length);
        nothing.ObjectsWritten.Should().Be(0);

        var output = Edit(document, out var result);
        output.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{entry.Name} is a byte-identical prefix of its update");
        result.BytesWritten.Should().Be(output.Length);
        result.Mode.Should().Be(PdfSaveMode.Incremental);

        using var updated = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output);
        // The edit of /Info is brought into the packet, where there is one the library edits — and, in 2.0, only there.
        var edited = HasCatalogObject(document) && !result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved) && !result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataConflict);

        if (result.Version != PdfVersion.Pdf20 || !edited)
        {
            updated.Info.GetText(Title).Should().Be("Updated", $"{entry.Name} updated reads the edit");
        }

        if (edited)
        {
            Pdf20MetadataTests.PacketOf(updated).ValueOf(XmpProperty.Title).Should().Be("Updated", $"{entry.Name} updated keeps its packet in step");
        }
        if (HasCatalogObject(document))
        {
            updated.WasRepaired.Should().BeFalse($"{entry.Name} updated opens without repair");
        }
        else
        {
            // The appended section is read as written; the reader rebuilds all the same, looking for the catalog the file
            // does not have.
            updated.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefSectionMissing, $"{entry.Name} updated has a section where its startxref says");
        }

        PageTreeWalk.Run(updated).PageCount.Should().Be(PageTreeWalk.Run(document).PageCount, $"{entry.Name} updated keeps its pages");
        updated.WasRepaired.Should().Be(!HasCatalogObject(document), $"{entry.Name} updated reads its pages without repair");
    }

    [Theory]
    [MemberData(nameof(SignedDocuments))]
    public void Existing_signatures_still_cover_their_byte_range(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Existing_signatures_still_cover_their_byte_range)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var before = ByteRanges(document);
        before.Should().NotBeEmpty($"{entry.Name} is signed");

        var output = Edit(document, out var result);
        using var updated = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output);

        // The /Title edit is a change of the metadata alone, which only a certification forbids: on a file without one, the
        // write guard lets it through with no report, though these tests insist.
        var signatures = entry.Expect.Signatures ?? [];

        if (signatures.All(signature => signature.DocMdp is null))
        {
            result.Diagnostics.Should().NotContain(report => report.Code == Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated, $"{entry.Name} holds no certification");
        }
        else if (signatures.Any(signature => signature.DocMdp is not null && signature.Revision == signatures.Max(other => other.Revision) && signature.Coverage == "ENTIRE_FILE") && !entry.Expect.Encrypted)
        {
            // A certification over the whole file, nothing after it: the edit alone is the change it forbids, written because
            // these tests insist, and reported.
            result.Diagnostics.Should().Contain(report => report.Code == Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated, $"{entry.Name}'s certification forbids a change of its metadata alone");
        }

        ByteRanges(updated).Should().BeEquivalentTo(before, options => options.WithStrictOrdering(), $"each signature of {entry.Name} names the range it named");

        // A range that already ran past the original's end — DSS's damaged file, its manifest says byterange-past-eof — named
        // bytes no file held: it covers the update's bytes now, but signed nothing whole before.
        before.Should().OnlyContain(range => range[2] + range[3] <= input.Length || entry.Features.Contains("byterange-past-eof"), $"each range of {entry.Name} lies in the bytes the update copied");
    }

    [Theory]
    [MemberData(nameof(UpdateShapes))]
    public void An_update_follows_the_shape_of_the_file(string file)
    {
        var entry = Corpus.Get(file);
        var input = Corpus.Read(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(input);
        var (newestOffset, newestKind) = NewestSection(input);
        var header = Encoding.Latin1.GetString(input).IndexOf("%PDF-", StringComparison.Ordinal);

        var output = Edit(document, out var result);
        using var updated = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output);
        var appended = updated.Reader.Structure.Sections[0];

        appended.Kind.Should().Be(newestKind, $"the section appended to {entry.Name} is of the kind its newest is");
        result.CrossReference.Stream.Should().Be(newestKind == XRefSectionKind.Stream);
        appended.WasRelocated.Should().BeFalse($"the startxref appended to {entry.Name} names its section");
        appended.Offset.Should().BeGreaterThanOrEqualTo(input.Length, $"the section appended to {entry.Name} follows its bytes");
        appended.Trailer!.GetInteger(PdfName.Get("Prev")).Should().Be(newestOffset - header, $"the /Prev appended to {entry.Name} names its newest section in its frame");
        appended.Trailer!.ContainsKey(PdfName.Get("XRefStm")).Should().BeFalse();
        updated.Reader.Structure.Sections[1].Offset.Should().Be(newestOffset, $"the chain of {entry.Name} updated goes on at its newest section");
        updated.Reader.Structure.Sections[1].WasRelocated.Should().BeFalse($"the /Prev appended to {entry.Name} names its newest section where it is");
        updated.WasRepaired.Should().BeFalse();
        PageTreeWalk.Run(updated).PageCount.Should().Be(PageTreeWalk.Run(document).PageCount, $"{entry.Name} updated keeps its pages");
    }

    [Theory]
    [MemberData(nameof(UpdatableDocuments))]
    public void An_update_raised_to_2_0_carries_the_metadata_in_xmp(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(An_update_raised_to_2_0_carries_the_metadata_in_xmp)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var original = new PdfReader(options).Open(Corpus.Read(file));
        var output = new MemoryStream();

        if (!HasCatalogObject(original))
        {
            FluentActions.Invoking(() => original.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 })).Should().Throw<PdfWriteException>($"{entry.Name} has no catalog to carry /Version");
            output.Length.Should().Be(0, $"nothing of {entry.Name} is written");
            return;
        }

        var result = original.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 });

        result.Version.Should().Be(PdfVersion.Pdf20);

        if (original.Version == PdfVersion.Pdf20)
        {
            // A file that declares 2.0 already, with no edit, is written as it is, byte for byte: nothing the update writes
            // could carry its /Info, which a full rewrite in 2.0 carries (CorpusVersionTests).
            output.ToArray().Should().Equal(Corpus.Read(file), $"{entry.Name}, in 2.0 already and not edited, is written as it is");
            return;
        }

        using var updated = new PdfReader(options).Open(output.ToArray());
        updated.WasRepaired.Should().BeFalse($"{entry.Name} updated in 2.0 needs no repair");
        CorpusVersionTests.CarriesMetadataInXmp(entry.Name, original, result, updated);
    }

    /// <summary>
    /// An incremental update that insists: what these tests assert is what an update keeps of the file's bytes, not what a
    /// signature's permissions allow, which the write guard judges (M04 slice 9) and an /Info edit under a certification breaks.
    /// </summary>
    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };

    /// <summary>Sets <paramref name="document"/>'s <c>/Title</c> to <c>Updated</c>, and saves it as an incremental update.</summary>
    private static byte[] Edit(PdfDocument document, out PdfSaveResult result)
    {
        var info = document.Info?.Clone() ?? new PdfDictionary();
        info.Set(Title, PdfString.FromText("Updated"));
        document.SetInfo(info);

        var output = new MemoryStream();
        result = document.Save(output, Incremental);
        return output.ToArray();
    }

    /// <summary>
    /// The newest section as the file's bytes say, not as the reader found it: where the last <c>startxref</c> points, in
    /// the header's frame, and its kind from what stands there past the white space a writer may leave before it
    /// (node-signpdf's points a line early) — the <c>xref</c> keyword of a table, or the object that holds a stream.
    /// </summary>
    private static (long Offset, XRefSectionKind Kind) NewestSection(byte[] input)
    {
        var text = Encoding.Latin1.GetString(input);
        var header = text.IndexOf("%PDF-", StringComparison.Ordinal);
        var named = Regex.Match(text[text.LastIndexOf("startxref", StringComparison.Ordinal)..], @"^startxref\s+(\d+)");
        named.Success.Should().BeTrue();
        var offset = header + long.Parse(named.Groups[1].Value, CultureInfo.InvariantCulture);
        var at = (int)offset;

        while (text[at] is ' ' or '\t' or '\r' or '\n' or '\f' or '\0')
        {
            at++;
        }

        if (text.AsSpan(at).StartsWith("xref", StringComparison.Ordinal))
        {
            return (offset, XRefSectionKind.Table);
        }

        Regex.IsMatch(text.AsSpan(at, 32), @"^\d+\s+\d+\s+obj").Should().BeTrue("a startxref names a table or the object of a stream");
        return (offset, XRefSectionKind.Stream);
    }

    /// <summary>The <c>/ByteRange</c> of each signature dictionary the document holds, in the order of their numbers.</summary>
    private static List<long[]> ByteRanges(PdfDocument document)
    {
        var ranges = new List<(int Number, long[] Range)>();

        foreach (var number in document.ObjectNumbers)
        {
            if (document.GetObject(number) is PdfDictionary dictionary && dictionary.Get(ByteRange) is PdfArray { Count: 4 } range
                && range.All(item => item is PdfInteger))
            {
                ranges.Add((number, [.. range.Select(item => ((PdfInteger)item).Value)]));
            }
        }

        return [.. ranges.OrderBy(pair => pair.Number).Select(pair => pair.Range)];
    }
}
