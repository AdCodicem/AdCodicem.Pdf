using AdCodicem.Pdf.Validation;
using AdCodicem.Pdf.Validation.Rules;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The structural profile without <see cref="PageTreePageOrphanedRule"/>, which reads every object the index holds — a rebuilt
/// index's too, since #865 —: for the tests that count what the other rules read, or the order in which the cache lets go of it.
/// </summary>
internal static class WithoutOrphanRule
{
    /// <summary>Gets a validator of the structural profile less the orphan rule.</summary>
    public static PdfValidator Validator { get; } = new(new PdfValidatorOptions
    {
        Profile = ValidationProfileRules.Create(
            "structural-without-orphans",
            ValidationProfile.Structural.Version,
            [.. ValidationProfile.Structural.Rules.Where(rule => rule is not PageTreePageOrphanedRule)]),
    });
}
