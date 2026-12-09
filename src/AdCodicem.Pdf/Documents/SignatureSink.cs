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
}
