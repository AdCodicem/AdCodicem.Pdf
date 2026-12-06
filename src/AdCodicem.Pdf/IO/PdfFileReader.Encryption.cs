using System.Globalization;
using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    /// <summary>Whether the document was found encrypted as it opened (<see cref="DecideEncryption"/>).</summary>
    private bool _encrypted;

    /// <summary>Whether <see cref="DecideEncryption"/> ran: what a rebuild merges afterward changes nothing of it.</summary>
    private bool _encryptionDecided;

    /// <summary>Whether the trailer the document opened with gave <c>/Encrypt</c>, whatever it resolved to.</summary>
    private bool _encryptGivenAtOpening;

    /// <summary>
    /// Whether the last rebuild after opening finished resolved the <c>/Encrypt</c> the trailer the document opened with gave,
    /// which left it unencrypted, as encrypting it (<see cref="ResolveEncryptAfterRebuild"/>).
    /// </summary>
    private bool _encryptResolvedLate;

    /// <summary>
    /// Gets a value indicating whether the document was found encrypted as it opened: its trailer's <c>/Encrypt</c>
    /// resolved to a dictionary (<see cref="DecideEncryption"/>).
    /// </summary>
    public bool IsEncrypted => _encrypted;

    /// <summary>
    /// Gets a value indicating whether a rebuild after opening merged into the trailer an <c>/Encrypt</c> the trailer the
    /// document opened with did not give, or resolved the one it gave, which left the document unencrypted, as encrypting
    /// it (<see cref="EncryptResolvedAfterOpening"/>, <see cref="PdfDiagnosticCodes.TrailerEncryptLate"/>): the document is
    /// read as it opened, and what an encrypted file holds may be encrypted.
    /// </summary>
    public bool EncryptFoundAfterOpening => _encryptResolvedLate || EncryptMergedAfterOpening;

    /// <summary>
    /// Gets a value indicating whether a rebuild after opening resolved the <c>/Encrypt</c> the trailer the document opened
    /// with gave, which left the document unencrypted, as encrypting it: to a dictionary, or to an object one of the
    /// reader's guards kept it from reading, as <see cref="DecideEncryption"/> would have decided through the rebuilt index
    /// (<see cref="ResolveEncryptAfterRebuild"/>, #354).
    /// </summary>
    public bool EncryptResolvedAfterOpening => _encryptResolvedLate;

    /// <summary>
    /// Gets a value indicating whether a rebuild after opening merged into the trailer an <c>/Encrypt</c> the trailer the
    /// document opened with did not give.
    /// </summary>
    private bool EncryptMergedAfterOpening => _encryptionDecided && !_encryptGivenAtOpening && Trailer.ContainsKey(PdfName.Encrypt);

    /// <summary>
    /// Decides, once, as the document opens, whether it is encrypted: its trailer's <c>/Encrypt</c> resolves to a dictionary,
    /// or names an object one of the reader's guards kept it from reading — through a chain of references, the object the
    /// chain leads to (#173). One that names an object the file lacks, or one
    /// that is null, or that is a value of another type, leaves the document unencrypted, and is reported
    /// (<see cref="PdfDiagnosticCodes.TrailerEncryptInvalid"/>, #154).
    /// </summary>
    /// <remarks>
    /// Loading the object <c>/Encrypt</c> names may rebuild the index, its entry broken, as the document opens: the load then
    /// gives what the rebuilt index serves, and the rebuild, which merges into the trailer only the keys it lacks, leaves
    /// <c>/Encrypt</c> as it was, so nothing is resolved again. A guard that load reaches, the document opened to throw on
    /// one, leaves opening. What a rebuild after this merges is reported, not followed, and so is an <c>/Encrypt</c> that
    /// left the document unencrypted and that a rebuild after this resolves as encrypting it
    /// (<see cref="PdfDiagnosticCodes.TrailerEncryptLate"/>, <see cref="ResolveEncryptAfterRebuild"/>).
    /// </remarks>
    internal void DecideEncryption()
    {
        var resolved = ResolveEncrypt(out var named);
        _encryptGivenAtOpening = Trailer.ContainsKey(PdfName.Encrypt);
        _encrypted = Encrypts(resolved, named);
        _encryptionDecided = true;

        if (!_encryptGivenAtOpening || _encrypted)
        {
            return;
        }

        var what = named > 0
            ? string.Create(CultureInfo.InvariantCulture, $"names object {named}, which reads as {PdfObjectParser.KindOf(resolved)}")
            : "is " + PdfObjectParser.KindOf(resolved);
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.TrailerEncryptInvalid,
            $"The trailer's /Encrypt {what}, not an encryption dictionary; the document is read as unencrypted.",
            TrailerLocation);
    }

    /// <summary>
    /// Determines whether the trailer's <c>/Encrypt</c>, resolved to <paramref name="resolved"/> through the reference to
    /// object <paramref name="named"/> it holds, or 0, makes the document encrypted (<see cref="DecideEncryption"/>).
    /// </summary>
    private bool Encrypts(PdfObject? resolved, int named) =>

        // An object a guard kept the reader from reading is the reader's limit, not the file's fault: the file's /Encrypt
        // stands, unread — but for a reference that names a generation its object does not carry, which names no object
        // whatever a guard did to the object of its number (#185). Through a chain of references, the object is the one the
        // chain leads to (#173).
        resolved is PdfDictionary ||
        (named > 0 && resolved is PdfNull && Trailer.GetRaw(PdfName.Encrypt) is PdfReference encrypt && LeftByGuard(encrypt));

    /// <summary>
    /// Resolves again, once a rebuild after opening is finished, the <c>/Encrypt</c> the trailer the document opened with
    /// gave, which left the document unencrypted, and reports it where it now encrypts it
    /// (<see cref="EncryptResolvedAfterOpening"/>, <see cref="PdfDiagnosticCodes.TrailerEncryptLate"/>): a reference whose
    /// object the index the document opened with did not give as a dictionary, which the rebuilt index finds (#354). Nothing
    /// before the document has opened, and nothing for a value that is no reference, which no index changes.
    /// </summary>
    /// <remarks>
    /// Resolved from the finished index, the answer is the same whatever read set the rebuild off, a validation's start among
    /// them (ADR 50). A guard the resolution reaches is held in <paramref name="reached"/>, unless one is held already, for a
    /// document opened to throw on one: the object is then one a guard kept the reader from reading, which encrypts the
    /// document as it does as the document opens.
    /// </remarks>
    /// <param name="reached">The exception a guard reached held, for a document opened to throw on one.</param>
    private void ResolveEncryptAfterRebuild(ref ExceptionDispatchInfo? reached)
    {
        if (!_encryptionDecided || _encrypted || !_encryptGivenAtOpening || Trailer.GetRaw(PdfName.Encrypt) is not PdfReference encrypt)
        {
            return;
        }

        PdfObject? resolved;

        try
        {
            resolved = ResolveEncrypt(out _);
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
            resolved = null;
        }

        if (resolved is not null && !Encrypts(resolved, encrypt.Id.Number))
        {
            return;
        }

        _encryptResolvedLate = true;
        var what = resolved is PdfDictionary ? "a dictionary" : "an object one of the reader's limits kept it from reading";
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.TrailerEncryptLate,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The trailer's /Encrypt names object {encrypt.Id.Number}, which gave no encryption dictionary as the document opened and leads through the rebuilt index to {what}; the document is still read as unencrypted, as it opened."),
            TrailerLocation);
    }

    /// <summary>
    /// Reports that the trailer a rebuild after opening merged gives an <c>/Encrypt</c> the trailer the document opened with
    /// did not (<see cref="PdfDiagnosticCodes.TrailerEncryptLate"/>); nothing before the document has opened.
    /// </summary>
    private void ReportEncryptFoundLate()
    {
        if (EncryptMergedAfterOpening)
        {
            _diagnostics.RecordWarning(
                PdfDiagnosticCodes.TrailerEncryptLate,
                "The trailer the rebuilt index merged gives /Encrypt, which the trailer the document opened with did not; the document is still read as unencrypted, as it opened.",
                TrailerLocation);
        }
    }

    /// <summary>
    /// Resolves the trailer's <c>/Encrypt</c>, through a chain of references as any reference resolves (#173): null when the
    /// trailer gives none, and the number of the object it names, or 0, in <paramref name="named"/>.
    /// </summary>
    private PdfObject? ResolveEncrypt(out int named)
    {
        var value = Trailer.GetRaw(PdfName.Encrypt);
        named = 0;

        if (value is PdfReference reference)
        {
            named = reference.Id.Number;
            return reference.Resolve();
        }

        return value;
    }
}
