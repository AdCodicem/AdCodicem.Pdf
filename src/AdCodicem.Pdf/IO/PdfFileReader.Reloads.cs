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

    /// <summary>What was parsed so far, the data of streams aside.</summary>
    private long _parsedLength;

    /// <summary>Gets how much data was parsed to load objects that had been loaded before, since counting began.</summary>
    internal long ReparsedLength { get; private set; }

    /// <summary>Gets how much the object streams decoded again held, since counting began.</summary>
    internal long RedecodedLength { get; private set; }

    /// <summary>Starts to count, every object taken for one not loaded yet; what was counted before stays counted.</summary>
    internal void CountReloads()
    {
        _loadedOnce = new Dictionary<int, ulong>(SeededComparer.Instance);
        _decodedOnce = new Dictionary<int, ulong>(SeededComparer.Instance);
    }

    private void CountLoad(int number, long parsedBefore)
    {
        if (_loadedOnce is { } loaded && !IsFirst(loaded, number))
        {
            ReparsedLength += _parsedLength - parsedBefore;
        }
    }

    private void CountObjectStream(int number, int length)
    {
        if (_decodedOnce is { } decoded && !IsFirst(decoded, number))
        {
            RedecodedLength += length;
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
