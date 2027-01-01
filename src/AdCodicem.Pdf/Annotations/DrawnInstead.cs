using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What pages show in place of the annotations taken out of them.</summary>
/// <param name="Elements">The numbers of the elements of the structure that held some of them, and hold what shows them.</param>
/// <param name="Forms">The forms the pages now draw.</param>
internal sealed record DrawnInstead(HashSet<int> Elements, HashSet<PdfObjectId> Forms);
