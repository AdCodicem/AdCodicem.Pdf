using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What takes each signature dictionary <see cref="SignatureFinder.Search"/> finds, as soon as it is found.</summary>
/// <remarks>
/// The dictionary is the one the walk read: a sink keeps what it needs of it and lets it go, so that the walk holds no
/// signature past the moment it is found.
/// </remarks>
internal abstract class SignatureSink
{
    /// <summary>Takes <paramref name="dictionary"/>, found as <paramref name="signature"/> says.</summary>
    public abstract void Take(FoundSignature signature, PdfDictionary dictionary);

    /// <summary>
    /// Takes the <c>/Lock</c> of a field that reaches a signature dictionary already handed, <paramref name="value"/> by
    /// number: a value its kids inherit, or one several fields name.
    /// </summary>
    /// <param name="value">The signature dictionary's identifier.</param>
    /// <param name="fieldLock">The field's <c>/Lock</c>, as written.</param>
    public virtual void TakeLock(PdfObjectId value, PdfObject fieldLock)
    {
    }
}
