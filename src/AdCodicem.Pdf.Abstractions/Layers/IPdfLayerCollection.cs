using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// The layers of a document (optional content, ISO 32000-1, 8.11), in the order the document declares them, and what they show.
/// </summary>
/// <remarks>
/// <para>
/// They are read when first asked for, and again once the document has changed. A document without layers has none, and shows everything.
/// </para>
/// <para>
/// <b>Faults of the file.</b> What names an object the document does not declare as a layer waits on nothing, and is shown. A visibility expression that is not
/// one, or that holds itself, is passed over for the simpler rule beside it, and reported
/// (<see cref="PdfDiagnosticCode.LayerExpressionIgnored"/>) when the condition that has it is read. No member gives a content's condition yet.
/// </para>
/// <para>
/// <b>When they cannot be read.</b> Counting them, going through them and every member throw <see cref="InvalidOperationException"/> while a
/// <c>SaveAsync</c> of the document has not completed, and <see cref="PdfLimitExceededException"/> where reading an object reaches one of the reader's limits and
/// <see cref="Documents.PdfReaderOptions.ThrowOnLimit"/> is set.
/// </para>
/// <para>
/// <b>An encrypted document.</b> Its layers are given with their names as the file holds them, encrypted, which the library cannot decrypt yet, and those its encrypted object
/// streams hold are not read. No member changes them: each that would throws <see cref="PdfEncryptedException"/>.
/// </para>
/// </remarks>
public interface IPdfLayerCollection : IReadOnlyCollection<PdfLayer>
{
    /// <summary>
    /// Gets the configuration viewers open the document with (<c>/D</c>). A document that has none is read as one that shows every layer.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">A <c>SaveAsync</c> of the document has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">Reading an object reached a limit, and the document was opened to throw then.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Default is what ISO 32000 calls this configuration; a Visual Basic caller escapes it as [Default].")]
    PdfLayerConfiguration Default { get; }

    /// <summary>Gets the other configurations of the document (<c>/Configs</c>), in its order; empty in most.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">A <c>SaveAsync</c> of the document has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">Reading an object reached a limit, and the document was opened to throw then.</exception>
    IReadOnlyList<PdfLayerConfiguration> Configurations { get; }

    /// <summary>Tells which layers, and which contents that wait on them, are shown where the document is opened for <paramref name="event"/>.</summary>
    /// <remarks>
    /// <para>
    /// The configuration says first which layers are shown. Then, where it says that the usage of some layers applies to what the document is opened for
    /// (<c>/AS</c>), each is shown or hidden as its <see cref="PdfLayer.Usage"/> says, shown only where all that applies agrees. A layer whose intents the
    /// configuration does not have is shown, whatever else is said, and a content that waits on several layers is shown as if it did not name that one (ISO 32000-1, 8.11.2.3).
    /// </para>
    /// <para>
    /// For the printer as for the export, the answer starts from the configuration, not from what a screen shows at that moment: ISO 32000 has an interactive viewer
    /// print what its user sees, less what the print usages hide, so a layer hidden for the screen alone may be shown here and missing there.
    /// </para>
    /// <para>
    /// How <see cref="PdfLayerContext"/> matches a language and a name is said there.
    /// </para>
    /// <para>
    /// A usage no configuration applies changes nothing, as ISO 32000 has it: some viewers follow what it says of the screen and the printer all the same.
    /// </para>
    /// </remarks>
    /// <param name="event">What the document is opened for.</param>
    /// <param name="configuration">
    /// One of the document's configurations; <see cref="Default"/> where it is left out. Once the document has changed, ask for it again (<see cref="PdfLayerConfiguration"/>).
    /// </param>
    /// <param name="context">Who reads the document and how; nothing is known of it where it is left out.</param>
    /// <returns>What is shown, as the document is now.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="event"/> is not one of <see cref="PdfLayerEvent"/>'s.</exception>
    /// <exception cref="ArgumentException"><paramref name="configuration"/> is another document's.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">A <c>SaveAsync</c> of the document has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">Reading an object reached a limit, and the document was opened to throw then.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "event is the name ISO 32000 gives it, and that of its type; a Visual Basic caller passes it by position.")]
    PdfLayerVisibility VisibilityFor(PdfLayerEvent @event, PdfLayerConfiguration? configuration = null, PdfLayerContext? context = null);

    /// <summary>Adds a layer to the document, after those it has, with nothing in it yet: a mark goes in it by its name (<see cref="Documents.PdfMark.Layer"/>).</summary>
    /// <remarks>
    /// It is added to what viewers open the document with (<see cref="Default"/>), and to their panel where it is listed there. A document that gives its viewers no panel
    /// (<c>/Order</c>), which some of them take as every layer listed, is given one of the layers it has. Where what viewers open the document with considers no layer
    /// (an empty <c>/Intent</c>), and the layer is not to be seen everywhere, it is given an intent of the library's that it then considers: no other layer shows otherwise.
    /// </remarks>
    /// <param name="name">The layer's name.</param>
    /// <param name="options">How it is added; <see cref="PdfLayerOptions.Default"/> where it is left out.</param>
    /// <returns>The layer, as the document now has it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ValueObjectException"><paramref name="name"/> is empty, or has a lone surrogate (<see cref="PdfLayerName"/>).</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is that of a layer the document has; or <paramref name="options"/> hide a layer seen on the screen alone, or on paper alone.
    /// </exception>
    /// <exception cref="PdfConformanceException">The layer would break the PDF/A or PDF/UA claim the document makes.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">The document's trailer names no catalog that could list it, or a <c>SaveAsync</c> of the document has not completed.</exception>
    /// <exception cref="PdfLimitExceededException">Reading an object reached a limit, and the document was opened to throw then.</exception>
    PdfLayer Add(string name, PdfLayerOptions? options = null);

    /// <summary>
    /// Removes <paramref name="layer"/> with all it holds: what waits on it is taken out of the pages, not only hidden, and the document no longer lists it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>What goes.</b> The text, the images and the drawings of the layer, wherever pages draw them; the annotations in it, with their windows and their replies; and what the
    /// logical structure said of them. A content that waits on several layers follows its rule, this one hidden: it goes, stays, or waits on the others. What is around stays where
    /// it was. What only that content drew with, an image or a pattern, and the thumbnail of a page changed go too. A form field stays in the form, hidden (<see cref="Documents.PdfOperationCode.LayerFieldHidden"/>).
    /// An action that shows or hides the layer, that of a link or of a bookmark, sets the others it names, and goes where it names none.
    /// </para>
    /// <para>
    /// <b>What cannot be read stays</b>, and the layer with it, hidden when the document opens, whatever for: <see cref="Documents.PdfOperationCode.LayerContentUnreadable"/> and
    /// <see cref="Documents.PdfOperationCode.LayerInlineImageGuessed"/> say so, on the page. Where a text could not be kept in its place for certain,
    /// <see cref="Documents.PdfOperationCode.LayerTextPlaceGuessed"/> says it. Read the report before relying on a removal.
    /// </para>
    /// <para>
    /// <b>The file.</b> An incremental update keeps what the file held before it: save a full rewrite for what was removed to leave the file. What a program keeps for
    /// itself (<c>/PieceInfo</c>), the attachments and the metadata are not looked at: they may tell what a layer held. Nor are the page templates and the icons of a
    /// button that no appearance draws. A pattern or a font that what is left of the content still names stays, though nothing is painted with it any more. A signature
    /// that certifies the document does not allow the change.
    /// </para>
    /// </remarks>
    /// <param name="layer">A layer of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="layer"/> is another document's, or the document no longer has it.</exception>
    /// <exception cref="InvalidOperationException">The document is read-only, or its trailer names no catalog: repair it first.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// The pages name the same contents again and again, past <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/>; or a limit was reached and
    /// <see cref="Documents.PdfReaderOptions.ThrowOnLimit"/> is set. Nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void Remove(PdfLayer layer);

    /// <summary>
    /// Removes every layer, and leaves the document as it shows opened for <paramref name="event"/>: what <see cref="VisibilityFor"/> says is shown becomes content as any other, and
    /// the rest is taken out, as <see cref="Remove"/> does. Only a layer that something waits on in a page that cannot be read stays, as it says there, in the state it is flattened in.
    /// </summary>
    /// <param name="event">What the document is opened for, in its <see cref="Default"/> configuration.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="event"/> is not one of <see cref="PdfLayerEvent"/>'s.</exception>
    /// <exception cref="InvalidOperationException">The document is read-only, or its trailer names no catalog: repair it first.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">As <see cref="Remove"/> says. Nothing changed.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "event is the name ISO 32000 gives it, and that of its type; a Visual Basic caller passes it by position.")]
    void Flatten(PdfLayerEvent @event);

    /// <summary>
    /// Removes <paramref name="layer"/> as the document shows it opened for <paramref name="event"/>: what it holds becomes content as any other where it is shown, and is taken out
    /// where it is hidden, as <see cref="Remove"/> does. The other layers stay.
    /// </summary>
    /// <param name="layer">A layer of the document.</param>
    /// <param name="event">What the document is opened for, in its <see cref="Default"/> configuration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="layer"/> is another document's, or the document no longer has it.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="event"/> is not one of <see cref="PdfLayerEvent"/>'s.</exception>
    /// <exception cref="InvalidOperationException">The document is read-only, or its trailer names no catalog: repair it first.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">As <see cref="Remove"/> says. Nothing changed.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "event is the name ISO 32000 gives it, and that of its type; a Visual Basic caller passes it by position.")]
    void Flatten(PdfLayer layer, PdfLayerEvent @event);

    /// <summary>
    /// Removes the layers nothing is in: no page names them, for what it draws or for its annotations. <see cref="Documents.PdfOperationCode.LayerUnusedDropped"/> reports each. Nothing
    /// the pages show changes.
    /// </summary>
    /// <remarks>Where a limit cuts the search for what uses them, every layer stays.</remarks>
    /// <exception cref="InvalidOperationException">The document is read-only, or its trailer names no catalog: repair it first.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">As <see cref="Remove"/> says. Nothing changed.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void RemoveUnused();
}
