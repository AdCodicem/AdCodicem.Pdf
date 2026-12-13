using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A signature of a document, as its bytes describe it: which field holds it, what it is for, and which bytes of the file
/// it covers (<see cref="IPdfDocument.GetSignatures"/>).
/// </summary>
/// <remarks>
/// <para>
/// A description, never a verdict: it says what a signature <em>covers</em>, never whether it is <em>valid</em>. Whether the
/// covered bytes were signed by a key, and whether that key is trusted, is a matter of cryptography, which the core leaves to
/// <c>AdCodicem.Pdf.Signing</c> (ADR 41). It is computed once, when the signatures are listed, and reads nothing afterward, but for
/// <see cref="PdfSignaturePermissions.UsageRights"/>, the document's own dictionary.
/// </para>
/// <para>
/// An encrypted document's text strings are ciphertext until they are decrypted: its <see cref="FieldName"/> and
/// <see cref="SigningTime"/> are null. Its <c>/ByteRange</c> and <c>/Contents</c> are never encrypted
/// (ISO 32000-2, 7.6.2), and its coverage is computed all the same.
/// </para>
/// </remarks>
public sealed class PdfSignatureInfo
{
    /// <summary>
    /// The integers of a <c>/ByteRange</c> kept: real signers write four, a document signed again and again keeps each
    /// signature's own, and a range of millions of integers, which <see cref="PdfReaderLimits.MaxObjectLength"/> admits,
    /// would otherwise stay in memory with the listing, eight bytes an integer, for each signature that writes one (#715).
    /// </summary>
    internal const int MaxByteRangeKept = 64;

    private readonly FieldNameLink? _name;

    internal PdfSignatureInfo(
        FieldNameLink? name,
        PdfSignatureKind kind,
        string? filter,
        string? subFilter,
        string? signingTime,
        IReadOnlyList<long> byteRange,
        int byteRangeCount,
        PdfFileRange? contents,
        PdfSignatureCoverage coverage,
        int? revision,
        PdfSignaturePermissions permissions,
        PdfObjectId? id)
    {
        _name = name;
        Kind = kind;
        Filter = filter;
        SubFilter = subFilter;
        SigningTime = signingTime;
        ByteRange = byteRange;
        ByteRangeCount = byteRangeCount;
        Contents = contents;
        Coverage = coverage;
        Revision = revision;
        Permissions = permissions;
        Id = id;
    }

    /// <summary>
    /// Gets the fully qualified name of the signature field that holds the signature — the partial names from the root of the
    /// field tree down, joined by periods (ISO 32000-2, 12.7.4.2) —, or null: a signature <c>/Perms</c> alone names, a field
    /// with no name, an encrypted document, or a name whose partial names and the periods between them take more bytes than
    /// <see cref="PdfReaderLimits.MaxObjectLength"/>, which the listing reports under that guard's code. Under limits lifted
    /// past what a string can hold, a name whose characters a string cannot hold is not made: reading it throws
    /// <see cref="OutOfMemoryException"/>.
    /// </summary>
    /// <remarks>Made each time it is asked, from what was read when the signatures were listed: a name costs the depth of its field.</remarks>
    public string? FieldName => _name?.ToQualifiedName();

    /// <summary>Gets what the signature is for.</summary>
    public PdfSignatureKind Kind { get; }

    /// <summary>Gets the signature handler the dictionary's <c>/Filter</c> names, such as <c>Adobe.PPKLite</c>, or null.</summary>
    public string? Filter { get; }

    /// <summary>
    /// Gets the encoding of the signature value the dictionary's <c>/SubFilter</c> names, such as <c>ETSI.CAdES.detached</c>,
    /// or null.
    /// </summary>
    public string? SubFilter { get; }

    /// <summary>
    /// Gets the signing time as the dictionary's <c>/M</c> writes it — a PDF date, such as <c>D:20240115103000+01'00'</c> —,
    /// never read against a clock; null when it writes none, or the document is encrypted.
    /// </summary>
    /// <remarks>A time the signer's computer claims: a trusted time comes from a time stamp, which M27 reads.</remarks>
    public string? SigningTime { get; }

    /// <summary>
    /// Gets the integers of the dictionary's <c>/ByteRange</c> as written — pairs of an offset and a length —, the first 64 of
    /// them where it writes more (<see cref="ByteRangeCount"/> gives how many it writes); empty when it holds anything but
    /// integers, is indirect, or is absent.
    /// </summary>
    /// <remarks><see cref="Coverage"/> is decided over every integer the range writes, not only those kept here.</remarks>
    public IReadOnlyList<long> ByteRange { get; }

    /// <summary>
    /// Gets how many integers the dictionary's <c>/ByteRange</c> writes — four for every known signer —, of which
    /// <see cref="ByteRange"/> keeps the first 64; 0 when it holds anything but integers, is indirect, or is absent.
    /// </summary>
    public int ByteRangeCount { get; }

    /// <summary>
    /// Gets where the dictionary's <c>/Contents</c> string lies in the file, from its <c>&lt;</c> to its <c>&gt;</c>, found
    /// by lexing the dictionary's own bytes; null when it is not a hexadecimal string the dictionary holds once, the
    /// dictionary has no bytes of its own to lex — in an object stream, or written direct in a field itself written direct —,
    /// or a key that leads to it is written twice. A dictionary written direct in a field's <c>/V</c> or in an entry of
    /// <c>/Perms</c> is lexed in the object that holds it.
    /// A dictionary — or the object holding it — that a revision later than the one <see cref="ByteRange"/> ends with wrote
    /// again, in the file or in an object stream, is lexed where that revision placed it, the definition it signed, and its <see cref="Coverage"/>
    /// and <see cref="Revision"/> decided there; the other members are read from the newest definition, which is kept
    /// whole where that revision gives no entry in use or none whose bytes can be lexed.
    /// </summary>
    public PdfFileRange? Contents { get; }

    /// <summary>Gets which bytes of the file the signature covers.</summary>
    public PdfSignatureCoverage Coverage { get; }

    /// <summary>
    /// Gets the index, oldest first from 0, of the revision the covered bytes end with — the one the signature closes —, or
    /// null when they end at none.
    /// </summary>
    public int? Revision { get; }

    /// <summary>
    /// Gets what the signature says may change after it: a certification's access permission, the fields it locks, the usage
    /// rights it grants, as the file declares them.
    /// </summary>
    public PdfSignaturePermissions Permissions { get; }

    /// <summary>A copy of this description with <paramref name="permissions"/> in place of its own.</summary>
    internal PdfSignatureInfo WithPermissions(PdfSignaturePermissions permissions) =>
        new(_name, Kind, Filter, SubFilter, SigningTime, ByteRange, ByteRangeCount, Contents, Coverage, Revision, permissions, Id)
        {
            Defect = Defect,
            PlaceDefect = PlaceDefect,
            Position = Position,
            InField = InField,
        };

    /// <summary>
    /// A copy of this description with <paramref name="contents"/>, <paramref name="coverage"/>, <paramref name="revision"/>,
    /// <paramref name="defect"/> and <paramref name="position"/> in place of its own; the newest definition's place stays.
    /// </summary>
    internal PdfSignatureInfo WithCoverage(PdfFileRange? contents, PdfSignatureCoverage coverage, int? revision, SignatureCoverageDefect defect, long position) =>
        new(_name, Kind, Filter, SubFilter, SigningTime, ByteRange, ByteRangeCount, contents, coverage, revision, Permissions, Id)
        {
            Defect = defect,
            PlaceDefect = PlaceDefect,
            Position = position,
            InField = InField,
        };

    /// <summary>Gets the signature dictionary's identifier, or null when it is direct.</summary>
    internal PdfObjectId? Id { get; }

    /// <summary>Gets why the coverage is malformed or partial, which the <c>signature.*</c> rules report.</summary>
    internal SignatureCoverageDefect Defect { get; init; }

    /// <summary>
    /// Gets whether the newest definition of the signature dictionary has no bytes of its own — in an object stream, or written
    /// where no key leads to it —, which <c>signature.dictionary-in-object-stream</c> reports: kept when the coverage is
    /// decided where the signed revision placed the dictionary instead (#744).
    /// </summary>
    internal SignatureCoverageDefect PlaceDefect { get; init; }

    /// <summary>Gets where the signature dictionary, or the object it is written in, lies in the file; −1 where unknown.</summary>
    internal long Position { get; init; } = -1;

    /// <summary>Gets a value indicating whether a signature field holds the signature, not <c>/Perms</c> alone.</summary>
    internal bool InField { get; init; } = true;
}
