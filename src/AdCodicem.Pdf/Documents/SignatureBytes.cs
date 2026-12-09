using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What lexing a signature dictionary's own bytes found of it (<see cref="SignatureBytes.Locate(PdfFileSource, long, PdfObjectId, string[], int)"/>).</summary>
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

    /// <summary>
    /// A key on the way to a dictionary written direct — a field's <c>/V</c>, <c>/Perms</c>, <c>/UR3</c> — is written twice in
    /// the object that holds it: which value a reader takes is not the file's to decide.
    /// </summary>
    DuplicateKey,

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
    /// <summary>
    /// The window read first, grown eightfold while the dictionary runs past it: what is read stays within eight times the
    /// dictionary's length, and a few kilobytes for a short one.
    /// </summary>
    internal const int InitialWindow = 8 * 1024;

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
    public static SignatureBytes Locate(PdfFileSource source, long position, PdfObjectId id, int bound) =>
        Locate(source, position, id, [], bound);

    /// <summary>
    /// Lexes the object <paramref name="id"/> written at <paramref name="position"/> as <see cref="Locate(PdfFileSource, long, PdfObjectId, int)"/>
    /// does, for a dictionary written direct in it: the one its keys <paramref name="path"/> lead to, each the value of the
    /// previous one's key — <c>/V</c> in a field, <c>/Perms</c> then <c>/UR3</c> in a catalog.
    /// </summary>
    /// <remarks>
    /// The white space and comments before the object's header count toward no object's length, as the reader counts them
    /// (#428): the window may grow past <paramref name="bound"/> by as many bytes, so that a dictionary the reader reads whole
    /// from an entry a few bytes short of its header is lexed whole here too (#716).
    /// </remarks>
    public static SignatureBytes Locate(PdfFileSource source, long position, PdfObjectId id, string[] path, int bound)
    {
        var size = Math.Min(InitialWindow, bound);

        while (true)
        {
            using var window = source.GetWindow(position, size);
            var cut = window.Length == size && position + size < source.Length;
            var found = Lex(window.Memory.Span, window.Offset, id, path, cut, out var lead);
            // A run of white space longer than the bound is the bound's, as the reader takes it: at most twice the bound read.
            var limit = PdfFileReader.WindowPast(bound, Math.Min(lead, bound));

            if (found.Status != SignatureBytesStatus.Cut || !cut || size >= limit)
            {
                return found;
            }

            size = (int)Math.Min((long)size * 8, limit);
        }
    }

    /// <summary>
    /// Lexes one window; <see cref="SignatureBytesStatus.Cut"/> when its edge, not the file's end, stopped it.
    /// <paramref name="lead"/> gives the white space and comments before the header's first token: the whole window when it
    /// holds none.
    /// </summary>
    private static SignatureBytes Lex(ReadOnlySpan<byte> span, long offset, PdfObjectId id, string[] path, bool cut, out long lead)
    {
        var lexer = new PdfLexer(span);
        var number = lexer.Read();
        lead = number.Kind == PdfTokenKind.EndOfInput ? span.Length : number.Start;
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

        foreach (var key in path)
        {
            var step = Descend(ref lexer, span, key, cut);

            if (step.Status != SignatureBytesStatus.Located)
            {
                return step;
            }

        }

        var dictionaryStart = path.Length == 0 ? start.Start : lexer.Position - 2;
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

            // A token the window's edge reaches may run on past it — a '>' of '>>', a reference's 'R' —: the window grows.
            if (cut && token.End >= span.Length)
            {
                return new SignatureBytes(SignatureBytesStatus.Cut, default, default, -1, false);
            }

            // What ends an object ends the dictionary's search too, at any depth: a dictionary the parser closed at endobj
            // never closes here, and the file's next objects are not lexed in its stead.
            if (token.Kind == PdfTokenKind.Keyword && IsStructural(token))
            {
                return new SignatureBytes(SignatureBytesStatus.NotFound, default, default, -1, false);
            }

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

                contentsKey = IsKey(token.Text, "Contents");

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

            if (token.Kind == PdfTokenKind.Integer && !SkipReference(ref lexer, cut, span.Length))
            {
                return new SignatureBytes(SignatureBytesStatus.Cut, default, default, -1, false);
            }
        }
    }

    /// <summary>
    /// Passes over the generation and <c>R</c> of a reference whose number was just read, or nothing; false when the window's
    /// edge cut what followed the number, which may be a reference that runs past it.
    /// </summary>
    private static bool SkipReference(ref PdfLexer lexer, bool cut, int length)
    {
        var back = lexer.Position;
        var generation = lexer.Read();

        if (cut && generation.End >= length)
        {
            return false;
        }

        if (generation.Kind == PdfTokenKind.Integer)
        {
            var keyword = lexer.Read();

            if (cut && keyword.End >= length)
            {
                return false;
            }

            if (keyword.IsKeyword("R"u8))
            {
                return true;
            }
        }

        lexer.Position = back;
        return true;
    }

    /// <summary>Whether a keyword belongs to the file's structure, never inside a dictionary: an object's or a section's.</summary>
    private static bool IsStructural(PdfToken keyword) =>
        keyword.IsKeyword("endobj"u8) || keyword.IsKeyword("obj"u8) || keyword.IsKeyword("stream"u8) || keyword.IsKeyword("endstream"u8)
        || keyword.IsKeyword("xref"u8) || keyword.IsKeyword("trailer"u8) || keyword.IsKeyword("startxref"u8);

    /// <summary>
    /// Passes over the keys of the dictionary just opened up to <paramref name="key"/>, and into its value, which must be a
    /// dictionary: <see cref="SignatureBytesStatus.Located"/> once inside it, the lexer just past its <c>&lt;&lt;</c>. The rest
    /// of the dictionary is read to its end first: a key written twice, of which the parser keeps the last value where this
    /// would follow the first, gives <see cref="SignatureBytesStatus.DuplicateKey"/> and no location (#717); an <c>endobj</c>
    /// or the end of the input, met past the value, which close the holder for the parser, end its keys as its
    /// <c>&gt;&gt;</c> would.
    /// </summary>
    private static SignatureBytes Descend(ref PdfLexer lexer, ReadOnlySpan<byte> span, string key, bool cut)
    {
        var depth = 1;
        var expectKey = true;
        var inside = -1;
        var cutAt = new SignatureBytes(SignatureBytesStatus.Cut, default, default, -1, false);
        var notFound = new SignatureBytes(SignatureBytesStatus.NotFound, default, default, -1, false);

        while (true)
        {
            var token = lexer.Read();

            if (cut && token.End >= span.Length)
            {
                return cutAt;
            }

            if (token.Kind == PdfTokenKind.Keyword && IsStructural(token))
            {
                // Only an endobj closes the holder for the parser, which reads on past any other keyword.
                return token.IsKeyword("endobj"u8) ? Inside(ref lexer, inside, notFound) : notFound;
            }

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    // A window's edge is caught above: this is the file's own end, which closes the holder for the parser.
                    return inside >= 0 ? Inside(ref lexer, inside, notFound) : Ended(cut, lexer, span);
                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    if (--depth == 0)
                    {
                        return Inside(ref lexer, inside, notFound);
                    }

                    expectKey |= depth == 1;
                    continue;
                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    depth++;
                    expectKey = false;
                    continue;
            }

            if (depth > 1)
            {
                continue;
            }

            if (!expectKey)
            {
                expectKey = true;

                if (token.Kind == PdfTokenKind.Integer && !SkipReference(ref lexer, cut, span.Length))
                {
                    return cutAt;
                }

                continue;
            }

            if (token.Kind != PdfTokenKind.Name)
            {
                // The parser passes over a key that is no name and reads on: a key written again after it would be its.
                return notFound;
            }

            if (!IsKey(token.Text, key))
            {
                expectKey = false;
                continue;
            }

            if (inside >= 0)
            {
                return new SignatureBytes(SignatureBytesStatus.DuplicateKey, default, default, -1, false);
            }

            var value = lexer.Read();

            if (cut && value.End >= span.Length)
            {
                return cutAt;
            }

            if (value.Kind != PdfTokenKind.DictionaryStart)
            {
                return notFound;
            }

            // Into the value, which the loop passes over by depth, then on with the dictionary's other keys.
            inside = lexer.Position;
            depth++;
            expectKey = false;
        }
    }

    /// <summary>
    /// Where the holder's keys end — its <c>&gt;&gt;</c>, an <c>endobj</c> or the end of the input —: back inside the value of
    /// the key, written once, at <paramref name="inside"/>; <paramref name="notFound"/> when the key was not met.
    /// </summary>
    private static SignatureBytes Inside(ref PdfLexer lexer, int inside, SignatureBytes notFound)
    {
        if (inside < 0)
        {
            return notFound;
        }

        lexer.Position = inside;
        return new SignatureBytes(SignatureBytesStatus.Located, default, default, -1, false);
    }

    /// <summary>
    /// Whether a name's text, as written, is <paramref name="key"/>: its <c>#</c> escapes decoded as the parser decodes them
    /// (ISO 32000-1, 7.3.5), so that <c>/Con#74ents</c> is the key the parser reads.
    /// </summary>
    private static bool IsKey(ReadOnlySpan<byte> text, string key)
    {
        var at = 0;

        foreach (var expected in key)
        {
            if (at >= text.Length)
            {
                return false;
            }

            var current = text[at];

            if (current == (byte)'#' && at + 2 < text.Length
                && char.IsAsciiHexDigit((char)text[at + 1]) && char.IsAsciiHexDigit((char)text[at + 2]))
            {
                current = (byte)((HexValue(text[at + 1]) << 4) | HexValue(text[at + 2]));
                at += 3;
            }
            else
            {
                at++;
            }

            if (current != expected)
            {
                return false;
            }
        }

        return at == text.Length;
    }

    private static int HexValue(byte digit) => digit <= (byte)'9' ? digit - '0' : (digit | 0x20) - 'a' + 10;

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
