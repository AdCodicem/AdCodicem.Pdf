using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The signed-part and certified-part policies of a document made of parts (M06, *Signed, certified and portfolio inputs*):
/// a part refused before a byte is written, every signature value left out of the copy, each one reported, and under
/// <see cref="PdfSignedPartPolicy.AttachOriginal"/> the part's original file attached to its first page.
/// </summary>
/// <remarks>
/// <para>
/// A signature covers bytes, and a document made of copied pages is new bytes: no signature survives into it, and none is
/// claimed to. The signatures of a document's form are found once for each document (<see cref="PartSignatures"/>), whatever
/// the parts it gives, and the signature widgets the form does not reach once for each part, on the pages it gives, before
/// the writer writes its header, so that a refusal leaves the output untouched. Nothing here needs cryptography.
/// </para>
/// <para>
/// The original is the file the document was read from, copied a buffer at a time into an embedded file stream, as it is:
/// never decoded, never held whole, never compressed — the evidence is the exact bytes the signatures cover. It is written once
/// for each document, after the first of its parts that is signed, and each signed part of it names it on its first page: a
/// part signed by its form's fields, or by a signature widget its own pages hold. The embedded files' tree lists it too
/// (<see cref="AttachmentsMerge.AddOriginal"/>).
/// </para>
/// </remarks>
internal sealed class PartSignaturePolicy
{
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName EF = PdfName.Get("EF");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Desc = PdfName.Get("Desc");
    private static readonly PdfName Size = PdfName.Get("Size");
    private static readonly PdfName Params = PdfName.Get("Params");
    private static readonly PdfName Filespec = PdfName.Get("Filespec");
    private static readonly PdfName EmbeddedFile = PdfName.Get("EmbeddedFile");
    private static readonly PdfName AFRelationship = PdfName.Get("AFRelationship");
    private static readonly PdfName SourceRelationship = PdfName.Get("Source");
    private static readonly PdfName ApplicationPdf = PdfName.Get("application/pdf");

    private readonly AssemblySettings _settings;
    /// <summary>The signatures of each part's document, by the part's place in the plan.</summary>
    private readonly PartSignatures[] _found;

    /// <summary>The first part of each part's document: the parts of one document share its original.</summary>
    private readonly int[] _first;

    /// <summary>
    /// The file specification of each document's original, reserved by the first part that attaches it, under the place of
    /// the document's first part.
    /// </summary>
    private readonly Original?[] _originals;

    /// <summary>The keys the originals written are listed under.</summary>
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    private PartSignaturePolicy(AssemblySettings settings, PartSignatures[] found, int[] first)
    {
        _settings = settings;
        _found = found;
        _first = first;
        _originals = new Original?[found.Length];
    }

    /// <summary>
    /// Finds the signatures of each document <paramref name="parts"/> give pages of, under the walk begun on its reader, and
    /// refuses a part the policies of <paramref name="settings"/> refuse.
    /// </summary>
    /// <exception cref="PdfSignatureInvalidationException">A part is certified, or signed, and its policy refuses it.</exception>
    /// <exception cref="PdfLimitExceededException">A guard cut a read: a signature could have been missed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PartSignaturePolicy Check(IReadOnlyList<PageAssemblyWriter.Part> parts, AssemblySettings settings)
    {
        var first = First(parts);
        var forms = new PartSignatures[parts.Count];
        var found = new PartSignatures[parts.Count];
        var several = parts.Count > 1;

        // What the search of each document reads, shared by its parts: the write keeps the signatures found, not these.
        var reads = new PartSignatures.Reads[parts.Count];

        for (var p = 0; p < parts.Count; p++)
        {
            var document = parts[p].Document!;

            if (first[p] == p)
            {
                reads[p] = new();
                forms[p] = PartSignatures.Find(document, reads[p]);
            }

            found[p] = forms[first[p]].OnPages(document, parts[p].Pages, reads[first[p]]);
            Refuse(found[p], PagesTaken.OfPart(p, several), settings);
        }

        return new PartSignaturePolicy(settings, found, first);
    }

    /// <summary>
    /// Gives the policy of parts whose signatures were found before (<see cref="Find"/>), checked again under
    /// <paramref name="settings"/>: the first part of a document held gives its form's signatures to the others, each part
    /// keeping the widgets found on its own pages.
    /// </summary>
    /// <exception cref="PdfSignatureInvalidationException">A part is certified, or signed, and its policy refuses it.</exception>
    public static PartSignaturePolicy Of(IReadOnlyList<PageAssemblyWriter.Part> parts, IReadOnlyList<PartSignatures> signatures, AssemblySettings settings)
    {
        var first = First(parts);
        var found = new PartSignatures[parts.Count];

        for (var p = 0; p < parts.Count; p++)
        {
            found[p] = signatures[first[p]].WithWidgetsOf(signatures[p]);

            // The plan found them under the analyzing assembler's policy: the writing one's may refuse what it took.
            Refuse(found[p], PagesTaken.OfPart(p, parts.Count > 1), settings);
        }

        return new PartSignaturePolicy(settings, found, first);
    }

    /// <summary>
    /// Gives the policy of pages inserted into a document (#1038): the document, the first part, kept in place with its
    /// signatures; the pages inserted, the second, carried under <paramref name="settings"/> as
    /// <paramref name="inserted"/>, their signatures, found and checked against them, say.
    /// </summary>
    public static PartSignaturePolicy Inserting(PartSignatures inserted, AssemblySettings settings) =>
        new(settings, [PartSignatures.None, inserted], [0, 1]);

    /// <summary>
    /// Gives each part the place of the first part of its document: a document held gives several parts one document, and a
    /// part opened again for each pass is a document of its own.
    /// </summary>
    private static int[] First(IReadOnlyList<PageAssemblyWriter.Part> parts)
    {
        var first = new int[parts.Count];
        var held = new Dictionary<PdfDocument, int>(ReferenceEqualityComparer.Instance);

        for (var p = 0; p < parts.Count; p++)
        {
            first[p] = parts[p].Document is { } document && parts[p].Open is null && !held.TryAdd(document, p) ? held[document] : p;
        }

        return first;
    }

    /// <summary>
    /// Finds the signatures of the document of the pages <paramref name="taken"/>, unless an earlier part of it found them
    /// (<paramref name="form"/>), and those of its <paramref name="pages"/> the form does not reach, through what the search
    /// of the document reads (<paramref name="reads"/>), and refuses the part where <paramref name="settings"/>' policy for it
    /// does.
    /// </summary>
    /// <exception cref="PdfSignatureInvalidationException">The part is certified, or signed, and its policy refuses it.</exception>
    public static PartSignatures Find(
        PdfDocument document, int[] pages, PartSignatures.Reads reads, PagesTaken taken, AssemblySettings settings, PartSignatures? form = null)
    {
        var signatures = (form ?? PartSignatures.Find(document, reads)).OnPages(document, pages, reads);
        Refuse(signatures, taken, settings);
        return signatures;
    }

    /// <summary>Refuses the pages <paramref name="taken"/> where <paramref name="settings"/>' policy refuses their <paramref name="signatures"/>.</summary>
    /// <exception cref="PdfSignatureInvalidationException">The part is certified, or signed, and its policy refuses it.</exception>
    public static void Refuse(PartSignatures signatures, PagesTaken taken, AssemblySettings settings)
    {
        if (signatures.Certification is { } certification && settings.CertifiedParts == PdfCertifiedPartPolicy.Refuse)
        {
            var message =
                $"{Sentence(taken)} are certified — {certification.Where} is the signature its /Perms /DocMDP names —, and a copy of them voids the certification: the policy for certified parts refuses it. PdfCertifiedPartPolicy.Insist copies it all the same, as PdfSignaturePolicy.AllowInvalidatingSignatures does for an extraction.";
            throw certification.Name is { } field
                ? new PdfSignatureInvalidationException(message, field, PdfSignaturePermissionKind.DocMdp)
                : new PdfSignatureInvalidationException(message, PdfSignaturePermissionKind.DocMdp);
        }

        if (settings.SignedParts == PdfSignedPartPolicy.Refuse && signatures.FirstSigned() is { } signed)
        {
            var message =
                $"{Sentence(taken)} are signed — {signed.Where} holds a signature —, and a copy of them carries no signature: the policy for signed parts, PdfSignedPartPolicy.Refuse, or PdfSignaturePolicy.RefuseSignedDocuments of the save options, refuses it.";
            throw signed.Name is { } field ? new PdfSignatureInvalidationException(message, field) : new PdfSignatureInvalidationException(message);
        }
    }

    /// <summary>Begins a sentence with whose pages <paramref name="taken"/> are.</summary>
    private static string Sentence(PagesTaken taken)
    {
        var described = taken.Describe();
        return $"{char.ToUpperInvariant(described[0])}{described.AsSpan(1)}";
    }

    /// <summary>
    /// Readies the copy of the pages of part <paramref name="index"/>'s document by <paramref name="copier"/>: every signature value left out,
    /// and, where the part's original is attached, the number of its file specification reserved.
    /// </summary>
    /// <returns>The file specification the part's first page names as an associated file; default for none.</returns>
    public PdfObjectId Prepare(int index, PdfObjectCopier copier, IObjectOutput writer)
    {
        var signatures = _found[index];

        foreach (var value in signatures.Values)
        {
            copier.Omit(value);
        }

        foreach (var value in signatures.WidgetValues)
        {
            copier.Omit(value);
        }

        foreach (var field in signatures.DirectHolders)
        {
            copier.LeaveOut(field, V);
        }

        foreach (var widget in signatures.WidgetHolders)
        {
            copier.LeaveOut(widget, V);
        }

        var direct = 0;

        foreach (var widget in signatures.Widgets)
        {
            direct += widget.Object is null ? 1 : 0;
        }

        copier.ExpectDirectSignatures(direct);

        if (_settings.SignedPart(index) != PdfSignedPartPolicy.AttachOriginal || !signatures.IsSigned)
        {
            return default;
        }

        var first = _first[index];

        if (_originals[first] is not { } original)
        {
            original = new Original(writer.Reserve(), Written: false);
            _originals[first] = original;
        }

        return original.FileSpecification;
    }

    /// <summary>
    /// Ends the copy of <paramref name="document"/>'s pages for part <paramref name="index"/>: its original written, the first
    /// time it is attached, and the report's entries made — the certification voided, each signature field's value left out.
    /// </summary>
    /// <param name="document">The part's document, open for its copy.</param>
    /// <param name="index">The part's place in the plan.</param>
    /// <param name="reported">The part a report entry names, or null for a document of one part.</param>
    /// <param name="firstPage">The page of the output the part's first page was written as.</param>
    /// <param name="output">The output.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="attachments">
    /// The merge of the embedded files' tree, which lists the original, so that a tool that lists a document's attachments by
    /// that tree finds it; none for a table without one.
    /// </param>
    /// <param name="flush">
    /// Whether the writer is deferred, and the original given to the stream through its asynchronous writes as it goes.
    /// </param>
    /// <param name="cancellationToken">Given to the stream's writes.</param>
    /// <exception cref="IOException">The source ended before its length: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask Finish(
        PdfDocument document, int index, int? reported, int firstPage, CatalogOutput output, byte[] buffer, AttachmentsMerge? attachments, bool flush, CancellationToken cancellationToken)
    {
        var signatures = _found[index];
        var first = _first[index];
        var attached = _originals[first] is not null;

        if (_originals[first] is { Written: false } original)
        {
            var name = await WriteOriginal(document, index, reported, original.FileSpecification, output, buffer, flush, cancellationToken).ConfigureAwait(false);
            _originals[first] = original with { Written = true };
            attachments?.AddOriginal(index, PdfString.FromText(KeyOf(name)), original.FileSpecification, reported);
        }

        if (signatures.Certification is { } certification)
        {
            output.Report(
                PdfOperationCode.CertificationVoided,
                $"The part was certified by {certification.Where}: the certification does not survive the copy of its pages, as PdfCertifiedPartPolicy.Insist allowed.",
                reported,
                id: certification.Object);
        }

        foreach (var field in signatures.Fields)
        {
            ReportNotCarried(field, attached, firstPage, reported, output);
        }

        foreach (var widget in signatures.Widgets)
        {
            ReportNotCarried(widget, attached, firstPage, reported, output);
        }
    }

    /// <summary>Reports that <paramref name="found"/>, a signature, is not carried.</summary>
    private static void ReportNotCarried(PartSignatures.Signature found, bool attached, int firstPage, int? reported, CatalogOutput output)
    {
        var name = found.Name is { } text ? $" ({text})" : string.Empty;
        var what = $"{char.ToUpperInvariant(found.Where[0])}{found.Where.AsSpan(1)}{name} held {Describe(found)}";
        var message = attached && found.Signed
            ? string.Create(CultureInfo.InvariantCulture, $"{what}, which the copy leaves out; the part's original file, which the signature covers, is attached to page {firstPage} as an associated file.")
            : $"{what}, which the copy leaves out.";
        output.Report(PdfOperationCode.SignatureNotCarried, message, reported, id: found.Object);
    }

    /// <summary>
    /// The key the embedded files' tree lists an original under: its name, or, for a second original of that name, the name
    /// followed by <c> (2)</c>, <c> (3)</c>… The tree's merge renames a key a part's own tree holds, and reports it.
    /// </summary>
    private string KeyOf(string name)
    {
        var key = name;

        for (var n = 2; !_keys.Add(key); n++)
        {
            key = string.Create(CultureInfo.InvariantCulture, $"{name} ({n})");
        }

        return key;
    }

    private static string Describe(PartSignatures.Signature field)
    {
        var kind = field.Kind switch
        {
            PdfSignatureKind.Certification => "the certification",
            PdfSignatureKind.DocumentTimestamp => "a document time stamp",
            PdfSignatureKind.UsageRights => "a usage-rights signature",
            _ => "an approval signature",
        };

        return field.Signed ? kind : $"{kind} not signed yet";
    }

    /// <summary>
    /// Writes <paramref name="document"/>'s original file as an embedded file stream, then the file specification
    /// <paramref name="specification"/> that names it with <c>/AFRelationship /Source</c>.
    /// </summary>
    /// <returns>The name the file specification gives the original.</returns>
    private static async ValueTask<string> WriteOriginal(
        PdfDocument document, int index, int? reported, PdfObjectId specification, CatalogOutput output, byte[] buffer, bool flush, CancellationToken cancellationToken)
    {
        var reader = document.Reader;
        var source = reader.Source;
        var length = source.Length;
        var writer = output.Writer;
        var file = writer.Reserve();

        var parameters = new PdfDictionary(1);
        parameters.Set(Size, PdfInteger.Create(length));
        var stream = new PdfDictionary(3);
        stream.Set(PdfName.Type, EmbeddedFile);
        stream.Set(PdfName.Subtype, ApplicationPdf);
        stream.Set(Params, parameters);

        if (writer is ChangeSetOutput changes)
        {
            // Pages inserted into a document: the original is read when that document is saved, as the streams copied with
            // them are, from the file the source reads.
            if (length > int.MaxValue)
            {
                throw new PdfWriteException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The original file of the pages inserted holds {length} bytes: pages inserted into a document carry a stream of at most 2147483647 bytes. Assemble the documents instead (IPdfAssembler), whose output writes the original as it goes."));
            }

            changes.WriteStream(file, stream, ((IPdfStreamDataProvider)reader).Create(0, (int)length, cutByGuard: false, endHidden: false, afterKeywordWhiteSpace: false));
        }
        else
        {
            var bytes = (PdfWriter)writer;
            var data = bytes.BeginStream(file, stream, length);

            for (var copied = 0L; copied < length;)
            {
                reader.Monitor.Check();
                var count = (int)Math.Min(buffer.Length, length - copied);
                var read = source.Fill(copied, buffer.AsSpan(0, count));

                if (read < count)
                {
                    throw new IOException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"The source ended at byte {copied + read}, {length - copied - read} bytes short of the {length} it held when the document was read: the file changed since."));
                }

                // Asynchronous, the piece goes as much as the buffer has room for at a time, given to the stream in between.
                for (var at = 0; at < read;)
                {
                    if (flush)
                    {
                        await bytes.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }

                    var room = flush ? Math.Min(read - at, bytes.Room) : read - at;
                    data.Write(buffer, at, room);
                    at += room;
                }

                copied += read;
            }

            bytes.EndStream();
        }

        var name = output.Settings.Unpacking?.Names[index] ?? NameOf(source, index);
        var files = new PdfDictionary(2);
        files.Set(F, PdfObjectCopier.Own(file));
        files.Set(UF, PdfObjectCopier.Own(file));
        var specificationDictionary = new PdfDictionary(6);
        specificationDictionary.Set(PdfName.Type, Filespec);
        specificationDictionary.Set(F, new PdfString(Ascii(name)));
        specificationDictionary.Set(UF, PdfString.FromText(name));
        specificationDictionary.Set(EF, files);
        specificationDictionary.Set(AFRelationship, SourceRelationship);
        specificationDictionary.Set(Desc, PdfString.FromText(
            writer is ChangeSetOutput ? "The original file of the pages inserted, whose signatures cover its bytes."
            : reported is null ? "The original file of the document these pages were copied from, whose signatures cover its bytes."
            : string.Create(CultureInfo.InvariantCulture, $"The original file of part {index}, whose signatures cover its bytes.")));
        writer.WriteObject(specification, specificationDictionary, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        return name;
    }

    /// <summary>The name of the original: the file's own, where the document was read from a file; one made from the part's place otherwise.</summary>
    private static string NameOf(PdfFileSource source, int index) =>
        source.FilePath is { } path && Path.GetFileName(path) is { Length: > 0 } name
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"part-{index}.pdf");

    /// <summary>The bytes of <paramref name="name"/> as a file specification string: each character outside printable ASCII an underscore.</summary>
    private static byte[] Ascii(string name)
    {
        var bytes = new byte[name.Length];

        for (var i = 0; i < name.Length; i++)
        {
            bytes[i] = name[i] is >= ' ' and <= '~' ? (byte)name[i] : (byte)'_';
        }

        return bytes;
    }

    /// <summary>A document's original, attached: its file specification, and whether it is written.</summary>
    private readonly record struct Original(PdfObjectId FileSpecification, bool Written);
}
