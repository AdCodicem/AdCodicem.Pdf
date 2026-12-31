using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// What loading the same objects again takes: a caller that reads objects as often as the file repeats them — the search for
/// the resources pages use — weighs it. What an object takes the first time follows the file, and is not counted.
/// </summary>
internal sealed partial class PdfFileReader
{
    /// <summary>The objects loaded, and the object streams decoded, since counting began: a bit each, sixty-four to an entry.</summary>
    private Dictionary<int, ulong>? _loadedOnce;

    private Dictionary<int, ulong>? _decodedOnce;

    /// <summary>What reading a byte into objects takes, in bytes decoded, about: it makes objects of them.</summary>
    internal const int ParsingCost = 8;

    /// <summary>What loading objects took so far, first loads included.</summary>
    private long _loadingCost;

    /// <summary>What decoding object streams took so far, as <see cref="ReloadingCost"/> counts it, first decodings included.</summary>
    private long _decodingCost;

    /// <summary>Gets what loading objects took so far, first loads included, counted as <see cref="ReloadingCost"/> is, whether that is counted or not.</summary>
    internal long LoadingCost => _loadingCost + _decodingCost;

    /// <summary>
    /// Gets what loading again objects loaded before took, since counting began: what every filter of the object streams
    /// decoded again took and gave, the data of a stream, whose end may be searched for, and <see cref="ParsingCost"/> for each
    /// byte parsed.
    /// </summary>
    internal long ReloadingCost { get; private set; }

    /// <summary>Gets a value indicating whether what is loaded again is counted.</summary>
    internal bool CountsReloads => _loadedOnce is not null;

    /// <summary>Gets how many entries the tables of what was loaded and decoded hold, each of sixty-four numbers in a row.</summary>
    internal int ReloadTables => (_loadedOnce?.Count ?? 0) + (_decodedOnce?.Count ?? 0);

    /// <summary>
    /// Starts to count, every object taken for one not loaded yet, or, with <paramref name="counting"/> false, ends, and lets go
    /// of what counting holds; what was counted before stays counted.
    /// </summary>
    internal void CountReloads(bool counting = true)
    {
        _loadedOnce = counting ? new Dictionary<int, ulong>(SeededComparer.Instance) : null;
        _decodedOnce = counting ? new Dictionary<int, ulong>(SeededComparer.Instance) : null;
    }

    private void CountParsed(long parsed, long dataLength) => _loadingCost += (ParsingCost * parsed) + dataLength;

    private void CountLoad(int number, long costBefore)
    {
        if (_loadedOnce is { } loaded && !IsFirst(loaded, number))
        {
            ReloadingCost += _loadingCost - costBefore;
        }
    }

    private void CountObjectStream(int number, long length)
    {
        _decodingCost += length;

        if (_decodedOnce is { } decoded && !IsFirst(decoded, number))
        {
            ReloadingCost += length;
        }
    }

    private static bool IsFirst(Dictionary<int, ulong> seen, int number)
    {
        ref var bits = ref CollectionsMarshal.GetValueRefOrAddDefault(seen, number >> 6, out _);
        var bit = 1UL << (number & 63);
        var first = (bits & bit) == 0;
        bits |= bit;
        return first;
    }
}
