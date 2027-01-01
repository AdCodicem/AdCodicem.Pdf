using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Hyphenation.Patterns;

/// <summary>Gathers the patterns and the exceptions of a language, and makes the trie of them.</summary>
internal sealed class HyphenationTrieBuilder
{
    /// <summary>The most sequences of levels that differ, which a node names by 16 bits. German has 433, over 36,709 patterns.</summary>
    internal const int MaxSequences = ushort.MaxValue;

    private readonly Dictionary<string, ushort> _patterns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ushort> _exceptions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ushort> _sequences = new(StringComparer.Ordinal);

    /// <summary>Where each sequence starts, and the last ends; the first, for what raises nothing, is empty.</summary>
    private readonly List<int> _sequenceStarts = [0, 0];
    private readonly List<byte> _sequenceLevels = [];

    /// <summary>Gets a value indicating whether what was added last had a sequence more than <see cref="MaxSequences"/> lets a node name: nothing is to be built.</summary>
    public bool IsFull { get; private set; }

    /// <summary>Adds a pattern.</summary>
    /// <param name="letters">Its letters, a period standing for an edge of the word.</param>
    /// <param name="levels">The level before each letter, then the one after the last.</param>
    /// <returns>
    /// False where the same letters were added with other levels. With the same, it is the same pattern: files that write each apostrophe both ways have it twice.
    /// </returns>
    public bool TryAddPattern(ReadOnlySpan<char> letters, ReadOnlySpan<byte> levels)
    {
        var key = letters.ToString();
        var sequence = SequenceOf(levels, isException: false);
        return _patterns.TryAdd(key, sequence) || _patterns[key] == sequence;
    }

    /// <summary>Adds an exception, which takes the place of the one its word had.</summary>
    /// <param name="letters">The letters of the word, between two periods.</param>
    /// <param name="levels">An odd level before each letter the word may be cut at.</param>
    public void AddException(ReadOnlySpan<char> letters, ReadOnlySpan<byte> levels) =>
        _exceptions[letters.ToString()] = SequenceOf(levels, isException: true);

    /// <summary>Makes the trie, whose nodes are numbered level by level, so that the children of a node follow one another.</summary>
    public HyphenationTrie Build()
    {
        // The pattern an exception shares its letters with is about that word alone, which the exception answers for.
        foreach (var (word, sequence) in _exceptions)
        {
            _patterns[word] = sequence;
        }

        var keys = _patterns.Keys.ToArray();
        Array.Sort(keys, StringComparer.Ordinal);

        List<char> letters = ['\0'];
        List<int> children = [];
        List<ushort> sequences = [];
        Queue<(int Start, int End, int Depth)> nodes = new([(0, keys.Length, 0)]);

        while (nodes.TryDequeue(out var node))
        {
            var (start, end, depth) = node;
            children.Add(letters.Count);
            sequences.Add(start < end && keys[start].Length == depth ? _patterns[keys[start++]] : (ushort)0);

            while (start < end)
            {
                var letter = keys[start][depth];
                var next = start + 1;

                while (next < end && keys[next][depth] == letter)
                {
                    next++;
                }

                letters.Add(letter);
                nodes.Enqueue((start, next, depth + 1));
                start = next;
            }
        }

        children.Add(letters.Count);
        var characters = new SortedSet<char>(letters.Skip(1)).Where(character => character != '.').ToArray();

        // A hyphen ends a word, whatever patterns are about it: none is cut beside one.
        var signs = characters.Where(character => !HyphenationTrie.IsLetter(character) && char.GetUnicodeCategory(character) != UnicodeCategory.DashPunctuation);
        return new HyphenationTrie([.. letters], [.. children], [.. sequences], [.. _sequenceStarts], [.. _sequenceLevels], string.Concat(signs), CompositionsOf(characters));
    }

    /// <summary>
    /// Gives the letters with an accent, each with what it is made of, in every order its accents may come in. They are found here, and not as a word is read: the
    /// runtime's normalization allocates, and does nothing where the application runs without globalization data.
    /// </summary>
    private static string CompositionsOf(IEnumerable<char> letters)
    {
        var compositions = new SortedSet<string>(StringComparer.Ordinal);
        var left = new Stack<char>(letters);

        while (left.TryPop(out var letter))
        {
            var parts = letter.ToString().Normalize(NormalizationForm.FormD);

            for (var i = 1; i < parts.Length; i++)
            {
                // What the letter is without one of its accents has one fewer: the walk ends.
                if (HyphenationTrie.IsMark(parts[i]) && parts.Remove(i, 1).Normalize() is [var without] && HyphenationTrie.TryCompose(without, parts[i], out var composed) && composed == letter
                    && compositions.Add($"{without}{parts[i]}{letter}"))
                {
                    left.Push(without);
                }
            }
        }

        return string.Concat(compositions);
    }

    /// <summary>Gives the number of a sequence of levels, kept once: how many levels are 0 before it, then the levels, without the zeros after.</summary>
    private ushort SequenceOf(ReadOnlySpan<byte> levels, bool isException)
    {
        var first = levels.IndexOfAnyExcept((byte)0);

        if (first < 0 && !isException)
        {
            return 0;
        }

        first = int.Max(first, 0);
        var last = int.Max(levels.LastIndexOfAnyExcept((byte)0), 0);
        var kept = levels[first..(last + 1)];
        Span<char> key = stackalloc char[kept.Length + 1];
        key[0] = (char)(first + (isException ? HyphenationTrie.ExceptionMark : 0));

        for (var i = 0; i < kept.Length; i++)
        {
            key[i + 1] = (char)kept[i];
        }

        var known = _sequences.GetAlternateLookup<ReadOnlySpan<char>>();

        if (known.TryGetValue(key, out var sequence))
        {
            return sequence;
        }

        if (_sequenceStarts.Count > MaxSequences)
        {
            IsFull = true;
            return 0;
        }

        sequence = (ushort)(_sequenceStarts.Count - 1);
        known[key] = sequence;
        _sequenceLevels.Add((byte)key[0]);
        _sequenceLevels.AddRange(kept);
        _sequenceStarts.Add(_sequenceLevels.Count);
        return sequence;
    }
}
