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
}
