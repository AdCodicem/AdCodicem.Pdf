using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The penalties of the eight masks of a QR Code, counted a module at a time from the code as it is drawn.</summary>
internal static class QrCodePenalties
{
    /// <summary>Gives what each mask would cost the code, the first of them first.</summary>
    public static int[] Of(ModuleMatrix modules)
    {
        var read = QrCodeReader.Read(modules);
        var patterns = QrCodeReader.Patterns(read.Version);
        return [.. Enumerable.Range(0, 8).Select(mask => Penalty(Masked(modules, patterns, read, mask)))];
    }

    private static bool[,] Masked(ModuleMatrix modules, bool?[,] patterns, QrCodeReader read, int mask)
    {
        var size = modules.Rows;
        var masked = new bool[size, size];

        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                masked[row, column] = modules.IsDark(row, column)
                    ^ (QrCodeReader.IsData(patterns, row, column) && QrCodeReader.Changes(read.Mask, row, column) != QrCodeReader.Changes(mask, row, column));
            }
        }

        var said = (read.Level switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 } << 3) | mask;
        var rest = said << 10;

        for (var bit = 14; bit >= 10; bit--)
        {
            rest ^= (rest >> bit & 1) != 0 ? 0b10100110111 << (bit - 10) : 0;
        }

        var format = ((said << 10) | rest) ^ 0b101010000010010;

        foreach (var places in QrCodeReader.FormatPlaces(size))
        {
            foreach (var (index, (row, column)) in places.Index())
            {
                masked[row, column] = (format >> (14 - index) & 1) != 0;
            }
        }

        return masked;
    }

    private static int Penalty(bool[,] code)
    {
        var size = code.GetLength(0);
        var (penalty, dark) = (0, 0);

        for (var line = 0; line < size; line++)
        {
            penalty += Line(place => code[line, place]) + Line(place => code[place, line]);

            for (var place = 0; place < size; place++)
            {
                dark += code[line, place] ? 1 : 0;
                penalty += line > 0 && place > 0 && code[line, place] == code[line - 1, place] && code[line, place] == code[line, place - 1]
                    && code[line, place] == code[line - 1, place - 1] ? 3 : 0;
            }
        }

        return penalty + (Math.Abs((20 * dark) - (10 * size * size)) / (size * size) * 10);

        // Around the code, all is light.
        int Line(Func<int, bool> module)
        {
            var text = string.Concat(Enumerable.Range(-4, size + 8).Select(place => place >= 0 && place < size && module(place) ? '#' : '.'));
            var cost = 0;

            for (var (start, place) = (4, 5); place <= size + 4; place++)
            {
                if (place == size + 4 || text[place] != text[start])
                {
                    cost += place - start >= 5 ? place - start - 2 : 0;
                    start = place;
                }
            }

            for (var place = 4; place + 7 <= size + 4; place++)
            {
                cost += text.AsSpan(place, 7) is "#.###.#" && (text.AsSpan(place - 4, 4) is "...." || text.AsSpan(place + 7, 4) is "....") ? 40 : 0;
            }

            return cost;
        }
    }
}
