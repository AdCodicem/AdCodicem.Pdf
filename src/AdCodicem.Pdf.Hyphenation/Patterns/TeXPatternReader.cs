using System.Globalization;

namespace AdCodicem.Pdf.Hyphenation.Patterns;

/// <summary>
/// Reads the patterns and the exceptions of a text in TeX's format: what the braces of <c>\patterns</c> and <c>\hyphenation</c> hold.
/// </summary>
/// <remarks>
/// The text is anyone's. It is read once, forward, with a count of the open braces and no recursion, and what it makes is in proportion to its length. What is
/// outside the two commands is skipped; what is inside and is no pattern is refused, with its line.
/// </remarks>
internal ref struct TeXPatternReader
{
    /// <summary>
    /// The most letters a pattern or an exception has. TeX hyphenates the first 63 letters of a word and reads no more of a pattern, so that no file made for it holds a
    /// longer one; and the cost of a word is its length times this.
    /// </summary>
    internal const int MaxLetters = 63;

    /// <summary>The most characters a text has: fifteen times German's file, the largest the package carries. It bounds the memory the trie is built in, half a gigabyte for the worst text.</summary>
    internal const int MaxLength = 4_194_304;

    private readonly ReadOnlySpan<char> _text;
    private readonly HyphenationTrieBuilder _trie;
    private int _position;

    private TeXPatternReader(ReadOnlySpan<char> text, HyphenationTrieBuilder trie)
    {
        _text = text;
        _trie = trie;
    }

    /// <summary>Makes the trie of a text.</summary>
    /// <exception cref="PdfHyphenationPatternsException">The text is not in TeX's format, or is past a bound.</exception>
    public static HyphenationTrie Read(string text)
    {
        if (text.Length > MaxLength)
        {
            throw new PdfHyphenationPatternsException(1, string.Create(CultureInfo.InvariantCulture, $"the text has {text.Length} characters, and {MaxLength} at most are read."));
        }

        var trie = new HyphenationTrieBuilder();
        new TeXPatternReader(text, trie).Read();
        return trie.Build();
    }

    private void Read()
    {
        var open = 0;
        var any = false;
        var hasEnded = false;

        while (_position < _text.Length)
        {
            switch (_text[_position++])
            {
                case '%':
                    SkipComment();
                    break;

                case '{' or '}' when hasEnded:
                    break;

                case '{':
                    open++;
                    break;

                case '}' when open-- == 0:
                    throw Refused("a brace closes nothing.", _position - 1);

                case '\\':
                    var command = Command();

                    if (command is "endinput")
                    {
                        hasEnded = true;
                    }
                    else if (command is "patterns" or "hyphenation")
                    {
                        if (hasEnded)
                        {
                            // TeX would leave them out in silence, and the caller would not know why a word stays as it was.
                            throw Refused("patterns or exceptions follow \\endinput, after which TeX reads nothing: put them before it.", _position);
                        }

                        ReadBlock(exceptions: command is "hyphenation");
                        any |= command is "patterns";
                    }

                    break;

                default:
                    break;
            }
        }

        if (open > 0)
        {
            throw Refused("a brace is not closed.", _text.Length);
        }

        if (!any)
        {
            throw Refused("the text has no \\patterns{…}.", _text.Length);
        }
    }

    /// <summary>Reads the name after a backslash: letters, or one character that is none.</summary>
    private ReadOnlySpan<char> Command()
    {
        var start = _position;

        while (_position < _text.Length && char.IsAsciiLetter(_text[_position]))
        {
            _position++;
        }

        if (_position == start && _position < _text.Length)
        {
            _position++;
        }

        return _text[start.._position];
    }

    private void ReadBlock(bool exceptions)
    {
        var start = _position;
        SkipBlanks();

        if (_position == _text.Length || _text[_position++] != '{')
        {
            throw Refused("a brace is expected after \\patterns and \\hyphenation.", start);
        }

        Span<char> letters = stackalloc char[MaxLetters + 2];
        Span<byte> levels = stackalloc byte[MaxLetters + 3];

        while (true)
        {
            SkipBlanks();

            if (_position == _text.Length)
            {
                throw Refused("a brace is not closed.", start);
            }

            if (_text[_position] == '}')
            {
                _position++;
                return;
            }

            start = _position;
            levels.Clear();
            var length = exceptions ? ReadException(letters, levels) : ReadPattern(letters, levels);

            if (exceptions)
            {
                _trie.AddException(letters[..length], levels[..(length + 1)]);
            }
            else if (!_trie.TryAddPattern(letters[..length], levels[..(length + 1)]))
            {
                throw Refused("a pattern is given twice, with other digits.", start);
            }

            if (_trie.IsFull)
            {
                throw Refused(string.Create(CultureInfo.InvariantCulture, $"the patterns have more than {HyphenationTrieBuilder.MaxSequences - 1} sequences of digits."), start);
            }
        }
    }

    /// <summary>Reads a pattern: letters, with a digit before, between or after them, and a period for an edge of the word.</summary>
    /// <returns>How many letters it has, its periods among them.</returns>
    private int ReadPattern(scoped Span<char> letters, scoped Span<byte> levels)
    {
        var start = _position;
        var count = 0;
        var words = 0;
        var hasLevel = false;
        var hasEnded = false;

        while (TryTake(out var character))
        {
            if (char.IsAsciiDigit(character))
            {
                if (hasLevel)
                {
                    throw Refused("two digits follow each other in a pattern.", _position - 1);
                }

                levels[count] = (byte)(character - '0');
                hasLevel = true;
                continue;
            }

            if (hasEnded)
            {
                throw Refused("a period is inside a pattern: it stands for an edge of the word.", _position - 1);
            }

            if (character == '.')
            {
                hasEnded = count > 0;
            }
            else
            {
                character = Letter(character);

                if (words > 0 && !hasLevel && HyphenationTrie.TryCompose(letters[count - 1], character, out var composed))
                {
                    letters[count - 1] = composed;
                    continue;
                }

                words++;
            }

            if (words > MaxLetters)
            {
                throw Refused(string.Create(CultureInfo.InvariantCulture, $"a pattern has more than {MaxLetters} letters."), start);
            }

            letters[count++] = character;
            hasLevel = false;
        }

        return words > 0 ? count : throw Refused("a pattern has no letter.", start);
    }

    /// <summary>Reads an exception: a word, with a hyphen where it may be cut.</summary>
    /// <returns>How many letters it has, with the period put at each edge.</returns>
    private int ReadException(scoped Span<char> letters, scoped Span<byte> levels)
    {
        var start = _position;
        var count = 0;
        letters[count++] = '.';

        while (TryTake(out var character))
        {
            if (character == '-')
            {
                levels[count] = 1;
                continue;
            }

            if (character == '.' || char.IsAsciiDigit(character))
            {
                throw Refused($"an exception is a word, and holds no '{character}'.", _position - 1);
            }

            character = Letter(character);

            if (count > 1 && levels[count] == 0 && HyphenationTrie.TryCompose(letters[count - 1], character, out var composed))
            {
                letters[count - 1] = composed;
                continue;
            }

            if (count > MaxLetters)
            {
                throw Refused(string.Create(CultureInfo.InvariantCulture, $"an exception has more than {MaxLetters} letters."), start);
            }

            letters[count++] = character;
        }

        if (count == 1)
        {
            throw Refused("an exception has no letter.", start);
        }

        letters[count++] = '.';
        return count;
    }

    /// <summary>Takes the next character of a pattern or an exception, past a comment, which takes the end of its line with it.</summary>
    private bool TryTake(out char character)
    {
        while (_position < _text.Length && _text[_position] == '%')
        {
            _position++;
            SkipComment();

            while (_position < _text.Length && _text[_position] is ' ' or '\t')
            {
                _position++;
            }
        }

        if (_position == _text.Length || _text[_position] == '}' || char.IsWhiteSpace(_text[_position]))
        {
            character = default;
            return false;
        }

        character = _text[_position++];
        return true;
    }

    private readonly char Letter(char character) => character switch
    {
        '\\' or '{' or '^' or '~' or '#' or '$' or '&' or '_' =>
            throw Refused($"'{character}' is a command of TeX, which is not run: give a file that holds its characters as they are, such as those of hyph-utf8.", _position - 1),
        _ when char.IsControl(character) || char.IsSurrogate(character) || character >= '\ufffe' =>
            throw Refused(string.Create(CultureInfo.InvariantCulture, $"U+{(int)character:X4} is no letter of a pattern."), _position - 1),
        _ => HyphenationTrie.Fold(character),
    };

    /// <summary>Goes past blanks and comments.</summary>
    private void SkipBlanks()
    {
        while (_position < _text.Length)
        {
            if (_text[_position] == '%')
            {
                _position++;
                SkipComment();
            }
            else if (char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Goes past the end of the line.</summary>
    private void SkipComment()
    {
        var end = _text[_position..].IndexOf('\n');
        _position = end < 0 ? _text.Length : _position + end + 1;
    }

    private readonly PdfHyphenationPatternsException Refused(string message, int position) => new(1 + _text[..position].Count('\n'), message);
}
