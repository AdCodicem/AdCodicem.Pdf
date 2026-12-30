using System.Numerics;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The modules of a row or of a column, a bit each, the first the lowest: up to 192, more than the 177 of the largest QR Code.</summary>
internal readonly record struct BitLine(ulong Low, ulong Middle, ulong High)
{
    /// <summary>Gets how many bits are at one.</summary>
    public int Count => BitOperations.PopCount(Low) + BitOperations.PopCount(Middle) + BitOperations.PopCount(High);

    /// <summary>Reads a line from the words of a matrix.</summary>
    public static BitLine Read(ReadOnlySpan<ulong> words) => new(words[0], words.Length > 1 ? words[1] : 0, words.Length > 2 ? words[2] : 0);

    /// <summary>Gives a line whose first bits are at one.</summary>
    public static BitLine Ones(int count) => new(Word(count), Word(count - 64), Word(count - 128));

    /// <summary>Gives a line that repeats twelve bits.</summary>
    public static BitLine Repeat(int twelve)
    {
        // 64 is four more than five times twelve: each word starts four bits further in the twelve.
        const ulong Every = 0x1001001001001001;
        return new((ulong)twelve * Every, (ulong)Turn(twelve, 4) * Every, (ulong)Turn(twelve, 8) * Every);

        static int Turn(int twelve, int by) => (twelve >> by) | ((twelve << (12 - by)) & 0xFFF);
    }

    public static BitLine operator &(BitLine left, BitLine right) => new(left.Low & right.Low, left.Middle & right.Middle, left.High & right.High);

    public static BitLine operator |(BitLine left, BitLine right) => new(left.Low | right.Low, left.Middle | right.Middle, left.High | right.High);

    public static BitLine operator ^(BitLine left, BitLine right) => new(left.Low ^ right.Low, left.Middle ^ right.Middle, left.High ^ right.High);

    public static BitLine operator ~(BitLine line) => new(~line.Low, ~line.Middle, ~line.High);

    /// <summary>Gives the line whose each bit is the one so many places on, 1 to 63, a zero past the end.</summary>
    public static BitLine operator >>(BitLine line, int by) =>
        new((line.Low >> by) | (line.Middle << (64 - by)), (line.Middle >> by) | (line.High << (64 - by)), line.High >> by);

    /// <summary>Gives the line whose each bit is the one so many places before, 1 to 63, a zero before the start.</summary>
    public static BitLine operator <<(BitLine line, int by) =>
        new(line.Low << by, (line.Middle << by) | (line.Low >> (64 - by)), (line.High << by) | (line.Middle >> (64 - by)));

    /// <summary>Writes the line into the words of a matrix.</summary>
    public void Write(Span<ulong> words)
    {
        words[0] = Low;

        if (words.Length > 1)
        {
            words[1] = Middle;
        }

        if (words.Length > 2)
        {
            words[2] = High;
        }
    }

    private static ulong Word(int count) => count <= 0 ? 0 : count >= 64 ? ulong.MaxValue : (1UL << count) - 1;
}
