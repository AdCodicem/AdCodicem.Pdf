namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// Thrown when reading reaches one of the reader's guards and
/// <see cref="Documents.PdfReaderOptions.ThrowOnLimit"/> asks for an exception rather than a warning; or when a render reaches one of its own
/// (<see cref="Html.PdfRenderLimits"/>) and <see cref="Html.PdfRenderOptions.ThrowOnLimit"/> does.
/// </summary>
/// <remarks>
/// The guard is the reader's, not a fault of the file: the document may be valid. Raising the property
/// <see cref="LimitName"/> names on <see cref="Documents.PdfReaderLimits"/> reads it further, but where the message says
/// the thread's stack cut the read first: a thread with a larger stack does then
/// (<see cref="PdfDiagnosticCode.LimitNestingDepth"/>). A limit reached has no cause of its own to carry, which is why it
/// takes no inner exception (#191).
/// </remarks>
public sealed class PdfLimitExceededException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The <c>limit.*</c> code of <see cref="PdfDiagnosticCode"/> the guard reports under.</param>
    /// <param name="limitName">The property of <see cref="Documents.PdfReaderLimits"/> or of <see cref="Html.PdfRenderLimits"/> that sets the guard.</param>
    /// <param name="limit">The value of that property when the guard was reached.</param>
    /// <param name="message">What was reached, and where.</param>
    /// <param name="position">The byte offset the guard was reached at, or -1 when it relates to no position.</param>
    public PdfLimitExceededException(PdfDiagnosticCode code, string limitName, int limit, string message, long position = -1)
        : base(message)
    {
        Code = code;
        LimitName = limitName;
        Limit = limit;
        Position = position;
    }

    /// <summary>Gets the <c>limit.*</c> code of <see cref="PdfDiagnosticCode"/> the guard reports under.</summary>
    public PdfDiagnosticCode Code { get; }

    /// <summary>
    /// Gets the name of the property of <see cref="Documents.PdfReaderLimits"/>, or of <see cref="Html.PdfRenderLimits"/>, that sets the guard, such as
    /// <c>MaxDecodedStreamLength</c>.
    /// </summary>
    public string LimitName { get; }

    /// <summary>Gets the value of that property when the guard was reached.</summary>
    public int Limit { get; }

    /// <summary>
    /// Gets the byte offset the guard was reached at, or -1 when it relates to no position, as the diagnostic the guard
    /// reports under places it (<see cref="PdfDiagnostic.Position"/>): a chain of cross-reference sections cut where it
    /// goes on outside the file is placed at the section that names where.
    /// </summary>
    public long Position { get; }
}
