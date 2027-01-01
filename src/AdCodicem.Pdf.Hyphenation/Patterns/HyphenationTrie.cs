using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.Hyphenation.Patterns;

/// <summary>
/// The patterns and the exceptions of a language, and Liang's algorithm over them: each pattern a word holds raises the level of the places between its letters,
/// and the word is cut where the level ends odd. An exception answers for its word alone, in place of every pattern.
/// </summary>
/// <remarks>
/// <para>
/// A node is a number. Nodes are numbered level by level, so the children of a node are those from <c>children[node]</c> up to <c>children[node + 1]</c>, in
/// the order of their letters, and no node names another: eight bytes each.
/// </para>
/// <para>Immutable: one trie serves any number of threads.</para>
/// </remarks>
internal sealed class HyphenationTrie
{
    /// <summary>What is added to the first byte of a sequence of levels that is an exception's: no place is so far in a pattern (<see cref="TeXPatternReader.MaxLetters"/>).</summary>
    internal const int ExceptionMark = 128;

    /// <summary>The longest word whose buffers are on the stack.</summary>
    private const int OnStack = 128;

    /// <summary>How many children are looked through one by one: with more, the half that has the letter is found first.</summary>
    private const int FewChildren = 8;

    private readonly char[] _letters;
    private readonly int[] _children;
    private readonly ushort[] _sequences;
    private readonly int[] _sequenceStarts;
    private readonly byte[] _sequenceLevels;

    /// <summary>What the patterns have that is neither a letter nor a mark, an apostrophe first: it does not end a word.</summary>
    private readonly string _signs;

    /// <summary>The letters with an accent the patterns have, three characters each: what it is without the accent, the accent, the letter. In order.</summary>
    private readonly string _compositions;

    internal HyphenationTrie(char[] letters, int[] children, ushort[] sequences, int[] sequenceStarts, byte[] sequenceLevels, string signs, string compositions)
    {
        _letters = letters;
        _children = children;
        _sequences = sequences;
        _sequenceStarts = sequenceStarts;
        _sequenceLevels = sequenceLevels;
        _signs = signs;
        _compositions = compositions;
    }

    /// <summary>Gets how many nodes the trie has.</summary>
    internal int NodeCount => _letters.Length;

    /// <summary>Tells whether a character is a letter, or a mark on one.</summary>
    internal static bool IsLetter(char character) => char.IsLetter(character) || IsMark(character);

    /// <summary>Finds where the words of a text may be cut.</summary>
    /// <param name="text">A word, or several with what separates them.</param>
    /// <param name="minimumBefore">The fewest letters before a cut.</param>
    /// <param name="minimumAfter">The fewest letters after a cut.</param>
    /// <param name="positions">Where the places go, as long as <paramref name="text"/>.</param>
    /// <returns>How many places there are.</returns>
    public int Hyphenate(ReadOnlySpan<char> text, int minimumBefore, int minimumAfter, Span<int> positions)
    {
        var count = 0;
        var start = 0;

        while (start < text.Length)
        {
            if (!IsLetter(text[start]))
            {
                start++;
                continue;
            }

            // A sign at the end of a word, a quotation mark maybe, is not of it.
            var end = start + 1;

            for (var i = end; i < text.Length && (IsLetter(text[i]) || IsSign(text[i])); i++)
            {
                if (IsLetter(text[i]))
                {
                    end = i + 1;
                }
            }

            count += HyphenateWord(text[start..end], start, minimumBefore, minimumAfter, positions[count..]);
            start = end;
        }

        return count;
    }

    private int HyphenateWord(ReadOnlySpan<char> word, int offset, int minimumBefore, int minimumAfter, Span<int> positions)
    {
        char[]? rentedLetters = null;
        int[]? rentedSources = null;
        byte[]? rentedLevels = null;
        var size = word.Length + 3;

        var letters = size <= OnStack ? stackalloc char[OnStack] : (rentedLetters = ArrayPool<char>.Shared.Rent(size));
        var sources = size <= OnStack ? stackalloc int[OnStack] : (rentedSources = ArrayPool<int>.Shared.Rent(size));
        var levels = size <= OnStack ? stackalloc byte[OnStack] : (rentedLevels = ArrayPool<byte>.Shared.Rent(size));

        try
        {
            var length = Fold(word, letters, sources);
            levels = levels[..(length + 1)];
            levels.Clear();
            Raise(letters[..length], levels);

            // The letters are between the two periods. A mark left apart is one with the letter before it.
            var count = 0;
            var before = 0;
            var after = 0;

            foreach (var letter in letters[1..(length - 1)])
            {
                after += IsMark(letter) ? 0 : 1;
            }

            for (var i = 1; i < length - 1; i++)
            {
                if (IsMark(letters[i]))
                {
                    continue;
                }

                if ((levels[i] & 1) != 0 && before >= minimumBefore && after >= minimumAfter)
                {
                    positions[count++] = offset + sources[i];
                }

                before++;
                after--;
            }

            return count;
        }
        finally
        {
            if (rentedLetters is not null)
            {
                ArrayPool<char>.Shared.Return(rentedLetters);
                ArrayPool<int>.Shared.Return(rentedSources!);
                ArrayPool<byte>.Shared.Return(rentedLevels!);
            }
        }
    }

    /// <summary>Writes a word as the patterns are: in lowercase, an accent in one character with its letter, between two periods.</summary>
    /// <param name="word">The word.</param>
    /// <param name="letters">Where it goes.</param>
    /// <param name="sources">Where the place of each letter in the word goes.</param>
    /// <returns>How many characters were written.</returns>
    private int Fold(ReadOnlySpan<char> word, Span<char> letters, Span<int> sources)
    {
        letters[0] = '.';
        var count = 1;

        for (var i = 0; i < word.Length; i++)
        {
            var letter = Fold(word[i]);

            if (count > 1 && IsMark(letter) && TryFindComposed(letters[count - 1], letter, out var composed))
            {
                letters[count - 1] = composed;
                continue;
            }

            letters[count] = letter;
            sources[count++] = i;
        }

        letters[count++] = '.';
        return count;
    }

    /// <summary>Raises the levels of the places of a word by every pattern it holds, or sets them by its exception.</summary>
    private void Raise(ReadOnlySpan<char> letters, Span<byte> levels)
    {
        for (var start = 0; start < letters.Length; start++)
        {
            var node = 0;

            // As deep as the longest pattern, which the reader bounds.
            for (var i = start; i < letters.Length && (node = Child(node, letters[i])) != 0; i++)
            {
                var number = _sequences[node];

                if (number == 0)
                {
                    continue;
                }

                var sequence = _sequenceLevels.AsSpan(_sequenceStarts[number].._sequenceStarts[number + 1]);
                var place = start + sequence[0];

                if (sequence[0] >= ExceptionMark)
                {
                    levels.Clear();
                    sequence[1..].CopyTo(levels[(place - ExceptionMark)..]);
                    return;
                }

                for (var k = 1; k < sequence.Length; k++, place++)
                {
                    levels[place] = byte.Max(levels[place], sequence[k]);
                }
            }
        }
    }

    /// <summary>Gives the child of a node by a letter, or 0, the root, which is no child.</summary>
    private int Child(int node, char letter)
    {
        var start = _children[node];
        var end = _children[node + 1];

        while (end - start > FewChildren)
        {
            var middle = (start + end) >>> 1;

            if (_letters[middle] <= letter)
            {
                start = middle;
            }
            else
            {
                end = middle;
            }
        }

        var found = _letters.AsSpan(start..end).IndexOf(letter);
        return found < 0 ? 0 : start + found;
    }

    private bool IsSign(char character) => _signs.Contains(Fold(character));

    /// <summary>Gives a character as the patterns and the words are both read: in lowercase, and every apostrophe a typewritten one.</summary>
    internal static char Fold(char character) => character == '\u2019' ? '\'' : char.ToLowerInvariant(character);

    /// <summary>Tells whether a character is an accent or another mark, written after its letter.</summary>
    internal static bool IsMark(char character) =>
        character >= '\u0300' && char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Puts an accent on a letter, where the patterns have the two in one: elsewhere no pattern would match either way.</summary>
    private bool TryFindComposed(char letter, char mark, out char composed)
    {
        var start = 0;
        var end = _compositions.Length / 3;

        while (start < end)
        {
            var middle = (start + end) >>> 1;
            var order = _compositions.AsSpan(middle * 3, 2).SequenceCompareTo([letter, mark]);

            if (order == 0)
            {
                composed = _compositions[(middle * 3) + 2];
                return true;
            }

            (start, end) = order < 0 ? (middle + 1, end) : (start, middle);
        }

        composed = default;
        return false;
    }

    /// <summary>Puts an accent on a letter, where one character holds the two. It allocates: patterns are read with it, and no word.</summary>
    internal static bool TryCompose(char letter, char mark, out char composed)
    {
        composed = default;

        if (!IsMark(mark) || $"{letter}{mark}".Normalize() is not [var single])
        {
            return false;
        }

        composed = single;
        return true;
    }

    /// <summary>Writes the trie, compressed, for <see cref="Load"/>.</summary>
    public void Save(Stream stream)
    {
        using var compressed = new BrotliStream(stream, new BrotliCompressionOptions { Quality = 11 }, leaveOpen: true);
        using var writer = new BinaryWriter(compressed, Encoding.UTF8);
        writer.Write(_signs);
        writer.Write(_compositions);
        writer.Write(_letters.Length);

        foreach (var letter in _letters)
        {
            writer.Write((ushort)letter);
        }

        // How many children a node has, rather than where they start: smaller once compressed.
        for (var i = 0; i < _letters.Length; i++)
        {
            writer.Write((ushort)(_children[i + 1] - _children[i]));
        }

        foreach (var sequence in _sequences)
        {
            writer.Write(sequence);
        }

        writer.Write(_sequenceStarts.Length);

        foreach (var start in _sequenceStarts)
        {
            writer.Write(start);
        }

        writer.Write(_sequenceLevels.Length);
        writer.Write(_sequenceLevels);
    }

    /// <summary>Reads a trie this library carries.</summary>
    public static HyphenationTrie Load(Stream stream)
    {
        using var compressed = new BrotliStream(stream, CompressionMode.Decompress);
        using var reader = new BinaryReader(compressed, Encoding.UTF8);
        var signs = reader.ReadString();
        var compositions = reader.ReadString();
        var letters = new char[reader.ReadInt32()];

        for (var i = 0; i < letters.Length; i++)
        {
            letters[i] = (char)reader.ReadUInt16();
        }

        var children = new int[letters.Length + 1];
        children[0] = 1;

        for (var i = 0; i < letters.Length; i++)
        {
            children[i + 1] = children[i] + reader.ReadUInt16();
        }

        var sequences = new ushort[letters.Length];

        for (var i = 0; i < sequences.Length; i++)
        {
            sequences[i] = reader.ReadUInt16();
        }

        var starts = new int[reader.ReadInt32()];

        for (var i = 0; i < starts.Length; i++)
        {
            starts[i] = reader.ReadInt32();
        }

        return new HyphenationTrie(letters, children, sequences, starts, reader.ReadBytes(reader.ReadInt32()), signs, compositions);
    }
}
