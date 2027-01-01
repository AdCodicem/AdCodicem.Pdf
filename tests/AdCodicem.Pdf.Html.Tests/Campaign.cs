using FsCheck;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>
/// How much the suite explores: fixed and small on a commit, set by the environment in the nightly campaign, as the core's suite is
/// (<c>ADCODICEM_PROPERTY_TESTS</c>, <c>ADCODICEM_PROPERTY_SEED</c>, <c>ADCODICEM_FUZZ_ITERATIONS</c>, <c>ADCODICEM_FUZZ_ROTATION</c>). A failure replays from what it prints.
/// </summary>
internal static class Campaign
{
    /// <summary>FsCheck's own second half of a seed, which must be odd.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    /// <summary>Gets the settings of a property.</summary>
    internal static Config Properties =>
        Config.QuickThrowOnFailure
            .WithMaxTest((int)Number("ADCODICEM_PROPERTY_TESTS", 500))
            .WithReplay(Number("ADCODICEM_PROPERTY_SEED", 0x5EED_1729UL), Gamma)
            .WithQuietOnSuccess(true);

    /// <summary>Gets the seeds of the mutants tried of each document: others each night, by the number of its run. One alone is tried again with itself as the rotation, and one iteration.</summary>
    internal static IEnumerable<int> Seeds
    {
        get
        {
            var mutants = (int)Number("ADCODICEM_FUZZ_ITERATIONS", 60);
            return Enumerable.Range((int)(Number("ADCODICEM_FUZZ_ROTATION", 0) * (ulong)mutants % 1_000_000_000), mutants);
        }
    }

    private static ulong Number(string variable, ulong otherwise) =>
        ulong.TryParse(Environment.GetEnvironmentVariable(variable), out var value) && value > 0 ? value : otherwise;
}
