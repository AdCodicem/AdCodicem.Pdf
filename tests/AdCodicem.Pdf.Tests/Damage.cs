using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>Damage done to a sound file, in place, for the repair's tests.</summary>
internal static class Damage
{
    /// <summary>The file with the offset its last <c>startxref</c> gives written as zeros: no section is found there.</summary>
    public static byte[] StartXRefWrong(byte[] bytes)
    {
        var damaged = (byte[])bytes.Clone();
        var keyword = Encoding.ASCII.GetBytes("startxref");
        var at = damaged.AsSpan().LastIndexOf(keyword) + keyword.Length;

        while (damaged[at] is (byte)'\r' or (byte)'\n' or (byte)' ')
        {
            at++;
        }

        for (; damaged[at] is >= (byte)'0' and <= (byte)'9'; at++)
        {
            damaged[at] = (byte)'0';
        }

        return damaged;
    }

    /// <summary>
    /// The file with the <c>/Kids</c> array of object <paramref name="node"/> written blank between its brackets: every kid
    /// it listed is out of the tree, and nothing moves.
    /// </summary>
    public static byte[] KidsBlanked(byte[] bytes, int node)
    {
        var damaged = (byte[])bytes.Clone();
        var start = damaged.AsSpan().IndexOf(Encoding.ASCII.GetBytes(FormattableString.Invariant($"\n{node} 0 obj")));
        var open = start + damaged.AsSpan(start).IndexOf("/Kids ["u8) + "/Kids ["u8.Length;
        var close = open + damaged.AsSpan(open).IndexOf((byte)']');
        damaged.AsSpan(open, close - open).Fill((byte)' ');
        return damaged;
    }

    /// <summary>
    /// The file with the catalog's <c>/Pages</c> naming, in as many digits, an object it lacks: the root of the page tree is
    /// lost.
    /// </summary>
    public static byte[] PagesNamingNothing(byte[] bytes)
    {
        var damaged = (byte[])bytes.Clone();
        var at = damaged.AsSpan().IndexOf("/Pages "u8) + "/Pages "u8.Length;
        damaged[at] = (byte)'9';
        return damaged;
    }
}
