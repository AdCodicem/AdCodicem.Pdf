using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SecurityEncryptionInvalid"/>: the trailer's <c>/Encrypt</c> is an encryption dictionary,
/// and each value it gives is one ISO 32000 defines for its key.
/// </summary>
/// <remarks>
/// <para>
/// An <c>/Encrypt</c> that reads as a value of another type than a dictionary — a name, an integer, a stream —, or names an
/// object that is one, gives nothing to decrypt with: the reader reads the document as unencrypted, as qpdf, pdf.js and
/// PDFBox do, and reports it (<see cref="Diagnostics.PdfDiagnosticCode.TrailerEncryptInvalid"/>). One that reads as null
/// is no <c>/Encrypt</c> at all (<see cref="EncryptionDictionary"/>).
/// </para>
/// <para>
/// Of a dictionary, the values judged are those of the right type: a <c>/V</c> outside 1 to 5 — 0 is "an algorithm that is
/// undocumented" which "shall not be used" (Table 20) —, 6 accepted in a file that declares PDF 2.0 (ISO/TS 32003); a
/// <c>/Length</c>, under a <c>/V</c> of 2 or 3, that is not a multiple of 8 from 40 to 128 (Table 20) — under another
/// <c>/V</c> it gives no key length the algorithm reads, and a <c>/V</c> of 1 with one other than 40 is
/// <see cref="PdfValidationRuleId.SecurityEncryptionIncoherent"/>'s —; and, of each crypt filter <c>/CF</c> gives, a
/// <c>/CFM</c> other than <c>/None</c>, <c>/V2</c>, <c>/AESV2</c> and <c>/AESV3</c> — <c>/AESV4</c> accepted in PDF 2.0 —
/// and an <c>/AuthEvent</c> other than <c>/DocOpen</c> and <c>/EFOpen</c> (Table 25). Of the standard security handler's
/// dictionary (Table 21), an <c>/R</c> outside 2 to 6 — 7 accepted in PDF 2.0 —, and strings of another length than the
/// one the revision gives them: <c>/O</c> and <c>/U</c> 32 bytes up to revision 4, 48 from revision 5; <c>/OE</c> and
/// <c>/UE</c> 32, <c>/Perms</c> 16 (ISO 32000-2, 7.6.4.4). A string's length is judged only under an <c>/R</c> ISO 32000
/// defines. Another handler's dictionary is judged by Table 20 alone (<see cref="PdfValidationRuleId.SecurityHandlerUnknown"/>).
/// </para>
/// <para>
/// A reader that meets such a value cannot decrypt the document, or not as its writer meant: the document reads as
/// written only once decrypted, and before M16 the library decrypts nothing. Every fault is the file's, and none keeps
/// the structure from being read, the encryption dictionary and its strings being clear text: a warning (ADR 45). One
/// finding per value.
/// </para>
/// </remarks>
internal sealed class EncryptionInvalidRule : IValidationRule
{
    private static readonly PdfName O = PdfName.Get("O");
    private static readonly PdfName U = PdfName.Get("U");
    private static readonly PdfName OE = PdfName.Get("OE");
    private static readonly PdfName UE = PdfName.Get("UE");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName Cfm = PdfName.Get("CFM");
    private static readonly PdfName AuthEvent = PdfName.Get("AuthEvent");

    /// <summary>The crypt filter methods ISO 32000-1 defines (Table 25), and ISO 32000-2 with them.</summary>
    private static readonly string[] Methods = ["None", "V2", "AESV2", "AESV3"];

    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SecurityEncryptionInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        if (EncryptionDictionary.Find(context) is not { } encryption)
        {
            return;
        }

        if (encryption.Dictionary is null)
        {
            var what = encryption.Written is PdfReference reference
                ? string.Create(CultureInfo.InvariantCulture, $"names object {reference.Target().Number}, which is {RuleText.Kind(encryption.Resolved)}")
                : "is " + RuleText.Kind(encryption.Resolved);
            context.Report(
                this,
                encryption.Location,
                $"The trailer's /Encrypt {what}, not an encryption dictionary: the reader reads the document as unencrypted.",
                "Point /Encrypt at the encryption dictionary, or remove it if the document is not encrypted.");
            return;
        }

        var subject = encryption.Subject;

        if (encryption.Integer(EncryptionDictionary.V) is { } version && !encryption.IsVersion(version))
        {
            Report(context, encryption, Invariant($"{subject} gives /V {version}, which names no encryption algorithm ISO 32000 defines for use."));
        }

        if (encryption.Version is 2 or 3 && encryption.Integer(PdfName.Length) is { } length && (length is < 40 or > 128 || length % 8 != 0))
        {
            Report(context, encryption, Invariant($"{subject} gives /Length {length}, where /V {encryption.Version} asks for a key length that is a multiple of 8 from 40 to 128 bits."));
        }

        if (encryption.IsStandard)
        {
            CheckStandard(context, encryption, subject);
        }

        if (encryption.Value(encryption.Dictionary, EncryptionDictionary.CF) is not PdfDictionary filters)
        {
            return;
        }

        foreach (var (name, _) in filters)
        {
            if (encryption.Value(filters, name) is not PdfDictionary filter)
            {
                continue;
            }

            if (encryption.Name(filter, Cfm) is { } method && !IsMethod(method, encryption.Pdf20))
            {
                Report(context, encryption, $"{subject} gives the crypt filter {FileQuote(name)} the method {FileQuote(method)}, which ISO 32000 does not define.");
            }

            if (encryption.Name(filter, AuthEvent) is { Value: not ("DocOpen" or "EFOpen") } authEvent)
            {
                Report(context, encryption, $"{subject} gives the crypt filter {FileQuote(name)} the /AuthEvent {FileQuote(authEvent)}, where ISO 32000 defines /DocOpen and /EFOpen.");
            }
        }
    }

    private void CheckStandard(ValidationContext context, EncryptionDictionary encryption, string subject)
    {
        if (encryption.Integer(EncryptionDictionary.R) is { } written && !encryption.IsRevision(written))
        {
            Report(context, encryption, Invariant($"{subject} gives /R {written}, which names no revision of the standard security handler ISO 32000 defines."));
        }

        if (encryption.Revision is not { } revision)
        {
            return;
        }

        var passwords = revision <= 4 ? 32 : 48;
        CheckLength(context, encryption, subject, O, passwords, revision);
        CheckLength(context, encryption, subject, U, passwords, revision);
        CheckLength(context, encryption, subject, OE, 32, revision);
        CheckLength(context, encryption, subject, UE, 32, revision);
        CheckLength(context, encryption, subject, Perms, 16, revision);
    }

    private void CheckLength(ValidationContext context, EncryptionDictionary encryption, string subject, PdfName key, int expected, long revision)
    {
        if (encryption.Value(encryption.Dictionary, key) is PdfString value && value.Bytes.Length != expected)
        {
            Report(
                context,
                encryption,
                Invariant($"{subject} gives {FileQuote(key)} as a string of {value.Bytes.Length} bytes, where revision {revision} of the standard security handler gives it {expected}."));
        }
    }

    private void Report(ValidationContext context, EncryptionDictionary encryption, string message)
    {
        // One finding per value, as many as the dictionary has values: past the report's room, counted (#168).
        if (context.HasRoomFor(this))
        {
            context.Report(this, encryption.Location, message, "Write the encryption dictionary as ISO 32000 defines it, which only its writer can: the document is decrypted with it.");
        }
    }

    /// <summary>Determines whether <paramref name="method"/> is a crypt filter method ISO 32000 defines (Table 25).</summary>
    internal static bool IsMethod(PdfName method, bool pdf20) => Array.IndexOf(Methods, method.Value) >= 0 || (pdf20 && method.Value == "AESV4");

    private static string FileQuote(PdfName name) => IO.FileQuote.Name(name);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
