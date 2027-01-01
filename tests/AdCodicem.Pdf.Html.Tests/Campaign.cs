using FsCheck;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>
/// How much the suite explores: fixed and small on a commit, set by the environment in the nightly campaign, as the core's suite is
/// (<c>ADCODICEM_PROPERTY_TESTS</c>, <c>ADCODICEM_PROPERTY_SEED</c>, <c>ADCODICEM_FUZZ_ITERATIONS</c>). A failure replays from what it prints.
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

    /// <summary>Gets how many mutants of a seed are tried.</summary>
    internal static int Mutations => (int)Number("ADCODICEM_FUZZ_ITERATIONS", 60);

    private static ulong Number(string variable, ulong otherwise) =>
        ulong.TryParse(Environment.GetEnvironmentVariable(variable), out var value) && value > 0 ? value : otherwise;
}
