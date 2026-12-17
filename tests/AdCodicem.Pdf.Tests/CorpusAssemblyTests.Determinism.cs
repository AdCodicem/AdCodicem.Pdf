using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>M06's assembly is deterministic (invariant 6): the same parts and options, written twice, give the same bytes.</summary>
public partial class CorpusAssemblyTests
{
    /// <summary>
    /// The merges of the acceptance table — forms, a contract and its exhibits, attached files, signed parts, page labels,
    /// tagged documents, conformance claims, annotations and the catalog's keys —, each set's files separated by a bar.
    /// </summary>
    public static TheoryData<string> MergedSets => new()
    {
        "documents/form/pyhanko-subscription-form-filled-dupont.pdf|documents/form/pyhanko-subscription-form-filled-martin.pdf|vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        "documents/contract/chromium-contract-fr.pdf|documents/contract/qpdf-exhibits-list-fr-uri-base.pdf|vendor/pikepdf/handwritten-cyclic-toc.pdf",
        "documents/invoice/qpdf-invoice-with-facturx-xml.pdf|vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf|vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf",
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf|vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf|vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf|vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf|vendor/docentric/fop-factur-x-visualization.pdf|vendor/pdf-association/handwritten-utf16le-strings.pdf|vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf",
        "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf|vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf|vendor/pdf-association/indesign15-pdfua1-form.pdf",
        "vendor/verapdf/pdfa1b-annotations-pass.pdf|vendor/verapdf/pdfa2b-content-pass.pdf",
        "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf|vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf|vendor/us-federal/omniform-usda-rd1924-5-hidden-widgets.pdf",
        "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf|vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf|vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
    };

    [Theory]
    [MemberData(nameof(MergedSets))]
    public void Assembly_is_deterministic(string set)
    {
        var token = TestContext.Current.CancellationToken;
        var parts = new List<PdfAssemblyPart>();
        var files = set.Split('|');

        for (var i = 0; i < files.Length; i++)
        {
            parts.Add(PdfAssemblyPart.FromFile(Corpus.PathOf(files[i]), new PdfAssemblyPartOptions { Title = $"Part {i}" }));
        }

        var first = Merge(parts, token);
        var second = Merge(parts, token);

        first.Should().Equal(second, "the same parts and options write the same bytes, each write by an assembler of its own");
    }

    [Theory]
    [MemberData(nameof(MergedSets))]
    public async Task An_asynchronous_write_gives_the_synchronous_write_s_bytes_a_buffer_at_a_time(string set)
    {
        var token = TestContext.Current.CancellationToken;
        var parts = new List<PdfAssemblyPart>();
        var files = set.Split('|');

        for (var i = 0; i < files.Length; i++)
        {
            parts.Add(PdfAssemblyPart.FromFile(Corpus.PathOf(files[i]), new PdfAssemblyPartOptions { Title = $"Part {i}" }));
        }

        var assembler = Assembler();
        var plan = assembler.Analyze(parts, cancellationToken: token);
        var output = new AsyncOnlyWriteStream(yields: true);

        var report = await assembler.WriteAsync(plan, output, cancellationToken: token);

        output.Written.Should().Equal(Merge(parts, token), "the asynchronous write settles its streams where the synchronous one does");
        report.Entries.Should().Equal(assembler.Write(plan, Stream.Null, cancellationToken: token).Entries);
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the buffer as it fills, not the document");
    }

    [Fact]
    public void Any_plan_drawn_from_the_corpus_writes_the_same_bytes_twice()
    {
        // Parts drawn from the documents of the merged sets, each with its ranges and options, under any assembly options: two
        // writes, each by an assembler of its own, give the same bytes, or the same refusal.
        var token = TestContext.Current.CancellationToken;
        var written = 0;

        Check.One(DeterminismSettings, Prop.ForAll(Plans().ToArbitrary(), plan =>
        {
            var (parts, options) = plan;
            var first = Outcome(parts, options, token);
            var second = Outcome(parts, options, token);

            if (first.Bytes is not null)
            {
                written++;
            }

            return first.Refusal == second.Refusal
                && (first.Bytes is null ? second.Bytes is null : second.Bytes is not null && first.Bytes.AsSpan().SequenceEqual(second.Bytes));
        }));

        written.Should().BeGreaterThan(DeterminismPlans / 2, "most plans drawn write a document, not a refusal");
    }

    /// <summary>How many plans the property draws.</summary>
    private const int DeterminismPlans = 24;

    /// <summary>The property's settings: its draws replayed alike on every run.</summary>
    private static Config DeterminismSettings =>
        Config.QuickThrowOnFailure.WithMaxTest(DeterminismPlans).WithReplay(0x1034_0006UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    /// <summary>The documents of the merged sets, of at most 400 KB, with their pages.</summary>
    private static (string File, int Pages)[] Pool()
    {
        var files = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var row in MergedSets)
        {
            foreach (var file in row.Data.Split('|'))
            {
                if (new FileInfo(Corpus.PathOf(file)).Length <= 400 * 1024)
                {
                    _ = files.Add(file);
                }
            }
        }

        return [.. files.Select(file => (file, Corpus.Get(file).Expect.Pages!.Value))];
    }

    /// <summary>Plans of one to four parts and the assembly's options.</summary>
    private static Gen<(PdfAssemblyPart[] Parts, PdfAssemblyOptions Options)> Plans()
    {
        var pool = Pool();
        var part =
            from document in Gen.Elements(pool)
            from pages in Ranges(document.Pages)
            from title in Gen.Elements<string?>(null, "Part")
            from outline in Gen.Elements(PdfOutlinePlacement.Keep, PdfOutlinePlacement.Nest, PdfOutlinePlacement.Drop)
            from prefix in Gen.Elements<string?>(null, "A-")
            from fields in Gen.Elements<string?>(null, "group")
            select PdfAssemblyPart.FromFile(
                Corpus.PathOf(document.File),
                new PdfAssemblyPartOptions { Pages = pages, Title = title, Outline = outline, LabelPrefix = prefix, FieldGroupName = fields });
        var options =
            from signed in Gen.Elements(PdfSignedPartPolicy.CarryUnsigned, PdfSignedPartPolicy.AttachOriginal, PdfSignedPartPolicy.Refuse)
            from certified in Gen.Elements(PdfCertifiedPartPolicy.Refuse, PdfCertifiedPartPolicy.Insist)
            from fields in Gen.Elements(PdfFieldCollisionPolicy.Rename, PdfFieldCollisionPolicy.Nest, PdfFieldCollisionPolicy.Join, PdfFieldCollisionPolicy.Refuse)
            from structure in Gen.Elements(PdfStructurePolicy.Nest, PdfStructurePolicy.Keep, PdfStructurePolicy.Drop)
            from labels in Gen.Elements(PdfPageLabelPlan.Keep, PdfPageLabelPlan.Continuous, PdfPageLabelPlan.PerPart)
            from mode in Gen.Elements<PdfPageMode?>(null, PdfPageMode.UseOutlines)
            from layout in Gen.Elements<PdfPageLayout?>(null, PdfPageLayout.SinglePage)
            select new PdfAssemblyOptions
            {
                SignedParts = signed,
                CertifiedParts = certified,
                FieldCollisions = fields,
                Structure = structure,
                PageLabels = labels,
                PageMode = mode,
                PageLayout = layout,
            };

        return
            from count in Gen.Choose(1, 4)
            from parts in Gen.ArrayOf(part, count)
            from chosen in options
            select (parts, chosen);
    }

    /// <summary>Every page, one range, or two ranges the second before the first, of a part of <paramref name="pages"/> pages.</summary>
    private static Gen<IReadOnlyList<PdfPageRange>?> Ranges(int pages)
    {
        var one =
            from first in Gen.Choose(0, pages - 1)
            from last in Gen.Choose(first, pages - 1)
            select (IReadOnlyList<PdfPageRange>?)[new PdfPageRange((PdfPageIndex)first, (PdfPageIndex)last)];

        if (pages < 2)
        {
            return Gen.OneOf(Gen.Constant<IReadOnlyList<PdfPageRange>?>(null), one);
        }

        var two =
            from split in Gen.Choose(1, pages - 1)
            select (IReadOnlyList<PdfPageRange>?)[
                new PdfPageRange((PdfPageIndex)split, (PdfPageIndex)(pages - 1)),
                new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(split - 1))];

        return Gen.OneOf(Gen.Constant<IReadOnlyList<PdfPageRange>?>(null), one, two);
    }

    /// <summary>What analyzing and writing <paramref name="parts"/> gives: the bytes written, or the refusal's type and message.</summary>
    private static (byte[]? Bytes, string? Refusal) Outcome(PdfAssemblyPart[] parts, PdfAssemblyOptions options, CancellationToken token)
    {
        var assembler = new PdfAssembler(options);
        var output = new MemoryStream();

        try
        {
            _ = assembler.Write(assembler.Analyze(parts, cancellationToken: token), output, cancellationToken: token);
            return (output.ToArray(), null);
        }
        catch (Exception exception) when (exception is PdfException or ArgumentException or InvalidOperationException)
        {
            return (null, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>The assembler of these tests, under every policy that writes.</summary>
    private static PdfAssembler Assembler() => new(new PdfAssemblyOptions
    {
        SignedParts = PdfSignedPartPolicy.AttachOriginal,
        CertifiedParts = PdfCertifiedPartPolicy.Insist,
        FieldCollisions = PdfFieldCollisionPolicy.Nest,
        PageLabels = PdfPageLabelPlan.Continuous,
    });

    /// <summary>Analyzes and writes <paramref name="parts"/> with an assembler of its own, under every policy that writes.</summary>
    private static byte[] Merge(List<PdfAssemblyPart> parts, CancellationToken token)
    {
        var assembler = Assembler();
        var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze(parts, cancellationToken: token), output, cancellationToken: token);
        return output.ToArray();
    }
}
