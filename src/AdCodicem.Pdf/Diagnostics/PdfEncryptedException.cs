namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when a document is encrypted and cannot be opened with the credentials supplied.</summary>
public sealed class PdfEncryptedException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    public PdfEncryptedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance whose cause is <paramref name="innerException"/>.</summary>
    /// <remarks>
    /// For a failure that has a cause of its own to carry, such as a key source that declines or a platform primitive that is
    /// missing (M16). A limit reached has none, which is why <see cref="PdfLimitExceededException"/> takes no inner exception
    /// (#191).
    /// </remarks>
    public PdfEncryptedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
