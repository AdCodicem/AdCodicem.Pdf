using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A signature of a document, as its bytes describe it: which field holds it, what it is for, and which bytes of the file
/// it covers (<see cref="PdfDocument.GetSignatures"/>).
/// </summary>
/// <remarks>
/// <para>
/// A description, never a verdict: it says what a signature <em>covers</em>, never whether it is <em>valid</em>. Whether the
/// covered bytes were signed by a key, and whether that key is trusted, is a matter of cryptography, which the core leaves to
/// <c>AdCodicem.Pdf.Signing</c> (ADR 41). It is computed once, when the signatures are listed, and reads nothing afterward,
/// but for <see cref="FieldName"/>, made from what was read when first asked.
/// </para>
/// <para>
/// An encrypted document's text strings are ciphertext until they are decrypted: its <see cref="FieldName"/> and
/// <see cref="SigningTime"/> are null. Its <c>/ByteRange</c> and <c>/Contents</c> are never encrypted
/// (ISO 32000-2, 7.6.2), and its coverage is computed all the same.
/// </para>
/// </remarks>
public sealed class PdfSignatureInfo
{
    /// <summary>What <see cref="_fieldName"/> holds until the name is made: an instance no name made is.</summary>
    private static readonly string Unmade = new('\uFFFF', 1);

    private readonly FieldNameLink? _name;
    private string? _fieldName;

    internal PdfSignatureInfo(
        FieldNameLink? name,
        PdfSignatureKind kind,
        string? filter,
        string? subFilter,
        string? signingTime,
        IReadOnlyList<long> byteRange,
        PdfFileRange? contents,
        PdfSignatureCoverage coverage,
        int? revision,
        PdfObjectId? id)
    {
        _name = name;
        _fieldName = name is null ? null : Unmade;
        Kind = kind;
        Filter = filter;
        SubFilter = subFilter;
        SigningTime = signingTime;
        ByteRange = byteRange;
        Contents = contents;
        Coverage = coverage;
        Revision = revision;
        Id = id;
    }

    /// <summary>
    /// Gets the fully qualified name of the signature field that holds the signature — the partial names from the root of the
    /// field tree down, joined by periods (ISO 32000-2, 12.7.4.2) —, or null: a signature <c>/Perms</c> alone names, a field
    /// with no name, or an encrypted document.
    /// </summary>
    public string? FieldName
    {
        get
        {
            // Made from what was read when the signatures were listed; a race makes the same string twice.
            var name = Volatile.Read(ref _fieldName);

            if (ReferenceEquals(name, Unmade))
            {
                name = _name!.ToQualifiedName();
                Volatile.Write(ref _fieldName, name);
            }

            return name;
        }
    }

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
    /// Gets the integers of the dictionary's <c>/ByteRange</c> as written — pairs of an offset and a length, whatever their
    /// count —; empty when it holds anything but integers, is indirect, or is absent.
    /// </summary>
    public IReadOnlyList<long> ByteRange { get; }

    /// <summary>
    /// Gets where the dictionary's <c>/Contents</c> string lies in the file, from its <c>&lt;</c> to its <c>&gt;</c>, found
    /// by lexing the dictionary's own bytes; null when it is not a hexadecimal string the dictionary holds once, or the
    /// dictionary has no bytes of its own — written direct, or in an object stream.
    /// </summary>
    public PdfFileRange? Contents { get; }

    /// <summary>Gets which bytes of the file the signature covers.</summary>
    public PdfSignatureCoverage Coverage { get; }

    /// <summary>
    /// Gets the index, oldest first from 0, of the revision the covered bytes end with — the one the signature closes —, or
    /// null when they end at none.
    /// </summary>
    public int? Revision { get; }

    /// <summary>Gets the signature dictionary's identifier, or null when it is direct.</summary>
    internal PdfObjectId? Id { get; }
}
