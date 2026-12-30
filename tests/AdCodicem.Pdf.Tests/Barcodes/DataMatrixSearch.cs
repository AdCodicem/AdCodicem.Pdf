namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The smallest symbol any encoder could write a content in, by trying every way there is for each size of symbol.</summary>
internal static class DataMatrixSearch
{
    private const string Capitals = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    private enum Mode
    {
        Ascii,
        C40,
        Text,
        X12,
        Edifact,
    }

    /// <summary>Gives how many codewords of data the smallest symbol that holds a content has, after some that say what it is.</summary>
    public static int Smallest(byte[] content, IEnumerable<int> sizes, int before = 0) => sizes.First(data => Fits(content, data, before));

    private static bool Fits(byte[] content, int data, int before)
    {
        var seen = new HashSet<(int Place, Mode Mode, int Phase, int Used)>();
        var next = new Stack<(int Place, Mode Mode, int Phase, int Used)>([(0, Mode.Ascii, 0, before)]);

        while (next.TryPop(out var state))
        {
            if (state.Used > data || !seen.Add(state))
            {
                continue;
            }

            var (place, mode, phase, used) = state;
            var room = data - used;
            var ended = place == content.Length;

            // Nothing is left, in ASCII, or with nothing left to read, or with two values of C40 or Text that a shift completes.
            if (ended && (mode == Mode.Ascii || (room == 0 && (phase == 0 || (phase == 2 && mode is Mode.C40 or Mode.Text)))))
            {
                return true;
            }

            switch (mode)
            {
                case Mode.Ascii:
                    next.Push((place + 1, mode, 0, used + (content[place] < 128 ? 1 : 2)));

                    if (place + 1 < content.Length && char.IsAsciiDigit((char)content[place]) && char.IsAsciiDigit((char)content[place + 1]))
                    {
                        next.Push((place + 2, mode, 0, used + 1));
                    }

                    foreach (var other in Enum.GetValues<Mode>().Where(other => other != Mode.Ascii))
                    {
                        next.Push((place, other, 0, used + 1));
                    }

                    for (var length = 1; place + length <= content.Length; length++)
                    {
                        next.Push((place + length, mode, 0, used + 1 + (length < 250 ? 1 : 2) + length));

                        if (place + length == content.Length && used + 2 + length == data)
                        {
                            next.Push((place + length, mode, 0, data));
                        }
                    }

                    break;
                case Mode.Edifact:
                    // The last two codewords of a symbol are in ASCII, whatever they are.
                    if (phase == 0 && room <= 2)
                    {
                        next.Push((place, Mode.Ascii, 0, used));
                        break;
                    }

                    next.Push((place, Mode.Ascii, 0, used + (phase == 3 ? 0 : 1)));

                    if (!ended && content[place] is >= 32 and < 95)
                    {
                        next.Push((place + 1, mode, (phase + 1) % 4, used + (phase == 3 ? 0 : 1)));
                    }

                    break;
                default:
                    if (phase == 0)
                    {
                        next.Push((place, Mode.Ascii, 0, room == 1 && !ended ? used : used + 1));
                    }

                    if (!ended && Values(mode, content[place]) is > 0 and var values && !(phase == 0 && room == 1))
                    {
                        next.Push((place + 1, mode, (phase + values) % 3, used + (2 * (Groups(phase + values) - Groups(phase)))));
                    }

                    break;
            }
        }

        return false;

        static int Groups(int values) => (values + 2) / 3;
    }

    private static int Values(Mode mode, byte character)
    {
        var one = mode switch
        {
            Mode.C40 => Capitals,
            Mode.Text => Capitals.ToLowerInvariant(),
            _ => Capitals + "\r*>",
        };
        return one.Contains((char)character, StringComparison.Ordinal) ? 1
            : mode == Mode.X12 ? 0
            : character < 128 ? 2
            : 2 + Values(mode, (byte)(character - 128));
    }
}
