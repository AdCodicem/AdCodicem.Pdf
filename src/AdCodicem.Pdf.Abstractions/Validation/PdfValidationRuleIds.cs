namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The identifiers of the validation rules. They are part of the public contract: callers filter on them and
/// repair keys its remedies off them, so renaming one is a breaking change once a stable release carries it.
/// </summary>
/// <remarks>
/// An identifier is <c>family.name</c>, both in lowercase kebab case. The family is never a profile's name,
/// since a rule runs in every profile that includes it. One identifier names one rule, which always reports at
/// the same severity, and no identifier equals one of <see cref="Diagnostics.PdfDiagnosticCodes"/>: findings
/// and diagnostics are different things. <c>docs/website/docs/reference/validation-rules.md</c> lists every
/// identifier.
/// </remarks>
public static class PdfValidationRuleIds
{
    /// <summary>
    /// No <c>%PDF-</c> header in the first 1,024 bytes of the file, where readers look for it: some refuse the
    /// file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileHeaderMissing = "file.header-missing";

    /// <summary>
    /// The <c>%PDF-</c> header does not start at the file's first byte: something precedes it.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileHeaderOffset = "file.header-offset";

    /// <summary>
    /// The header names no version of PDF — 1.0 to 1.7, or 2.0. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileHeaderVersionInvalid = "file.header-version-invalid";

    /// <summary>
    /// No <c>%%EOF</c> marker in the last 1,024 bytes of the file: the file was cut short, or something was
    /// appended after its end. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileEofMissing = "file.eof-missing";

    /// <summary>
    /// No <c>startxref</c> followed by an offset at the end of the file: the file gives no way into its
    /// cross-reference index, which readers rebuild each in their own way. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string FileStartXRefMissing = "file.startxref-missing";

    /// <summary>
    /// The offset <c>startxref</c> gives holds no cross-reference section. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string FileStartXRefWrong = "file.startxref-wrong";

    /// <summary>
    /// A cross-reference table is not followed by its trailer: the <c>trailer</c> keyword is missing.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string FileTrailerMissing = "file.trailer-missing";

    /// <summary>
    /// A trailer is not a well-formed dictionary. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string FileTrailerMalformed = "file.trailer-malformed";

    /// <summary>
    /// The trailer's <c>/Root</c> is missing, is not a reference — unless it is the catalog written in the trailer, which
    /// <see cref="FileRootDirect"/> reports —, or does not lead to a document catalog. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string FileRootInvalid = "file.root-invalid";

    /// <summary>
    /// The trailer's <c>/Root</c> is the document catalog written in the trailer, a direct dictionary, where ISO 32000-1
    /// (Table 15) asks for an indirect reference to it. The reader takes it as the catalog.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileRootDirect = "file.root-direct";

    /// <summary>
    /// A section's <c>/Size</c> is missing, or is not one more than the highest object number the section and
    /// those it updates use. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileSizeWrong = "file.size-wrong";

    /// <summary>
    /// A value a section's trailer — a classic table's, or a cross-reference stream's dictionary — gives the reader to read
    /// the chain is written as the specification does not allow: a reference where it must be direct, a real with no
    /// fractional part where it must be an integer. The reader reads such a value all the same, reads it only to tell a
    /// place — a hybrid file's stream's own <c>/Prev</c>, which the chain does not follow —, or does not read it at all —
    /// a <c>/W</c> element past the third —, which is then judged as written.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FileTrailerValueWrong = "file.trailer-value-wrong";

    /// <summary>
    /// A cross-reference section the chain names is there and cannot be read, holds fewer rows than it declares, or
    /// has a row that gives an object in use what no entry can hold. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefSectionMalformed = "xref.section-malformed";

    /// <summary>
    /// A cross-reference stream gives a row of a reserved type: a type ISO 32000-1 does not define, which it reads as a
    /// reference to the null object. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefEntryTypeReserved = "xref.entry-type-reserved";

    /// <summary>
    /// A cross-reference section a <c>/Prev</c> or an <c>/XRefStm</c> names is neither there nor near it, or what
    /// names it is not an offset. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefSectionNotFound = "xref.section-not-found";

    /// <summary>
    /// A cross-reference section a <c>/Prev</c> or an <c>/XRefStm</c> names starts a few bytes from where it is
    /// named. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefSectionShifted = "xref.section-shifted";

    /// <summary>
    /// A cross-reference section a <c>/Prev</c> or an <c>/XRefStm</c> names is not where it is named, and the reader
    /// takes one near it that the file does not confirm: found only where it may lie inside another object and the
    /// reader's scan for objects does not count what it takes as found between objects — in the data of a stream whose
    /// length that scan does not confirm, which it does for a direct <c>/Length</c> an <c>endstream</c> follows and for
    /// an indirect one whose object the file's bytes give where an <c>endstream</c> follows the length it holds, short
    /// of where a load ends the data of a stream that lost its <c>endstream</c>, as far as the bytes it reads tell, and,
    /// past there, in a comment or a string as a load reads the bytes from there; in the data of an attached file — a
    /// stream of <c>/Type /EmbeddedFile</c>, or data that starts with <c>%PDF-</c> or <c>%FDF-</c> —, short of where its
    /// own length ends it; or past a string that runs past its object —, or past where what that scan keeps is whole —
    /// past the places it records within <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/>, or past the last
    /// object it passed before where a source's data ends, short of the length it gives, or, where either
    /// ends what it keeps while it awaits the object of a stream's indirect <c>/Length</c>, past that stream's data's
    /// start. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefSectionUnconfirmed = "xref.section-unconfirmed";

    /// <summary>
    /// A classic cross-reference table holds no subsection: its <c>trailer</c> keyword follows its <c>xref</c> keyword, or
    /// a dictionary with no keyword before it does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefSubsectionMissing = "xref.subsection-missing";

    /// <summary>
    /// A classic cross-reference table holds rows not in the 20-byte form ISO 32000-1 (7.5.4) gives each: a ten-digit offset,
    /// a space, a five-digit generation, a space, <c>n</c> or <c>f</c>, and a two-byte end of line. The reader reads them by
    /// their tokens. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefEntryWidthWrong = "xref.entry-width-wrong";

    /// <summary>
    /// A <c>/Prev</c> of the chain of cross-reference sections names a section the chain has already read, or one it has
    /// already reached and could not read though it declares itself one, or an offset it has already named, and the
    /// sections before the loop are out of reach — not a hybrid file's stream the chain read only through a newer table's
    /// <c>/XRefStm</c> and that starts before the section whose <c>/Prev</c> it is, an older revision's, which that
    /// <c>/Prev</c> reads again, the <c>/XRefStm</c> being <see cref="XRefHybridStreamWrong"/>'s; one that starts past that
    /// section, newer than it, is a loop (#330). Nor one that section, a classic table, gives a row for, its own revision's,
    /// whose stale <c>/Prev</c> is looked past for the section it means, <see cref="XRefSectionShifted"/>'s or
    /// <see cref="XRefSectionNotFound"/>'s (#466). <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefChainLoop = "xref.chain-loop";

    /// <summary>
    /// The chain of cross-reference sections, each read whole, indexes no object, not even the free head of the list, and
    /// the index is rebuilt by scanning the file. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefChainEmpty = "xref.chain-empty";

    /// <summary>
    /// A hybrid file's table names through <c>/XRefStm</c> no cross-reference stream of its revision — an older revision's
    /// stream an older section's <c>/Prev</c> reaches too among them, one that starts before that section (#330), and that
    /// this section, where it is a classic table, gives no row for (#466) —, and what only that stream indexes is lost.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefHybridStreamWrong = "xref.hybrid-stream-wrong";

    /// <summary>
    /// A hybrid file's cross-reference stream that an older table names through <c>/XRefStm</c> is named too by a newer
    /// table, and the chain reads sections between the two: read with the newer table, the stream's rows stand over the
    /// updates those sections made (#321). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefHybridStreamStale = "xref.hybrid-stream-stale";

    /// <summary>
    /// An in-use entry places its object where it is not, nor near it; or in an object stream that does not hold
    /// it, or holds it written as a stream. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefEntryBroken = "xref.entry-broken";

    /// <summary>
    /// An in-use entry places its object a few bytes from where it is, or at another index of its object stream.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefEntryShifted = "xref.entry-shifted";

    /// <summary>
    /// An in-use entry leads the reader to a header of its object the file does not designate, which it serves the
    /// object from all the same. Where the offset holds no header of the object, the reader takes one within 512 bytes
    /// either side of it: the nearest of several definitions its scan for objects counts as found between objects, none
    /// of which the entries next to it in the file's index are shifted alike to; or a header that scan takes only as
    /// the bytes give it and does not count so — in the data of a stream whose length it does not confirm, which it
    /// does for a direct <c>/Length</c> an <c>endstream</c> follows and for an indirect one whose object the file's
    /// bytes give where an <c>endstream</c> follows the length it holds, short of where a load ends the data of a
    /// stream that lost its <c>endstream</c>, as far as the bytes it reads tell, and, past there, in a comment or a
    /// string as a load reads the bytes from there; in the data of an attached file
    /// (<see cref="XRefSectionUnconfirmed"/>), short of where its own length ends it; or past a string that runs past its
    /// object —, or past where what that scan keeps is whole — past the places it records within
    /// <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/>, or past the last object it passed before where a source's data ends, short of the length it gives, or, where either ends what it keeps while it awaits the
    /// object of a stream's indirect <c>/Length</c>, past that stream's data's start. Where the offset cuts a number —
    /// a digit before it, a digit or a sign at it — and a header of the object is written there, glued to the digits before
    /// it, which the reader cannot tell from an offset that lands inside another header's number, the reader takes the
    /// definition of the object it finds within those bytes, though none of the entries next to it is shifted alike to it,
    /// or, where it finds none there, the header written at the offset. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefEntryUnconfirmed = "xref.entry-unconfirmed";

    /// <summary>
    /// An entry's generation is not the one its object is written with: readers that match generations read the
    /// object as missing. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefGenerationMismatch = "xref.generation-mismatch";

    /// <summary>
    /// An object stream needs, to be read, an object that only reading it — or another stream that needs it in turn —
    /// can give: its <c>/Length</c>, <c>/Type</c>, <c>/Filter</c>, <c>/DecodeParms</c>, <c>/N</c> or <c>/First</c>
    /// names an object it holds — of a stream not of <c>/Type /ObjStm</c>, its <c>/Type</c>.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefObjectStreamCircular = "xref.object-stream-circular";

    /// <summary>
    /// An object stream entries place objects in is missing, is not an object stream, or cannot be read.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string XRefObjectStreamBroken = "xref.object-stream-broken";

    /// <summary>
    /// An object stream gives its <c>/N</c>, <c>/First</c> or <c>/Length</c> as a real number with no fractional part,
    /// where the specification asks for an integer, and is read all the same. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefObjectStreamValueWrong = "xref.object-stream-value-wrong";

    /// <summary>
    /// Offsets of the file name the white space before what they designate rather than its first byte — reported
    /// once for the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefOffsetImprecise = "xref.offset-imprecise";

    /// <summary>
    /// In-use objects are numbered above the trailer's <c>/Size</c>, which the specification makes a conforming
    /// reader ignore — reported once for the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string XRefObjectPastSize = "xref.object-past-size";

    /// <summary>
    /// Part of the index could not be checked: one of the reader's limits stopped it, or the document is
    /// encrypted and its object streams are readable only once decrypted. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string XRefCheckedInPart = "xref.checked-in-part";

    /// <summary>
    /// An object reachable from the trailer refers to an object the file lacks — none in its index, a free entry, or a
    /// generation other than the one the object of that number carries: its header's, or 0 for one an object stream
    /// holds —, which reads as null. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectReferenceMissing = "object.reference-missing";

    /// <summary>
    /// An object reachable from the trailer refers to an object whose value is a reference, and so on along a chain that
    /// reaches no value — it loops back to an object it passed, or runs past the 32 references a resolution follows —,
    /// which reads as null. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string ObjectReferenceChainUnresolved = "object.reference-chain-unresolved";

    /// <summary>
    /// An object reachable from the trailer does not end with <c>endobj</c>. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectEndObjMissing = "object.endobj-missing";

    /// <summary>
    /// An object reachable from the trailer holds a name with a null character, written <c>#00</c>, which a name
    /// cannot contain. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectNameNullCharacter = "object.name-null-character";

    /// <summary>
    /// An object reachable from the trailer lacks a key the Arlington PDF Model requires of its type in the version
    /// the file declares, or an array lacks an element it requires. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectKeyMissing = "object.key-missing";

    /// <summary>
    /// A value of an object reachable from the trailer is of a type the Arlington PDF Model does not allow for its key
    /// — a string where an integer belongs, a stream where a dictionary does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectValueTypeWrong = "object.value-type-wrong";

    /// <summary>
    /// The <c>/Type</c> or <c>/Subtype</c> of an object reachable from the trailer is a name the Arlington PDF Model does
    /// not list for its type. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string ObjectTypeValueWrong = "object.type-value-wrong";

    /// <summary>
    /// An object reachable from the trailer has a key the Arlington PDF Model says the version the file declares
    /// deprecates. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string ObjectKeyDeprecated = "object.key-deprecated";

    /// <summary>
    /// A kid of the page tree loops back to the node listing it or to a node above it: what the tree should have
    /// listed there is unknown. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string PageTreeCycle = "page-tree.cycle";

    /// <summary>
    /// A kid of the page tree names a node or a page the tree lists elsewhere, which counts each time it is listed.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeNodeRepeated = "page-tree.node-repeated";

    /// <summary>
    /// A node of the page tree has no <c>/Kids</c> array, so lists no page. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeKidsMissing = "page-tree.kids-missing";

    /// <summary>
    /// A kid of the page tree is null, names an object the file lacks, is a stream, is neither a page nor a node,
    /// or is written in the array rather than referred to. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeKidInvalid = "page-tree.kid-invalid";

    /// <summary>
    /// A node of the page tree has no <c>/Count</c>, or one that is not the number of pages below it.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeCountMismatch = "page-tree.count-mismatch";

    /// <summary>
    /// A node or a page has no <c>/Parent</c>, or one that is not the node listing it; or the root has one.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeParentWrong = "page-tree.parent-wrong";

    /// <summary>
    /// A page has no <c>/MediaBox</c>, its own or inherited, or one that is not a rectangle of four numbers
    /// enclosing an area. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeMediaBoxInvalid = "page-tree.mediabox-invalid";

    /// <summary>
    /// A page has no <c>/Resources</c>, its own or inherited. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string PageTreeResourcesMissing = "page-tree.resources-missing";

    /// <summary>
    /// An object of <c>/Type /Page</c>, with a <c>/Parent</c> or <c>/Contents</c>, that the page tree does not list:
    /// no reader shows it. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string PageTreePageOrphaned = "page-tree.page-orphaned";

    /// <summary>
    /// A stream's <c>/Length</c> is missing, is not an integer a stream can have, or does not give the length of its data,
    /// which the <c>endstream</c> found after it ends: the reader took the data up to that keyword, as every reader does.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamLengthWrong = "stream.length-wrong";

    /// <summary>
    /// A stream's data is not followed by <c>endstream</c>, though its <c>/Length</c> gives where it ends, which its object's
    /// <c>endobj</c> follows: the reader took the declared length. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamEndStreamMissing = "stream.endstream-missing";

    /// <summary>
    /// Nothing the file holds confirms where a stream's data ends — no <c>endstream</c>, and no <c>/Length</c> that its
    /// object's <c>endobj</c> follows —, or the data ends short of what confirmed it: the reader took a length it cannot
    /// vouch is the stream's. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string StreamEndUnconfirmed = "stream.end-unconfirmed";

    /// <summary>
    /// A stream's <c>stream</c> keyword is followed by spaces or tabs before its end of line, which ISO 32000-1 (7.3.8.1)
    /// does not allow: its <c>/Length</c>, counted from past the end of line, ends before its <c>endstream</c>, and the reader
    /// took the data from there, as qpdf does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamKeywordEolWrong = "stream.keyword-eol-wrong";

    /// <summary>
    /// A stream's <c>/DecodeParms</c> does not match its <c>/Filter</c>: given without a filter, an array of another length
    /// than the filters, an element that is neither a dictionary nor null, or a parameter whose value the filter does not
    /// allow, which decoding replaced. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamDecodeParmsMismatch = "stream.decode-parms-mismatch";

    /// <summary>
    /// An image XObject lacks an entry its filter requires, or gives one a value its filter does not allow: a
    /// <c>/BitsPerComponent</c> or <c>/ColorSpace</c> missing where neither <c>/ImageMask</c> nor JPX supplies it, a
    /// <c>/BitsPerComponent</c> other than 1, 2, 4, 8 or 16, other than 1 for a mask or a CCITT or JBIG2 image, other than
    /// 8 for a DCT image, or a <c>/ColorSpace</c> on a mask. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamImageEntryWrong = "stream.image-entry-wrong";

    /// <summary>
    /// A stream's data does not decode whole: data was lost, or decoded to what may be wrong — Flate data cut short or
    /// corrupt, an end marker inside a unit, bytes that encode nothing passed over, predicted rows that do not fit. A content
    /// rule (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string StreamDataLost = "stream.data-lost";

    /// <summary>
    /// A stream's data decodes whole but is not as its filters write it: a Flate checksum that disagrees with it, data that
    /// is not zlib or lacks its end marker, a filter ISO 32000-1 does not define. A content rule
    /// (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string StreamDataMalformed = "stream.data-malformed";

    /// <summary>
    /// A stream's data was not decoded whole because one of the reader's limits stopped it, or the streams left once the
    /// content rules decoded as much as <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/> lets them were not
    /// checked: raising the limit lets them be. Or the document is encrypted, and the data of its streams, which the content
    /// rules do not decrypt, was not checked: one finding gives their count. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>).
    /// <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string StreamCheckedInPart = "stream.checked-in-part";

    /// <summary>
    /// A widget annotation a page lists belongs to no field of the interactive form: neither the form's <c>/Fields</c> nor a
    /// field's <c>/Kids</c> lists it. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string AnnotationWidgetFieldMissing = "annotation.widget-field-missing";

    /// <summary>
    /// A destination an outline item, an action or a link annotation goes to names no page of the page tree, or a view ISO
    /// 32000 does not define, or gives that view parameters it does not take. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string DestinationTargetInvalid = "destination.target-invalid";

    /// <summary>
    /// A named destination names nothing the catalog's <c>/Dests</c> or its <c>/Dests</c> name tree defines: a viewer goes
    /// nowhere. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string DestinationNameUnresolved = "destination.name-unresolved";

    /// <summary>
    /// The trailer gives no file identifier <c>/ID</c> where ISO 32000 requires one: in an encrypted document, whose key the
    /// standard security handler computes from it, and in a file that declares PDF 2.0. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string MetadataIdMissing = "metadata.id-missing";

    /// <summary>
    /// The trailer's <c>/ID</c> is not an array of two byte strings, or, in an encrypted document, is written as a reference,
    /// whose strings would be encrypted. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string MetadataIdInvalid = "metadata.id-invalid";

    /// <summary>
    /// A value the Arlington PDF Model types as a date is a string no reader reads as one — words, nothing, a year of zero —:
    /// ISO 32000-1 writes <c>D:YYYYMMDDHHmmSSOHH'mm</c>, and the rule holds a date to what poppler reads.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string MetadataDateMalformed = "metadata.date-malformed";

    /// <summary>
    /// The trailer's <c>/Encrypt</c> is not an encryption dictionary, or the dictionary gives a value ISO 32000 does not
    /// define for its key: a <c>/V</c>, an <c>/R</c>, a key length, a crypt filter's method, a password string of the wrong
    /// length. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SecurityEncryptionInvalid = "security.encryption-invalid";

    /// <summary>
    /// Values the encryption dictionary gives disagree: an <c>/R</c> another <c>/V</c> asks for, a crypt filter <c>/CF</c>
    /// does not give, a method the algorithm does not use, a key the revision requires absent.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SecurityEncryptionIncoherent = "security.encryption-incoherent";

    /// <summary>
    /// The standard security handler's <c>/P</c> does not set its reserved bits as ISO 32000-1's Table 22 writes them, or
    /// holds more than 32 bits. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SecurityPermissionsInvalid = "security.permissions-invalid";

    /// <summary>
    /// The encryption dictionary names a security handler ISO 32000 does not define: only a reader that has it can decrypt
    /// the document. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string SecurityHandlerUnknown = "security.handler-unknown";

    /// <summary>
    /// A font lacks the metrics its kind requires: a simple font's <c>/FirstChar</c>, <c>/LastChar</c> or <c>/Widths</c>,
    /// or, but for a Type 3 font, its <c>/FontDescriptor</c>; a CIDFont's <c>/FontDescriptor</c>. The standard 14 fonts are
    /// spared. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FontMetricsMissing = "font.metrics-missing";

    /// <summary>
    /// A simple font's <c>/Widths</c> does not hold one width for each code from <c>/FirstChar</c> to <c>/LastChar</c>.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FontWidthsMismatch = "font.widths-mismatch";

    /// <summary>
    /// A font's descriptor's <c>/FontName</c> is not its <c>/BaseFont</c>, the subset tag compared with the rest.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FontDescriptorMismatch = "font.descriptor-mismatch";

    /// <summary>
    /// A font's <c>/Encoding</c> names no encoding its kind may use — a predefined encoding for a simple font, a predefined
    /// CMap for a Type 0 font —, or is malformed. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FontEncodingInvalid = "font.encoding-invalid";

    /// <summary>
    /// A font's <c>/Subtype</c> is missing, or names no font a resource dictionary may name.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string FontSubtypeInvalid = "font.subtype-invalid";

    /// <summary>
    /// A font embeds no program and is not one of the standard 14, by its exact name: readers draw its text with a font of
    /// their own. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string FontNotEmbedded = "font.not-embedded";

    /// <summary>
    /// A font's text maps to Unicode by no method of ISO 32000-1 9.10.2, and cannot be extracted or searched; symbolic simple
    /// fonts are left out. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string FontUnicodeUnmapped = "font.unicode-unmapped";

    /// <summary>
    /// A signature's <c>/ByteRange</c> is absent or not what ISO 32000 requires: not pairs of non-negative integers, two pairs
    /// or more, starting at 0, ascending, not overlapping and inside the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SignatureByteRangeMalformed = "signature.byte-range-malformed";

    /// <summary>
    /// The bytes a signature's range leaves out are not exactly its own <c>/Contents</c>: something no validator digests sits
    /// there — the shape of signature wrapping, on which validators disagree. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string SignatureGapNotContents = "signature.gap-not-contents";

    /// <summary>
    /// A signature's covered bytes end before or inside a revision, or leave out bytes beside its <c>/Contents</c>.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SignatureRevisionPartiallyCovered = "signature.revision-partially-covered";

    /// <summary>
    /// A signature dictionary lies in an object stream, or is written where no key leads to it: no byte range can leave out
    /// its <c>/Contents</c>. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SignatureDictionaryInObjectStream = "signature.dictionary-in-object-stream";

    /// <summary>
    /// A signature, a field's value or one <c>/Perms</c> names, is a placeholder — names or zeros in its <c>/ByteRange</c>, a
    /// <c>/Contents</c> of zeros —: nothing is signed yet. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string SignatureUnsignedPlaceholder = "signature.unsigned-placeholder";

    /// <summary>
    /// What signatures declare may change is malformed: two certifications, a DocMDP transform no <c>/Perms</c> names as a
    /// certification, a DocMDP <c>/P</c> outside 1 to 3 or unreadable, a
    /// <c>/Perms /DocMDP</c> that names no field's signature, a lock that disagrees with its reference, a certification after
    /// an approval signature. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SignaturePermissionsMalformed = "signature.permissions-malformed";

    /// <summary>
    /// A revision after a signature makes a change its certification or a field lock forbids: some validators notice and some
    /// do not. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    public const string SignatureForbiddenChange = "signature.forbidden-change";

    /// <summary>
    /// A revision after a signature makes a change of class <see cref="Documents.PdfChangeClass.Other"/> that no permission
    /// forbids — after an approval signature, which forbids nothing, most often —: content a viewer shows and no signature
    /// covers. A content rule
    /// (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    public const string SignatureUnexplainedChange = "signature.unexplained-change";

    /// <summary>
    /// The change rules judged the signatures closing only the oldest signed revisions,
    /// <see cref="Documents.PdfReaderLimits.MaxSignatureClassifications"/> of them: the signatures closing later ones were
    /// not judged. One finding gives their count. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>).
    /// <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    public const string SignatureCheckedInPart = "signature.checked-in-part";
}
