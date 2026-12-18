using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document does as it opens (the catalog's <c>/OpenAction</c>, ISO 32000-1, 7.7.2 and 12.6): it opens at a
/// <see cref="Destination"/>, or it runs an <see cref="Action"/>.
/// </summary>
/// <remarks>
/// <para>
/// Read from a document (<see cref="IPdfDocument.OpenAction"/>), an action is given as the document holds it, with its type;
/// a go-to action (<c>/S /GoTo</c>) has the destination its <c>/D</c> leads to as well, where that lands on a page of the
/// document. The action is the document's own dictionary, as its reader read it, not a copy: a reference it holds is resolved
/// through the document when read, so it is read while the document is open. Two open actions are equal where their
/// destinations are, their types too, and they hold the same dictionary, the same object.
/// </para>
/// <para>
/// One that opens at a destination alone is immutable, and safe to share. Given to an assembly
/// (<see cref="PdfAssemblyOptions.OpenAction"/>), it opens at a destination of the document written. An action is the first
/// part's, carried as it is, its destination following its page: one read from a document is not one a caller sets.
/// </para>
/// </remarks>
public sealed record PdfOpenAction
{
    /// <summary>Initializes an open action that opens the document at <paramref name="destination"/>.</summary>
    /// <param name="destination">Where the document opens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    public PdfOpenAction(PdfDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Destination = destination;
    }

    /// <summary>Initializes the open action of a document that runs <paramref name="action"/>.</summary>
    /// <param name="action">The action, as the document holds it.</param>
    /// <param name="type">The action's type, its <c>/S</c>; null where it names none.</param>
    /// <param name="destination">Where a go-to action leads, or null.</param>
    internal PdfOpenAction(PdfDictionary action, PdfName? type, PdfDestination? destination)
    {
        Action = action;
        ActionType = type;
        Destination = destination;
    }

    /// <summary>
    /// Gets where the document opens: its destination, or where its go-to action leads; null for an action of another type,
    /// or one whose destination lands on no page of the document.
    /// </summary>
    public PdfDestination? Destination { get; }

    /// <summary>Gets the action the document runs as it opens, as the document holds it; null where it opens at a destination.</summary>
    public PdfDictionary? Action { get; }

    /// <summary>
    /// Gets the type of <see cref="Action"/>, its <c>/S</c>, such as <c>GoTo</c> or <c>JavaScript</c>; null where it names none,
    /// or where the document opens at a destination.
    /// </summary>
    public PdfName? ActionType { get; }
}
