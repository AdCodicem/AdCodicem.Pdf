using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Unicode;
using ShapingBuffer = HarfBuzzSharp.Buffer;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Counts the work HarfBuzz does for a text as it goes from one lookup to the next, and has it pass over the others once that is too much.</summary>
/// <remarks>
/// What a table asks for a glyph is known before (<see cref="LayoutWork"/>), and how many glyphs there are is not: a letter may become 16,384 of them, and a text 64 times its own, and be as before when HarfBuzz returns.
/// It says when it starts a lookup, in words, which the binding does not pass on: that is asked of the library here, for a font that could make much of it alone.
/// </remarks>
/// <param name="works">What each lookup asks for a glyph: the more of the two tables' where both have one of its number.</param>
/// <param name="whole">What they all ask for.</param>
internal sealed class LayoutWatch(LookupWork[] works, LookupWork whole)
{
    /// <summary>How HarfBuzz says it starts a lookup, whose number follows.</summary>
    private const string Start = "start lookup ";

    /// <summary>How it says it puts the letters of an Indic syllable in order: it tries lookups on each of its consonants then, which it does not say.</summary>
    private const string Reordering = "start reordering indic initial";

    /// <summary>How many times over each lookup is tried on a consonant then, at most: with what is before it, and with what is after.</summary>
    private const int TriesOfConsonant = 2;

    /// <summary>What it costs to be told one thing, as glyphs compared.</summary>
    private const int ToldAsCompared = 256;

    private Said? _said;
    private ShapingBuffer? _buffer;
    private double _left;

    /// <summary>For each place in the text, how many characters that show nothing are before it.</summary>
    private int[] _ignorable = [];
    private int _length;
    private int _start;

    /// <summary>What HarfBuzz calls with what it is about to do.</summary>
    /// <param name="buffer">The text.</param>
    /// <param name="font">The font.</param>
    /// <param name="message">What it does, in ASCII, ended by a zero.</param>
    /// <param name="data">Nothing.</param>
    /// <returns>Zero to have it not done.</returns>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Said(nint buffer, nint font, nint message, nint data);

    /// <summary>Shapes a text, and counts.</summary>
    /// <param name="font">The font.</param>
    /// <param name="buffer">The text, as HarfBuzz has it.</param>
    /// <param name="text">The text.</param>
    /// <param name="start">Where it starts for HarfBuzz.</param>
    /// <param name="features">The features asked for.</param>
    /// <param name="most">How much may be done.</param>
    /// <returns>Whether it was: what the buffer holds is of no use otherwise.</returns>
    public bool Shape(HarfBuzzSharp.Font font, ShapingBuffer buffer, ReadOnlySpan<char> text, int start, HarfBuzzSharp.Feature[] features, double most)
    {
        (_buffer, _left, _start, _length) = (buffer, most, start, text.Length);
        CountIgnorable(text);
        SetMessageFunction(buffer.Handle, _said ??= Count, 0, 0);

        try
        {
            font.Shape(buffer, features);
        }
        finally
        {
            SetMessageFunction(buffer.Handle, null, 0, 0);
            _buffer = null;
        }

        return _left >= 0;
    }

    /// <summary>Counts what HarfBuzz says it starts, or ends: the length of the text at least, whatever it is, and for a lookup what its table asks for.</summary>
    private int Count(nint buffer, nint font, nint message, nint data)
    {
        _left -= ToldAsCompared + _buffer!.Length;

        if (_left < 0)
        {
            return 0;
        }

        if (Says(message, Reordering))
        {
            _left -= TriesOfConsonant * whole.Over(_buffer.Length);

            return _left >= 0 ? 1 : 0;
        }

        if (!Says(message, Start))
        {
            return 1;
        }

        var lookup = 0;

        for (var i = Start.Length; Marshal.ReadByte(message, i) is >= (byte)'0' and <= (byte)'9' and var digit; i++)
        {
            lookup = (10 * lookup) + digit - '0';
        }

        // One that was not counted before would be of a table read otherwise than HarfBuzz does: nothing more is done.
        _left -= lookup < works.Length ? works[lookup].Over(_buffer.Length, IgnorableGlyphs(_buffer)) : double.PositiveInfinity;

        return _left >= 0 ? 1 : 0;
    }

    private static bool Says(nint message, string start)
    {
        for (var i = 0; i < start.Length; i++)
        {
            if (Marshal.ReadByte(message, i) != start[i])
            {
                return false;
            }
        }

        return true;
    }

    private void CountIgnorable(ReadOnlySpan<char> text)
    {
        if (_ignorable.Length <= text.Length)
        {
            _ignorable = new int[text.Length + 1];
        }

        var count = 0;

        for (var at = 0; at < text.Length;)
        {
            _ignorable[at] = count;
            count += UnicodeText.IsIgnorable(UnicodeText.CodePointAt(text, at, out var length)) ? 1 : 0;
            at += length;

            if (length == 2)
            {
                _ignorable[at - 1] = count;
            }
        }

        _ignorable[text.Length] = count;
    }

    /// <summary>
    /// Counts the glyphs that may come of a character that shows nothing: those of a cluster that has one. A lookup may have put thousands in its place, which are passed over as it is: HarfBuzz
    /// forgets, from one feature of some scripts to the next, that they were substituted.
    /// </summary>
    private int IgnorableGlyphs(ShapingBuffer buffer)
    {
        if (_ignorable[_length] == 0)
        {
            return 0;
        }

        var glyphs = buffer.GetGlyphInfoSpan();
        var count = 0;

        for (var first = 0; first < glyphs.Length;)
        {
            var (next, cluster) = (first + 1, glyphs[first].Cluster);

            while (next < glyphs.Length && glyphs[next].Cluster == cluster)
            {
                next++;
            }

            // Clusters go up or down, as the text is written: it ends where the one after it starts, on either side. A vowel an Indic script puts before its letter is between the two for a while,
            // and what its letter has may be missed: one syllable's.
            var end = next < glyphs.Length && glyphs[next].Cluster > cluster ? glyphs[next].Cluster
                : first > 0 && glyphs[first - 1].Cluster > cluster ? glyphs[first - 1].Cluster
                : (uint)(_start + _length);
            count += _ignorable[(int)end - _start] > _ignorable[(int)cluster - _start] ? next - first : 0;
            first = next;
        }

        return count;
    }

    [DllImport("libHarfBuzzSharp", EntryPoint = "hb_buffer_set_message_func", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories | DllImportSearchPath.AssemblyDirectory)]
    [SuppressMessage("Security", "CA5393:Use of unsafe DllImportSearchPath value", Justification = "It is beside the application, where the package puts it and where the binding has loaded it from.")]
    [SuppressMessage("Interoperability", "SYSLIB1054:Use 'LibraryImportAttribute' instead of 'DllImportAttribute'", Justification = "What it generates is unsafe code, which nothing else here needs; the runtime marshals a delegate as well.")]
    private static extern void SetMessageFunction(nint buffer, Said? function, nint data, nint destroy);
}
