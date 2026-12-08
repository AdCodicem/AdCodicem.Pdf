using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What lexing a signature dictionary's own bytes found of it (<see cref="SignatureBytes.Locate"/>).</summary>
internal enum SignatureBytesStatus : byte
{
    /// <summary>
    /// What lies at the offset is not this object's header, or not a dictionary that closes; or nothing was lexed, the
    /// dictionary having no bytes of its own.
    /// </summary>
    NotFound,

    /// <summary>The dictionary was read to its <c>&gt;&gt;</c>, and its one <c>/Contents</c> is a hexadecimal string.</summary>
    Located,

    /// <summary>The dictionary has no <c>/Contents</c> of its own.</summary>
    NoContents,

    /// <summary>The dictionary names <c>/Contents</c> twice: which one a reader takes is not the file's to decide.</summary>
    DuplicateContents,

    /// <summary>The dictionary's <c>/Contents</c> is something else than a hexadecimal string: a reference, a name, a literal string.</summary>
    NotHexString,

    /// <summary>The dictionary runs past <see cref="PdfReaderLimits.MaxObjectLength"/>.</summary>
    Cut,
}

/// <summary>
/// Where a signature dictionary and its <c>/Contents</c> string lie in the file, found by lexing the dictionary's own bytes —
/// never by looking for a <c>&lt;</c> near a byte range's gap, which a wrapped signature puts exactly there.
/// </summary>
/// <param name="Status">What the lexing found.</param>
/// <param name="Dictionary">The dictionary, from its <c>&lt;&lt;</c> to its <c>&gt;&gt;</c>, when it closes.</param>
/// <param name="Contents">The <c>/Contents</c> string, from its <c>&lt;</c> to its <c>&gt;</c>, when it is located.</param>
/// <param name="Digits">The string's hexadecimal digits, when it is located: −1 when anything else lies between its delimiters.</param>
/// <param name="AllZero">Whether every digit of the string is <c>0</c>: the room a signing tool reserves before it signs.</param>
internal readonly record struct SignatureBytes(
    SignatureBytesStatus Status, PdfFileRange Dictionary, PdfFileRange Contents, long Digits, bool AllZero)
{
    /// <summary>The window read first: a signature's <c>/Contents</c> takes a few tens of kilobytes at most in practice.</summary>
    internal const int InitialWindow = 64 * 1024;

    private static readonly byte[] ContentsKey = "Contents"u8.ToArray();

    /// <summary>
    /// Lexes the object <paramref name="id"/> written at <paramref name="position"/> of <paramref name="source"/>, a window that
    /// grows eightfold up to <paramref name="bound"/> bytes, and says where its dictionary and that dictionary's own
    /// <c>/Contents</c> lie.
    /// </summary>
    /// <remarks>
    /// Only the dictionary's own keys are read: what its values hold — a <c>/Reference</c> array's dictionaries, a
    /// <c>/Prop_Build</c> — is passed over by depth, a literal string by the lexer, so that no <c>/Contents</c> nested in them
    /// and no <c>&gt;&gt;</c> inside a string is taken for the dictionary's. The window bounds the bytes read; nothing is
    /// sized by a value read.
    /// </remarks>
    public static SignatureBytes Locate(PdfFileSource source, long position, PdfObjectId id, int bound)
    {
        var size = Math.Min(InitialWindow, bound);

        while (true)
        {
            using var window = source.GetWindow(position, size);
            var cut = window.Length == size && position + size < source.Length;
            var found = Lex(window.Memory.Span, window.Offset, id, cut);

            if (found.Status != SignatureBytesStatus.Cut || !cut || size >= bound)
            {
                return found;
            }

            size = (int)Math.Min((long)size * 8, bound);
        }
    }

    /// <summary>Lexes one window; <see cref="SignatureBytesStatus.Cut"/> when its edge, not the file's end, stopped it.</summary>
    private static SignatureBytes Lex(ReadOnlySpan<byte> span, long offset, PdfObjectId id, bool cut)
    {
        var lexer = new PdfLexer(span);
        var number = lexer.Read();
        var generation = lexer.Read();
        var keyword = lexer.Read();

        if (number.Kind != PdfTokenKind.Integer || number.Integer != id.Number
            || generation.Kind != PdfTokenKind.Integer || generation.Integer != id.Generation || !keyword.IsKeyword("obj"u8))
        {
            return Ended(cut, lexer, span);
        }

        var start = lexer.Read();

        if (start.Kind != PdfTokenKind.DictionaryStart)
        {
            return Ended(cut, lexer, span);
        }

        var dictionaryStart = start.Start;
        var depth = 1;
        var expectKey = true;
        var contentsKey = false;
        var contentsSeen = false;
        var status = SignatureBytesStatus.NoContents;
        PdfFileRange contents = default;
        long digits = -1;
        var allZero = false;

        while (true)
        {
            var token = lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    return Ended(cut, lexer, span);

                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    if (--depth == 0)
                    {
                        // A dictionary closed by ']' is not one; the parser would not have read it as one either.
                        return token.Kind == PdfTokenKind.ArrayEnd
                            ? new SignatureBytes(SignatureBytesStatus.NotFound, default, default, -1, false)
                            : new SignatureBytes(status, new PdfFileRange(offset + dictionaryStart, token.End - dictionaryStart), contents, digits, allZero);
                    }

                    expectKey |= depth == 1;
                    continue;

                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    if (depth == 1 && contentsKey)
                    {
                        status = SignatureBytesStatus.NotHexString;
                        contentsKey = false;
                    }

                    depth++;
                    expectKey = false;
                    continue;
            }

            if (depth > 1)
            {
                continue;
            }

            if (expectKey)
            {
                // A key that is no name is no dictionary the parser read whole as one.
                if (token.Kind != PdfTokenKind.Name)
                {
                    return new SignatureBytes(SignatureBytesStatus.NotFound, default, default, -1, false);
                }

                contentsKey = token.Text.SequenceEqual(ContentsKey);

                if (contentsKey)
                {
                    if (contentsSeen)
                    {
                        status = SignatureBytesStatus.DuplicateContents;
                    }

                    contentsSeen = true;
                }

                expectKey = false;
                continue;
            }

            if (contentsKey && status != SignatureBytesStatus.DuplicateContents)
            {
                if (token.Kind == PdfTokenKind.HexString)
                {
                    // A string the window's edge cuts runs on past it, its '>' unseen.
                    if (token.End - token.Start != token.Text.Length + 2)
                    {
                        return Ended(cut, lexer, span);
                    }

                    status = SignatureBytesStatus.Located;
                    contents = new PdfFileRange(offset + token.Start, token.End - token.Start);
                    (digits, allZero) = Count(token.Text);
                }
                else
                {
                    status = SignatureBytesStatus.NotHexString;
                }
            }

            contentsKey = false;
            expectKey = true;

            if (token.Kind == PdfTokenKind.Integer)
            {
                SkipReference(ref lexer);
            }
        }
    }

    /// <summary>Passes over the generation and <c>R</c> of a reference whose number was just read, or nothing.</summary>
    private static void SkipReference(ref PdfLexer lexer)
    {
        var back = lexer.Position;
        var generation = lexer.Read();

        if (generation.Kind == PdfTokenKind.Integer && lexer.Read().IsKeyword("R"u8))
        {
            return;
        }

        lexer.Position = back;
    }

    /// <summary>What a lexing stopped short of the dictionary's end gives: cut when the window's edge stopped it.</summary>
    private static SignatureBytes Ended(bool cut, PdfLexer lexer, ReadOnlySpan<byte> span) =>
        new(cut && lexer.Position >= span.Length ? SignatureBytesStatus.Cut : SignatureBytesStatus.NotFound, default, default, -1, false);

    /// <summary>Counts the hexadecimal digits of a string's text: −1 when anything else lies there.</summary>
    private static (long Digits, bool AllZero) Count(ReadOnlySpan<byte> text)
    {
        var allZero = true;

        foreach (var digit in text)
        {
            if (!char.IsAsciiHexDigit((char)digit))
            {
                return (-1, false);
            }

            allZero &= digit == (byte)'0';
        }

        return (text.Length, allZero && text.Length > 0);
    }
}
