using System.Buffers;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// What content leaves open, or takes from what comes before it: what whoever adds content after it, or around it, has to answer.
/// </summary>
/// <remarks>
/// A page restores nothing for what is added to it: Chromium and ReportLab open with a transformation outside any <c>q</c> that
/// holds to the end, PDFKit leaves a state saved, and content cut short ends in a text object.
/// </remarks>
/// <param name="UnansweredRestores">How many <c>Q</c> answer no <c>q</c> of the content: how far below where it began it takes the graphics states saved.</param>
/// <param name="OpenSaves">How many <c>q</c> nothing answers.</param>
/// <param name="EndsInText">Whether it ends in a text object.</param>
/// <param name="UnansweredMarkEnds">How many <c>EMC</c> answer no marked content of its own.</param>
/// <param name="OpenMarkedContent">How many sequences of marked content nothing ends.</param>
/// <param name="TransformsOutsideSaves">Whether a <c>cm</c> outside every <c>q</c> of its own transforms what comes after it.</param>
/// <param name="OpenMarksInText">
/// How many of the open sequences of marked content began inside the text object it ends in: they are closed before it, the others
/// after it.
/// </param>
internal readonly record struct PdfContentBalance(
    int UnansweredRestores, int OpenSaves, bool EndsInText, int UnansweredMarkEnds, int OpenMarkedContent, bool TransformsOutsideSaves,
    int OpenMarksInText = 0)
{
    /// <summary>Gets a value indicating whether it takes no state saved before it, and leaves nothing open: it may stand alone.</summary>
    public bool StandsAlone => this is { UnansweredRestores: 0, OpenSaves: 0, EndsInText: false, OpenMarkedContent: 0 };

    /// <summary>Gets whether it ends inside a value or an inline image (<see cref="PdfContentReader.EndsInToken"/>), which nothing added after it is sure to end.</summary>
    public bool EndsInToken { get; init; }

    /// <summary>Gets whether an inline image in it ends where what comes after it told (<see cref="PdfContentImage.Guessed"/>).</summary>
    public bool IsGuessed { get; init; }

    /// <summary>Gets how many of <see cref="UnansweredRestores"/> come before the last <c>cm</c> outside every <c>q</c> of its own.</summary>
    public int RestoresBeforeTransform { get; init; }

    /// <summary>Gives the balance of this content with content of balance <paramref name="next"/> after it, where this ends after an operator and out of a text object.</summary>
    public PdfContentBalance Then(PdfContentBalance next)
    {
        // A cm outside every q of the content after is outside those of this one once as many Q came before it.
        var transforms = next.TransformsOutsideSaves && next.RestoresBeforeTransform >= OpenSaves;
        return new PdfContentBalance(
            UnansweredRestores + Math.Max(0, next.UnansweredRestores - OpenSaves),
            next.OpenSaves + Math.Max(0, OpenSaves - next.UnansweredRestores),
            next.EndsInText,
            UnansweredMarkEnds + Math.Max(0, next.UnansweredMarkEnds - OpenMarkedContent),
            next.OpenMarkedContent + Math.Max(0, OpenMarkedContent - next.UnansweredMarkEnds),
            TransformsOutsideSaves || transforms,
            next.OpenMarksInText)
        {
            EndsInToken = next.EndsInToken,
            IsGuessed = IsGuessed || next.IsGuessed,
            RestoresBeforeTransform = transforms ? UnansweredRestores + next.RestoresBeforeTransform - OpenSaves : RestoresBeforeTransform,
            HoldsBox = HoldsBox || next.HoldsBox,
            EndsInOperands = next.EndsInOperands,
        };
    }

    /// <summary>
    /// Gets whether a property list written in the content itself gives a bounding box: an artifact's (ISO 32000-1, 14.8.2.2), in the page's own
    /// coordinates, which nothing written before the content moves.
    /// </summary>
    public bool HoldsBox { get; init; }

    /// <summary>Gets whether it ends after operands no operator follows (<see cref="PdfContentReader.EndsInOperands"/>): the first operator after it takes them.</summary>
    public bool EndsInOperands { get; init; }

    /// <summary>Reads <paramref name="content"/>, decoded and joined, and says what it leaves open.</summary>
    public static PdfContentBalance Of(ReadOnlyMemory<byte> content, PdfDiagnostics diagnostics)
    {
        var (restores, saves, ends, marks, inTextMarks) = (0, 0, 0, 0, 0);
        var (inText, transforms, guessed, box) = (false, false, false, false);
        var beforeTransform = 0;
        using var reader = new PdfContentReader(content, diagnostics);

        while (reader.Read())
        {
            box = box || (reader.Operator is [(byte)'B', (byte)'D', (byte)'C'] or [(byte)'D', (byte)'P'] && GivesBox(reader.Operands, content.Span));

            switch (reader.Operator)
            {
                case [(byte)'q']:
                    saves++;
                    break;
                case [(byte)'Q'] when saves > 0:
                    saves--;
                    break;
                case [(byte)'Q']:
                    restores++;
                    break;
                case [(byte)'c', (byte)'m']:
                    transforms |= saves == 0;
                    beforeTransform = saves == 0 ? restores : beforeTransform;
                    break;
                case [(byte)'B', (byte)'I']:
                    guessed |= reader.Image.Guessed;
                    break;
                case [(byte)'B', (byte)'T']:
                    inTextMarks = inText ? inTextMarks : 0;
                    inText = true;
                    break;
                case [(byte)'E', (byte)'T']:
                    inText = false;
                    inTextMarks = 0;
                    break;
                case [(byte)'B', (byte)'M' or (byte)'D', (byte)'C']:
                    marks++;
                    inTextMarks += inText ? 1 : 0;
                    break;
                case [(byte)'E', (byte)'M', (byte)'C'] when marks > 0:
                    marks--;
                    inTextMarks = Math.Max(0, inTextMarks - 1);
                    break;
                case [(byte)'E', (byte)'M', (byte)'C']:
                    ends++;
                    break;
                default:
                    break;
            }
        }

        return new PdfContentBalance(restores, saves, inText, ends, marks, transforms, inTextMarks)
        {
            EndsInToken = reader.EndsInToken,
            IsGuessed = guessed,
            RestoresBeforeTransform = beforeTransform,
            HoldsBox = box,
            EndsInOperands = reader.EndsInOperands,
        };
    }

    /// <summary>Writes the states saved that <see cref="UnansweredRestores"/> take, before the content.</summary>
    public void WriteOpening(IBufferWriter<byte> into) => Repeat(into, "q\n"u8, UnansweredRestores);

    /// <summary>
    /// Writes what closes what the content leaves open, after it: its text object and its marked content, the last opened first, then
    /// the states it saved — none may be restored in a text object.
    /// </summary>
    public void WriteClosing(IBufferWriter<byte> into)
    {
        Repeat(into, "EMC\n"u8, OpenMarksInText);
        Repeat(into, "ET\n"u8, EndsInText ? 1 : 0);
        Repeat(into, "EMC\n"u8, OpenMarkedContent - OpenMarksInText);
        Repeat(into, "Q\n"u8, OpenSaves);
    }

    /// <summary>Whether the last of <paramref name="operands"/>, those of marked content or of a marked point, is a property list that gives a <c>/BBox</c>.</summary>
    private static bool GivesBox(ReadOnlySpan<PdfContentOperand> operands, ReadOnlySpan<byte> content)
    {
        if (operands is not [.., { Kind: PdfContentOperandKind.Dictionary } list])
        {
            return false;
        }

        var written = content[list.Start..list.End];

        // Most lists hold an identifier alone.
        if (written.IndexOf("BBox"u8) < 0 && !written.Contains((byte)'#'))
        {
            return false;
        }

        var lexer = new PdfLexer(written);
        var depth = 0;

        while (lexer.Read() is { Kind: not PdfTokenKind.EndOfInput } token)
        {
            switch (token.Kind)
            {
                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    depth++;
                    break;
                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    depth--;
                    break;
                case PdfTokenKind.Name when depth == 1 && IsBBox(token.Text):
                    var after = lexer.Position;

                    if (IsRectangle(ref lexer))
                    {
                        return true;
                    }

                    lexer.Position = after;
                    break;
                default:
                    break;
            }
        }

        return false;
    }

    /// <summary>Whether a name, as it is written, is <c>BBox</c>.</summary>
    private static bool IsBBox(ReadOnlySpan<byte> name)
    {
        // Each of its four bytes takes three where it is escaped.
        Span<byte> bytes = stackalloc byte[12];
        return name.Length <= bytes.Length && bytes[..PdfStringDecoder.UnescapeName(name, bytes, out _)].SequenceEqual("BBox"u8);
    }

    private static bool IsRectangle(ref PdfLexer lexer)
    {
        if (lexer.Read().Kind != PdfTokenKind.ArrayStart)
        {
            return false;
        }

        for (var number = 0; number < 4; number++)
        {
            if (lexer.Read().Kind is not (PdfTokenKind.Integer or PdfTokenKind.Real))
            {
                return false;
            }
        }

        return lexer.Read().Kind == PdfTokenKind.ArrayEnd;
    }

    private static void Repeat(IBufferWriter<byte> into, ReadOnlySpan<byte> line, int count)
    {
        for (; count > 0; count--)
        {
            into.Write(line);
        }
    }
}
