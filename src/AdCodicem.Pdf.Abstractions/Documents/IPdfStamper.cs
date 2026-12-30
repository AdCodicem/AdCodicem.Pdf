using System.ComponentModel;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Puts marks on the pages of an existing document, around what they show already, which it leaves as it is (ADR 74): stamps, headers and
/// footers, the stamps of a case file's pieces, Bates numbers, or what the caller draws.
/// </summary>
/// <remarks>
/// <para>
/// A call records the marks among the document's edits, beside those of its pages, and changes nothing else: the document's save,
/// full or incremental, writes them, and its result's <see cref="PdfSaveResult.Report"/> says what a page left open that had to
/// be closed before a mark could be drawn. A character none of the fonts has is drawn as a box, which the result's
/// <see cref="PdfSaveResult.Diagnostics"/> say (<see cref="PdfDiagnosticCode.TextCodePointNotCovered"/>). A mark follows its page where it is moved. It goes with
/// it where it is removed (<see cref="IPdfPageCollection.RemoveAt"/>), and what it alone brought then leaves the document as when <see cref="Remove"/> takes the mark
/// back; of a mark read from the file, the layers stay listed. A document marked is not copied from, once saved either
/// (<see cref="IPdfPageCollection.Extract"/>, a merge, a split): open the file saved for that.
/// </para>
/// <para>
/// A mark that breaks the PDF/A or PDF/UA claim of the document is refused, or put and the claim taken out, as
/// <see cref="PdfStampOptions.Conformance"/> says. What is judged is the mark: its fonts, its colors, its transparency, the language of its text, and
/// what a page or an image it draws brings, the page by what its own document claims. Not whether the document held to its claim before, nor what a
/// drawing names of the objects the document has.
/// </para>
/// <para>
/// <c>PdfStamper</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton: it holds its options and its fonts, which do not change, and serves any number of threads.
/// </para>
/// </remarks>
public interface IPdfStamper
{
    /// <summary>Gets how this stamper puts marks on documents.</summary>
    PdfStampOptions Options { get; }

    /// <summary>Puts a stamp on the pages it names.</summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="stamp">The stamp.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="stamp"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened, or the stamp's pages name a label or a bookmark the
    /// document lacks, or it draws a page of <paramref name="document"/> itself, or of a document the library's reader did not open.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The stamp's pages name one the document does not have, or it draws one its document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it was given a mark
    /// under the same identifier (<see cref="PdfMark.Id"/>) since the document was opened, or has one in the file and
    /// <see cref="PdfStampOptions.ReplacesMarks"/> is false; or the
    /// document is a revision's view, or is being read or saved. Or the document of a page the stamp draws was marked, whether a save wrote the marks
    /// or not, or is being read; or either was edited meanwhile, from a callback; or that page has layers, and the trailer of <paramref name="document"/> names no catalog to list them; or the page has a size no page has; or the factory of an image gave no stream, or one that does not read and seek.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet; or that of a page the stamp draws is.</exception>
    /// <exception cref="PdfConformanceException">The stamp breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfStampOptions.Conformance"/> refuses it.</exception>
    /// <exception cref="PdfImageException">An image the stamp draws is of no format the library takes, or its headers are damaged.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// A page or an image the stamp draws passes a guard, and would be drawn cut; or <see cref="PdfStampOptions.ReplacesMarks"/> is false, and the pages
    /// name the same streams again and again, more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read; or the document
    /// claims PDF/A, and its marks read its output intents again and again, more than that.
    /// </exception>
    /// <exception cref="PdfWriteException">A value a page the stamp draws brings nests deeper than the document's <see cref="PdfReaderLimits.MaxNestingDepth"/>.</exception>
    /// <exception cref="IOException">The file of an image cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path of an image is a directory, or a file the caller may not read.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed, or that of a page the stamp draws.</exception>
    /// <remarks>Where it throws, no page was marked.</remarks>
    void Stamp(IPdfDocument document, PdfStamp stamp);

    /// <summary>Puts a header, a footer or both on the pages they name.</summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="headerFooter">The header and the footer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="headerFooter"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened, or the pages name a label or a bookmark the
    /// document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it was given a mark
    /// under the same identifier (<see cref="PdfMark.Id"/>) since the document was opened, or has one in the file and
    /// <see cref="PdfStampOptions.ReplacesMarks"/> is false; or the document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// <see cref="PdfStampOptions.ReplacesMarks"/> is false, and the pages name the same streams again and again, more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read; or the document claims PDF/A, and its
    /// marks read its output intents again and again, more than that.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">The mark breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfStampOptions.Conformance"/> refuses it.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    /// <remarks>Where it throws, no page was marked.</remarks>
    void Stamp(IPdfDocument document, PdfHeaderFooter headerFooter);

    /// <summary>
    /// Stamps the pieces of a case file, each with its number: a document that is one piece, or a volume whose pages are several. Separator pages are inserted at once,
    /// where the stamp has any; the marks are written by the save.
    /// </summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="exhibit">The stamp.</param>
    /// <param name="pieces">The pieces the document holds, in any order. Pages of none are left as they are.</param>
    /// <returns>Where each piece now is, in the order they were given: separator pages move the pages after them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/>, <paramref name="exhibit"/> or <paramref name="pieces"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or <paramref name="pieces"/> holds null; or two pieces share a page, or one has none; or a piece's pages name a
    /// label or a bookmark the document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A piece's pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, or separators cannot be inserted in the document's page tree or its page labels (<see cref="IPdfPageCollection.InsertBlank"/>),
    /// which a repair of the document mends (<c>IPdfRepairer</c>); or a page of a piece was given a mark
    /// under the same identifier (<see cref="PdfMark.Id"/>) since the document was opened, or has one in the file and <see cref="PdfStampOptions.ReplacesMarks"/> is false;
    /// or the document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Separators need new objects, and <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> stopped the search for the numbers the
    /// file names, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says; or the pages name the same streams again and again, more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read for the marks they have; or the document claims PDF/A, and its
    /// marks read its output intents again and again, more than that.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">The stamp breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfStampOptions.Conformance"/> refuses it.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    /// <remarks>
    /// <para>
    /// Where it throws, no page was marked nor inserted. A page has the place in its piece it had at the call, wherever it is moved since. Bookmarks and links go to the pages they
    /// went to. Where the document has page labels, a separator's goes on from that of the page before it, the first page's having none, and every other page keeps its own.
    /// </para>
    /// <para>
    /// Stamping again a file stamped under the same identifier updates it. The pieces' pages have the new stamp in place of the old one, also those on which the new one says nothing.
    /// A separator an earlier stamping left before a piece's first page says what the new stamp has it say, rather than having another inserted; it is no page of the piece, even
    /// where the piece's pages name it. One the pieces' pages name elsewhere, as where
    /// a piece now starts at another page, is cleared of what it said, and stays as a blank page that no piece counts. A stamp without separators leaves the one before a piece as it is, for
    /// the caller to remove.
    /// </para>
    /// <para>
    /// A separator is an artifact whole, as every mark is: it breaks no claim to PDF/A or PDF/UA, and assistive technology says nothing of the page.
    /// </para>
    /// </remarks>
    IReadOnlyList<PdfStampedPiece> Stamp(IPdfDocument document, PdfExhibitStamp exhibit, IReadOnlyList<PdfPiece> pieces);

    /// <summary>Draws on a page whatever the caller draws, over what it shows already or under it.</summary>
    /// <remarks>
    /// <para>
    /// <b>The save draws, not this call.</b> <paramref name="draw"/> is kept, and run by each save of the document, as it comes to the page,
    /// once in each. So what it throws ends the save, and is thrown by it; a second save runs it again, and is as long; and what it
    /// uses must still be open, and say the same, then. It draws on the canvas and nothing else: the document cannot be changed or saved from it.
    /// </para>
    /// <para>
    /// Coordinates are in points on paper, from the bottom left corner of the visible page as its reader sees it: a page's <c>/Rotate</c>,
    /// its <c>/UserUnit</c> and the corner its boxes start from are undone. The canvas starts with a graphics state of its own,
    /// whatever the page set, and draws the forms and the images that are objects of the document. What is drawn past the visible page is not shown.
    /// </para>
    /// <para>
    /// What is drawn is an artifact, which assistive technology passes over: on a tagged document, the save's report says so
    /// (<see cref="PdfOperationCode.StampDrawingNotTagged"/>).
    /// </para>
    /// <para>
    /// In a document that claims PDF/A or PDF/UA, each thing is judged as it is drawn, by <see cref="PdfStampOptions.Conformance"/>. Where it
    /// refuses, the call on the canvas that breaks the claim throws <see cref="PdfConformanceException"/>, and the save ends with it, whether
    /// <paramref name="draw"/> catches it or not: a save to a path leaves no file, one to a stream may have written to it. Where it takes the claim out, the same
    /// save does, and its report says so; but this call does, whatever is drawn, where the save could not: where the metadata does not parse, and goes
    /// whole, or is no object of its own.
    /// </para>
    /// <para>
    /// It has no identifier: once saved, it is neither found nor removed, and stays as it was drawn on a page stamped again. Give the drawing to a
    /// stamp (<see cref="PdfStampDrawing"/>) to change it later.
    /// </para>
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="page">The page drawn on.</param>
    /// <param name="draw">Draws on it, and leaves no graphics state, text object or marked content open; an <c>async</c> lambda does not compile.</param>
    /// <param name="depth">
    /// Whether it is drawn over what the page shows, the default, or under it. Over a page whose content is damaged, it is drawn under it, as a
    /// mark is (<see cref="PdfOperationCode.MarkPlacedUnder"/>).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="draw"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The document has no such page, or <paramref name="depth"/> is no value of its type.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the
    /// document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The document claims PDF/A, and its marks read its output intents again and again, more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    /// <example>
    /// <code>
    /// stamper.Draw(document, (PdfPageIndex)0, canvas =&gt; canvas.DrawText("Received", 40, 40, PdfTextStyle.Default));
    /// </code>
    /// </example>
    void Draw(IPdfDocument document, PdfPageIndex page, Action<IPdfCanvas> draw, PdfMarkDepth depth = PdfMarkDepth.Over);

    /// <summary>Refuses, as the caller compiles, a drawing that awaits: the page is drawn when the call returns.</summary>
    /// <remarks>
    /// Without it an <c>async</c> lambda would be an <see cref="Action{T}"/>, whose drawing past its first <c>await</c> is lost. The compiler
    /// chooses it too for a lambda that does nothing but throw, which a method says instead.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="page">The page.</param>
    /// <param name="draw">The drawing.</param>
    /// <param name="depth">Whether it is drawn over or under.</param>
    /// <exception cref="NotSupportedException">Always, where a caller reaches it all the same.</exception>
    [Obsolete("A page is drawn at once: await the data before the call, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    void Draw(IPdfDocument document, PdfPageIndex page, Func<IPdfCanvas, Task> draw, PdfMarkDepth depth = PdfMarkDepth.Over) =>
        throw new NotSupportedException("A page is drawn at once: await the data before the call, then draw.");

    /// <summary>
    /// Puts a Bates number on each of the pages a numbering names, one after the other from <paramref name="first"/>, in the document's order.
    /// A set of documents is numbered one call each, the <see cref="PdfBatesRange.Next"/> of one the first of the following.
    /// </summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="numbering">How the numbers are written, where they stand and which pages have one.</param>
    /// <param name="first">The first page's number; <see cref="PdfBatesNumber.First"/> to start a set.</param>
    /// <returns>The numbers given, and the one that follows them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="numbering"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened, or the pages name a label or a bookmark the
    /// document lacks; or <paramref name="first"/> is its type's default, which is no number.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it was given a mark
    /// under the same identifier (<see cref="PdfMark.Id"/>) since the document was opened, or has one in the file and
    /// <see cref="PdfStampOptions.ReplacesMarks"/> is false; or the numbers are mirrored in the page labels
    /// (<see cref="PdfBatesPageLabels.Mirror"/>), and the document has no catalog of its own to hold them, or no number left for a new object; or the
    /// document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="OverflowException">
    /// A number needs more digits than the numbering writes, which it refuses (<see cref="PdfBatesOverflow.Refuse"/>); or no number is left
    /// after the last page's, <see cref="PdfBatesNumber"/> going no further than 9,223,372,036,854,775,807.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The labels need a new object, and <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> stopped the search for the numbers the
    /// file names, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says; or <see cref="PdfStampOptions.ReplacesMarks"/> is false, and the pages name
    /// the same streams again and again, more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read; or the document
    /// claims PDF/A, and its marks read its output intents again and again, more than that.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">The numbers break the PDF/A or PDF/UA claim of the document, and <see cref="PdfStampOptions.Conformance"/> refuses it.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    /// <remarks>
    /// Where it throws, no page was marked and no label changed. A number is its page's from the call on: it follows the page where it is
    /// moved, and a page removed leaves its number unused. A page inserted after the call has none, though a blank
    /// page's label, which goes on from the page before it, may read as one where the numbers are mirrored: insert pages first. A page the document's tree lists twice is one page, and has one number.
    /// </remarks>
    PdfBatesRange Number(IPdfDocument document, PdfBatesNumbering numbering, PdfBatesNumber first);

    /// <summary>Finds the marks the library put on a document's pages. Marks not saved yet are among them; marks removed are not.</summary>
    /// <remarks>
    /// A mark is found by what the library left in the file saved, whichever process saved it, and stays so on a page copied into another
    /// document. It is not where another program changed the page's content since, which the save of a mark put on that page reports
    /// (<see cref="PdfOperationCode.ForeignMark"/>); nor are the marks other programs put, nor what a caller drew, which nothing names.
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <returns>The marks, in the order the pages show them; empty where there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The pages name the same streams again and again, more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    IReadOnlyList<PdfPlacedMark> Find(IPdfDocument document);

    /// <summary>
    /// Removes a mark the library put from every page that has it, saved or not. A page left with no mark, and nothing a caller drew, has the content and the
    /// resources it had before the first; one whose geometry changed keeps that change.
    /// </summary>
    /// <remarks>
    /// A file saved by an incremental update still holds what was removed, in the revisions before: a full rewrite leaves it out. No other
    /// program's mark is removed, nor one that <see cref="Find"/> does not give. The layers of a page of another document a stamp drew leave
    /// the document's with the last mark that brought them, but for one that a page uses otherwise; where a limit keeps the pages from being looked through, all stay.
    /// The page labels Bates numbers were mirrored in (<see cref="PdfBatesPageLabels.Mirror"/>) stay:
    /// nothing in the file says that they came from the numbers, nor what they took the place of. A PDF/A or PDF/UA claim the mark had taken out does not come back.
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="mark">What the mark is known by.</param>
    /// <returns>How many pages had it: 0 where none did, and nothing changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened.</exception>
    /// <exception cref="InvalidOperationException">The document is a revision's view, or is being read or saved.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The pages name the same streams again and again, more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    int Remove(IPdfDocument document, PdfMarkId mark);
}
