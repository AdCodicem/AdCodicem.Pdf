using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Reads a content stream as a sequence of operators, each with its operands (ISO 32000-1, 7.8.2), and interprets none: an
/// operator it does not know, or a compatibility section, is given as any other.
/// </summary>
/// <remarks>
/// <para>
/// Content is as hostile as the file that holds it. Reading it never throws; every read advances, so that it ends; nothing
/// recurses, a container being passed over by counting what it opens; and nothing is allocated but the reports, at most one of each code, and what
/// <see cref="ToObject"/> and <see cref="ToDictionary"/> are asked for, which the parser bounds.
/// </para>
/// <para>
/// What a page draws is one sequence, however many streams hold it: an operator's operands may lie in two of them. It is joined
/// first (<see cref="PdfContentSequence"/>), and read once.
/// </para>
/// <para>
/// An array or a dictionary an operator comes inside ends there: the content goes on, and what lost its end is an operand of
/// that operator.
/// </para>
/// </remarks>
internal ref struct PdfContentReader
{
    /// <summary>The most operands kept for an operator; those past them are dropped, and reported.</summary>
    /// <remarks>
    /// No guard (ADR 34): no valid content reaches it. An operator takes 33 operands at most, <c>scn</c> with 32 components — a
    /// color space has no more (ISO 32000-1, Annex C) — and a pattern.
    /// </remarks>
    internal const int MaxOperands = 256;

    /// <summary>Made once: hostile content drops operands by the million, and only the first is reported.</summary>
    private static readonly string OperandsDropped =
        string.Create(CultureInfo.InvariantCulture, $"An operator is given more than {MaxOperands} operands, where none takes more than 33: those past them are dropped");

    /// <summary>
    /// How much white space may lie between the data of an inline image whose length is known and its <c>EI</c>.
    /// </summary>
    /// <remarks>
    /// No bound (ADR 34): an image with more is read all the same, its <c>EI</c> looked for as one of unknown length has it. It keeps
    /// images that all give a length ending in one run of white space from reading that run once each.
    /// </remarks>
    private const int MaxImageEndSpace = 64;

    /// <summary>How many bytes past an <c>EI</c> are looked at to tell whether it ends an image: what follows one is operators, which are text.</summary>
    /// <remarks>No bound (ADR 34): an image none of whose <c>EI</c> is followed so ends at the first between white space.</remarks>
    private const int ImageEndText = 15;

    private readonly ReadOnlyMemory<byte> _content;
    private readonly PdfDiagnostics _diagnostics;
    private readonly int _maxDepth;
    private PdfContentOperand[]? _operands;
    private PdfLexer _lexer;
    private int _count;
    private int _operatorStart;
    private int _operatorEnd;
    private Reports _reported;

    /// <summary>Whether the content was searched to its end for an <c>EI</c> text follows, and has none left.</summary>
    private bool _searched;

    /// <summary>Initializes a reader of <paramref name="content"/>, decoded.</summary>
    /// <param name="content">The content.</param>
    /// <param name="diagnostics">Receives what reading meets, each kind once, at the first place it is met.</param>
    /// <param name="maxDepth">How deeply the containers of an operand may nest for it to be read whole as an object.</param>
    public PdfContentReader(ReadOnlyMemory<byte> content, PdfDiagnostics diagnostics, int maxDepth = PdfReaderLimits.DefaultNestingDepth)
    {
        _content = content;
        _diagnostics = diagnostics;
        _maxDepth = maxDepth;
        _operands = ArrayPool<PdfContentOperand>.Shared.Rent(MaxOperands);
        _lexer = new PdfLexer(content.Span);
    }

    [Flags]
    private enum Reports
    {
        None = 0,
        UnexpectedToken = 1,
        Truncated = 2,
        NumberOutOfRange = 4,
        OperandsDropped = 8,
        ImageEndGuessed = 16,
        KeyRepeated = 32,
        Reference = 64,
    }

    /// <summary>Gets the operator read last; <c>BI</c> for an inline image, whatever it holds.</summary>
    public readonly ReadOnlySpan<byte> Operator => _content.Span[_operatorStart.._operatorEnd];

    /// <summary>Gets where the operator read last starts in the content.</summary>
    public readonly int Position => _operatorStart;

    /// <summary>Gets where the operation read last ends, past an inline image's <c>EI</c>: what follows is the next one's.</summary>
    public readonly int End => _lexer.Position;

    /// <summary>Gets the operands of the operator read last, none for an inline image; the next <see cref="Read"/> writes over them.</summary>
    public readonly ReadOnlySpan<PdfContentOperand> Operands => _operands.AsSpan(0, _count);

    /// <summary>Gets the inline image read last, where <see cref="Operator"/> is <c>BI</c>.</summary>
    public PdfContentImage Image { get; private set; }

    /// <summary>Gets what encodes the data of that image as it is written.</summary>
    public PdfInlineImageShape.Encoding ImageEncoding { get; private set; }

    /// <summary>
    /// Gets whether the content read so far ended inside a string, an array, a dictionary or an inline image, which takes in what
    /// a viewer reads after it.
    /// </summary>
    public bool EndsInToken { get; private set; }

    /// <summary>Gets whether the content read ended after operands no operator follows.</summary>
    public bool EndsInOperands { get; private set; }

    /// <summary>Reads the next operator with its operands.</summary>
    /// <returns>False at the end of the content.</returns>
    public bool Read()
    {
        _count = 0;

        while (true)
        {
            var token = _lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    if (_count > 0)
                    {
                        EndsInOperands = true;
                        Report(Reports.Truncated, PdfDiagnosticCode.SyntaxTruncatedObject, "The content ends after operands no operator follows", _operands![0].Start);
                    }

                    _operatorStart = _operatorEnd = _content.Length;
                    _count = 0;
                    return false;

                case PdfTokenKind.Keyword when !TryReadConstant(token):
                    _operatorStart = token.Start;
                    _operatorEnd = token.End;

                    if (token.Text[0] is (>= (byte)'0' and <= (byte)'9') or (byte)'+' or (byte)'-' or (byte)'.')
                    {
                        Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "A number and an operator are one token, nothing between them, read as an operator that is none", token.Start);
                    }

                    if (token.IsKeyword("BI"u8))
                    {
                        if (_count > 0)
                        {
                            Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "Operands come before an inline image, which takes none", token.Start);
                            _count = 0;
                        }

                        ReadImage();
                    }

                    return true;

                case PdfTokenKind.Keyword:
                    break;

                default:
                    if (!TryReadOperand(token, out var operand))
                    {
                        Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "The content holds a delimiter that opens or closes nothing", token.Start);
                    }
                    else
                    {
                        Push(operand);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Gives an operand as the object it writes: null for a container nested past the bound, and a reference, which content has none
    /// of but some generators write in a property list, as one that resolves to null.
    /// </summary>
    public readonly PdfObject ToObject(PdfContentOperand operand)
    {
        // A number too large was reported as it was read.
        if (operand.Kind == PdfContentOperandKind.Null)
        {
            return PdfNull.Instance;
        }

        var parser = new PdfObjectParser(_content[operand.Start..operand.End], diagnostics: _diagnostics, readsStreams: false, maxDepth: _maxDepth);
        return parser.ParseObject();
    }

    /// <summary>Gives the name <paramref name="operand"/> writes, which is one.</summary>
    public readonly PdfName ToName(PdfContentOperand operand)
    {
        var names = new PdfContentNames(_content.Span[operand.Start..operand.End], stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);
        _ = names.MoveNext();
        return PdfName.Get(names.Current.ToString());
    }

    /// <summary>
    /// Gives an inline image's dictionary as an image XObject's: its keys, its color space and its filters named in full
    /// (ISO 32000-1, Tables 93 and 94). A key given both ways has the value its full name gives.
    /// </summary>
    public PdfDictionary ToDictionary(PdfContentImage image)
    {
        var dictionary = new PdfDictionary();
        var full = new HashSet<PdfName>();
        var lexer = new PdfLexer(_content.Span[..image.DictionaryEnd], image.DictionaryStart);

        while (TryReadEntry(ref lexer, out var key, out var value))
        {
            var written = (PdfName)ToObject(key);
            var name = PdfInlineImageNames.Key(written);
            var isFull = name == written;

            if (dictionary.ContainsKey(name) && !isFull && full.Contains(name))
            {
                continue;
            }

            if (isFull)
            {
                full.Add(name);
            }

            dictionary.Set(name, PdfInlineImageNames.Value(name, ToObject(value)));
        }

        return dictionary;
    }

    /// <summary>Gives back what the reader rented.</summary>
    public void Dispose()
    {
        if (_operands is { } rented)
        {
            _operands = null;
            _count = 0;
            ArrayPool<PdfContentOperand>.Shared.Return(rented);
        }
    }

    /// <summary>Tells whether the bytes at <paramref name="position"/>, past any white space, are an <c>EI</c> that ends there.</summary>
    private static bool EndsImage(ReadOnlySpan<byte> content, long position)
    {
        if (position > content.Length)
        {
            return false;
        }

        var at = (int)position;
        var last = Math.Min(content.Length, at + MaxImageEndSpace);

        while (at < last && PdfCharacters.IsWhitespace(content[at]))
        {
            at++;
        }

        return content[at..].StartsWith("EI"u8) && IsToken(content, at + 2);
    }

    /// <summary>
    /// Reads the next entry of an inline image's dictionary, past what is none, reported; false at the operator, the image's <c>ID</c>,
    /// or the end of the content that ends the dictionary, which is left unread.
    /// </summary>
    private bool TryReadEntry(ref PdfLexer lexer, out PdfContentOperand key, out PdfContentOperand value)
    {
        value = default;

        while (true)
        {
            var before = lexer.Position;
            var token = lexer.Read();
            key = new PdfContentOperand(PdfContentOperandKind.Name, token.Start, token.End);

            if (EndsEntries(token))
            {
                lexer.Position = before;
                return false;
            }

            if (token.Kind == PdfTokenKind.Name)
            {
                before = lexer.Position;
                var next = lexer.Read();

                if (next.Kind == PdfTokenKind.Keyword && IsConstant(next))
                {
                    value = Constant(next);
                    return true;
                }

                if (TryReadOperand(ref lexer, next, out value))
                {
                    return true;
                }

                // A key with no value: what comes in its place is read next.
                lexer.Position = before;
            }
            else
            {
                _ = TryReadOperand(ref lexer, token, out _);
            }

            Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "An inline image's dictionary holds what is no key with its value, which is passed over", token.Start);
        }
    }

    private static bool EndsEntries(PdfToken token) =>
        token.Kind == PdfTokenKind.EndOfInput || (token.Kind == PdfTokenKind.Keyword && !IsConstant(token) && !token.IsKeyword("R"u8));

    /// <summary>Reads an inline image past its <c>BI</c>: its entries, then its data, up to its <c>EI</c>.</summary>
    private void ReadImage()
    {
        var content = _content.Span;
        var start = _lexer.Position;
        var shape = new PdfInlineImageShape();

        while (TryReadEntry(ref _lexer, out var key, out var value))
        {
            if (!shape.Take(content[(key.Start + 1)..key.End], value, content))
            {
                Report(Reports.KeyRepeated, PdfDiagnosticCode.SyntaxKeyRepeated, "An inline image gives an entry more than once, its name abbreviated or in full, and the value its full name gives last is kept", key.Start);
            }
        }

        ImageEncoding = shape.Encoded;
        var end = _lexer.Position;
        var keyword = _lexer.Read();

        // Data that is text need not be separated from ID (ISO 32000-1, 8.9.7).
        var isGlued = IsText(shape.Encoded) && keyword.Kind == PdfTokenKind.Keyword && keyword.Text.StartsWith("ID"u8);

        if (!isGlued && !keyword.IsKeyword("ID"u8))
        {
            // No data: what follows is read as the content it is.
            EndsInToken |= keyword.Kind == PdfTokenKind.EndOfInput;
            _lexer.Position = keyword.Start;
            Image = new PdfContentImage(start, end, end, end, Guessed: false);
            Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "An inline image has no data: no ID follows its entries", _operatorStart);
            return;
        }

        // One white-space byte separates ID from the data; two where a line ending is a carriage return and a line feed.
        var data = keyword.Start + 2;
        data = data < content.Length && !(isGlued && !PdfCharacters.IsWhitespace(content[data])) ? data + 1 : data;
        var afterLine = data < content.Length && content[data] == (byte)'\n' && content[data - 1] == (byte)'\r' ? data + 1 : data;

        if (shape.Length() is >= 0 and var length)
        {
            var known = EndsImage(content, data + length) ? data : EndsImage(content, afterLine + length) ? afterLine : -1;

            if (known >= 0)
            {
                Image = new PdfContentImage(start, end, known, (int)(known + length), Guessed: false);
                _lexer.Position = (int)(known + length) + content[(int)(known + length)..].IndexOf("EI"u8) + 2;
                return;
            }
        }

        FindImageEnd(start, end, afterLine, shape.Encoded);
    }

    /// <summary>
    /// Looks for the <c>EI</c> that ends data whose length nothing tells: the first between white space, or right after the marker that
    /// ends it, for data that is text; for any other, the first that text follows, as operators are, else the first between white
    /// space. Without one, the data runs to the end.
    /// </summary>
    private void FindImageEnd(int start, int end, int data, PdfInlineImageShape.Encoding encoding)
    {
        var content = _content.Span;
        var at = IsText(encoding) ? -1 : FindFollowedImageEnd(content, data);

        if (at < 0)
        {
            at = FindSeparatedImageEnd(content, data, encoding);
        }

        if (at < 0)
        {
            Image = new PdfContentImage(start, end, data, content.Length, Guessed: true);
            _lexer.Position = content.Length;
            EndsInToken = true;
            Report(Reports.Truncated, PdfDiagnosticCode.SyntaxTruncatedObject, "An inline image has no EI: its data was taken to run to the end of the content", _operatorStart);
            return;
        }

        Image = new PdfContentImage(start, end, data, Math.Max(data, PdfCharacters.IsWhitespace(content[at - 1]) ? at - 1 : at), Guessed: true);
        _lexer.Position = at + 2;
        Report(Reports.ImageEndGuessed, PdfDiagnosticCode.ContentInlineImageEndGuessed, "An inline image says neither how long its data is nor, whole, what it holds: its data was taken to end at the first EI what comes before or after it tells is one, or that stands between white space", _operatorStart);
    }

    private static bool IsText(PdfInlineImageShape.Encoding encoding) =>
        encoding is PdfInlineImageShape.Encoding.Hexadecimal or PdfInlineImageShape.Encoding.Base85;

    private int FindFollowedImageEnd(ReadOnlySpan<byte> content, int data)
    {
        // A search that found none leaves none for the images after it, which would each search the rest of the content.
        if (_searched)
        {
            return -1;
        }

        for (var at = data; content[at..].IndexOf("EI"u8) is >= 0 and var next; at += next + 2)
        {
            var found = at + next;

            if (IsToken(content, found + 2) && IsFollowedByText(content, found + 2, isSeparated: PdfCharacters.IsWhitespace(content[found - 1])))
            {
                return found;
            }
        }

        _searched = true;
        return -1;
    }

    /// <summary>Tells whether <paramref name="data"/> ends in the marker that ends what is encoded so, whose two bytes a line ending may part.</summary>
    private static bool EndsInMarker(ReadOnlySpan<byte> data, PdfInlineImageShape.Encoding encoding)
    {
        if (!IsText(encoding) || !data.EndsWith(">"u8))
        {
            return false;
        }

        if (encoding == PdfInlineImageShape.Encoding.Hexadecimal)
        {
            return true;
        }

        var last = data.Length - 2;
        var first = Math.Max(0, last - 2);

        while (last > first && PdfCharacters.IsWhitespace(data[last]))
        {
            last--;
        }

        return last >= 0 && data[last] == (byte)'~';
    }

    /// <summary>Tells whether a token ends at <paramref name="at"/>.</summary>
    private static bool IsToken(ReadOnlySpan<byte> content, int at) => at == content.Length || !PdfCharacters.IsRegular(content[at]);

    /// <summary>
    /// Tells whether what comes at <paramref name="at"/>, past an <c>EI</c>, is text: up to a string, a comment or a name, which hold
    /// any byte, where white space separates the <c>EI</c> from the data.
    /// </summary>
    private static bool IsFollowedByText(ReadOnlySpan<byte> content, int at, bool isSeparated)
    {
        var following = content[at..Math.Min(content.Length, at + ImageEndText)];

        if (isSeparated && following.StartsWith("\0"u8))
        {
            following = following[1..];
        }

        foreach (var value in following)
        {
            if (isSeparated && value is ((byte)'(' or (byte)'%' or (byte)'/'))
            {
                return true;
            }

            if (value is not (>= 0x20 and <= 0x7E) and not ((byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'\r'))
            {
                return false;
            }
        }

        return true;
    }

    private static int FindSeparatedImageEnd(ReadOnlySpan<byte> content, int data, PdfInlineImageShape.Encoding encoding)
    {
        for (var at = data; content[at..].IndexOf("EI"u8) is >= 0 and var next; at += next + 2)
        {
            var found = at + next;

            if (PdfCharacters.IsWhitespace(content[found - 1]) && (found + 2 == content.Length || PdfCharacters.IsWhitespace(content[found + 2])))
            {
                return found;
            }

            if (IsToken(content, found + 2) && EndsInMarker(content[data..found], encoding))
            {
                return found;
            }
        }

        return -1;
    }

    private bool TryReadConstant(PdfToken token)
    {
        if (!IsConstant(token))
        {
            return false;
        }

        Push(Constant(token));
        return true;
    }

    private static bool IsConstant(PdfToken token) => token.IsKeyword("true"u8) || token.IsKeyword("false"u8) || token.IsKeyword("null"u8);

    private static PdfContentOperand Constant(PdfToken token) => token.Text[0] switch
    {
        (byte)'n' => new PdfContentOperand(PdfContentOperandKind.Null, token.Start, token.End),
        (byte)'t' => new PdfContentOperand(PdfContentOperandKind.Boolean, token.Start, token.End, 1),
        _ => new PdfContentOperand(PdfContentOperandKind.Boolean, token.Start, token.End),
    };

    private bool TryReadOperand(PdfToken token, out PdfContentOperand operand) => TryReadOperand(ref _lexer, token, out operand);

    /// <summary>Reads the operand <paramref name="token"/> is, or opens; false where it is neither.</summary>
    private bool TryReadOperand(ref PdfLexer lexer, PdfToken token, out PdfContentOperand operand)
    {
        operand = default;

        switch (token.Kind)
        {
            case PdfTokenKind.Integer:
                operand = new PdfContentOperand(PdfContentOperandKind.Integer, token.Start, token.End, token.Integer);
                return true;

            case PdfTokenKind.Real when double.IsInfinity(token.Real):
                Report(Reports.NumberOutOfRange, PdfDiagnosticCode.SyntaxNumberOutOfRange, "The content holds a number too large to read, taken as null", token.Start);
                operand = new PdfContentOperand(PdfContentOperandKind.Null, token.Start, token.End);
                return true;

            case PdfTokenKind.Real:
                operand = new PdfContentOperand(PdfContentOperandKind.Real, token.Start, token.End, token.Real);
                return true;

            case PdfTokenKind.Name:
                operand = new PdfContentOperand(PdfContentOperandKind.Name, token.Start, token.End);
                return true;

            case PdfTokenKind.LiteralString or PdfTokenKind.HexString:
                // Closed, a string's token is longer than its text by both its delimiters.
                if (token.End - token.Start != token.Text.Length + 2)
                {
                    EndsInToken = true;
                    Report(Reports.Truncated, PdfDiagnosticCode.SyntaxTruncatedObject, "The content ends in a string nothing closes", token.Start);
                }

                operand = new PdfContentOperand(PdfContentOperandKind.String, token.Start, token.End);
                return true;

            case PdfTokenKind.ArrayStart or PdfTokenKind.DictionaryStart:
                operand = new PdfContentOperand(
                    token.Kind == PdfTokenKind.ArrayStart ? PdfContentOperandKind.Array : PdfContentOperandKind.Dictionary, token.Start, SkipContainer(ref lexer, token.Start));
                return true;

            default:
                return false;
        }
    }

    /// <summary>Passes over the container open, and gives where it ends: at its closing delimiter, or at the operator or the end of the content met inside it.</summary>
    private int SkipContainer(ref PdfLexer lexer, int start)
    {
        var open = 1;

        while (true)
        {
            var token = lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.ArrayStart or PdfTokenKind.DictionaryStart:
                    open++;
                    break;

                case PdfTokenKind.ArrayEnd or PdfTokenKind.DictionaryEnd:
                    if (--open == 0)
                    {
                        return token.End;
                    }

                    break;

                case PdfTokenKind.Keyword when token.IsKeyword("R"u8):
                    Report(Reports.Reference, PdfDiagnosticCode.SyntaxUnexpectedToken, "An array or a dictionary holds a reference, which content may not (ISO 32000-1, 7.8.2): it leads to nothing", token.Start);
                    break;

                case PdfTokenKind.Keyword when !IsConstant(token):
                    lexer.Position = token.Start;
                    Report(Reports.UnexpectedToken, PdfDiagnosticCode.SyntaxUnexpectedToken, "An operator comes inside an array or a dictionary, which ends there", token.Start);
                    return token.Start;

                case PdfTokenKind.EndOfInput:
                    EndsInToken = true;
                    Report(Reports.Truncated, PdfDiagnosticCode.SyntaxTruncatedObject, "The content ends in an array or a dictionary nothing closes", start);
                    return token.Start;

                default:
                    break;
            }
        }
    }

    private void Push(PdfContentOperand operand)
    {
        if (_count < MaxOperands)
        {
            _operands![_count++] = operand;
            return;
        }

        Report(
            Reports.OperandsDropped,
            PdfDiagnosticCode.ContentOperandsDropped,
            OperandsDropped,
            operand.Start);
    }

    private void Report(Reports kind, PdfDiagnosticCode code, string what, int at)
    {
        if ((_reported & kind) == 0)
        {
            _reported |= kind;
            _diagnostics.Warn(code, string.Create(CultureInfo.InvariantCulture, $"{what}: first at byte {at} of the decoded content."));
        }
    }
}
