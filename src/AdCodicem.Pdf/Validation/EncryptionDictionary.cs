using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The trailer's <c>/Encrypt</c>, as the security rules judge it: what it is written as, what it reads as, and, where it
/// reads as a dictionary, the security handler it names and the values Tables 20 and 21 of ISO 32000-1 give it.
/// </summary>
/// <remarks>
/// <para>
/// The trailer judged is the one the reader reads the document with, its sections merged as readers merge them. An
/// <c>/Encrypt</c> that reads as null — none, a <c>null</c>, a reference to an object the file lacks — gives nothing to judge:
/// the key is absent (ISO 32000-1, 7.3.7, 7.3.10), and a reference to nothing is <c>object.reference-missing</c>'s. Nor is
/// one the reader read only as far as one of its limits let it: written in a trailer a limit cut, or naming an object a
/// limit cut or left out of the index, through a chain of references too — what it holds past the cut is unknown, and
/// <c>xref.checked-in-part</c> or the reader's <c>limit.*</c> report says so (ADR 34).
/// </para>
/// <para>
/// The encryption dictionary and the strings written in it are never encrypted (7.6.1): they read as written in an encrypted
/// document too, as the reader reads them before M16 decrypts anything. A string the dictionary reaches through a reference
/// is an indirect object's, which 7.6.1 does not exempt, and is judged as the reader reads it. A value whose type is not the one the Arlington
/// model gives its key is <c>object.value-type-wrong</c>'s, a required key absent <c>object.key-missing</c>'s: the security
/// rules judge what a value of the right type says, and read none of another type.
/// </para>
/// </remarks>
internal sealed class EncryptionDictionary
{
    /// <summary>The <c>/R</c> key of the standard security handler's dictionary (Table 21).</summary>
    internal static readonly PdfName R = PdfName.Get("R");

    /// <summary>The <c>/V</c> key of an encryption dictionary (Table 20).</summary>
    internal static readonly PdfName V = PdfName.Get("V");

    /// <summary>The <c>/SubFilter</c> key of an encryption dictionary (Table 20).</summary>
    internal static readonly PdfName SubFilter = PdfName.Get("SubFilter");

    /// <summary>The <c>/CF</c> key of an encryption dictionary, its crypt filters (Table 20).</summary>
    internal static readonly PdfName CF = PdfName.Get("CF");

    /// <summary>The <c>/P</c> key of the standard security handler's dictionary, its permissions (Table 21).</summary>
    internal static readonly PdfName P = PdfName.Get("P");

    private static readonly PdfName Standard = PdfName.Get("Standard");

    private readonly IO.PdfFileReader _reader;

    private EncryptionDictionary(IO.PdfFileReader reader, PdfObject written, PdfObject resolved, PdfValidationLocation location, bool pdf20)
    {
        _reader = reader;
        Written = written;
        Resolved = resolved;
        Location = location;
        Pdf20 = pdf20;
        Dictionary = resolved as PdfDictionary;

        if (Dictionary is not null)
        {
            Handler = Name(PdfName.Filter);
            IsStandard = Handler == Standard;
        }
    }

    /// <summary>Gets the trailer's <c>/Encrypt</c> as the file wrote it.</summary>
    public PdfObject Written { get; }

    /// <summary>Gets what <see cref="Written"/> reads as: never null, nor <see cref="PdfNull"/>.</summary>
    public PdfObject Resolved { get; }

    /// <summary>Gets <see cref="Resolved"/> as a dictionary, or null when it is a value of another type — a stream among them.</summary>
    public PdfDictionary? Dictionary { get; }

    /// <summary>Gets where a finding on the dictionary is placed: the object it is, or the trailer it is written in.</summary>
    public PdfValidationLocation Location { get; }

    /// <summary>Gets a value indicating whether the file declares PDF 2.0, whose values ISO 32000-2 adds.</summary>
    public bool Pdf20 { get; }

    /// <summary>Gets the security handler <c>/Filter</c> names, or null when it names none.</summary>
    public PdfName? Handler { get; }

    /// <summary>Gets a value indicating whether <c>/Filter</c> names the standard security handler, whose dictionary Table 21 gives.</summary>
    public bool IsStandard { get; }

    /// <summary>
    /// Gets how a message names the dictionary: <c>The encryption dictionary, object 9,</c>, or the one written in the
    /// trailer.
    /// </summary>
    public string Subject => Written is PdfReference reference
        ? string.Create(CultureInfo.InvariantCulture, $"The encryption dictionary, object {reference.Target().Number},")
        : "The encryption dictionary written in the trailer";

    /// <summary>
    /// Finds the trailer's <c>/Encrypt</c> the security rules judge, or null when there is none to judge: it reads as null,
    /// or one of the reader's limits kept it from being read whole.
    /// </summary>
    public static EncryptionDictionary? Find(ValidationContext context)
    {
        var reader = context.Document.Reader;

        if (context.Document.Trailer.GetRaw(PdfName.Encrypt) is not { } written || reader.IsWrittenInCutTrailer(PdfName.Encrypt))
        {
            return null;
        }

        var resolved = written.Resolve();

        // An object whose endobj is missing may be one the end of the file cut, a truncated file's last: its values may be
        // what the cut left of them.
        if (resolved is PdfNull || (written is PdfReference reference && (reader.LeftByGuard(reference) || reader.IsEndObjMissing(reference.Target().Number, out _))))
        {
            return null;
        }

        var location = written is PdfReference named
            ? PdfValidationLocation.OfObject(named.Target())
            : reader.TrailerLocation >= 0 ? PdfValidationLocation.AtPosition(reader.TrailerLocation) : default;
        return new EncryptionDictionary(reader, written, resolved, location, ArlingtonWalk.DeclaredVersion(context.Document) == 20);
    }

    /// <summary>Gets the integer <paramref name="key"/> gives, through a reference too, or null when it gives none.</summary>
    public long? Integer(PdfName key) => Integer(Dictionary, key);

    /// <summary>Gets the name <paramref name="key"/> gives, through a reference too, or null when it gives none.</summary>
    public PdfName? Name(PdfName key) => Name(Dictionary, key);

    /// <summary>
    /// Gets what <paramref name="key"/> of <paramref name="dictionary"/> reads as, through a reference too; null when it gives
    /// none, or names an object one of the reader's limits cut or left out of the index, whose value is the guard's.
    /// </summary>
    public PdfObject? Value(PdfDictionary? dictionary, PdfName key)
    {
        if (dictionary?.GetRaw(key) is not { } written)
        {
            return null;
        }

        var value = written.Resolve();
        return written is PdfReference reference && _reader.LeftByGuard(reference) ? null : value;
    }

    /// <summary>
    /// Determines whether <paramref name="dictionary"/> lacks <paramref name="key"/>: none, or a value that reads as null —
    /// not one that names an object a guard cut or left out, which may be there.
    /// </summary>
    public bool Lacks(PdfDictionary dictionary, PdfName key) =>
        dictionary.GetRaw(key) is not { } written ||
        (written.Resolve() is PdfNull && !(written is PdfReference reference && _reader.LeftByGuard(reference)));

    /// <summary>Gets the integer <paramref name="key"/> of <paramref name="dictionary"/> gives, as <see cref="Value"/> reads it.</summary>
    public long? Integer(PdfDictionary? dictionary, PdfName key) => Value(dictionary, key) is PdfInteger integer ? integer.Value : null;

    /// <summary>Gets the name <paramref name="key"/> of <paramref name="dictionary"/> gives, as <see cref="Value"/> reads it.</summary>
    public PdfName? Name(PdfDictionary? dictionary, PdfName key) => Value(dictionary, key) as PdfName;

    /// <summary>
    /// Gets the <c>/V</c> the dictionary gives, where it is one ISO 32000 defines: 1 to 5, and 6 in a file that declares PDF
    /// 2.0 (ISO/TS 32003); null otherwise.
    /// </summary>
    public long? Version => Integer(V) is { } version && IsVersion(version) ? version : null;

    /// <summary>
    /// Gets the <c>/R</c> the standard security handler's dictionary gives, where it is one ISO 32000 defines: 2 to 6, and 7
    /// in a file that declares PDF 2.0 (ISO/TS 32003); null otherwise, and for another handler.
    /// </summary>
    public long? Revision => IsStandard && Integer(R) is { } revision && IsRevision(revision) ? revision : null;

    /// <summary>Determines whether <paramref name="version"/> is a <c>/V</c> ISO 32000 defines, 0 — "undocumented, shall not be used" — aside.</summary>
    public bool IsVersion(long version) => version is >= 1 and <= 5 || (Pdf20 && version == 6);

    /// <summary>Determines whether <paramref name="revision"/> is an <c>/R</c> ISO 32000 defines for the standard security handler.</summary>
    public bool IsRevision(long revision) => revision is >= 2 and <= 6 || (Pdf20 && revision == 7);
}
