using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfAssembler.Analyze"/> makes: what it found of each part, and the pages each gives, in order.</summary>
internal sealed class PdfAssemblyPlan : IPdfAssemblyPlan
{
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<PdfAssemblyPartPlan> _parts;

    /// <summary>Initializes a plan of <paramref name="parts"/>, part <c>i</c> giving the pages <paramref name="pages"/>[i].</summary>
    public PdfAssemblyPlan(PdfAssemblyPartPlan[] parts, int[][] pages, int pageCount, PageAssemblyWriter.Prelude prelude, Analyzed[] analyzed, PdfReaderOptions readerOptions)
    {
        ReaderOptions = readerOptions;
        Prelude = prelude;
        Read = analyzed;
        _parts = Array.AsReadOnly(parts);
        Pages = pages;
        PageCount = pageCount;
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfAssemblyPartPlan> Parts => _parts;

    /// <inheritdoc/>
    public int PageCount { get; }

    /// <summary>Gets the pages each part gives, in order, counted from 0 in its document.</summary>
    public int[][] Pages { get; }

    /// <summary>
    /// Gets the place in the document written of each page, by its rank among <see cref="Pages"/> read one part after the
    /// other; empty where the parts follow one another.
    /// </summary>
    public int[] Places { get; init; } = [];

    /// <summary>Gets the entry that says the parts collated do not give the same number of pages; null where they do.</summary>
    public PdfOperationEntry? Uneven { get; init; }

    /// <summary>Gets what the analysis found of each part that the writer needs before its first byte: signatures, versions.</summary>
    public PageAssemblyWriter.Prelude Prelude { get; }

    /// <summary>
    /// Gets the options the analysis read the parts under: a part opened again for the write is read under them, so that what
    /// its reading finds — its fingerprint among it — is what the analysis found, whatever assembler writes the plan.
    /// </summary>
    public PdfReaderOptions ReaderOptions { get; }

    /// <summary>Gets what the analysis read of each part: what the write checks it against, and what its report carries.</summary>
    public Analyzed[] Read { get; }

    /// <summary>
    /// What the analysis read of one part. A document given is held: where its diagnostics stood when the analysis took it, and
    /// the version of its edits. A file or a stream is opened again: what identifies its bytes, and what its reading raised.
    /// </summary>
    /// <param name="From">The diagnostics a document held had when the analysis took it; 0 for a part opened again.</param>
    /// <param name="Suppressed">The diagnostics it had counted and not kept by then; for a part opened again, all it counted.</param>
    /// <param name="ChangeVersion">The version of a document held's edits; 0 for a part opened again.</param>
    /// <param name="Raised">What the reading of a part opened again raised; empty for a document held.</param>
    /// <param name="Findings">What the pages of an image could not take from its file, or took otherwise; empty for another part.</param>
    /// <param name="File">What identifies the bytes of a part opened again; none for a document held.</param>
    internal sealed record Analyzed(int From, int Suppressed, int ChangeVersion, PdfDiagnostic[] Raised, IReadOnlyList<ImageFinding> Findings, Fingerprint? File = null);

    /// <summary>
    /// What identifies a file's bytes, cheaply: its length, the offset its last <c>startxref</c> gives, and a hash of its
    /// trailer's <c>/ID</c>, null where the trailer has none. An update, a rewrite or another file changes one of them.
    /// </summary>
    internal readonly record struct Fingerprint(long Length, long StartXRef, UInt128? Id)
    {
        /// <summary>Takes the fingerprint of <paramref name="document"/>'s file.</summary>
        public static Fingerprint Of(PdfDocument document)
        {
            UInt128? id = null;

            if (document.Trailer.GetRaw(PdfName.ID) is PdfArray array)
            {
                // Each entry's length before its bytes, -1 for one that is no string: two arrays hash alike only where equal.
                using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                Span<byte> length = stackalloc byte[sizeof(int)];

                for (var i = 0; i < array.Count; i++)
                {
                    var value = array[i] as PdfString;
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, value?.Bytes.Length ?? -1);
                    hash.AppendData(length);

                    if (value is not null)
                    {
                        hash.AppendData(value.Bytes.Span);
                    }
                }

                Span<byte> digest = stackalloc byte[32];
                _ = hash.GetHashAndReset(digest);
                id = System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(digest);
            }

            return new Fingerprint(document.Source.Length, document.Reader.Structure.StartXRef, id);
        }
    }
}
