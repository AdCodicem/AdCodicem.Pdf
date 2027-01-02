using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// A diagnostic's code: stable and machine-readable, what a caller filters on, such as <c>xref.rebuilt</c>.
/// </summary>
/// <remarks>
/// The codes the library reports are the named values below. They are part of the public contract: renaming one is a
/// breaking change, because callers filter and assert on them, and each has two segments or more. A caller collecting its
/// own diagnostics may build another code: segments separated by periods, each lowercase letters and digits joined by
/// single hyphens; one with a single segment is never one of the library's.
/// </remarks>
[ValueObject<string>(MaxLength = 64, Unicode = false, Description = "A diagnostic's code, such as xref.rebuilt.")]
public readonly partial struct PdfDiagnosticCode : IValueObjectValidator<string>
{
    /// <summary>
    /// The file has no <c>%PDF-</c> header within the bytes the reader searches at its start (ISO 32000-1, 7.5.2): the
    /// file was read all the same, its offsets counted from its first byte.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode HeaderMissing = Known(PdfDiagnosticCodes.HeaderMissing);

    /// <summary>The cross-reference table was rebuilt by scanning the whole file.</summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefRebuilt = Known(PdfDiagnosticCodes.XRefRebuilt);

    /// <summary>
    /// An object, or a cross-reference section the chain names, was not at the offset the file claimed, and was
    /// found nearby — a section never where a section the chain reached starts, nor at a header whose object number ends
    /// where that of a stream the chain reached does, whatever byte of that number its reading started at (#327, #332), but
    /// for what a hybrid table's <c>/XRefStm</c> read in the stream's place, which that table's <c>/Prev</c> takes, reading
    /// it whole (#156), and, near the offset a <c>/Prev</c> names, a stream the chain read only through a newer table's
    /// <c>/XRefStm</c>, which that <c>/Prev</c> may read again as an older revision's: the one that <c>/Prev</c> reaches where
    /// it names it — by the offset that <c>/XRefStm</c> named and found it moved from, or by a byte of its number from which
    /// no header reads —, and any other where it comes nearest and its own <c>/Prev</c> names a section the chain has not
    /// reached; never one that starts past the section whose <c>/Prev</c> names the offset, newer than that section, nor one
    /// that gives no <c>/Prev</c>, nor one whose <c>/Prev</c> leads back to what the chain reached, each a newer revision's,
    /// the section then reported missing where nothing else is near (#330); nor the one the classic table whose
    /// <c>/Prev</c> names the offset gives a row for, free or in use where its reading started, that table's own revision's
    /// stream, which the <c>/Prev</c> cannot mean (#466); nor near one that is there and cannot be read. Where the offset
    /// holds no section, the nearest place near it that declares
    /// itself one — an <c>xref</c> keyword, a stream whose dictionary gives <c>/Type /XRef</c> — is the section found
    /// moved though it cannot be read, which <see cref="XRefSectionUnreadable"/> then reports where it was found (#281).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefOffsetAdjusted = Known(PdfDiagnosticCodes.XRefOffsetAdjusted);

    /// <summary>
    /// A cross-reference section the chain names, through <c>/Prev</c> or <c>/XRefStm</c>, is neither where
    /// it is named nor near it — nothing there reads as a section, which <see cref="XRefSectionUnreadable"/> reports
    /// otherwise, and an object that gives a <c>/W</c> and another <c>/Type</c>, a CIDFont, holds none unless it reads as
    /// one —, lies outside the file, or is named by a value that is not an offset; or what the offset reaches — the
    /// header of a hybrid file's stream a newer table's <c>/XRefStm</c> read, the white space before it, or a byte of its
    /// object number — is the stream the classic table whose <c>/Prev</c> names it gives a row for, free or in use where
    /// its reading started, that table's own revision's, never the section before it (#466). The objects only it
    /// indexes are missing from the index, which is rebuilt by scanning the file when one of them is asked for. The report
    /// is placed at the offset the section was named at, or, when that offset lies outside the file or the value is not an
    /// offset, at the section whose trailer named it. The section <c>startxref</c> names is not looked for nearby: where
    /// nothing at the offset reads as a section, or it lies outside the file, the report says the whole index is rebuilt by
    /// scanning the file, which it is as the document opens, and is placed at the offset, or, outside the file, at the
    /// <c>startxref</c> keyword (#323). A section one of the reader's limits cut as it was read is the limit's, whose report
    /// stands for it; where a limit was met but lost no section — a value of another type written whole before its cut, a
    /// token no header starts —, the section is the file's to lack, reported beside the limit (#435).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefSectionMissing = Known(PdfDiagnosticCodes.XRefSectionMissing);

    /// <summary>
    /// A cross-reference section the chain names cannot be read whole. Through <c>/Prev</c> or <c>/XRefStm</c>, it is where
    /// it is named but cannot be read — a stray token among a table's rows or in place of its trailer, a subsection
    /// numbering objects past 2,147,483,647, a table the end of the file cuts before its first row, within its
    /// <c>trailer</c> keyword too, a cross-reference stream whose <c>/W</c>, <c>/Index</c>, <c>/Size</c> or data cannot give
    /// rows, data its filters decode nothing of among them (#221), or whose <c>/Length</c> no section read before it places
    /// and whose data no <c>endstream</c> ends before the next object or the end of the file —: an <c>xref</c> keyword, or
    /// a stream whose dictionary gives <c>/Type /XRef</c>, for which no section near it is taken, and which, the nearest
    /// place to an offset that holds no section, is the section found moved, reported where it was found (#281); or a
    /// stream that only gives a <c>/W</c>, when nothing near it can be read in its place. A value that leads to an object
    /// one of the reader's limits cut is the limit's: the chain ends there, and nothing is reported of the section. The
    /// rows read before the fault, if any, were kept, but for those it refused itself and those whose numbers a newer
    /// section refused — none of them, where a newer section refused every number, as the message says —; the objects only
    /// the rest indexes are missing from the index, which is rebuilt by scanning the file when one of them is asked for. A
    /// stream of <c>/Type /XRef</c> whose dictionary was read whole loses its rows alone: no older section's row stands for
    /// an object it numbers — for any, where its numbering cannot be read —, which is missing from the index as the objects
    /// only it indexes are; and one that gives a <c>/Prev</c> hands that <c>/Prev</c> on, the chain going on to the older
    /// sections, as the message says where that <c>/Prev</c> names an offset or leads to what one of the reader's limits
    /// hides (#208). A classic table a <c>/Prev</c> names whose fault lies among its rows — a row that is no row and what
    /// follows it, a subsection header that is no header, a stray token — is read on from its first fault to its trailer,
    /// the search ending with none where the table's revision ends, at a <c>startxref</c> keyword or another table's
    /// <c>xref</c>; the trailer is merged, and hands its <c>/Prev</c> on so too, as the message says, no older section's
    /// row standing for an object numbered below that trailer's <c>/Size</c>, or in the rest of a subsection the table's
    /// faults ended — for any, where that <c>/Size</c> gives no count or a row the table read numbers an object at or above
    /// it —; a trailer one of the reader's limits cut has its <c>/Prev</c> judged as a whole read of the table judges it, not
    /// followed, and the table is reported all the same, its fault met before the cut (#324). A classic table an <c>/XRefStm</c> names, past which the chain goes on through the
    /// table that names it, leaves no older section's row standing for the rest of the subsection its fault ended, nor,
    /// where what follows the fault cannot be known — a subsection header that is no header, a stray token, the end of the
    /// file —, for any number its rows do not give (#156). The section <c>startxref</c> names that is there and cannot be
    /// read hands nothing on: the report says the whole index is rebuilt by scanning the file, which it is as the document
    /// opens, unless one of the reader's limits met the section as it was read, whose report stands for it (#323).
    /// Or the section, the one <c>startxref</c> names among them, was read only in part, and kept, the chain going on from
    /// it where its trailer was read (#207, #210): a row that is no row ended a subsection of a table, a cross-reference
    /// stream holds fewer rows than it declares, the end of the file cuts a table before its trailer or within its
    /// <c>trailer</c> keyword, a table's <c>trailer</c> keyword is followed by no dictionary, which loses the trailer and the
    /// sections it would name, whatever catalog its rows hold, a table's rows run into a dictionary with no <c>trailer</c>
    /// keyword before it, which is read as its trailer though rows may have been lost before it, so that no older section's
    /// row stands for a number the table does not give (#322), or a row that gives an object in use what no entry can hold
    /// was refused alone, its object rebuilt where no row read before it — a newer section's, or the section's own for the
    /// same number — indexes it. The
    /// rows read were kept, but for those it refused itself, which the message says without naming them beside the fault it
    /// names, and those whose numbers a newer section refused — none of them, where a newer section refused every number —,
    /// and the message says which, or that the table read no row (#377), and what was lost: the objects the lost rows would
    /// index, which no older section's row stands for, nor, for a hybrid table, a row of the stream its <c>/XRefStm</c>
    /// names, read after it, as the message says (#378) — every object neither its rows nor a section read before it
    /// indexes, where the section refused every number: a stream whose numbering is written with references, or more than
    /// 4,096 ranges lost, its own or once joined
    /// with those refused before, which the message says, but for a table <c>startxref</c> or a <c>/Prev</c> names whose
    /// rest cannot be known, at which the chain ends, whose message says, however many ranges it lost, that what only the
    /// rest of the table, or the sections its trailer would name, index is looked for, the same objects, unless a newer
    /// section refused every number before the chain came to it, which the message says instead —, and those only the
    /// sections a lost trailer would name index, are missing from the index, rebuilt when one of them is asked for. The
    /// report is placed at the section, once, one fault in its message — the first that lost rows, else the end of the file
    /// before its trailer, else the first row it refused, which is not named beside either of the others —, and beside it
    /// what became of the trailer, where its keyword is followed by no dictionary or its rows run into one with no keyword. A
    /// table an <c>/XRefStm</c> read before a <c>/Prev</c> reads it again is reported by the reading that finds it read in
    /// part: the <c>/Prev</c>'s, where only its trailer, which an <c>/XRefStm</c>'s reading does not follow, is lost (#377).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefSectionUnreadable = Known(PdfDiagnosticCodes.XRefSectionUnreadable);

    /// <summary>
    /// A classic cross-reference table the chain names holds no subsection: its <c>trailer</c> keyword follows its
    /// <c>xref</c> keyword, or a dictionary with no keyword before it does (#377), where ISO 32000-1 (7.5.4) has one or more
    /// subsections follow it. It was read as indexing nothing, as a table whose one subsection is <c>0 0</c> is, and nothing
    /// is rebuilt for it (#222) — unless no section of the chain indexes anything, which rebuilds the index as the document
    /// opens, the validator reporting it as
    /// <c>xref.chain-empty</c> where every section was read whole (#218). It is reported whatever else became of the table,
    /// its trailer keyword followed by no dictionary too, or the keyword missing, either of which reads it in part (#322). The
    /// report is placed at the table, once, though a <c>/Prev</c> reads again a table an <c>/XRefStm</c> read (#377).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefSectionEmpty = Known(PdfDiagnosticCodes.XRefSectionEmpty);

    /// <summary>
    /// The chain of previous cross-reference sections looped back on itself: a <c>/Prev</c> names an offset the chain has
    /// already reached — where a section it reached starts, or the white space and comments before it, a section it read
    /// however it was named and one there that it could not read though it declares itself one among them (#188, #208), any
    /// byte of a reached stream's header from its token start to the end of its object number, whatever byte the chain read
    /// it from (#332), or an offset a <c>/Prev</c> or an <c>/XRefStm</c> named where it read none, in the file or outside
    /// it. An <c>/XRefStm</c> ends no chain: one that names what the chain has reached names a hybrid file's stream again,
    /// or is <see cref="XRefHybridStreamLost"/>'s (#156). Nor does a <c>/Prev</c> that reaches a hybrid file's stream the
    /// chain read only through a newer table's <c>/XRefStm</c> and that starts before the section whose <c>/Prev</c> it
    /// is, an older revision's stream under updates appended to the file, which it reads again, that <c>/XRefStm</c> being
    /// <see cref="XRefHybridStreamLost"/>'s (#330); one that starts past that section is newer than it, and the
    /// <c>/Prev</c> that reaches it loops, no <c>/XRefStm</c> blamed, as a writer that leaves a <c>/Prev</c> stale at the end
    /// of the file its update closes, where the next update's stream starts, leaves it. Nor does a <c>/Prev</c> that reaches
    /// such a stream which the classic table whose <c>/Prev</c> it is gives a row for, free or in use where the stream's
    /// reading started, that table's own revision's: that <c>/Prev</c> is stale, and the search near the offset it names
    /// looks for the section it means, found moved (<see cref="XRefOffsetAdjusted"/>) or missing
    /// (<see cref="XRefSectionMissing"/>) (#466).
    /// The report is placed at the offset the <c>/Prev</c> names, or where the section it reaches past the white space there
    /// starts, or at the section whose trailer named it when that offset lies outside the file.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefChainCycle = Known(PdfDiagnosticCodes.XRefChainCycle);

    /// <summary>
    /// A hybrid file's table names through <c>/XRefStm</c> no cross-reference stream of its revision (ISO 32000-1, Table 19):
    /// a classic table — the table itself, another the chain read, one it reads in the stream's place, its rows taken, or
    /// one that cannot be read, at each table that names it —, a cross-reference stream the chain read through
    /// <c>/Prev</c> or <c>startxref</c>, or what the table's own <c>/Prev</c> reaches too — at the same offset, through the
    /// white space before that section, at another byte of its header's object number (#332), or where the search near
    /// the offset the <c>/XRefStm</c> names comes to it and that <c>/Prev</c> keeps its place there, as its own reading
    /// does —, which the chain reads through that <c>/Prev</c> rather than in the stream's place — or, past a guard that
    /// keeps that <c>/Prev</c> from being read, in the stream's place all the same, where the <c>/XRefStm</c> read it first
    /// (#469) —, the report saying no more of it than the chain knows before that <c>/Prev</c> is read (#156): what the
    /// <c>/Prev</c> names too, where the two name one offset, or one section through the white space before it, and what it
    /// reaches too, where the section's data tells the two offsets apart from naming it — two bytes of one header's object
    /// number, or a stream a newer table's <c>/XRefStm</c> read, which the <c>/Prev</c> reads again where it reaches it
    /// (#330, #332). So does a newer table's
    /// <c>/XRefStm</c> whose stream an older section's <c>/Prev</c> reaches — at the offset it names, or found moved there
    /// by the search near it, which may take a stream the chain read only through a newer table's <c>/XRefStm</c> —, where
    /// the stream starts before that section: an older revision's stream under updates appended to the file, which the
    /// chain reads again as that section's previous one, through to the sections past it, the report naming that section,
    /// once; the rows the stream gave as the newer table's stand, the first row for each number (#330). One that starts
    /// past that section is newer than it, and no <c>/XRefStm</c> is reported for it: the <c>/Prev</c> loops
    /// (<see cref="XRefChainCycle"/>), and its search passes the stream over. Nor is one that section, a classic table,
    /// gives a row for, free or in use where the stream's reading started: that table's own revision's stream, which the
    /// <c>/Prev</c> cannot mean, and which the search near the offset it names passes over (#466). A search that stopped
    /// there only because one of the reader's limits cut what the <c>/Prev</c> names, before it said what it is or in a
    /// value its rows are read with, is the limit's, and not reported (#264). The objects only the table's stream indexes
    /// are missing from the index, which is rebuilt by scanning the file when one of them is asked for. The report is
    /// placed at the offset the <c>/XRefStm</c> names, or at the table when that offset lies outside the file.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefHybridStreamLost = Known(PdfDiagnosticCodes.XRefHybridStreamLost);

    /// <summary>
    /// A cross-reference stream near the offset a hybrid file's table names through <c>/Prev</c>, where that offset holds
    /// no section, may be that table's own — its dictionary gives no <c>/Prev</c>, or the offset the table's names, and it
    /// starts no sooner than the stream the table's <c>/XRefStm</c> read, or names again —, and was passed over for another
    /// section near that offset, which the search took first; the chain did not reach the stream, at its header or inside
    /// its object number: a reading from inside the number reads the same stream where it reads a header there, and where
    /// it reads none, as from the 0 of a number 20, the search near that place finds the stream moved (#156). Only a stream
    /// that declares itself one is reported: its dictionary gives <c>/Type /XRef</c>, the search tried it, as a place the
    /// rebuild's scan for objects takes — not one inside another object's stream data, string or comment, as far as that
    /// scan's record reaches (#171) —, and its header is a token a load reads from the start of its line, not in a
    /// comment or a string there. A header whose object number is written with a run of signs that starts with a
    /// <c>+</c>, which a load reads as its first sign, is said to start at that sign; one a <c>-</c> starts is no
    /// object's header (#327).
    /// Nothing is reported where one of the reader's limits left part of the chain unread — the number of its sections,
    /// a section it cut before the section said what it is, white space and comments past
    /// <see cref="Documents.PdfReaderLimits.MaxTrailerLength"/> where the chain names a section, or a header that limit
    /// cut there (#289), rows, a trailer, an object a value the rows or a link are read with leads to, or an index it
    /// filled —, the limit's report standing for what it left unread. Nor is anything reported anywhere in the document
    /// where <c>MaxTrailerLength</c> may have hidden a link the chain would have followed, or cut what would end it:
    /// wherever it cut the reading at an offset the chain names, whatever it cut, that the reading does not take for a
    /// section the guard cut — a dictionary read whole before the cut, which hides only what follows it, one of another
    /// type that gives a <c>/W</c>, a value that starts as no dictionary, or a token where no header starts, no object then
    /// read; where the reading takes it for the guard's section — a dictionary the cut leaves open, whatever <c>/Type</c> it
    /// gave before the cut (#429), or one whose <c>/Type</c> the cut parted, the parser dropping it (#279), or the object's
    /// header —, the chain's own cut withholds the reports already. At an offset a <c>/Prev</c> or <c>startxref</c> names,
    /// where any <c>/W</c> makes a stream of any <c>/Type</c> the section (#263), the cut may have hidden whether the object
    /// is a stream, its <c>/Prev</c> not followed, wherever it lies; at one an <c>/XRefStm</c> names, whose stream's
    /// <c>/Prev</c> the chain never follows, the cut is what would end the chain, as a guard's cut of that stream does
    /// (#264). The reader cannot tell what the cut hid without reading past the guard: a token no header starts withholds
    /// the report too. A cut that leaves nothing unread — data past a stream's last row, an
    /// object past a whole reference it holds — leaves the report made,
    /// and so does the cut of the trailer of a classic table an <c>/XRefStm</c> names, whose links the chain never follows
    /// (#263): it hides no link the chain follows and ends nothing, the chain going on through the table that names it. Nor
    /// is anything reported where the chain indexed nothing: the whole file is rebuilt then, which reads every object. Its
    /// rows, if it is the table's own stream, are not in the index the chain read: the objects only it indexes are missing
    /// from it, and the report leaves the index as it is, rebuilding nothing for them — only a rebuild for another cause,
    /// which scans the file, finds them. The report is placed at the stream, once, however many searches passed over it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefStreamPassedOver = Known(PdfDiagnosticCodes.XRefStreamPassedOver);

    /// <summary>
    /// The chain read classic tables alone, whose free rows stand for objects an object stream holds: some name a number no
    /// object header in the file gives, and the file holds a cross-reference stream the chain did not reach — the view a
    /// hybrid file's table gives readers older than PDF 1.5, whose objects in object streams it marks free (ISO 32000-1,
    /// 7.5.8.4), read alone where the newest section, or the <c>/XRefStm</c> that names the stream, was lost, as a file whose
    /// tail is cut loses it (#635). A free row an update wrote for an object it deleted names one whose header the older
    /// revision left in the file, and is no such row. The index is rebuilt by scanning the file
    /// (<see cref="XRefRebuilt"/>), which reads the objects the object streams hold, when a load meets a free row, or a
    /// validation settles the index; not as the document opens, whose free rows are asked about only then. Nothing is
    /// reported where the chain read a cross-reference stream, nor where one of the reader's limits stopped the chain or
    /// filled the index, whose report stands for what it left unread; where <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/>
    /// kept the scan from recording every header, that limit is reported instead, and nothing rebuilt. Reported once, at the
    /// first cross-reference stream the scan meets, the message counting the free rows that name a number no header gives.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefHybridStreamUnreached = Known(PdfDiagnosticCodes.XRefHybridStreamUnreached);

    /// <summary>
    /// An object's cross-reference entry places it outside the file. The report carries no position, since the index
    /// does not keep where the entry was read; its message gives the offset. A section named outside the file is
    /// <see cref="XRefSectionMissing"/>'s, or the rebuild's when <c>startxref</c> names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefEntryOutOfRange = Known(PdfDiagnosticCodes.XRefEntryOutOfRange);

    /// <summary>
    /// A cross-reference stream the chain reads gives rows of a reserved type: a type past 2, or a type field wider than 8
    /// bytes whose leading bytes are not all zero. ISO 32000-1 (7.5.8.3) defines types 0, 1 and 2, and reads any other as a
    /// reference to the null object, permitting new types to be defined in the future: each such row is read so, its object
    /// indexed as a free one's is, and no older section's row stands for it (#221), until the index is rebuilt for another
    /// fault, which reads the object as the scan finds it; but for one whose number was refused before it was read — by a
    /// newer section, or by a row of the stream's own for the same number —, which stands for nothing, its object rebuilt,
    /// as the message says (#208, #210). Reported once for each section, at the section, the first such row in the message
    /// and the others counted.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode XRefEntryReserved = Known(PdfDiagnosticCodes.XRefEntryReserved);

    /// <summary>
    /// A stream's <c>/Length</c> is not where its data ends: its <c>endstream</c> lies elsewhere and ends the data, the
    /// <c>/Length</c> gives no length the reader can take and the <c>endstream</c> ends the data, or no
    /// <c>endstream</c> follows the declared length — none before the next object or the end of the file, or none
    /// looked for once the document's searches read as much of the file as they may — and that length is kept, or the
    /// data runs to the next object, or, taken without a search, to the end of the file. A <c>/Length</c> that leads to
    /// an object one of the reader's limits cut, or left out of the index, is not judged: the limit's report says why —
    /// but for the integer a cut object held before the cut, which an <c>endstream</c> confirms, weighed as a declared
    /// length is, and for the data a guard leaves taken without a search, or that a search made for another object
    /// found, weighed as below. An <c>endstream</c> that follows the declared length confirms it. But every length the
    /// reader takes without having read where the data ends — one an <c>endstream</c> confirms, one taken without a
    /// search, or what a search made for another object whose data starts at the same place found, an <c>endstream</c>
    /// or none — is counted once the lengths so taken were parsed four times the file's length over, once for each
    /// object and place its data starts at, at the longest length taken for it; past four times the file's length
    /// counted, as no valid file's lengths reach, the data ends at the first of the places the indexes give inside it,
    /// of the first 64, at which a header starts as a load reads one, or at the first where none does, as long as what
    /// the streams so ended keep fits four times the file's length more, and otherwise, or where nothing is placed
    /// inside it, it reads empty, even where a search made for another object found an <c>endstream</c>; whether the
    /// object ends with <c>endobj</c> is not judged then (#280). Data so kept short is reported once for each place its
    /// data starts at, whichever object is read there, by the first reading that keeps it short, though another fault
    /// of the stream was reported there before. Past both bounds, which of a crafted file's streams are so ended, and
    /// where, depends on the order they are read in (#138).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode StreamLengthInvalid = Known(PdfDiagnosticCodes.StreamLengthInvalid);

    /// <summary>
    /// A stream has no <c>endstream</c> before the next object or the end of the file: its object's <c>endobj</c> ends its
    /// data — after its declared length, or where the object ends —, or its data runs to the end of the file. Data taken
    /// without a search, the document's searches having read as much of the file as they may, is
    /// <see cref="StreamLengthInvalid"/>'s, whose <c>endstream</c> no search said is missing; so is data kept short of what a
    /// search made for another object whose data starts at the same place found.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode StreamTruncated = Known(PdfDiagnosticCodes.StreamTruncated);

    /// <summary>
    /// A <c>stream</c> keyword is followed by spaces or tabs before its end of line, which ISO 32000-1 (7.3.8.1) does not
    /// allow, and the declared <c>/Length</c>, counted from past that end of line, ends where an <c>endstream</c> follows:
    /// the data is taken from past the end of line, as qpdf takes it — a repair, placed where the keyword ends. So it is
    /// where the length counted from the keyword is followed by an <c>endstream</c> too, as it is where the data ends in
    /// white space, which a cross-reference stream's zero bytes are. Where the length counted from past the end of line is
    /// not confirmed, the white space is read as the data's start, and the length judged as any other
    /// (<see cref="StreamLengthInvalid"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode StreamKeywordWhiteSpace = Known(PdfDiagnosticCodes.StreamKeywordWhiteSpace);

    /// <summary>
    /// An object stream's dictionary names an object the stream holds — as its <c>/Type</c>, <c>/Length</c>, <c>/N</c>,
    /// <c>/First</c>, a filter or one of its parameters —, which cannot be read before the stream is: the stream was
    /// decoded without it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode StreamSelfReference = Known(PdfDiagnosticCodes.StreamSelfReference);

    /// <summary>
    /// An object is in the object stream its entry names, at another index than the entry gives: the object stream's
    /// header lists it elsewhere, and it was read from there. The report is placed where the object stream's data
    /// starts, and names the object, the object stream and both indexes.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectStreamMemberMoved = Known(PdfDiagnosticCodes.ObjectStreamMemberMoved);

    /// <summary>
    /// An object an object stream holds is written as a stream — a dictionary followed by <c>stream</c> —, or holds one,
    /// which an object stream cannot hold (ISO 32000-1 7.5.7): it reads as null, and its data is not read. The report is
    /// placed where the object stream's data starts, and names the object, the object stream and the byte the object
    /// starts at; it is made once for each object and each definition of its object stream.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectStreamMemberStream = Known(PdfDiagnosticCodes.ObjectStreamMemberStream);

    /// <summary>
    /// What an object stream — a stream an entry of the index names as one — says of itself cannot be believed: it is not
    /// of <c>/Type /ObjStm</c>, its <c>/N</c> is absent or no non-negative integer, or, when it declares objects, its
    /// <c>/First</c> is, or lies past its decoded data, or its header ends or breaks before listing as many objects as its
    /// <c>/N</c> declares — a pair that is not two integers, that gives a number no object can have or an offset no member
    /// can start at, whose offset is not past the one before it, or whose member would start at or past the end of the
    /// decoded data, unless a guard cut it. The header is read as far as it goes, whatever its <c>/N</c> claims: the objects
    /// listed before the fault, if any, are read; the others cannot be read from it. Data its filters decode nothing of is
    /// read as the filters before the one that stopped left it; where it lists none of the objects before its fault, or its
    /// <c>/First</c> lies past it, the fault is the data's: it could not be decoded. The report is placed where the object stream's data
    /// starts, and names the object stream and its fault.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectStreamUnreadable = Known(PdfDiagnosticCodes.ObjectStreamUnreadable);

    /// <summary>
    /// A token stood where the syntax does not allow it: where a value or a dictionary key was expected, after a key
    /// that has no value, or closing an array with a dictionary's end. It was read as null, skipped, or it ended what
    /// it stood in.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxUnexpectedToken = Known(PdfDiagnosticCodes.SyntaxUnexpectedToken);

    /// <summary>
    /// An object ended before it was whole: the file, or an object stream's decoded data, ended in the middle of it — a value
    /// missing, or an array, a dictionary or a string it opened never closed —, or an <c>endobj</c> stood where a value or a
    /// key should be, inside an array or a dictionary it opened. What was read is kept: a string takes the bytes to the end of
    /// the data, and an <c>endobj</c> ends every container it finds open: the object's own, or, when the object lost it too, the
    /// next object's, the container then taking that object. An object an object stream holds is read to the next one's
    /// start, the last to the end of the decoded data: running into either, it is cut short there, and the message says
    /// which. An object read through a window that leaves it open past more than 64 places an index gives other objects
    /// inside it — in its comments or strings, which hide them from its parse — is read as though the file ended at the
    /// first of them, which the message says.
    /// Reported once, for the innermost construct left open, where it opens — where the value would start, when none is open;
    /// past the depth the reader follows, the container it skipped, which holds what it did not follow —, the constructs
    /// around it counted in the message; inside an object an object stream holds, where the stream's data
    /// starts, the member and the byte in the message. The edge of a window the reader grows is no end of the data, and a cut
    /// a guard made is the guard's: an object an object stream holds read past
    /// <see cref="Documents.PdfReaderLimits.MaxObjectLength"/> is <see cref="LimitObject"/>'s.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxTruncatedObject = Known(PdfDiagnosticCodes.SyntaxTruncatedObject);

    /// <summary>
    /// A number is beyond what a real can hold — its magnitude rounds past the largest a double holds, about 1.8 × 10^308
    /// —: it was read as null, so a dictionary holds no entry for its key. The report quotes the number, and is placed
    /// where it starts, or, for a number inside an object an object stream holds, where the stream's data starts, the
    /// member and the byte in its message. An integer past the range of a <see langword="long"/> is no fault of its own:
    /// it reads as a real, the one nearest to it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxNumberOutOfRange = Known(PdfDiagnosticCodes.SyntaxNumberOutOfRange);

    /// <summary>
    /// A hexadecimal string holds bytes that are neither hexadecimal digits nor white space, the only bytes ISO 32000-1
    /// (7.3.4.3) lets it hold — a <c>%</c> among them, which is no comment there —: they were skipped, as pdf.js and pdfium
    /// skip them, where PDFBox stops at the first, MuPDF and poppler read each as the digit 0, and qpdf and pypdf lose the
    /// string. Reported once for each string, where
    /// its first such byte lies, how many there are in the message; inside an object an object stream holds, where the
    /// stream's data starts, the member and the byte in the message.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxHexStringInvalid = Known(PdfDiagnosticCodes.SyntaxHexStringInvalid);

    /// <summary>
    /// A name holds a number sign that two hexadecimal digits do not follow: it was kept as the byte it is, as PDF 1.1 read
    /// it and most readers still do, where ISO 32000-1 (7.3.5) has a writer write <c>#23</c>. Reported once for each name,
    /// where its first such number sign lies, the name read quoted in the message; inside an object an object stream holds,
    /// where the stream's data starts, the member and the byte in the message. A <c>#00</c> is no such fault: it is an
    /// escape, of a byte no name may hold, which the validator reports.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxNameEscapeInvalid = Known(PdfDiagnosticCodes.SyntaxNameEscapeInvalid);

    /// <summary>
    /// A dictionary gives a key more than once, which ISO 32000-1 (7.3.7) forbids: keys compare as they read, so a key written
    /// with <c>#xx</c> escapes repeats the one written without. The last value given is kept, and a null given last removes
    /// the key, as qpdf, pdf.js, PDFBox, MuPDF and pdfium read it; a key given with no value, before <c>&gt;&gt;</c> or
    /// <c>endobj</c>, is one given null, and a value a guard's cut leaves short removes nothing. Reported for each key given
    /// again, where it is given, unless a window's edge reaches the key itself, the
    /// key quoted in the message; inside an object an object stream holds, where the stream's data starts, the member and the
    /// byte in the message.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode SyntaxKeyRepeated = Known(PdfDiagnosticCodes.SyntaxKeyRepeated);

    /// <summary>
    /// Rebuilding the index met more than one definition of an object number: the file was updated, or copies an
    /// object. It is reported once for each rebuild, as information with no position: how many definitions met a number
    /// already found, the first ten of those numbers, and which definition was kept: the one the file writes last, a member
    /// of an object stream counting where the stream's definition lies — an update appends what it changes, written
    /// directly or in a new object stream (ISO 32000-1, 7.5.6) —, and, of a number one object stream lists twice, the first
    /// listed (#189). A definition met again that holds no value — within the first 64 bytes from its header, its
    /// <c>obj</c> followed, past white space and comments, by nothing that starts a value, which a load reads as null: the
    /// end of the file, a closing delimiter, a keyword such as <c>endobj</c> or <c>trailer</c>; or by another object's
    /// header, whose number a load reads as the value — leaves the definition before it kept, a member of an object stream
    /// written before it included, and the report names it: an update cut right after a header is no newer object (#351).
    /// One whose value is read in part, cut by the end of the file or lacking its <c>endobj</c>, is kept, and so is one whose
    /// white space or comments run past those 64 bytes. Only the
    /// definition kept of an object stream's own number is read for members: the object streams are
    /// taken in from the last written to the first, so that one whose number a later object stream lists gives none (#348).
    /// A header the rebuild's scan finds inside another object — a string, a comment, or the data of a stream whose length
    /// an <c>endstream</c> confirms, a direct <c>/Length</c> or the one an indirect one's object gives (#363) — is no
    /// definition (#171); one in any other stream's data, or in what a string that runs past its object runs into, it
    /// takes as the bytes give it, and counts.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectRedefined = Known(PdfDiagnosticCodes.ObjectRedefined);

    /// <summary>
    /// A reference names an object under a generation other than the one the object carries — the generation its header
    /// gives, or 0 for an object an object stream holds (ISO 32000-1, 7.5.7) —, and reads as null: an object is named by
    /// its number and its generation together, and a reference to an object the file does not define is null (7.3.10).
    /// The generation is compared on every read of a reference, what the reader keeps of the object included; the entry's
    /// generation plays no part, a disagreement of the entry with the header being the validator's
    /// (<see cref="Validation.PdfValidationRuleId.XRefGenerationMismatch"/>). Raised as a warning, with no position: each
    /// distinct reference — number and generation — is reported once, on its first read, while the record has room; once it
    /// is full, each read of a reference not reported before is counted with what it drops. The object itself is read once,
    /// by its number, whatever generations name it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectGenerationMismatch = Known(PdfDiagnosticCodes.ObjectGenerationMismatch);

    /// <summary>
    /// A chain of objects whose values are references — which no valid file holds, an indirect object's value being one of
    /// the eight basic types (ISO 32000-1, 7.3.1 and 7.3.10) — reaches no value: it loops back to an object it passed, or
    /// leads from reference to reference past the 32 a resolution follows, the value of the 32nd object read still a
    /// reference. The reference it starts from reads as null, and no object past the 32nd is read. A shorter chain is read
    /// as the object it leads to, and not reported. Raised as a warning, with no position, by the read that cuts the chain —
    /// a resolution, or the reads made while the cross-reference chain is read, but for the <c>/Prev</c> of a stream the
    /// chain only weighs and does not take —: each object a cut chain starts from — the
    /// one a reference names, or a stream's <c>/Length</c> names — is reported once, while the record has room; once it is
    /// full, each read of a chain not reported before is counted with what it drops. The message names the object the chain
    /// loops back to, or says it is too long.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectReferenceChainCut = Known(PdfDiagnosticCodes.ObjectReferenceChainCut);

    /// <summary>
    /// The file names an object number past where new numbers may start — more than
    /// <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/> above the highest number its index defines, or past a third of
    /// the file's length, from where qpdf reads no object in the output —: a trailer's <c>/Size</c> less one, a reference in a trailer
    /// or inside an object, or the object stream a compressed entry names, as a damaged or hostile file does with a
    /// <c>/Size 2147483647</c> or a stray <c>2147483647 0 R</c>. The numbers <see cref="Documents.IPdfDocument.AddObject"/>
    /// and an incremental update give new objects start from below it, where they would start above every number the file
    /// names (#654), and skip each number left out when they reach it, the numbers between given, so that no number the
    /// file names is given (#662, #667); past <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/> numbers left out, the
    /// least kept, they skip from above the last kept to above the highest. Raised as a warning, with no position, once a document, when the numbers the file names are first scanned — by the
    /// first <see cref="Documents.IPdfDocument.AddObject"/>, or an incremental update that writes a revision —:
    /// the message names the least number left out, where the file names it, the highest left out when it is another, and
    /// the last kept past the bound. A scan the walks' guard cut reports nothing: it keeps nothing, and the next one reports.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ObjectNumberPastIndex = Known(PdfDiagnosticCodes.ObjectNumberPastIndex);

    /// <summary>
    /// The trailer's <c>/Root</c> did not lead to a document catalog, and the reader found the catalog among the
    /// file's objects: among those the file indexes when its index is sound, in a rebuilt index otherwise. A rebuild after
    /// opening that takes the same object again reports nothing more; one that takes another object reports it. A
    /// <c>/Root</c> a guard hid is no fault of the file's — one the trailers lack where a guard kept one of them from being
    /// read whole, such as <see cref="LimitTrailer"/> cutting it before its <c>/Root</c> or inside its reference, or one that
    /// names an object a guard left out of the index —: the catalog is found as before, and the guard's report stands for
    /// it, this code not reported (#423).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TrailerRootRecovered = Known(PdfDiagnosticCodes.TrailerRootRecovered);

    /// <summary>
    /// The trailer's <c>/Encrypt</c>, as the document opened, is no encryption dictionary: it names an object the file lacks
    /// or one that is null, which ISO 32000-1 reads as the key absent (7.3.10, 7.3.7) — not one a guard kept the reader
    /// from reading, which counts as encrypted —, or leads through a chain of references to one of these, or to none (#173),
    /// or it is a value of another type — a
    /// name, an integer —, which gives nothing to decrypt with. The document is read as unencrypted, as qpdf, pdf.js and
    /// PDFBox read the first and the last two the second, and <see cref="Documents.PdfReaderOptions.ThrowOnEncrypted"/>
    /// throws nothing for it (#154). Reported once, at opening, where the trailer lies.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TrailerEncryptInvalid = Known(PdfDiagnosticCodes.TrailerEncryptInvalid);

    /// <summary>
    /// A rebuild of the index after the document opened — set off by a read, or by the start of a validation — merged into
    /// the trailer an <c>/Encrypt</c> the trailer the document opened with did not give; or, once finished, resolved the one
    /// it gave, which left the document unencrypted (<see cref="TrailerEncryptInvalid"/>), to a dictionary or to an object
    /// one of the reader's limits kept it from reading — an object the index the document opened with did not give as a
    /// dictionary, which the rebuilt index finds (#354). Whether a document is encrypted is decided once, as it opens
    /// (<see cref="Documents.IPdfDocument.IsEncrypted"/>): it stays read as it opened, as unencrypted, and the validator
    /// treats its object streams as encrypted (#154). Reported once, by the rebuild that merged or resolved it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TrailerEncryptLate = Known(PdfDiagnosticCodes.TrailerEncryptLate);

    /// <summary>
    /// A filter's data is not what the filter says. Flate data that nothing could decode was left as the filters before it
    /// left it, and decoding stopped there; data that decoded in part — a Flate stream that lost its tail or turned corrupt,
    /// an LZW stream that uses a code it has not defined, ASCII85 data a <c>~</c> ends that something other than
    /// <c>&gt;</c> follows — was kept as far as it went; data that may have decoded wrong — a byte passed over that encodes
    /// nothing, an ASCII85 group past four bytes or of a single digit, data that ends inside a group, a pair, a run or an
    /// LZW code without its end marker — is a warning too; data read despite a fault that lost nothing, such as a missing
    /// zlib header or checksum, a checksum the data ends inside of whose bytes agree with it (#143), an end marker missing after a whole unit or ending on a <c>~</c>, or the <c>&lt;~</c>
    /// PostScript writes, is reported as a repair. The message says which; for a Flate stream turned corrupt, a byte that
    /// encodes nothing, an ASCII85 group past four bytes and a <c>~</c> something other than <c>&gt;</c> follows, it says at
    /// which byte of the filter's data the first lies, and how many bytes that data holds. It gives no length for data whose
    /// end is a guard's — data the reader cut at one of its limits, or whose end a guard hides, or that a filter before
    /// stopped at <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/> —, whose faults it counts in the part of
    /// the data read, as it says, nor for data the filter itself stopped decoding at that bound, whose faults it counts
    /// before decoding stopped, as it says too: such a report reads the same however much of the data was taken, and the
    /// document holds it once (#283). A cross-reference stream whose Flate data is so left, corrupt before its first byte
    /// decodes, holds no rows: the section cannot be read (#221). A predictor's data is the filter's too,
    /// each fault a warning: rows its parameters describe longer than the data, which is left as the filter decoded it;
    /// PNG rows that name a filter type past 4, which PNG does not define, each read as unfiltered, as MuPDF, qpdf and
    /// PDFium read it, the first and how many in the message, and of how many rows, but in data whose end is a guard's,
    /// whose rows it counts in the part read; and a last row the data holds in part, kept and undone as far as it goes —
    /// nothing, of a PNG row it holds only the filter type of —, reported only where the filter decoded its data to an end
    /// that loses nothing — Flate data that lost its tail or turned corrupt, LZW data that ends inside a code or uses one
    /// it has not defined, and data a guard cut are reported so already (#162).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FilterFailed = Known(PdfDiagnosticCodes.FilterFailed);

    /// <summary>
    /// A Flate stream's data decoded to its end, but the zlib checksum that follows it disagrees with what it
    /// decoded to — or, of data that ends inside its checksum, the bytes of it the data keeps do: all of it was kept, as
    /// other readers keep it, and some of it may be wrong. Of data that decoded to nothing, the report says only that it
    /// decoded to nothing. Reported as a repair where the checksum agrees once one end-of-line edit undoes what a tool
    /// converting line endings did to the data — a carriage return inserted before a line feed or dropped before one, a
    /// line feed inserted after a carriage return or read as one —: the data so restored was kept, and the message names
    /// the edit and the byte it was made at. The search tries the edits at each line feed and carriage return in the
    /// order of the data, and spends at most a small multiple of what decoding the stream once costs: a stream whose
    /// damage lies past that, or that needs two edits, is reported as a warning (#142).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FilterChecksumMismatch = Known(PdfDiagnosticCodes.FilterChecksumMismatch);

    /// <summary>
    /// A filter named by the file is not supported, and decoding stopped there: the data is what the filters before
    /// it decoded, or the stream's own when it is the first. A <c>/Filter</c> entry that is neither a name nor an
    /// array leaves the data as the stream holds it. A cross-reference stream whose data is so left, some of it still to
    /// decode, holds no rows: the section cannot be read (#221).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FilterUnsupported = Known(PdfDiagnosticCodes.FilterUnsupported);

    /// <summary>
    /// An element of a stream's <c>/Filter</c> — or the entry, a single name — names a filter by the abbreviation ISO
    /// 32000-1 allows only in an inline image's dictionary (Table 94): <c>/AHx</c>, <c>/A85</c>, <c>/LZW</c>, <c>/Fl</c>,
    /// <c>/RL</c>, <c>/CCF</c> or <c>/DCT</c>. It was read as the filter it abbreviates, as qpdf, MuPDF, pdf.js and PDFium
    /// read it, by decoding and by every reader of the chain — the check of a cross-reference stream before its rows,
    /// <c>PdfStreamDecodingExtensions.HasImageFilter</c> and the validator alike. A repair: nothing is lost,
    /// every other reader reading the name so. Reported once for each such element, where the stream's data starts (#250).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FilterNameAbbreviated = Known(PdfDiagnosticCodes.FilterNameAbbreviated);

    /// <summary>
    /// A filter's parameters do not read as the file wrote them, and decoding read them as other readers do, each value
    /// replaced reported once, where the stream's data starts. A <c>/Predictor</c> other than 1, 2 or 10 to 15 is read as
    /// 1, no predictor, and one past 15 as a PNG predictor, as PDFium splits them; a <c>/BitsPerComponent</c> other than 1,
    /// 2, 4, 8 or 16 as 8; a <c>/Colors</c> or <c>/Columns</c> below 1 as 1; an LZW <c>/EarlyChange</c> other than 0 or 1
    /// as 1; a value of the wrong kind as the entry absent; a value past what an int holds as the int nearest it, reported
    /// only where that int is one of the values above. A <c>/DecodeParms</c> that is neither a dictionary nor an array, an
    /// element of the array that is neither a dictionary nor null, or an array too short to reach a Flate, LZW or
    /// <c>/Crypt</c> filter, leaves that filter no parameters, and is reported; a null element, and the elements past
    /// those <c>/Filter</c> names, replace nothing, and are not. A <c>/Crypt</c> filter whose <c>/Name</c> names a crypt
    /// filter other than <c>/Identity</c>, in a stream of a document whose trailer gives no <c>/Encrypt</c> or one built in
    /// memory, passes its data along as it is: no encryption dictionary defines that filter. In a document that gives
    /// <c>/Encrypt</c> the name is the security handler's to read, and is not reported. A warning: the file does not read
    /// as it was written, and what a value replaced would have decoded to is unknown (ADR 45, #162).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FilterParametersInvalid = Known(PdfDiagnosticCodes.FilterParametersInvalid);

    /// <summary>
    /// A filter of a stream decodes to more than <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/>, or the
    /// filters before the last pass along more than it together, and decoding stopped there: the data comes back as the
    /// filters after the cut decode what was kept within the bound. A color profile an operation that copies pages compares
    /// by its decoded bytes is compared as encoded instead, reported once for its data. Like every <c>limit.*</c> code, the
    /// guard is the reader's, not damage in the file.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitDecodedStream = Known(PdfDiagnosticCodes.LimitDecodedStream);

    /// <summary>
    /// A stream's encoded data runs past <see cref="Documents.PdfReaderLimits.MaxStreamLength"/>, and was read up to it:
    /// what lies within it is decoded as data the reader cut, and handed back as it is where decoding hands its data back
    /// undecoded. Reported once for each stream in the document's diagnostics, when its data is first read, and in
    /// diagnostics of your own each time you decode it. Like every <c>limit.*</c> code, the guard is the reader's, not
    /// damage in the file.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitStreamLength = Known(PdfDiagnosticCodes.LimitStreamLength);

    /// <summary>
    /// An object is longer than <see cref="Documents.PdfReaderLimits.MaxObjectLength"/>, and only the part
    /// within it was parsed. An object an object stream holds is bounded alike, and reported once for each definition of
    /// its object stream, where that stream's data starts, the object, the object stream and the byte the object starts at
    /// in the message. A signature field's qualified name whose partial names and the periods between them take more
    /// bytes than that property allows is reported too, as the signatures are listed, and left out of the signature's description
    /// (<see cref="Documents.PdfSignatureInfo.FieldName"/>): fields sharing one long partial name could make one far longer
    /// than the file. So are the field locks a listing unites, once their names in all, 8 bytes a name, pass that many: signatures sharing
    /// one long lock could make the unions far longer than the file; the pairs of locks united from then on are taken as
    /// locking all fields
    /// (<see cref="Documents.PdfSignaturePermissions.FieldLock"/>). So, once for each signature whose later changes are
    /// classified, are the names of the changed fields a lock that includes or excludes names is matched against, once what
    /// they cost — their bytes and their links, in both revisions together, once for each lock, and the prefixes the locks
    /// look up at their names' lengths — passes that property: many changed fields under one long partial name, one long
    /// chain of fields, or a name of many periods under a lock of many lengths, could cost far more than the file; the changed
    /// fields matched from then on, a name heavier than that property on its own included, are taken as locked
    /// (<see cref="Documents.PdfObjectChange.BrokenPermission"/>). So, on a part's document as it is assembled, are the
    /// relative URI actions made absolute against its base, once what they may write in all passes that property: many
    /// short actions under a long base could make an output far longer than the file; the part's relative URI actions from
    /// then on are carried as written (<see cref="Documents.PdfOperationCode.UriBaseResolved"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitObject = Known(PdfDiagnosticCodes.LimitObject);

    /// <summary>
    /// A classic cross-reference section is longer than
    /// <see cref="Documents.PdfReaderLimits.MaxXRefSectionLength"/>, measured from its <c>xref</c> keyword, and only the
    /// entries within it were read — none, where the bound falls before its first entry, which the message says. In an
    /// index the reader rebuilt without the chain, a classic table the rebuild's scan found that runs past it is read again
    /// for none of the objects a later update deleted: what it and the older sections free is not applied (#815).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitXRefSectionLength = Known(PdfDiagnosticCodes.LimitXRefSectionLength);

    /// <summary>
    /// The chain of cross-reference sections is longer than
    /// <see cref="Documents.PdfReaderLimits.MaxXRefSectionCount"/>, and the older sections were not read; or, in an index
    /// the reader rebuilt, the rebuild's scan found more cross-reference sections — classic tables and streams together —
    /// than that bound, and what the older ones free — the objects a later update deleted — was not applied: such an object
    /// reads as its definition; or the revision
    /// history of such an index, reconstructed from the trailers and cross-reference streams the scan found, holds the newest
    /// that bound allows, and left the older revisions out (<see cref="Documents.IPdfDocument.GetRevisions"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitXRefSectionCount = Known(PdfDiagnosticCodes.LimitXRefSectionCount);

    /// <summary>
    /// A trailer, or a cross-reference stream's dictionary, measured from its object's header, is longer than
    /// <see cref="Documents.PdfReaderLimits.MaxTrailerLength"/>, and only the part within it was parsed; or the white space
    /// and comments an offset that names a cross-reference section falls short of it by run past that bound, and the section
    /// was not read from that offset. That white space, an object's header the bound cuts there, or an object the bound cuts
    /// past its header before its value says what it is, makes the section the guard's, cut where it is named and not looked
    /// for near the offset, the chain ending at it; for the one <c>startxref</c> names, which leaves the chain no section,
    /// the index is rebuilt (#289). The message then names no dictionary, none having been read. So does a dictionary the
    /// bound cuts open there, whatever <c>/Type</c> it gave before the cut, a <c>/W</c>, which makes a stream of any
    /// <c>/Type</c> the section (#263), possibly past it (#429). A value that starts before the cut as no dictionary, a
    /// dictionary the cut leaves whole, or a first token no header starts with, is no section's whatever the cut hid, and the
    /// section is looked for as one that is not there. A place the search near an offset tries that the bound cuts before it
    /// says what it is — its header, its object before its value says, or a dictionary that gives no <c>/Type</c> that is a
    /// name — keeps the report and ends the search: the section is the guard's, cut where it is named, the chain ending at
    /// it (#429). In an index the reader rebuilt without the chain, the trailer of a classic table the rebuild's scan found,
    /// read again for the objects a later update deleted, that runs past the bound is reported at its <c>trailer</c> keyword:
    /// what the table and the older sections free is not applied (#815).
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitTrailer = Known(PdfDiagnosticCodes.LimitTrailer);

    /// <summary>
    /// The index holds <see cref="Documents.PdfReaderLimits.MaxIndexEntries"/> object numbers, and took no more: the
    /// objects past them, in the order the reader met them, were not indexed, and read as null. Or a search near an
    /// entry's offset found a header of the object, or a search near an offset the chain names tried a place, past where
    /// what the scan for objects it asks for keeps is whole — that many object headers and keywords, or, where the scan
    /// reached that many while it awaited the object of a stream's indirect <c>/Length</c>, that stream's data's start —
    /// and short of where the end of a source's data, before the length it gives, left it whole, past which
    /// raising the bound would not let it answer: a header or a section it found past there is taken as the bytes give
    /// it. Or the cross-reference sections hold that many rows the index does not take — rows a newer section superseded,
    /// or that the chain refused —, and where those past them place objects was not kept: an <c>endstream</c> only they
    /// would prove a stream's own, under a <c>/Length</c> a guard cut or left out, leaves the data the guard's (#287). Each
    /// is reported once a document, apart from the others: the second where the first place the scan left out starts, the
    /// third where the first row left out places its object.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitIndexEntries = Known(PdfDiagnosticCodes.LimitIndexEntries);

    /// <summary>
    /// A stream's <c>/Filter</c> array names more filters than <see cref="Documents.PdfReaderLimits.MaxFilterChainLength"/>,
    /// and decoding stopped before the first past them: the data is what the filters within the bound decoded.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitFilterChain = Known(PdfDiagnosticCodes.LimitFilterChain);

    /// <summary>
    /// A rebuild of the index read past streams' direct lengths, to confirm them, as many times the length of the file as
    /// <see cref="Documents.PdfReaderLimits.MaxRebuildReadPasses"/> lets it: from then on, a stream whose direct length a
    /// first read cannot confirm was not confirmed, and the data of each stream the scan could not confirm was read up to
    /// its first <c>endstream</c>, the object headers there not taken. Reported once for each rebuild, where the data starts
    /// of the first stream the bound left so.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitRebuildReads = Known(PdfDiagnosticCodes.LimitRebuildReads);

    /// <summary>
    /// One of the library's walks of a document — the search for a catalog, a validation's rules, or a save — decoded again
    /// the object streams the reader let go as many times what its first decodings of them weighed as
    /// <see cref="Documents.PdfReaderLimits.MaxObjectStreamDecodePasses"/> lets it: the objects a stream it decoded and
    /// the reader let go holds read as null until that walk ends, and are read whole by any other read. A save that
    /// reaches it is refused, with a <see cref="PdfLimitExceededException"/> under this code, since the file written could
    /// not hold those objects in their place. Or a round of a
    /// rebuild's taking in of the object streams decoded an object stream its loads read from once and as many times again
    /// as that bound lets it: the objects the stream holds read as null for the rest of the round, and are read whole once
    /// the object streams are taken in, while the members of an object stream whose <c>/Type</c>, <c>/N</c> or
    /// <c>/First</c> — or, for now, <c>/Filter</c>, <c>/DecodeParms</c> or own <c>/Length</c> (#508) — the last round read
    /// through one of them stay out of the index. Reported once a document for the walks and once for the rebuild, where
    /// the object stream first left undecoded lies.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitObjectStreamDecodes = Known(PdfDiagnosticCodes.LimitObjectStreamDecodes);

    /// <summary>
    /// A validation's content rules read and decoded as many bytes of the document's streams as
    /// <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/> lets them: the streams left were not checked, which the
    /// report says as information (<c>stream.checked-in-part</c>). Reported once a validation, where the data of the first
    /// stream left unchecked starts. Or a copy of pages did, to find the resources they use: the pages left keep every
    /// resource they had (<see cref="Documents.PdfOperationCode.ResourcesKept"/>). Or the removal of a page did, to find whether the pages
    /// left use the layers its marks had brought: those layers stay listed. Or the embedded font programs did, for <c>adpdf fonts</c>:
    /// those of the fonts left are not read. Or the annotations did: those left are not listed
    /// (<see cref="Documents.IPdfDocument.Annotations"/>); or a rich text of theirs, read as none, takes more memory to read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitContentCheck = Known(PdfDiagnosticCodes.LimitContentCheck);

    /// <summary>
    /// A validation classified the changes after as many signed revisions as
    /// <see cref="Documents.PdfReaderLimits.MaxSignatureClassifications"/> lets it: the signatures closing a revision left
    /// were not judged by the change rules (<c>signature.forbidden-change</c>, <c>signature.unexplained-change</c>).
    /// Reported once a validation, at the first such signature's dictionary, or at the file's start where its position is
    /// unknown.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitSignatureClassification = Known(PdfDiagnosticCodes.LimitSignatureClassification);

    /// <summary>
    /// An object nests its arrays and dictionaries deeper than <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or
    /// deeper than the thread's stack leaves the parser room for: the container past the bound reads as null — an array
    /// element, or a dictionary's key dropped — and the object is one a guard cut. Reported once for each place.
    /// </summary>
    /// <remarks>
    /// The stack's case says so in its message, and no limit lifts it, nor the one
    /// <see cref="PdfLimitExceededException.LimitName"/> names under <see cref="Documents.PdfReaderOptions.ThrowOnLimit"/>:
    /// the remedy is a thread with a larger stack, started with an explicit size. An application published with Native AOT
    /// for <c>linux-musl</c> meets it on the process's main thread with any document: the runtime takes that stack to be the
    /// part musl reports mapped, about 128 KB, so its check of the room left fails at the first array or dictionary
    /// (<see href="https://github.com/dotnet/runtime/issues/139732">dotnet/runtime#139732</see>). A thread the application
    /// starts, and the pool's threads, have the size they were given. So does <see cref="LimitNestedLoads"/>.
    /// </remarks>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitNestingDepth = Known(PdfDiagnosticCodes.LimitNestingDepth);

    /// <summary>
    /// An object is reached through more objects loaded while loading another — an indirect <c>/Length</c>, an object
    /// stream and the values its decoding reads — than <see cref="Documents.PdfReaderLimits.MaxNestedLoads"/>, or than the
    /// thread's stack leaves the reader, or the validator's walk of what an object stream's decoding reads, room for: it
    /// reads as null there, and is read whole from a shallower place. So does an object a read past that bound would load
    /// again from where it loaded it before, the cache having let go of what it gave there. Reported once a document, where
    /// the first object it cut lies, as the same chain is met again from each of its objects; once more for the validator's
    /// walk. The stack's case is lifted as <see cref="LimitNestingDepth"/>'s is.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitNestedLoads = Known(PdfDiagnosticCodes.LimitNestedLoads);

    /// <summary>
    /// A range of the page labels numbers a page whose label, its prefix and its number together, passes
    /// <see cref="Documents.PdfReaderLimits.MaxPageLabelLength"/> characters — a huge <c>/St</c> in letters or Roman
    /// numerals: each such label is cut there (<see cref="Documents.PdfPageLabels.GetLabel"/>). Reported once each time the
    /// labels are read, at the first such range.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitPageLabel = Known(PdfDiagnosticCodes.LimitPageLabel);

    /// <summary>
    /// The color profiles of one document decode, while an operation compares them by their decoded bytes, past
    /// <see cref="Documents.PdfReaderLimits.MaxProfileDecodeLength"/> in all: each profile of the document left to compare
    /// whose encoding the operation has not decoded yet is compared as encoded, so that two encodings of one profile no longer compare equal, and a merge of output intents may
    /// report a conflict it would otherwise not. Reported once a document an operation reads, where the data of the first
    /// profile left lies.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitProfileDecode = Known(PdfDiagnosticCodes.LimitProfileDecode);

    /// <summary>
    /// The outline holds more than <see cref="Documents.PdfReaderLimits.MaxOutlineLength"/> characters, every object it
    /// is read from counted, when it is read as a value (<see cref="Documents.IPdfDocument.Outline"/>): it is read up to the item
    /// that passes the bound, the rest left out. Or the long links of the pages hold as much together, or what names the destinations links lead to
    /// does: those read past it have no <see cref="Annotations.PdfLinkAnnotation.Target"/>, or none known. Warning, with no position, reported once
    /// each time the outline is read, and once for the long links and once for the names until the document is edited.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitOutline = Known(PdfDiagnosticCodes.LimitOutline);

    /// <summary>
    /// The portfolio's fields, folders and values hold more than <see cref="Documents.PdfReaderLimits.MaxPortfolioLength"/>
    /// characters when they are read (<see cref="Documents.IPdfDocument.Portfolio"/>): they are read up to the one that passes
    /// the bound, the rest left out, while every member is still listed. Warning, with no position, reported once each time
    /// the portfolio is read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitPortfolio = Known(PdfDiagnosticCodes.LimitPortfolio);

    /// <summary>
    /// The pages of an image file would be put together from more pieces of it than
    /// <see cref="Documents.PdfReaderLimits.MaxImagePieces"/>: the image is refused, by a
    /// <see cref="PdfLimitExceededException"/> under this code.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitImagePieces = Known(PdfDiagnosticCodes.LimitImagePieces);

    /// <summary>
    /// The parts of a split read more entries of the document, all together, than
    /// <see cref="Documents.PdfReaderLimits.MaxSplitCatalogEntries"/>: the code of the <see cref="PdfLimitExceededException"/>
    /// <see cref="Documents.IPdfSplitter.Analyze"/> or <see cref="Documents.IPdfSplitter.Write"/> throws then, whatever the reader's options say. The parts written before stay, but for
    /// an archive.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitSplitCatalog = Known(PdfDiagnosticCodes.LimitSplitCatalog);

    /// <summary>
    /// A change of the pages' geometry would write again more values that the document holds once than
    /// <see cref="Documents.PdfReaderLimits.MaxGeometryCopies"/>: the code of the <see cref="PdfLimitExceededException"/> it throws then,
    /// whatever the reader's options say. Nothing has changed.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitGeometryCopies = Known(PdfDiagnosticCodes.LimitGeometryCopies);

    /// <summary>
    /// Finding the resources the pages copied use took more memory than
    /// <see cref="Documents.PdfReaderLimits.MaxResourceSearchMemory"/> lets it: the pages left keep every resource they had
    /// (<see cref="Documents.PdfOperationCode.ResourcesKept"/>). Reported once a part, or once a split, and once more as a split by
    /// size is analyzed, at the content last read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitResourceSearch = Known(PdfDiagnosticCodes.LimitResourceSearch);

    /// <summary>
    /// A font program is longer than <see cref="Documents.PdfReaderLimits.MaxFontLength"/>: its tables are read as far as the bound,
    /// and those past it as if they were empty; a face whose first twelve bytes are not within it is refused, and so is a web font, WOFF 1.0 or 2.0,
    /// that is longer or decodes to more. A font registry leaves out a face for which the bound cuts what its glyphs are placed and measured by, what
    /// says whether it may be embedded, or all of its outlines, for another font to draw the text. Or a subset of it would write more than that of glyphs composed of others, or repeated for other texts,
    /// besides what it copies: the others are drawn empty. Warning, with no position, once of each for each time the program is opened.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitFontLength = Known(PdfDiagnosticCodes.LimitFontLength);

    /// <summary>
    /// A glyph's charstring, in a CFF font, executes more operators than <see cref="Documents.PdfReaderLimits.MaxCharstringOperations"/>, its
    /// subroutines and its components counted: it is run no further. Or the glyphs of a subset run too much together, for which that property allows a
    /// kilobyte an operator: those composed of others that come after are drawn empty. Warning, with no position, once of each for each time the program is
    /// opened.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitCharstringOperations = Known(PdfDiagnosticCodes.LimitCharstringOperations);

    /// <summary>
    /// An HTML document, or one of its sections, is longer than <see cref="Html.PdfRenderLimits.MaxDocumentLength"/>: what comes after is not read. Or what its
    /// stylesheets add to it is: what goes past is left out. Warning, once for each part that is, at its start, or at the element the addition is for.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitDocumentLength = Known(PdfDiagnosticCodes.LimitDocumentLength);

    /// <summary>
    /// An HTML document, or one of its sections, has more elements and attributes than <see cref="Html.PdfRenderLimits.MaxNodes"/>, those HTML adds to what was
    /// written counted, or more comments: what comes after is not read. Warning, once for each part that has, at its start. Or its floats and its positioned elements
    /// that go on from page to page have more to lay out again there, counted apart: what is left of them is left out. Warning, once. Or its tables have
    /// more places with no cell of their own: the rows that come after are not shown. Warning, once for a document, at the first of these tables.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitNodes = Known(PdfDiagnosticCodes.LimitNodes);

    /// <summary>
    /// The elements of an HTML document are nested deeper than <see cref="Html.PdfRenderLimits.MaxBoxDepth"/>: those deeper are laid out side by side under the
    /// last allowed. Warning, once for each part of the document, at the first of them.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitBoxDepth = Known(PdfDiagnosticCodes.LimitBoxDepth);

    /// <summary>
    /// An HTML document has more pages than <see cref="Html.PdfRenderLimits.MaxPages"/>: what comes after the last is left out. Warning, once, at the element
    /// the next page would have started in.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitPages = Known(PdfDiagnosticCodes.LimitPages);

    /// <summary>
    /// A table of an HTML document has more columns than <see cref="Html.PdfRenderLimits.MaxTableColumns"/>: those past it are not shown. Warning, once, at the first such table.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitTableColumns = Known(PdfDiagnosticCodes.LimitTableColumns);

    /// <summary>
    /// A value has more CSS than <see cref="Html.PdfRenderLimits.MaxCustomPropertyExpansion"/> once its <c>var()</c> are replaced, or the
    /// elements of a document have had as much as they may together: its property has its inherited or initial value, as when it is not valid. Warning, at each
    /// such declaration, or without a place for a list in units of the font.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitCustomPropertyExpansion = Known(PdfDiagnosticCodes.LimitCustomPropertyExpansion);

    /// <summary>
    /// An HTML document asks for more resources than <see cref="Html.PdfRenderLimits.MaxResourceCount"/>, those refused counted: those after are not asked for.
    /// Warning, once a render, where the first of them is named.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitResourceCount = Known(PdfDiagnosticCodes.LimitResourceCount);

    /// <summary>
    /// A resource of an HTML document is longer than <see cref="Html.PdfRenderLimits.MaxResourceLength"/>: it is left out whole. Warning, once for each, where it
    /// is first named.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitResourceLength = Known(PdfDiagnosticCodes.LimitResourceLength);

    /// <summary>
    /// A resource of an HTML document takes them past <see cref="Html.PdfRenderLimits.MaxTotalResourceLength"/> together: it is left out whole, and a shorter one
    /// after it may fit, unless what gave it did not say its length: it was then read up to the limit. Warning, once for each, where it is first named.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitResourceTotalLength = Known(PdfDiagnosticCodes.LimitResourceTotalLength);

    /// <summary>
    /// A stylesheet of an HTML document takes those that apply with it past <see cref="Html.PdfRenderLimits.MaxTotalStylesheetLength"/>: it is left out whole, and a
    /// shorter one after it may fit. Warning, at each place that names one left out.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitStylesheetTotalLength = Known(PdfDiagnosticCodes.LimitStylesheetTotalLength);

    /// <summary>
    /// Stylesheets import one another deeper than <see cref="Html.PdfRenderLimits.MaxImportDepth"/>: those deeper are left out. Warning, at each <c>@import</c> that
    /// goes past.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitImportDepth = Known(PdfDiagnosticCodes.LimitImportDepth);

    /// <summary>
    /// A full rewrite removed the catalog's <c>/Version</c>, which named a version lower than the one the header it wrote
    /// names — a reader takes the later of the two (ISO 32000-1, 7.7.2), and a lower one only misleads a tool that reads the
    /// catalog alone (#240) —, or a later one ISO 32000 does not define, which the save read as the version it wrote
    /// (<see cref="WriteVersionUnknown"/>). Information, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteCatalogVersionDropped = Known(PdfDiagnosticCodes.WriteCatalogVersionDropped);

    /// <summary>
    /// A save wrote a later version of PDF than the one asked — the caller's <see cref="Documents.PdfSaveOptions.Version"/>,
    /// or the version the document declares —, since the document needs it (ADR 40): the version it declares, a developer
    /// extension its catalog's <c>/Extensions</c> names (on its base version, or 2.0 under the <c>ISO_</c> prefix), a
    /// cross-reference stream the save writes (1.5), what an edit put in it, as a layer (1.5) or an annotation (1.4 at
    /// least), or a UTF-8 text string a value of the caller's holds (2.0). The message names the two versions and the cause
    /// of the later. Information, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteVersionRaised = Known(PdfDiagnosticCodes.WriteVersionRaised);

    /// <summary>
    /// The version the document declares is none ISO 32000 defines: its header names none, and the save took its catalog's
    /// <c>/Version</c> or, with none there either, wrote it as a new document is, in 1.7; or it names one between 1.7 and 2.0, such as PDFMaker 11's <c>1.8</c>, read as 1.7, one above
    /// 2.0, read as 2.0, or one below 1.0, read as none. A document is never written below the version it declares, read so.
    /// Warning, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteVersionUnknown = Known(PdfDiagnosticCodes.WriteVersionUnknown);

    /// <summary>
    /// A full rewrite left out the objects that nothing it wrote refers to — reachable neither from the trailer's
    /// <c>/Root</c> nor from its <c>/Info</c> —, as a rewrite does: the message gives their count, the file's and those the
    /// change set added or changed (ADR 59). It leaves out the file's object streams and cross-reference streams, whose
    /// objects a rewrite writes on their own, the objects that held a stream's <c>/Length</c>, which it writes direct, and
    /// those the caller removed. Information, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteUnreferencedDropped = Known(PdfDiagnosticCodes.WriteUnreferencedDropped);

    /// <summary>
    /// A full rewrite met references to objects the document does not hold — the file does not define them, or the caller
    /// removed them or set them under another generation (ADR 59) —, or that the reader could not produce, which mean
    /// <c>null</c> (ISO 32000-1, 7.3.10): it left out each dictionary entry that held one, as an entry whose value is null is
    /// no entry (7.3.7), and wrote a reference to an object whose value is null, one for each object named, where an array or an object's
    /// value held one. A direct <c>null</c> would mean the same, but some readers take one where a kid or a content stream
    /// belongs for an error, where the file's reference drew a warning. The message gives their count and the first object
    /// named. An incremental update reports it too, for a reference the caller built with no source, which it leaves out of a
    /// dictionary alike but writes as a direct <c>null</c> elsewhere (#657). Warning, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteDanglingReference = Known(PdfDiagnosticCodes.WriteDanglingReference);

    /// <summary>
    /// A full rewrite of a linearized file wrote a file that is not: its linearization dictionary and hint streams are
    /// objects nothing refers to, left out with the others, and the objects are no longer in the order a reader that
    /// displays the first page before the rest needs. Information, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteLinearizationDropped = Known(PdfDiagnosticCodes.WriteLinearizationDropped);

    /// <summary>
    /// A save invalidated one of the document's signatures, as the caller allowed
    /// (<see cref="Documents.PdfSignaturePolicy.AllowInvalidatingSignatures"/>) (ADR 60). A full rewrite rewrites the bytes the
    /// signature covers: the message names where it stands — the signature field's object, or the catalog's <c>/Perms</c>
    /// entry for one no field holds —, reported once for each signature. An incremental update made a change the signature's
    /// DocMDP permission or field lock forbids, by the classifier of <see cref="Documents.IPdfDocument.ClassifyChanges"/>, and
    /// that the same object did not already break before the update: the message names the signature by its dictionary's
    /// object, the permission and the first change that newly breaks it, by its object and class, never a string of the
    /// file, reported once for each signature and permission; where the field lock check reached its bound
    /// (<see cref="LimitObject"/>), it says that the fields past it were taken as locked, this update's or not. A further
    /// change to an object an earlier update broke the same permission with is not reported again. A conformance loss.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteSignatureInvalidated = Known(PdfDiagnosticCodes.WriteSignatureInvalidated);

    /// <summary>
    /// A save in PDF 2.0, which deprecates every entry of the document information dictionary but <c>/CreationDate</c> and
    /// <c>/ModDate</c> (ISO 32000-2, 14.3.3), carried the others that have an XMP equivalent — <c>/Title</c>,
    /// <c>/Author</c>, <c>/Subject</c>, <c>/Keywords</c>, <c>/Creator</c>, <c>/Producer</c>, <c>/Trapped</c> — into the
    /// catalog's XMP metadata, giving the packet those it lacked, and removed them from <c>/Info</c>; a dictionary left with
    /// nothing is not written. The two dates stay, the packet given those it lacked. Custom keys stay. The message names the
    /// entries moved; apart, those that held an empty text, which carries nothing, and those whose value the packet's,
    /// another, superseded — a value the caller changed in the packet, or one the packet held that wins. A document made of
    /// parts written in PDF 2.0 is reported alike (<see cref="Documents.PdfAssemblyOptions.Information"/>), and one whose
    /// metadata keeps a PDF/A-4 claim, which admits no <c>/Info</c> unless the catalog carries <c>/PieceInfo</c>, and then its
    /// <c>/ModDate</c> alone (ISO 19005-4, 6.1.3), reports the entries it left out of the dictionary, the packet holding the
    /// dates. Information, reported once a save for each kind.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteMetadataMovedToXmp = Known(PdfDiagnosticCodes.WriteMetadataMovedToXmp);

    /// <summary>
    /// The XMP metadata holds, for one of the nine entries of the document information dictionary with an equivalent, a
    /// value that differs from the dictionary's — a date naming another moment, a value in a form the library does not
    /// read —: XMP is authoritative (ADR 40), so its value was kept; in 1.7 output, and for a date the dictionary holds in
    /// 2.0, the dictionary was given it. Not reported where the caller changed the entry in one form alone, which the other then follows
    /// (<see cref="WriteMetadataSynchronized"/>), but where the two of the caller's edits disagree — the entry changed, emptied
    /// or removed in the dictionary and changed in the packet —, or where the packet property the caller wrote is in a form
    /// the library does not read. Warning, reported once for each entry.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteMetadataConflict = Known(PdfDiagnosticCodes.WriteMetadataConflict);

    /// <summary>
    /// Metadata a save would have carried from one form to the other stayed where it was, rather than be lost: the packet of
    /// the catalog's <c>/Metadata</c> cannot be added to — it is not well-formed XML, declares a document type, which the
    /// library refuses, is not text in the encoding it announces, or holds no <c>rdf:RDF</c> element with an end tag —, so
    /// <c>/Info</c> keeps its entries; or an entry holds no value of its kind — a title that is no string, a date that is
    /// none —, or text XML cannot hold, and stays where it is; or an incremental update would add a packet that the catalog
    /// must be written again to name, and the trailer's <c>/Root</c> names no catalog object, so neither form is brought in
    /// step. Warning, reported once a save. A guard the packet's decoding reaches is reported beside it, under its own
    /// <c>limit.*</c> code, which names the <see cref="Documents.PdfReaderLimits"/> property that lifts it; one reached by the
    /// file's own packet, which the caller replaced, is reported alone, the caller's packet edited all the same.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteMetadataNotMoved = Known(PdfDiagnosticCodes.WriteMetadataNotMoved);

    /// <summary>
    /// The change set touched one of the document's two forms of metadata — the document information dictionary, or the
    /// metadata stream of the catalog's <c>/Metadata</c> —, or an assembly's options gave either form, which a document made
    /// of parts is written with in place of its base part's (<see cref="Documents.PdfAssemblyOptions.Information"/>,
    /// <see cref="Documents.PdfAssemblyOptions.Metadata"/>), the base part's standing for the file's; and the save brought the
    /// other in step for the nine entries the dictionary has an XMP equivalent for (ADR 40), entry by entry: what the caller
    /// changed in one form — a value other than
    /// the file's, or an entry of <c>/Info</c> the file held taken out — leads the other, which takes the value or loses it;
    /// where they changed an entry in both forms, XMP leads, reported as <see cref="WriteMetadataConflict"/>. An entry no
    /// edit touched, or a property taken out of a packet the caller wrote, is given to the form that lacks it. In 2.0 output,
    /// also the dates the packet was given. The message names each entry and its direction. Information, reported once a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteMetadataSynchronized = Known(PdfDiagnosticCodes.WriteMetadataSynchronized);

    /// <summary>
    /// A save broke a conformance claim the document makes, as the caller asked: a document whose XMP metadata claims
    /// PDF/A-1 (<c>pdfaid:part</c> 1), written with a cross-reference stream, and object streams with it or not, which
    /// ISO 19005-1, built on PDF 1.4, does not admit, and which a save writes for such a document only when
    /// <see cref="Documents.PdfSaveOptions.CrossReference"/> or <see cref="Documents.PdfSaveOptions.ObjectStreams"/> asks for
    /// them; or a document claiming PDF/A-1, 2 or 3, whose files are PDF 1.n, written in PDF 2.0
    /// (<see cref="Documents.PdfSaveOptions.Version"/>), its metadata still making the claim. The message names the claim and
    /// what broke it. A conformance loss, reported once for each cause.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WriteConformanceLost = Known(PdfDiagnosticCodes.WriteConformanceLost);

    /// <summary>
    /// A save wrote a document whose catalog's <c>/Pages</c> names no page tree — no entry, an object the index lost, or a
    /// value that is no dictionary —: the file written has no page, whatever pages the file read holds outside the tree. A
    /// save writes what the reader reads, and does not repair, nor does a conservative repair; one in
    /// <see cref="Repair.PdfRepairMode.Rebuild"/> gathers the pages a file holds under a new root. A warning, reported once a save, full rewrite or incremental update.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode WritePagesLost = Known(PdfDiagnosticCodes.WritePagesLost);

    /// <summary>
    /// A revision's end could not be found (<see cref="Documents.IPdfDocument.GetRevisions"/>): no <c>%%EOF</c> marker follows
    /// its last-written cross-reference section within the bytes read after it — its trailer, or a cross-reference stream's
    /// data, then at most the <c>endstream</c> and <c>endobj</c> keywords, a <c>startxref</c> and its offset, and any amount
    /// of white space and comments —, nor another save's first bytes, which end the revision where they start, unreported; or
    /// something else stands between them; or the tails read before it reached the file's length, which only a chain naming
    /// sections inside another's tail does. The revision's <see cref="Documents.IPdfRevision.End"/>
    /// is null, and whatever rests on it — a signature's coverage — is undecidable rather than guessed. Warning, placed where the
    /// search started, reported once for each revision by the call that completes.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode RevisionEndNotFound = Known(PdfDiagnosticCodes.RevisionEndNotFound);

    /// <summary>
    /// Bytes lie past the newest revision's end (<see cref="Documents.IPdfDocument.GetRevisions"/>): junk after the last
    /// <c>%%EOF</c> and the white space that follows it — NUL padding included, which is the revision's —, or an update the
    /// cross-reference chain does not reach. They belong to no revision,
    /// and a signature that covers the newest revision covers it whole, not the whole file. The message gives how many,
    /// <see cref="Documents.IPdfRevisionHistory.TrailingBytes"/>. Information, placed at the first of them, reported once by the
    /// call that completes.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode RevisionTrailingBytes = Known(PdfDiagnosticCodes.RevisionTrailingBytes);

    /// <summary>
    /// Bytes between two revisions belong to neither (<see cref="Documents.IPdfDocument.GetRevisions"/>): past one revision's
    /// end, before the first byte the next one wrote — the lowest place its own cross-reference sections, or an object their
    /// in-use rows, start at —, something other than white space and comments stands, which starts no section of the history
    /// and which no row of that revision or a later one names: a row from the previous revision's marker up to it, or a few
    /// bytes off it, names it — but where revisions whose ends run out of file order give gaps that overlap, which no valid
    /// file does —, as Word's and PDFMaker's layouts write a stream or an object stream only a later revision's
    /// <c>/XRefStm</c> indexes before an update's own objects. An update the chain skips writes
    /// them: a later save whose <c>/Prev</c> names an older section than the one before it, leaving the update between in no
    /// revision. Each revision's end, and what rests on it, stands; the skipped update's objects are no revision's. The
    /// message counts the bytes from the first of them. Warning, placed there, reported once for each gap by the call that
    /// completes.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode RevisionUnattributedBytes = Known(PdfDiagnosticCodes.RevisionUnattributedBytes);

    /// <summary>
    /// The page tree lists nodes or pages again past what the document's pages can be listed with
    /// (<see cref="Documents.IPdfDocument.Pages"/>): the pages a page or a node listed again adds are bounded by the number of
    /// objects the index holds, which no valid tree reaches, a valid tree listing each page once (ISO 32000-1, 7.7.3.2); a
    /// tree listing nodes again may list 2^63 pages in a few hundred bytes. The pages are listed up to the first that would
    /// pass it, and the rest left out. Warning, with no position, reported once each time the pages are listed.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode PagesRepeatsCut = Known(PdfDiagnosticCodes.PagesRepeatsCut);

    /// <summary>
    /// A page's <c>/Annots</c> is no array, or has an entry that is no dictionary, which <see cref="Documents.IPdfDocument.Annotations"/> leaves out; or an
    /// entry is a stream, whose dictionary is read as the annotation. Or the rich text of an annotation is not well-formed XML, or declares a document type, and is read as none. Warning, with no position,
    /// reported once for each page, and once more for the rich text of a page.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode AnnotationEntryIgnored = Known(PdfDiagnosticCodes.AnnotationEntryIgnored);

    /// <summary>
    /// A file specification an attachment is read from gives related files (<c>/RF</c>, ISO 32000-1, 7.11.4.2): the resource
    /// forks of Mac OS files, which the attachments read as absent (<see cref="Documents.IPdfDocument.Attachments"/>), the
    /// file's data alone being its bytes. Information, with no position, reported once for each file specification.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode AttachmentRelatedFilesIgnored = Known(PdfDiagnosticCodes.AttachmentRelatedFilesIgnored);

    /// <summary>
    /// The <c>/Subtype</c> of an embedded file (ISO 32000-1, 7.11.4.1) is no media type (<see cref="Documents.PdfMediaType"/>): a name of another form,
    /// one followed by parameters among them, or no name. The attachment reads as having none (<see cref="Documents.PdfAttachment.MimeType"/>), the value
    /// staying in the file's dictionary, which a save and a merge write as it is. Warning, with no position, reported once for each embedded file.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode AttachmentMediaTypeIgnored = Known(PdfDiagnosticCodes.AttachmentMediaTypeIgnored);

    /// <summary>
    /// The embedded files' name tree (<c>/Names /EmbeddedFiles</c>) holds entries the attachments leave out: a key met again,
    /// whose later values a search through the tree never finds, a pair whose key is no string, or a node met again or that is
    /// no dictionary. The files they name are not listed (<see cref="Documents.IPdfDocument.Attachments"/>) nor carried by a
    /// merge, and a change to the tree writes them no more. Warning, with no position, reported once for each document.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode AttachmentTreeEntriesIgnored = Known(PdfDiagnosticCodes.AttachmentTreeEntriesIgnored);

    /// <summary>
    /// A name tree of the catalog's <c>/Names</c> other than the embedded files' — <c>/Dests</c>, <c>/AP</c>,
    /// <c>/JavaScript</c>, <c>/Templates</c>, <c>/Pages</c>, <c>/Renditions</c>, <c>/AlternatePresentations</c>, <c>/IDS</c>,
    /// <c>/URLS</c> — holds entries a reading leaves out: a key met again, whose later values a search through the tree never
    /// finds, a pair whose key is no string, or a node met again or that is no dictionary, the tree's root among them. What they
    /// hold is not read, and a merge carries none of it (<see cref="Documents.IPdfAssembler"/>): a script a key met again
    /// names is one a viewer running every script of the tree would have run. Warning, with no position, reported once for each
    /// document and tree.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode NameTreeEntriesIgnored = Known(PdfDiagnosticCodes.NameTreeEntriesIgnored);

    /// <summary>
    /// The outline holds items its reading leaves out (<see cref="Documents.IPdfDocument.Outline"/>): one met again — a loop, or
    /// an item two others lead to, kept where it is met first —, one that is no dictionary, or one written inside another item
    /// rather than as an object of its own (ISO 32000-1, Table 153). What only such an item leads to is left out with it.
    /// Warning, with no position, its message counting each kind, reported once each time the outline is read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode OutlineItemsIgnored = Known(PdfDiagnosticCodes.OutlineItemsIgnored);

    /// <summary>
    /// What a content waits on gives a visibility expression that is none — an operator other than <c>And</c>, <c>Or</c> and <c>Not</c>, too few operands or, for
    /// <c>Not</c>, too many, an operand that is neither a layer nor an expression, but null or a dictionary, passed over as a layer the document no longer has —, or one that holds itself: the content follows the layers and the policy given
    /// beside it, and is shown where there are none (<see cref="Layers.IPdfLayerCollection"/>). Warning, once for each such content's condition.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayerExpressionIgnored = Known(PdfDiagnosticCodes.LayerExpressionIgnored);

    /// <summary>
    /// A configuration of the layers shows two layers of one radio set, of which a viewer shows one at a time: both are read as shown
    /// (<see cref="Layers.PdfLayerConfiguration.RadioGroups"/>). Warning, once for each such configuration, when what it shows is asked for.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayerRadioGroupConflict = Known(PdfDiagnosticCodes.LayerRadioGroupConflict);

    /// <summary>
    /// A font program lacks a table its use needs, such as <c>head</c>, <c>hmtx</c> or <c>cmap</c>: what can be done without it is
    /// done. Warning, with no position: a font's offsets count from its own start.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramTableMissing = Known(PdfDiagnosticCodes.FontProgramTableMissing);

    /// <summary>
    /// A font program's directory, one of its tables or a subtable of its <c>cmap</c> ends before what it says it holds, or the
    /// program does, or gives 0 for a number it must have, its units per em or its count of advances: it is read up to there, and what
    /// it lacks reads as 0, a missing glyph or an advance of 0. So is a CFF font whose parts run past its end, overlap or contradict one
    /// another, or the font's count of glyphs. Warning, with no position, its message naming the table.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramTableTruncated = Known(PdfDiagnosticCodes.FontProgramTableTruncated);

    /// <summary>
    /// A table of a font program does not have the checksum the program gives it, as many fonts in use do not: it is read as it is.
    /// Information, with no position, once for each time the program is opened, at the first such table read whole.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramChecksumMismatch = Known(PdfDiagnosticCodes.FontProgramChecksumMismatch);

    /// <summary>
    /// The outline of a glyph cannot be read, or not whole: its data lies outside its table or ends too soon, it is made of a glyph the
    /// font lacks, or its charstring has a fault. The glyph is taken as empty, or without the part that cannot be read. Warning, with no
    /// position, its message naming the first such glyph.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramGlyphMalformed = Known(PdfDiagnosticCodes.FontProgramGlyphMalformed);

    /// <summary>
    /// A composite glyph of a font program is a part of itself, through the glyphs it is made of: it is not followed there. Warning, with
    /// no position, once for each time the program is opened.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramCompositeCycle = Known(PdfDiagnosticCodes.FontProgramCompositeCycle);

    /// <summary>
    /// A font program uses what the library does not read: a variable font, used at its default instance; outlines in a
    /// <c>CFF2</c> table, or bitmaps alone, not drawn; a <c>cmap</c> of a format no font in use has; or, on a runtime without Brotli, a
    /// WOFF 2.0 font, not read at all. Warning, with no position.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramUnsupported = Known(PdfDiagnosticCodes.FontProgramUnsupported);

    /// <summary>
    /// A font says that its license forbids embedding it, or its outlines. A font registry leaves it out: warning; or registers it, as its
    /// options ask: information, which the report of each document that embeds the font has as well, once for the font.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontProgramEmbeddingRestricted = Known(PdfDiagnosticCodes.FontProgramEmbeddingRestricted);

    /// <summary>
    /// A file of a folder of fonts, or a face of a collection, holds no font the library draws, or the file cannot be read, and it is left
    /// out of the registry. A font file registered by its own path is refused by an exception instead. Warning.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontRegistryFileSkipped = Known(PdfDiagnosticCodes.FontRegistryFileSkipped);

    /// <summary>
    /// A face registered has the family, the weight, the width and the slope of one registered before it, which is the one chosen for them:
    /// it draws only the characters no face before it has. Information.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode FontRegistryDuplicateFace = Known(PdfDiagnosticCodes.FontRegistryDuplicateFace);

    /// <summary>
    /// A content stream holds an inline image that does not say how long its data is, or not truthfully, and whose data is encoded, or
    /// in a color space the image does not give: its data was taken to end at the first <c>EI</c> that text follows, as operators
    /// are, or, where none is and for ASCII85 or hexadecimal data, at the first between white space or right after the marker that
    /// ends such data (ISO 32000-1, 8.9.7), which bytes of the data may be. ISO 32000-2 has the
    /// image give its length, <c>/L</c>, for that reason. Warning, with no position, the byte of the decoded content in the message,
    /// reported once each time the content is read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ContentInlineImageEndGuessed = Known(PdfDiagnosticCodes.ContentInlineImageEndGuessed);

    /// <summary>
    /// A content stream gives an operator more than 256 operands, where none takes more than 33: those past them are dropped.
    /// Warning, with no position, the byte of the decoded content in the message, reported once each time the content is read.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ContentOperandsDropped = Known(PdfDiagnosticCodes.ContentOperandsDropped);

    /// <summary>
    /// A text was drawn with characters its font has no glyph for, each drawn as what the font has in its place, a box in most and nothing in some, and still found and copied
    /// as the character asked. The message lists the code points the font lacks with their counts, the first 64 in their order and how many are left out: of a
    /// letter and its accent, drawn as one box, the one it does. Warning, once for each font of the document.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextCodePointNotCovered = Known(PdfDiagnosticCodes.TextCodePointNotCovered);

    /// <summary>
    /// Characters were drawn with a font registered that the style does not ask for, since none it asks for, a standard one included, has them. The message names
    /// the font and lists their code points as <see cref="TextCodePointNotCovered"/> does. Information, once for each such font of the document.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextFallbackUsed = Known(PdfDiagnosticCodes.TextFallbackUsed);

    /// <summary>
    /// A text has a script whose letters join, change or move with their neighbors, or that is read from right to left, and was drawn a
    /// glyph a character in the order it is written: it does not read as it should. The message has the script's code. Warning, once for
    /// each script of the document; a text drawn as glyphs already shaped is not looked at.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextShapingRequired = Known(PdfDiagnosticCodes.TextShapingRequired);

    /// <summary>
    /// What a style asks for was imitated: of the fonts registered, the one nearest to it that has the characters is no bold or no oblique, and
    /// its letters are drawn thicker, or slanted; or, in a page drawn from HTML, it has no small capitals, or lacks a superior or an inferior
    /// character, and those it has are drawn smaller. Information, once for each font and each of the four.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextStyleSynthesized = Known(PdfDiagnosticCodes.TextStyleSynthesized);

    /// <summary>
    /// The tables of layout of a font draw nothing for a text that shows: in a page drawn from HTML, that text is drawn without them, and so without ligatures, kerning or letters that join. Warning, once for each font.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextLayoutTablesIgnored = Known(PdfDiagnosticCodes.TextLayoutTablesIgnored);

    /// <summary>
    /// A document drawn from HTML asks by <c>hyphens: auto</c> for its words to be cut at the end of lines, in a language the hyphenator does not know, or that the document does not say, or with
    /// no hyphenator in the options: these words are cut at their soft hyphens alone. Information, once for each such language; not reported where the options ask for no word to be cut.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextHyphenationUnavailable = Known(PdfDiagnosticCodes.TextHyphenationUnavailable);

    /// <summary>
    /// A document was drawn with one of the 14 standard fonts, which is not embedded: its letters are those of the reader's own font.
    /// Warning in PDF 2.0, which deprecates it, once for each such font; not reported in PDF 1.7.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode TextStandardFontNotEmbedded = Known(PdfDiagnosticCodes.TextStandardFontNotEmbedded);

    /// <summary>
    /// An HTML document has a script, which the engine never runs: a <c>script</c> element but for one that holds data, an attribute of an event such as
    /// <c>onclick</c>, or a <c>javascript:</c> address. What the script would have drawn is missing. Information, once for each element.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode HtmlScriptIgnored = Known(PdfDiagnosticCodes.HtmlScriptIgnored);

    /// <summary>
    /// A resource an HTML document names is not one the renderer may load: no place of <see cref="Html.PdfRenderOptions.Resources"/> allows it, its address hides
    /// where it leads, or the application's own resolver refuses it. The message gives the address, cut where it is long, and the rule. Warning, once for each
    /// place that names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ResourceRefused = Known(PdfDiagnosticCodes.ResourceRefused);

    /// <summary>A resource an HTML document names is in none of the places allowed. Warning, once for each place that names it.</summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ResourceNotFound = Known(PdfDiagnosticCodes.ResourceNotFound);

    /// <summary>
    /// A resource an HTML document names could not be read where it is, or its <c>data:</c> address does not decode. Warning, once for each place that names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ResourceFailed = Known(PdfDiagnosticCodes.ResourceFailed);

    /// <summary>
    /// A resource an HTML document names came as something else than what it is named for, such as a stylesheet whose media type is not <c>text/css</c>: it has no
    /// effect. Warning, once for each place that names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode ResourceTypeMismatch = Known(PdfDiagnosticCodes.ResourceTypeMismatch);

    /// <summary>
    /// A rule or a declaration of a stylesheet or a <c>style</c> attribute does not read as one, its selectors among it, or a <c>style</c>
    /// attribute has a rule; or a selector in <c>:is()</c> or <c>:where()</c> does not, which then alone is dropped. It was dropped
    /// to where CSS resumes, as a browser drops it, and what is around it applies. Information, at the line and the column it starts at.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssSyntaxError = Known(PdfDiagnosticCodes.CssSyntaxError);

    /// <summary>
    /// A stylesheet has an at-rule this version does not apply, such as <c>@container</c> or <c>@scope</c>, or an <c>@property</c> that lacks a descriptor or has one
    /// that is not valid: it is left out, with the rules it has. So is an <c>@counter-style</c> that does not say what it writes numbers with. Warning, at the line
    /// and the column it starts at.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssAtRuleUnsupported = Known(PdfDiagnosticCodes.CssAtRuleUnsupported);

    /// <summary>
    /// A page of an HTML document ends where <c>break-before</c>, <c>break-after</c> or <c>break-inside</c> asks that none does, or leaves fewer lines than
    /// <c>orphans</c> or <c>widows</c> asks for: no other place on the page was left. Information, at the element the page ends before, or in.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutBreakRuleRelaxed = Known(PdfDiagnosticCodes.LayoutBreakRuleRelaxed);

    /// <summary>
    /// An element that is not to be cut is higher than a page: an image, a block of a given height that hides or scrolls what goes out of it, or a line. It is
    /// cut where each page ends. Warning, once, at the element.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutMonolithicOverflow = Known(PdfDiagnosticCodes.LayoutMonolithicOverflow);

    /// <summary>
    /// A selector of a stylesheet asks for what this engine does not support. One of these it reads all the same, and it alone matches nothing: a shadow tree (<c>:host</c>,
    /// <c>::part()</c>, <c>::slotted()</c>), a custom state (<c>:state()</c>), what a control holds or is made of (<c>:valid</c>,
    /// <c>:in-range</c>, <c>::file-selector-button</c>). Any other — a column of a table (<c>||</c>,
    /// <c>:nth-col()</c>), a name it does not know, a <c>:not()</c> with what a
    /// control holds anywhere in it, or selectors, or rules, within each other deeper than it reads — takes with it the whole list it is
    /// in, and so the rule and those nested in it, like one that does not read at all, but in <c>:is()</c> and <c>:where()</c>, where it alone is dropped. Warning.
    /// </summary>
    /// <remarks>
    /// What is on screen alone, such as <c>:hover</c>, <c>:focus</c>, <c>::selection</c>, <c>::backdrop</c> or a <c>::-webkit-</c> pseudo-element, is
    /// supported and matches nothing: it is not reported.
    /// </remarks>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssSelectorUnsupported = Known(PdfDiagnosticCodes.CssSelectorUnsupported);

    /// <summary>
    /// A selector asked for what is in other sections of a document given in sections — <c>:last-child</c> or <c>h1 + p</c> of what is right in the body,
    /// <c>body:has(table)</c> —, each of which is read alone: it was answered as if the section were the whole of the body. Warning.
    /// </summary>
    /// <remarks>An element around what a section has makes its own places known, and a document given whole is answered as a browser does.</remarks>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssStreamedSelectorApproximated = Known(PdfDiagnosticCodes.CssStreamedSelectorApproximated);

    /// <summary>
    /// Matching the selectors of a document and styling its elements took more steps than the guard allows, <see cref="Html.PdfRenderLimits.MaxSelectorMatchingSteps"/>,
    /// which the message names and which says what does not match from there on: some rules do not apply to the elements left, or no <c>@page</c>
    /// rule to the pages left. Warning, once for a document, or for each section of one; once more where it is reached for its pages too.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitSelectorCost = Known(PdfDiagnosticCodes.LimitSelectorCost);

    /// <summary>
    /// The tables of layout of a font asked for more work than the guard allows, <see cref="Html.PdfRenderLimits.MaxShapingStepsPerCharacter"/>, which the message names: texts are drawn without what they give, ligatures, kerning and
    /// letters that join, or with marks that are not placed. Warning, once for each font.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitShapingCost = Known(PdfDiagnosticCodes.LimitShapingCost);

    /// <summary>
    /// A declaration sets a property the engine does not have, and has no effect. Warning, at the declaration.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssPropertyUnsupported = Known(PdfDiagnosticCodes.CssPropertyUnsupported);

    /// <summary>
    /// A declaration gives a property a value it does not take, in CSS or in the engine, and has no effect: what an earlier one says stays. Warning, at the
    /// declaration. Or the text of a document asks for <c>counter(-adcp-group-pages)</c>, which the margins of its pages alone have: it is left out. Warning, once, at
    /// the first element that does.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssValueUnsupported = Known(PdfDiagnosticCodes.CssValueUnsupported);

    /// <summary>
    /// A declaration has a <c>var()</c>, and its property does not take the value once it is replaced, or the custom property has none; or it gives a custom property
    /// that <c>@property</c> registers a value its syntax does not take. The property is inherited, or has its initial value, and not what an earlier declaration
    /// says. Information, at the declaration.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssInvalidAtComputedValueTime = Known(PdfDiagnosticCodes.CssInvalidAtComputedValueTime);

    /// <summary>
    /// A custom property depends on itself: it names itself, or others that do, or is registered as a length in a unit of the font it gives the size of. It has no
    /// value, or its inherited or initial one where it is registered with a type. Warning, at the declaration of each that is in the circle.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode CssCustomPropertyCycle = Known(PdfDiagnosticCodes.CssCustomPropertyCycle);

    /// <summary>
    /// The <c>@page</c> rules ask for a page that cannot be, and it is another, which the message says. One whose margins, border, padding or size leave its content no
    /// room, or more than a page may have, keeps its sheet, with no border nor padding and the margins of the options, or none where these leave no room
    /// either; one whose <c>size</c> is under the 3 points a PDF may have has the sheet and the margins of the options; one over the 14,400 it may have is cut to that.
    /// Warning, at the strongest rule that says something of the sizes of the page, once for each of these and for the pages that have the same rules.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutPageAdjusted = Known(PdfDiagnosticCodes.LayoutPageAdjusted);

    /// <summary>
    /// The margins of the pages say how many there are, and that number is wider than the digits it was given room for before it was known
    /// (<c>PdfRenderOptions.ReservedCounterDigits</c>): it is narrowed to fit. Warning, once for each look it has, at the first element that asks for it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutReservedWidthExceeded = Known(PdfDiagnosticCodes.LayoutReservedWidthExceeded);

    /// <summary>
    /// The text says how many pages there are, by <c>counter(pages)</c>, and it is not their number: each time the document was laid out with the number found before,
    /// there were others. It was laid out as often as <c>PdfRenderLimits.MaxLayoutPasses</c> allows, or came back to a number it had had; or the source gave another document the last time; or a section given on its own asked first,
    /// once what is before it was written to an output that cannot be written again. Warning, at each place that says it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutForwardReferenceUnsettled = Known(PdfDiagnosticCodes.LayoutForwardReferenceUnsettled);

    /// <summary>
    /// A document given in sections was laid out more than once, and had not as many of them each time: it is what the source gave last. Warning.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutSourceChanged = Known(PdfDiagnosticCodes.LayoutSourceChanged);

    /// <summary>
    /// In a document given in sections, an element with <c>position: fixed</c> is in a section that comes after pages that were written already: it is on the page its
    /// section starts on and on those after, where a document given whole has it on every page. Warning, at the element.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutFixedElementLate = Known(PdfDiagnosticCodes.LayoutFixedElementLate);

    /// <summary>
    /// An element asks for a layout this version does not have: a flexible box, a grid or columns. What it
    /// has is laid out as blocks, one under the other. Warning, once for each of these, at the first element that asks for it.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LayoutModeUnsupported = Known(PdfDiagnosticCodes.LayoutModeUnsupported);

    /// <summary>
    /// Selectors are within each other, or rules nested in each other, deeper than <see cref="Html.PdfRenderLimits.MaxSelectorDepth"/>: what is deeper is left
    /// out, and the list it is in, and so the rule, but in <c>:is()</c> and <c>:where()</c>, where the selector it is in alone is dropped. Warning.
    /// </summary>
    [KnownValue]
    public static readonly PdfDiagnosticCode LimitSelectorDepth = Known(PdfDiagnosticCodes.LimitSelectorDepth);

    /// <summary>Gets whether the code is one of the <c>limit.*</c> codes, under which a guard reached is reported.</summary>
    internal bool IsLimit => Value.StartsWith("limit.", StringComparison.Ordinal);

    /// <summary>Accepts segments separated by periods, each lowercase letters and digits joined by single hyphens.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        StableCode.IsWellFormed(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat(StableCode.Format);
}
