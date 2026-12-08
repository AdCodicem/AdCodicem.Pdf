using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Names numbered from a prefix — <c>K0</c>, <c>K1</c>, … — that a test interns by the hundred thousand, taken back out of
/// the names <see cref="PdfName"/> interns for the process's life once the test is done with them (#691).
/// </summary>
/// <remarks>
/// Left in, they stay live, three objects a name, and every full collection after the test walks them. The tests of the
/// <see cref="TimingCollection"/> run last and force thousands: behind a million such names, a walk of the object
/// streams' dependencies that samples memory every sixteen reads took 367 seconds instead of 84, and the unit suite 21
/// minutes in CI instead of 11. Every name of the range is taken out, whoever interned it, so that two tests that share
/// a range, running side by side, leave none of it. Taking a name out changes no answer of the library, where names
/// compare by value, and <see cref="PdfName.Get"/> interns a new one for whoever asks again; the two comparers that
/// hold a round trip to interning (<c>PdfGraphComparer</c>, <c>ObjectSerializerTests</c>) compare names by reference,
/// and could tell a name taken out between a write and its read apart only if the objects they compare held a name of
/// the range, which no committed document's names do and a generated name holds only by drawing such bytes by chance.
/// Until #37 settles what the table keeps, it is reached by reflection, and the test fails loudly once it is gone, when
/// this class goes with it.
/// </remarks>
/// <param name="prefix">What every name of the range starts with.</param>
/// <param name="count">How many names the range holds, numbered from 0.</param>
internal sealed class ForgottenNames(string prefix, int count) : IDisposable
{
    private static readonly ConcurrentDictionary<string, PdfName> Interned =
        typeof(PdfName).GetField("Interned", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as ConcurrentDictionary<string, PdfName>
        ?? throw new InvalidOperationException("PdfName no longer interns its names in a table named Interned: drop ForgottenNames (#37).");

    /// <summary>The name numbered <paramref name="number"/>, without its solidus.</summary>
    /// <param name="number">The name's number, from 0.</param>
    public string Name(int number) => string.Create(CultureInfo.InvariantCulture, $"{prefix}{number}");

    /// <summary>Takes every name of the range out of the interned names.</summary>
    public void Dispose()
    {
        for (var i = 0; i < count; i++)
        {
            _ = Interned.TryRemove(Name(i), out _);
        }
    }
}
