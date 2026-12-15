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
/// claimed to. The signatures are found once for each document (<see cref="PartSignatures"/>), whatever the parts it gives,
/// before the writer writes its header, so that a refusal leaves the output untouched. Nothing here needs cryptography.
/// </para>
/// <para>
/// The original is the file the document was read from, copied a buffer at a time into an embedded file stream, as it is:
/// never decoded, never held whole, never compressed — the evidence is the exact bytes the signatures cover. It is written once
/// for each document, after the first part that gives pages of it, and each part of it names it on its first page. The
/// embedded files' tree lists it too (<see cref="AttachmentsMerge.Add"/>).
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
    private readonly Dictionary<object, PartSignatures> _found;

    /// <summary>The file specification of each document's original, reserved by the first part that attaches it.</summary>
    private readonly Dictionary<object, Original> _originals = new(ReferenceEqualityComparer.Instance);

    /// <summary>The keys the originals written are listed under.</summary>
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    private PartSignaturePolicy(AssemblySettings settings, Dictionary<object, PartSignatures> found)
    {
        _settings = settings;
        _found = found;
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
        var found = new Dictionary<object, PartSignatures>(ReferenceEqualityComparer.Instance);
        var several = parts.Count > 1;

        for (var p = 0; p < parts.Count; p++)
        {
            var document = parts[p].Document!;

            if (!found.ContainsKey(document))
            {
                found.Add(document, Find(document, p, several, settings));
            }
        }

        return new PartSignaturePolicy(settings, found);
    }

    /// <summary>
    /// Gives the policy of parts whose signatures were found and checked before (<see cref="Find"/>), each under the identity
    /// the writer knows its part by: the first part of an identity gives its signatures.
    /// </summary>
    public static PartSignaturePolicy Of(IReadOnlyList<object> identities, IReadOnlyList<PartSignatures> signatures, AssemblySettings settings)
    {
        var found = new Dictionary<object, PartSignatures>(ReferenceEqualityComparer.Instance);

        for (var p = 0; p < identities.Count; p++)
        {
            _ = found.TryAdd(identities[p], signatures[p]);
        }

        return new PartSignaturePolicy(settings, found);
    }

    /// <summary>
    /// Finds the signatures of part <paramref name="index"/>'s document, and refuses the part where <paramref name="settings"/>'
    /// policy for it does.
    /// </summary>
    /// <exception cref="PdfSignatureInvalidationException">The part is certified, or signed, and its policy refuses it.</exception>
    public static PartSignatures Find(PdfDocument document, int index, bool several, AssemblySettings settings)
    {
        var signatures = PartSignatures.Find(document);
        var part = several ? string.Create(CultureInfo.InvariantCulture, $"part {index}") : "the document";

        if (signatures.Certification is { } certification && settings.CertifiedParts == PdfCertifiedPartPolicy.Refuse)
        {
            throw new PdfSignatureInvalidationException(
                $"The pages of {part} are certified — {certification.Where} is the signature its /Perms /DocMDP names —, and a copy of them voids the certification: the policy for certified parts refuses it. PdfCertifiedPartPolicy.Insist copies it all the same, as PdfSaveOptions.AllowInvalidatingSignatures does for an extraction.",
                certification.Name,
                PdfSignaturePermissionKind.DocMdp);
        }

        if (settings.SignedParts == PdfSignedPartPolicy.Refuse && FirstSigned(signatures) is { } signed)
        {
            throw new PdfSignatureInvalidationException(
                $"The pages of {part} are signed — {signed.Where} holds a signature —, and a copy of them carries no signature: the policy for signed parts, PdfSignedPartPolicy.Refuse, refuses it.",
                signed.Name,
                null);
        }

        return signatures;
    }

    /// <summary>
    /// Readies the copy of the pages of the document known as <paramref name="identity"/> by <paramref name="copier"/>: every signature value left out,
    /// and, where the part's original is attached, the number of its file specification reserved.
    /// </summary>
    /// <returns>The file specification the part's first page names as an associated file; default for none.</returns>
    public PdfObjectId Prepare(object identity, PdfObjectCopier copier, PdfWriter writer)
    {
        var signatures = _found[identity];

        foreach (var value in signatures.Values)
        {
            copier.Omit(value);
        }

        foreach (var field in signatures.DirectHolders)
        {
            copier.Replace(field, V, null);
        }

        if (_settings.SignedParts != PdfSignedPartPolicy.AttachOriginal || !signatures.IsSigned)
        {
            return default;
        }

        if (!_originals.TryGetValue(identity, out var original))
        {
            original = new Original(writer.Reserve(), Written: false);
            _originals.Add(identity, original);
        }

        return original.FileSpecification;
    }

    /// <summary>
    /// Ends the copy of <paramref name="document"/>'s pages for part <paramref name="index"/>: its original written, the first
    /// time it is attached, and the report's entries made — the certification voided, each signature field's value left out.
    /// </summary>
    /// <param name="identity">What the writer knows the part's document by across its passes.</param>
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
    /// <exception cref="IOException">The source ended before its length: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public void Finish(object identity, PdfDocument document, int index, int? reported, int firstPage, CatalogOutput output, byte[] buffer, AttachmentsMerge? attachments)
    {
        var signatures = _found[identity];
        var attached = _originals.TryGetValue(identity, out var original);

        if (attached && !original.Written)
        {
            var name = WriteOriginal(document, index, reported, original.FileSpecification, output, buffer);
            _originals[identity] = original with { Written = true };
            attachments?.Add(index, reported, PdfString.FromText(KeyOf(name)), original.FileSpecification);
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
            var name = field.Name is { } text ? $" ({text})" : string.Empty;
            var what = $"{char.ToUpperInvariant(field.Where[0])}{field.Where.AsSpan(1)}{name} held {Describe(field)}";
            var message = !field.Removed
                ? $"{what}, written direct in a field itself written direct, which ISO 32000 forbids: the copy could not leave it out, and it covers none of the bytes written."
                : attached && field.Signed
                    ? string.Create(CultureInfo.InvariantCulture, $"{what}, which the copy leaves out; the part's original file, which the signature covers, is attached to page {firstPage} as an associated file.")
                    : $"{what}, which the copy leaves out.";
            output.Report(PdfOperationCode.SignatureNotCarried, message, reported, id: field.Object);
        }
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

    private static PartSignatures.Signature? FirstSigned(PartSignatures signatures)
    {
        foreach (var field in signatures.Fields)
        {
            if (field.Signed)
            {
                return field;
            }
        }

        return null;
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
    private static string WriteOriginal(PdfDocument document, int index, int? reported, PdfObjectId specification, CatalogOutput output, byte[] buffer)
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
        var data = writer.BeginStream(file, stream, length, compress: false);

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

            data.Write(buffer, 0, read);
            copied += read;
        }

        writer.EndStream();

        var name = NameOf(source, index);
        var files = new PdfDictionary(2);
        files.Set(F, PdfObjectCopier.Own(file));
        files.Set(UF, PdfObjectCopier.Own(file));
        var specificationDictionary = new PdfDictionary(6);
        specificationDictionary.Set(PdfName.Type, Filespec);
        specificationDictionary.Set(F, new PdfString(Ascii(name)));
        specificationDictionary.Set(UF, PdfString.FromText(name));
        specificationDictionary.Set(EF, files);
        specificationDictionary.Set(AFRelationship, SourceRelationship);
        specificationDictionary.Set(Desc, PdfString.FromText(reported is null
            ? "The original file of the document these pages were copied from, whose signatures cover its bytes."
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
