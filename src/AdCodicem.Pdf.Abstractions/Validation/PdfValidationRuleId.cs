using AdCodicem.Pdf.Diagnostics;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The identifier of a validation rule, such as <c>xref.entry-shifted</c>: part of the public contract, since callers filter
/// on it and repair keys its remedies off it, so renaming one is a breaking change once a stable release carries it.
/// </summary>
/// <remarks>
/// The rules the library runs are the named values below. Each is <c>family.name</c>, both in lowercase kebab case, and any
/// identifier takes the shape of a <see cref="Diagnostics.PdfDiagnosticCode"/>: segments separated by periods, each lowercase
/// letters and digits joined by single hyphens, 64 characters at most. The family is never a profile's name, since a rule
/// runs in every profile that includes it. One identifier names
/// one rule, which always reports at the same severity, and no identifier equals one of
/// <see cref="Diagnostics.PdfDiagnosticCode"/>: findings and diagnostics are different things.
/// <c>docs/website/docs/reference/validation-rules.md</c> lists every identifier.
/// </remarks>
[ValueObject<string>(MaxLength = 64, Unicode = false, Description = "A validation rule's identifier, such as xref.entry-shifted.")]
public readonly partial struct PdfValidationRuleId : IValueObjectValidator<string>
{
    /// <summary>
    /// No <c>%PDF-</c> header in the first 1,024 bytes of the file, where readers look for it: some refuse the
    /// file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileHeaderMissing = Known(PdfValidationRuleIds.FileHeaderMissing);

    /// <summary>
    /// The <c>%PDF-</c> header does not start at the file's first byte: something precedes it.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileHeaderOffset = Known(PdfValidationRuleIds.FileHeaderOffset);

    /// <summary>
    /// The header names no version of PDF — 1.0 to 1.7, or 2.0. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileHeaderVersionInvalid = Known(PdfValidationRuleIds.FileHeaderVersionInvalid);

    /// <summary>
    /// No <c>%%EOF</c> marker in the last 1,024 bytes of the file: the file was cut short, or something was
    /// appended after its end. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileEofMissing = Known(PdfValidationRuleIds.FileEofMissing);

    /// <summary>
    /// No <c>startxref</c> followed by an offset at the end of the file: the file gives no way into its
    /// cross-reference index, which readers rebuild each in their own way. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileStartXRefMissing = Known(PdfValidationRuleIds.FileStartXRefMissing);

    /// <summary>
    /// The offset <c>startxref</c> gives holds no cross-reference section. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileStartXRefWrong = Known(PdfValidationRuleIds.FileStartXRefWrong);

    /// <summary>
    /// A cross-reference table is not followed by its trailer: the <c>trailer</c> keyword is missing.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileTrailerMissing = Known(PdfValidationRuleIds.FileTrailerMissing);

    /// <summary>
    /// A trailer is not a well-formed dictionary. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileTrailerMalformed = Known(PdfValidationRuleIds.FileTrailerMalformed);

    /// <summary>
    /// The trailer's <c>/Root</c> is missing, is not a reference — unless it is the catalog written in the trailer, which
    /// <see cref="FileRootDirect"/> reports —, or does not lead to a document catalog. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileRootInvalid = Known(PdfValidationRuleIds.FileRootInvalid);

    /// <summary>
    /// The trailer's <c>/Root</c> is the document catalog written in the trailer, a direct dictionary, where ISO 32000-1
    /// (Table 15) asks for an indirect reference to it. The reader takes it as the catalog.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileRootDirect = Known(PdfValidationRuleIds.FileRootDirect);

    /// <summary>
    /// A section's <c>/Size</c> is missing, or is not one more than the highest object number the section and
    /// those it updates use. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileSizeWrong = Known(PdfValidationRuleIds.FileSizeWrong);

    /// <summary>
    /// A value a section's trailer — a classic table's, or a cross-reference stream's dictionary — gives the reader to read
    /// the chain is written as the specification does not allow: a reference where it must be direct, a real with no
    /// fractional part where it must be an integer. The reader reads such a value all the same, reads it only to tell a
    /// place — a hybrid file's stream's own <c>/Prev</c>, which the chain does not follow —, or does not read it at all —
    /// a <c>/W</c> element past the third —, which is then judged as written.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FileTrailerValueWrong = Known(PdfValidationRuleIds.FileTrailerValueWrong);

    /// <summary>
    /// A cross-reference section the chain names is there and cannot be read, holds fewer rows than it declares, or
    /// has a row that gives an object in use what no entry can hold. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefSectionMalformed = Known(PdfValidationRuleIds.XRefSectionMalformed);

    /// <summary>
    /// A cross-reference stream gives a row of a reserved type: a type ISO 32000-1 does not define, which it reads as a
    /// reference to the null object. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefEntryTypeReserved = Known(PdfValidationRuleIds.XRefEntryTypeReserved);

    /// <summary>
    /// A cross-reference section a <c>/Prev</c> or an <c>/XRefStm</c> names is neither there nor near it, or what
    /// names it is not an offset. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefSectionNotFound = Known(PdfValidationRuleIds.XRefSectionNotFound);

    /// <summary>
    /// A cross-reference section a <c>/Prev</c> or an <c>/XRefStm</c> names starts a few bytes from where it is
    /// named. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefSectionShifted = Known(PdfValidationRuleIds.XRefSectionShifted);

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
    [KnownValue]
    public static readonly PdfValidationRuleId XRefSectionUnconfirmed = Known(PdfValidationRuleIds.XRefSectionUnconfirmed);

    /// <summary>
    /// A classic cross-reference table holds no subsection: its <c>trailer</c> keyword follows its <c>xref</c> keyword, or
    /// a dictionary with no keyword before it does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefSubsectionMissing = Known(PdfValidationRuleIds.XRefSubsectionMissing);

    /// <summary>
    /// A classic cross-reference table holds rows not in the 20-byte form ISO 32000-1 (7.5.4) gives each: a ten-digit offset,
    /// a space, a five-digit generation, a space, <c>n</c> or <c>f</c>, and a two-byte end of line. The reader reads them by
    /// their tokens. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefEntryWidthWrong = Known(PdfValidationRuleIds.XRefEntryWidthWrong);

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
    [KnownValue]
    public static readonly PdfValidationRuleId XRefChainLoop = Known(PdfValidationRuleIds.XRefChainLoop);

    /// <summary>
    /// The chain of cross-reference sections, each read whole, indexes no object, not even the free head of the list, and
    /// the index is rebuilt by scanning the file. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefChainEmpty = Known(PdfValidationRuleIds.XRefChainEmpty);

    /// <summary>
    /// A hybrid file's table names through <c>/XRefStm</c> no cross-reference stream of its revision — an older revision's
    /// stream an older section's <c>/Prev</c> reaches too among them, one that starts before that section (#330), and that
    /// this section, where it is a classic table, gives no row for (#466) —, and what only that stream indexes is lost.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefHybridStreamWrong = Known(PdfValidationRuleIds.XRefHybridStreamWrong);

    /// <summary>
    /// A hybrid file's cross-reference stream that an older table names through <c>/XRefStm</c> is named too by a newer
    /// table, and the chain reads sections between the two: read with the newer table, the stream's rows stand over the
    /// updates those sections made (#321). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefHybridStreamStale = Known(PdfValidationRuleIds.XRefHybridStreamStale);

    /// <summary>
    /// An in-use entry places its object where it is not, nor near it; or in an object stream that does not hold
    /// it, or holds it written as a stream. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefEntryBroken = Known(PdfValidationRuleIds.XRefEntryBroken);

    /// <summary>
    /// An in-use entry places its object a few bytes from where it is, or at another index of its object stream.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefEntryShifted = Known(PdfValidationRuleIds.XRefEntryShifted);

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
    [KnownValue]
    public static readonly PdfValidationRuleId XRefEntryUnconfirmed = Known(PdfValidationRuleIds.XRefEntryUnconfirmed);

    /// <summary>
    /// An entry's generation is not the one its object is written with: readers that match generations read the
    /// object as missing. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefGenerationMismatch = Known(PdfValidationRuleIds.XRefGenerationMismatch);

    /// <summary>
    /// An object stream needs, to be read, an object that only reading it — or another stream that needs it in turn —
    /// can give: its <c>/Length</c>, <c>/Type</c>, <c>/Filter</c>, <c>/DecodeParms</c>, <c>/N</c> or <c>/First</c>
    /// names an object it holds — of a stream not of <c>/Type /ObjStm</c>, its <c>/Type</c>.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefObjectStreamCircular = Known(PdfValidationRuleIds.XRefObjectStreamCircular);

    /// <summary>
    /// An object stream entries place objects in is missing, is not an object stream, or cannot be read.
    /// <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefObjectStreamBroken = Known(PdfValidationRuleIds.XRefObjectStreamBroken);

    /// <summary>
    /// An object stream gives its <c>/N</c>, <c>/First</c> or <c>/Length</c> as a real number with no fractional part,
    /// where the specification asks for an integer, and is read all the same. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefObjectStreamValueWrong = Known(PdfValidationRuleIds.XRefObjectStreamValueWrong);

    /// <summary>
    /// Offsets of the file name the white space before what they designate rather than its first byte — reported
    /// once for the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefOffsetImprecise = Known(PdfValidationRuleIds.XRefOffsetImprecise);

    /// <summary>
    /// In-use objects are numbered above the trailer's <c>/Size</c>, which the specification makes a conforming
    /// reader ignore — reported once for the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefObjectPastSize = Known(PdfValidationRuleIds.XRefObjectPastSize);

    /// <summary>
    /// Part of the index could not be checked: one of the reader's limits stopped it, or the document is
    /// encrypted and its object streams are readable only once decrypted. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId XRefCheckedInPart = Known(PdfValidationRuleIds.XRefCheckedInPart);

    /// <summary>
    /// An object reachable from the trailer refers to an object the file lacks — none in its index, a free entry, or a
    /// generation other than the one the object of that number carries: its header's, or 0 for one an object stream
    /// holds —, which reads as null. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectReferenceMissing = Known(PdfValidationRuleIds.ObjectReferenceMissing);

    /// <summary>
    /// An object reachable from the trailer refers to an object whose value is a reference, and so on along a chain that
    /// reaches no value — it loops back to an object it passed, or runs past the 32 references a resolution follows —,
    /// which reads as null. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectReferenceChainUnresolved = Known(PdfValidationRuleIds.ObjectReferenceChainUnresolved);

    /// <summary>
    /// An object reachable from the trailer does not end with <c>endobj</c>. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectEndObjMissing = Known(PdfValidationRuleIds.ObjectEndObjMissing);

    /// <summary>
    /// An object reachable from the trailer holds a name with a null character, written <c>#00</c>, which a name
    /// cannot contain. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectNameNullCharacter = Known(PdfValidationRuleIds.ObjectNameNullCharacter);

    /// <summary>
    /// An object reachable from the trailer lacks a key the Arlington PDF Model requires of its type in the version
    /// the file declares, or an array lacks an element it requires. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectKeyMissing = Known(PdfValidationRuleIds.ObjectKeyMissing);

    /// <summary>
    /// A value of an object reachable from the trailer is of a type the Arlington PDF Model does not allow for its key
    /// — a string where an integer belongs, a stream where a dictionary does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectValueTypeWrong = Known(PdfValidationRuleIds.ObjectValueTypeWrong);

    /// <summary>
    /// The <c>/Type</c> or <c>/Subtype</c> of an object reachable from the trailer is a name the Arlington PDF Model does
    /// not list for its type. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectTypeValueWrong = Known(PdfValidationRuleIds.ObjectTypeValueWrong);

    /// <summary>
    /// An object reachable from the trailer has a key the Arlington PDF Model says the version the file declares
    /// deprecates. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId ObjectKeyDeprecated = Known(PdfValidationRuleIds.ObjectKeyDeprecated);

    /// <summary>
    /// A kid of the page tree loops back to the node listing it or to a node above it: what the tree should have
    /// listed there is unknown. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeCycle = Known(PdfValidationRuleIds.PageTreeCycle);

    /// <summary>
    /// A kid of the page tree names a node or a page the tree lists elsewhere, which counts each time it is listed.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeNodeRepeated = Known(PdfValidationRuleIds.PageTreeNodeRepeated);

    /// <summary>
    /// A node of the page tree has no <c>/Kids</c> array, so lists no page. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeKidsMissing = Known(PdfValidationRuleIds.PageTreeKidsMissing);

    /// <summary>
    /// A kid of the page tree is null, names an object the file lacks, is a stream, is neither a page nor a node,
    /// or is written in the array rather than referred to. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeKidInvalid = Known(PdfValidationRuleIds.PageTreeKidInvalid);

    /// <summary>
    /// A node of the page tree has no <c>/Count</c>, or one that is not the number of pages below it.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeCountMismatch = Known(PdfValidationRuleIds.PageTreeCountMismatch);

    /// <summary>
    /// A node or a page has no <c>/Parent</c>, or one that is not the node listing it; or the root has one.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeParentWrong = Known(PdfValidationRuleIds.PageTreeParentWrong);

    /// <summary>
    /// A page has no <c>/MediaBox</c>, its own or inherited, or one that is not a rectangle of four numbers
    /// enclosing an area. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeMediaBoxInvalid = Known(PdfValidationRuleIds.PageTreeMediaBoxInvalid);

    /// <summary>
    /// A page has no <c>/Resources</c>, its own or inherited. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreeResourcesMissing = Known(PdfValidationRuleIds.PageTreeResourcesMissing);

    /// <summary>
    /// An object of <c>/Type /Page</c>, with a <c>/Parent</c> or <c>/Contents</c>, that the page tree does not list:
    /// no reader shows it. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId PageTreePageOrphaned = Known(PdfValidationRuleIds.PageTreePageOrphaned);

    /// <summary>
    /// A stream's <c>/Length</c> is missing, is not an integer a stream can have, or does not give the length of its data,
    /// which the <c>endstream</c> found after it ends: the reader took the data up to that keyword, as every reader does.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamLengthWrong = Known(PdfValidationRuleIds.StreamLengthWrong);

    /// <summary>
    /// A stream's data is not followed by <c>endstream</c>, though its <c>/Length</c> gives where it ends, which its object's
    /// <c>endobj</c> follows: the reader took the declared length. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamEndStreamMissing = Known(PdfValidationRuleIds.StreamEndStreamMissing);

    /// <summary>
    /// Nothing the file holds confirms where a stream's data ends — no <c>endstream</c>, and no <c>/Length</c> that its
    /// object's <c>endobj</c> follows —, or the data ends short of what confirmed it: the reader took a length it cannot
    /// vouch is the stream's. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamEndUnconfirmed = Known(PdfValidationRuleIds.StreamEndUnconfirmed);

    /// <summary>
    /// A stream's <c>stream</c> keyword is followed by spaces or tabs before its end of line, which ISO 32000-1 (7.3.8.1)
    /// does not allow: its <c>/Length</c>, counted from past the end of line, ends before its <c>endstream</c>, and the reader
    /// took the data from there, as qpdf does. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamKeywordEolWrong = Known(PdfValidationRuleIds.StreamKeywordEolWrong);

    /// <summary>
    /// A stream's <c>/DecodeParms</c> does not match its <c>/Filter</c>: given without a filter, an array of another length
    /// than the filters, an element that is neither a dictionary nor null, or a parameter whose value the filter does not
    /// allow, which decoding replaced. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamDecodeParmsMismatch = Known(PdfValidationRuleIds.StreamDecodeParmsMismatch);

    /// <summary>
    /// An image XObject lacks an entry its filter requires, or gives one a value its filter does not allow: a
    /// <c>/BitsPerComponent</c> or <c>/ColorSpace</c> missing where neither <c>/ImageMask</c> nor JPX supplies it, a
    /// <c>/BitsPerComponent</c> other than 1, 2, 4, 8 or 16, other than 1 for a mask or a CCITT or JBIG2 image, other than
    /// 8 for a DCT image, or a <c>/ColorSpace</c> on a mask. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamImageEntryWrong = Known(PdfValidationRuleIds.StreamImageEntryWrong);

    /// <summary>
    /// A stream's data does not decode whole: data was lost, or decoded to what may be wrong — Flate data cut short or
    /// corrupt, an end marker inside a unit, bytes that encode nothing passed over, predicted rows that do not fit. A content
    /// rule (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamDataLost = Known(PdfValidationRuleIds.StreamDataLost);

    /// <summary>
    /// A stream's data decodes whole but is not as its filters write it: a Flate checksum that disagrees with it, data that
    /// is not zlib or lacks its end marker, a filter ISO 32000-1 does not define. A content rule
    /// (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamDataMalformed = Known(PdfValidationRuleIds.StreamDataMalformed);

    /// <summary>
    /// A stream's data was not decoded whole because one of the reader's limits stopped it, or the streams left once the
    /// content rules decoded as much as <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/> lets them were not
    /// checked: raising the limit lets them be. Or the document is encrypted, and the data of its streams, which the content
    /// rules do not decrypt, was not checked: one finding gives their count. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>).
    /// <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId StreamCheckedInPart = Known(PdfValidationRuleIds.StreamCheckedInPart);

    /// <summary>
    /// A widget annotation a page lists belongs to no field of the interactive form: neither the form's <c>/Fields</c> nor a
    /// field's <c>/Kids</c> lists it. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId AnnotationWidgetFieldMissing = Known(PdfValidationRuleIds.AnnotationWidgetFieldMissing);

    /// <summary>
    /// A resource of a page's content (<c>/Properties</c>), a form, an image or an annotation (<c>/OC</c>) names a layer, itself or through a membership
    /// dictionary, that the document's <c>/OCProperties</c> does not declare: viewers show what is in it, whatever it was meant to hide.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId LayerGroupUndeclared = Known(PdfValidationRuleIds.LayerGroupUndeclared);

    /// <summary>
    /// A list of a configuration of the layers — <c>/ON</c>, <c>/OFF</c>, <c>/Order</c>, <c>/RBGroups</c>, <c>/Locked</c>, or a usage application's
    /// <c>/OCGs</c> — names an object that <c>/OCProperties</c> does not declare as a layer: it is passed over.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId LayerConfigurationUnknownGroup = Known(PdfValidationRuleIds.LayerConfigurationUnknownGroup);

    /// <summary>
    /// The document declares a layer that nothing names: no resource of a content, no form, no image, no annotation. Showing or hiding it changes nothing.
    /// <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId LayerGroupUnused = Known(PdfValidationRuleIds.LayerGroupUnused);

    /// <summary>
    /// An annotation a page lists answers another (<c>/IRT</c>) that, from one to the next, answers it: no viewer can tell which began the thread. One
    /// finding for each circle. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId AnnotationReplyCycle = Known(PdfValidationRuleIds.AnnotationReplyCycle);

    /// <summary>
    /// A popup annotation, the window a text is shown in, names as what opens it (<c>/Parent</c>) another annotation than the one that names it
    /// (<c>/Popup</c>), or itself. One that names none is not reported. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId AnnotationPopupParentMismatch = Known(PdfValidationRuleIds.AnnotationPopupParentMismatch);

    /// <summary>
    /// A destination an outline item, an action or a link annotation goes to names no page of the page tree, or a view ISO
    /// 32000 does not define, or gives that view parameters it does not take. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId DestinationTargetInvalid = Known(PdfValidationRuleIds.DestinationTargetInvalid);

    /// <summary>
    /// A named destination names nothing the catalog's <c>/Dests</c> or its <c>/Dests</c> name tree defines: a viewer goes
    /// nowhere. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId DestinationNameUnresolved = Known(PdfValidationRuleIds.DestinationNameUnresolved);

    /// <summary>
    /// The trailer gives no file identifier <c>/ID</c> where ISO 32000 requires one: in an encrypted document, whose key the
    /// standard security handler computes from it, and in a file that declares PDF 2.0. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId MetadataIdMissing = Known(PdfValidationRuleIds.MetadataIdMissing);

    /// <summary>
    /// The trailer's <c>/ID</c> is not an array of two byte strings, or, in an encrypted document, is written as a reference,
    /// whose strings would be encrypted. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId MetadataIdInvalid = Known(PdfValidationRuleIds.MetadataIdInvalid);

    /// <summary>
    /// A value the Arlington PDF Model types as a date is a string no reader reads as one — words, nothing, a year of zero —:
    /// ISO 32000-1 writes <c>D:YYYYMMDDHHmmSSOHH'mm</c>, and the rule holds a date to what poppler reads.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId MetadataDateMalformed = Known(PdfValidationRuleIds.MetadataDateMalformed);

    /// <summary>
    /// The trailer's <c>/Encrypt</c> is not an encryption dictionary, or the dictionary gives a value ISO 32000 does not
    /// define for its key: a <c>/V</c>, an <c>/R</c>, a key length, a crypt filter's method, a password string of the wrong
    /// length. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SecurityEncryptionInvalid = Known(PdfValidationRuleIds.SecurityEncryptionInvalid);

    /// <summary>
    /// Values the encryption dictionary gives disagree: an <c>/R</c> another <c>/V</c> asks for, a crypt filter <c>/CF</c>
    /// does not give, a method the algorithm does not use, a key the revision requires absent.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SecurityEncryptionIncoherent = Known(PdfValidationRuleIds.SecurityEncryptionIncoherent);

    /// <summary>
    /// The standard security handler's <c>/P</c> does not set its reserved bits as ISO 32000-1's Table 22 writes them, or
    /// holds more than 32 bits. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SecurityPermissionsInvalid = Known(PdfValidationRuleIds.SecurityPermissionsInvalid);

    /// <summary>
    /// The encryption dictionary names a security handler ISO 32000 does not define: only a reader that has it can decrypt
    /// the document. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SecurityHandlerUnknown = Known(PdfValidationRuleIds.SecurityHandlerUnknown);

    /// <summary>
    /// A font lacks the metrics its kind requires: a simple font's <c>/FirstChar</c>, <c>/LastChar</c> or <c>/Widths</c>,
    /// or, but for a Type 3 font, its <c>/FontDescriptor</c>; a CIDFont's <c>/FontDescriptor</c>. The standard 14 fonts are
    /// spared. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontMetricsMissing = Known(PdfValidationRuleIds.FontMetricsMissing);

    /// <summary>
    /// A simple font's <c>/Widths</c> does not hold one width for each code from <c>/FirstChar</c> to <c>/LastChar</c>.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontWidthsMismatch = Known(PdfValidationRuleIds.FontWidthsMismatch);

    /// <summary>
    /// A font's descriptor's <c>/FontName</c> is not its <c>/BaseFont</c>, the subset tag compared with the rest.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontDescriptorMismatch = Known(PdfValidationRuleIds.FontDescriptorMismatch);

    /// <summary>
    /// A font's <c>/Encoding</c> names no encoding its kind may use — a predefined encoding for a simple font, a predefined
    /// CMap for a Type 0 font —, or is malformed. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontEncodingInvalid = Known(PdfValidationRuleIds.FontEncodingInvalid);

    /// <summary>
    /// A font's <c>/Subtype</c> is missing, or names no font a resource dictionary may name.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontSubtypeInvalid = Known(PdfValidationRuleIds.FontSubtypeInvalid);

    /// <summary>
    /// A font embeds no program and is not one of the standard 14, by its exact name: readers draw its text with a font of
    /// their own. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontNotEmbedded = Known(PdfValidationRuleIds.FontNotEmbedded);

    /// <summary>
    /// A font's text maps to Unicode by no method of ISO 32000-1 9.10.2, and cannot be extracted or searched; symbolic simple
    /// fonts are left out. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId FontUnicodeUnmapped = Known(PdfValidationRuleIds.FontUnicodeUnmapped);

    /// <summary>
    /// A signature's <c>/ByteRange</c> is absent or not what ISO 32000 requires: not pairs of non-negative integers, two pairs
    /// or more, starting at 0, ascending, not overlapping and inside the file. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureByteRangeMalformed = Known(PdfValidationRuleIds.SignatureByteRangeMalformed);

    /// <summary>
    /// The bytes a signature's range leaves out are not exactly its own <c>/Contents</c>: something no validator digests sits
    /// there — the shape of signature wrapping, on which validators disagree. <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureGapNotContents = Known(PdfValidationRuleIds.SignatureGapNotContents);

    /// <summary>
    /// A signature's covered bytes end before or inside a revision, or leave out bytes beside its <c>/Contents</c>.
    /// <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureRevisionPartiallyCovered = Known(PdfValidationRuleIds.SignatureRevisionPartiallyCovered);

    /// <summary>
    /// A signature dictionary lies in an object stream, or is written where no key leads to it: no byte range can leave out
    /// its <c>/Contents</c>. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureDictionaryInObjectStream = Known(PdfValidationRuleIds.SignatureDictionaryInObjectStream);

    /// <summary>
    /// A signature, a field's value or one <c>/Perms</c> names, is a placeholder — names or zeros in its <c>/ByteRange</c>, a
    /// <c>/Contents</c> of zeros —: nothing is signed yet. <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureUnsignedPlaceholder = Known(PdfValidationRuleIds.SignatureUnsignedPlaceholder);

    /// <summary>
    /// What signatures declare may change is malformed: two certifications, a DocMDP transform no <c>/Perms</c> names as a
    /// certification, a DocMDP <c>/P</c> outside 1 to 3 or unreadable, a
    /// <c>/Perms /DocMDP</c> that names no field's signature, a lock that disagrees with its reference, a certification after
    /// an approval signature. <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignaturePermissionsMalformed = Known(PdfValidationRuleIds.SignaturePermissionsMalformed);

    /// <summary>
    /// A revision after a signature makes a change its certification or a field lock forbids: some validators notice and some
    /// do not. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Error"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureForbiddenChange = Known(PdfValidationRuleIds.SignatureForbiddenChange);

    /// <summary>
    /// A revision after a signature makes a change of class <see cref="Documents.PdfChangeClass.Other"/> that no permission
    /// forbids — after an approval signature, which forbids nothing, most often —: content a viewer shows and no signature
    /// covers. A content rule
    /// (<see cref="ValidationProfile.ContentRuleIds"/>). <see cref="PdfValidationSeverity.Warning"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureUnexplainedChange = Known(PdfValidationRuleIds.SignatureUnexplainedChange);

    /// <summary>
    /// The change rules judged the signatures closing only the oldest signed revisions,
    /// <see cref="Documents.PdfReaderLimits.MaxSignatureClassifications"/> of them: the signatures closing later ones were
    /// not judged. One finding gives their count. A content rule (<see cref="ValidationProfile.ContentRuleIds"/>).
    /// <see cref="PdfValidationSeverity.Information"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfValidationRuleId SignatureCheckedInPart = Known(PdfValidationRuleIds.SignatureCheckedInPart);

    /// <summary>Accepts segments separated by periods, each lowercase letters and digits joined by single hyphens.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        StableCode.IsWellFormed(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat(StableCode.Format);
}
