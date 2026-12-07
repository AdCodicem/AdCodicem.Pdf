using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>Saving a document: written anew, its objects renumbered, into a stream or a file.</summary>
public sealed partial class PdfDocument
{
    /// <summary>Writes the document into <paramref name="output"/>.</summary>
    /// <remarks>
    /// <para>
    /// The output is written forward only, from where it stands, and left open. A full rewrite writes every object reachable
    /// from the trailer's <c>/Root</c> and <c>/Info</c>, numbered in the order it is met, its streams copied as they are
    /// encoded under the length the reader took for them, then a classic cross-reference table and a trailer whose
    /// <c>/ID</c> keeps the document's permanent identifier. The header names the version <see cref="PdfSaveOptions.Version"/>
    /// asks — the version the document declares, by default —, raised to the minimum the document needs, reported. Nothing
    /// the caller did not change is changed, but for a catalog <c>/Version</c> naming another version than the header
    /// written — a lower one, or one ISO 32000 does not define —, which is removed, and a reference to an object the document does not
    /// hold, left out of the dictionary that holds it and written <c>null</c> elsewhere; each is reported in the result's
    /// <see cref="PdfSaveResult.Diagnostics"/>, as are the objects nothing refers to, left out. The change set's version of
    /// each object it holds is written (<see cref="SetObject"/>). An object one of <see cref="PdfReaderOptions.Limits"/> cut
    /// is written as the reader read it, which the document's own <see cref="Diagnostics"/> report, not the result (#628).
    /// Saving the same document twice writes the same bytes.
    /// </para>
    /// <para>
    /// Whether the document is signed is read in the file, whatever the change set holds: a full rewrite invalidates what
    /// signs the file's bytes, and a value of the caller's signs none of them.
    /// </para>
    /// <para>
    /// A failure leaves what was written in <paramref name="output"/>, for the caller to discard; the document stays usable.
    /// </para>
    /// </remarks>
    /// <param name="output">The stream to write to.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="output"/> does not write.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// The document has no catalog, as <see cref="Catalog"/> says; or an object holds a value no file holds — a reference
    /// that resolves through another document, or data of the caller's whose bytes and length disagree, among those
    /// <see cref="PdfWriteException"/> lists —, or starts past the ten digits of a classic table's offsets.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place.
    /// </exception>
    /// <exception cref="IOException">The output failed, or the file the document reads changed since it was read.</exception>
    public PdfSaveResult Save(Stream output, PdfSaveOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        return DocumentRewriter.Rewrite(this, output, options ?? PdfSaveOptions.Default);
    }

    /// <summary>Writes the document into the file at <paramref name="path"/>, as <see cref="Save(Stream, PdfSaveOptions?)"/> does.</summary>
    /// <remarks>
    /// The file is written beside its place under a temporary name, and moved into place once whole, replacing a file there:
    /// a failure deletes the temporary file and leaves the place as it was. The file written is a new one, created as the
    /// process creates files: the permissions of a file it replaces are not carried over.
    /// </remarks>
    /// <param name="path">The file to write.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty, or names the file the document reads, which a save cannot write over while reading it.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// The document has no catalog, as <see cref="Catalog"/> says; or an object holds a value no file holds — a reference
    /// that resolves through another document, or data of the caller's whose bytes and length disagree, among those
    /// <see cref="PdfWriteException"/> lists —, or starts past the ten digits of a classic table's offsets.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place.
    /// </exception>
    /// <exception cref="IOException">The file could not be written, or the file the document reads changed since it was read.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller may not write the file, or create one in its directory.</exception>
    public PdfSaveResult Save(string path, PdfSaveOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();

        var target = Path.GetFullPath(path);

        if (Source.FilePath is { } source && string.Equals(source, target, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The path names the file the document reads: a save cannot write over it while reading it. Save to another file, and move it into place once the document is disposed.", nameof(path));
        }

        // A name of its own length, whatever the target's: a target whose name nears the file system's bound still saves.
        var temporary = Path.Combine(Path.GetDirectoryName(target) ?? ".", $".{Guid.NewGuid():N}.tmp");

        try
        {
            PdfSaveResult result;

            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.SequentialScan))
            {
                result = Save(output, options);
            }

            File.Move(temporary, target, overwrite: true);
            return result;
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
