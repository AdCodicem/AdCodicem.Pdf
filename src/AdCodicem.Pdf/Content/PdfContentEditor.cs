using System.Buffers;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Takes out of a content stream what some of its marked-content sections, and some of the XObjects it draws, paint, and leaves
/// the rest drawn exactly as it was (ISO 32000-1, 8.11.3.2 and 14.6).
/// </summary>
/// <remarks>
/// <para>
/// A viewer executes the operators of a section it does not show, and paints nothing: what comes after is drawn with the state they set.
/// So every operator of the graphics and the text state stays, unless the section saves the state before it and restores it after; what paints goes, a path with it unless it is made a clip; and text taken out
/// leaves the distance it moved, before the first text that stays on its line. That distance comes from the font's widths.
/// </para>
/// <para>
/// What stays is copied as it is written, never read and written again: an operator the library does not know, a comment and a number
/// are the ones the file has. An operator it does not know, in a section taken out, goes.
/// </para>
/// <para>
/// A section left with nothing it painted goes too, so that the structure tree may forget it (<see cref="PdfContentEdited.Rewritten.EmptiedMarks"/>).
/// </para>
/// <para>
/// The content is as hostile as the file: it is read once, in order; what is kept for it grows with its length alone; and nothing recurses.
/// </para>
/// </remarks>
internal ref struct PdfContentEditor : IDisposable
{
    private static readonly SearchValues<byte> WhiteSpace = SearchValues.Create("\0\t\n\f\r "u8);

    private readonly ReadOnlyMemory<byte> _content;
    private readonly IPdfContentEdit _edit;
    private readonly PdfContentStates _states;
    private readonly PdfContentSegments _segments;
    private readonly Stack<Section> _sections = new();

    /// <summary>The states saved since what is taken out began: whether in a text object or a path, or with a clip to come, and the number of the run that saves each.</summary>
    private readonly Stack<(bool IsApart, int Run)> _saved = new();
    private readonly HashSet<int> _painted = new(SeededComparer.Instance);
    private readonly HashSet<int> _emptied = new(SeededComparer.Instance);
    private readonly PdfInlineImageEnd _imageEnd = new();
    private PdfContentReader _reader;

    /// <summary>Where the operation before the one read ends.</summary>
    private int _end;

    /// <summary>How many of the sections open are taken out: what is read is not painted where there is one.</summary>
    private int _hidden;

    /// <summary>How many operations that paint stay, and how many were taken out.</summary>
    private long _stays;
    private long _goes;
    private bool _hasChanged;

    /// <summary>The number of the run the path being built starts at, or -1 where none is, or where something else was written since.</summary>
    private int _path = -1;
    private bool _isPathBegun;
    private bool _isClip;

    /// <summary>How far the text taken out moved, past what was written for it, on the line.</summary>
    private double _pending;
    private bool _isPendingGuessed;
    private bool _isTextGuessed;

    /// <summary>Whether text taken out of the text object was to clip.</summary>
    private bool _tookClip;
    private bool _isClipWidened;
    private bool _isInText;

    /// <summary>Whether what follows depends on what came before otherwise than through the graphics state.</summary>
    private readonly bool IsApart => _isInText || _isPathBegun || _isClip;

    private PdfContentEditor(ReadOnlyMemory<byte> content, IPdfContentEdit edit, PdfContentTextState start, PdfDiagnostics diagnostics)
    {
        _content = content;
        _edit = edit;
        _states = new PdfContentStates(edit, start);
        _segments = new PdfContentSegments(content.Length);
        _reader = new PdfContentReader(content, diagnostics);
    }

    /// <summary>A marked-content section open.</summary>
    /// <param name="IsRemoved">Whether what it holds is taken out.</param>
    /// <param name="IsWritten">Whether its operators are.</param>
    /// <param name="Run">The number of the run its first operator is.</param>
    /// <param name="Mark">Its number in the structure tree.</param>
    /// <param name="Stayed">What stayed before it.</param>
    /// <param name="Went">What went before it.</param>
    private readonly record struct Section(bool IsRemoved, bool IsWritten, int Run, int? Mark, long Stayed, long Went);

    /// <summary>Edits <paramref name="content"/>, decoded and joined.</summary>
    /// <param name="content">The content: a page's streams as the one sequence they are, or a form's.</param>
    /// <param name="edit">What is to be taken out.</param>
    /// <param name="start">The text state it starts with.</param>
    /// <param name="diagnostics">Receives what reading the content meets.</param>
    public static PdfContentEdited Edit(ReadOnlyMemory<byte> content, IPdfContentEdit edit, PdfContentTextState start, PdfDiagnostics diagnostics)
    {
        using var editor = new PdfContentEditor(content, edit, start, diagnostics);
        return editor.Run();
    }

    /// <summary>Gives back what the reader rented.</summary>
    public void Dispose() => _reader.Dispose();

    private PdfContentEdited Run()
    {
        while (_reader.Read())
        {
            var kind = PdfContentOperators.KindOf(_reader.Operator);

            if (kind == PdfContentOperatorKind.InlineImage && _reader.Image.Guessed && (_hidden > 0 || HoldsMark(_reader.Image)) && !IsImageEndSure())
            {
                return PdfContentEdited.Uncertain.Instance;
            }

            Take(kind);
            _end = _reader.End;
        }

        if (_hidden == 0)
        {
            _segments.Keep(_end, _content.Length);
        }

        while (_sections.TryPop(out var section))
        {
            _ = Settle(section);
        }

        if (!_hasChanged)
        {
            return PdfContentEdited.Unchanged.Instance;
        }

        _emptied.ExceptWith(_painted);
        return new PdfContentEdited.Rewritten(_segments.ToPatch(), [.. _emptied.Order()], _isTextGuessed, _isClipWidened);
    }

    private void Take(PdfContentOperatorKind kind)
    {
        switch (kind)
        {
            case PdfContentOperatorKind.MarkedContentBegin:
                Open(PdfContentSection.Kept, mark: null);
                break;

            case PdfContentOperatorKind.MarkedContentBeginWithProperties:
                Open();
                break;

            case PdfContentOperatorKind.MarkedContentEnd:
                Close();
                break;

            case PdfContentOperatorKind.PathConstruction:
                if (!_isPathBegun)
                {
                    (_isPathBegun, _path) = (true, _segments.Part());
                }

                KeepRead();
                break;

            case PdfContentOperatorKind.Clip:
                _isClip = true;
                KeepRead();
                break;

            case PdfContentOperatorKind.PathPainting or PdfContentOperatorKind.PathEnd:
                EndPath(kind);
                break;

            case PdfContentOperatorKind.Shading or PdfContentOperatorKind.InlineImage or PdfContentOperatorKind.Unknown:
                Paint(isDrawn: true);
                break;

            case PdfContentOperatorKind.XObject:
                Paint(_reader.Operands is not [.., { Kind: PdfContentOperandKind.Name } name] || _edit.Draws(_reader.ToName(name)));
                break;

            case PdfContentOperatorKind.MarkedPoint:
                if (_hidden > 0)
                {
                    Drop();
                }
                else
                {
                    // It paints nothing, but the section it is in holds it still.
                    _stays++;
                    KeepRead();
                }

                break;

            case PdfContentOperatorKind.TextShow or PdfContentOperatorKind.TextShowAdjusted or PdfContentOperatorKind.TextNextLineShow or PdfContentOperatorKind.TextSpacedNextLineShow:
                Show(kind);
                break;

            case PdfContentOperatorKind.Save:
                var run = _segments.Part();
                SetState(kind);

                if (_hidden > 0)
                {
                    _saved.Push((IsApart, run));
                }

                break;

            case PdfContentOperatorKind.Restore:
                SetState(kind);
                Restore();
                break;

            default:
                SetState(kind);
                break;
        }
    }

    /// <summary>
    /// Takes back what was kept since the state restored was saved, where both are in what is taken out: it painted nothing, and what it set is no more. Not in a text object,
    /// whose place on the page no state holds.
    /// </summary>
    private void Restore()
    {
        if (_saved.TryPop(out var saved) && !saved.IsApart && !IsApart)
        {
            Drop();
            _segments.TakeBack(saved.Run);
        }
    }

    /// <summary>Tells whether the data taken for an image's, whose end was guessed, holds what may start or end a section.</summary>
    private readonly bool HoldsMark(PdfContentImage image)
    {
        var data = _content.Span[image.DataStart..image.DataEnd];
        return data.IndexOf("BDC"u8) >= 0 || data.IndexOf("BMC"u8) >= 0 || data.IndexOf("EMC"u8) >= 0;
    }

    /// <summary>Tells whether the image read, whose end was guessed, says itself that it ends there (<see cref="PdfInlineImageEnd"/>).</summary>
    private readonly bool IsImageEndSure()
    {
        const int MarkerLength = 2;
        var content = _content.Span;
        var start = _reader.Image.DataStart;

        // One without an EI runs to the end of the content: whether something follows it, nothing tells.
        return !_reader.EndsInToken
            && _imageEnd.IsSure(content[start..(_reader.End - MarkerLength)], _reader.ImageEncoding, isStartSure: !content[..start].EndsWith("\r\n"u8));
    }

    // What stays and what goes.

    /// <summary>Keeps the operation read: as it is written, with what comes before it, or alone where that is taken out.</summary>
    private void KeepRead()
    {
        if (_hidden == 0)
        {
            _segments.Keep(_end, _reader.End);
            return;
        }

        // Alone: what is between its operands, and what it does not take, was in what is taken out.
        var operands = _reader.Operands;
        var name = _reader.Operator;
        var taken = PdfContentOperators.OperandsOf(name);

        if (operands.Length <= taken && IsPlain(operands))
        {
            _segments.Keep(operands.IsEmpty ? _reader.Position : operands[0].Start, _reader.End);
            return;
        }

        foreach (var operand in operands.Length > taken ? operands[^taken..] : operands)
        {
            switch (operand.Kind)
            {
                case PdfContentOperandKind.Integer or PdfContentOperandKind.Real or PdfContentOperandKind.Name:
                    _segments.Keep(operand.Start, operand.End);
                    break;
                case PdfContentOperandKind.Array when name is [(byte)'d']:
                    WriteDashes((PdfArray)_reader.ToObject(operand));
                    break;
            }
        }

        _segments.Keep(_reader.Position, _reader.End);
    }

    /// <summary>Tells whether <paramref name="operands"/>, those of the operation read, are numbers and names with nothing but white space after each.</summary>
    private readonly bool IsPlain(ReadOnlySpan<PdfContentOperand> operands)
    {
        for (var i = 0; i < operands.Length; i++)
        {
            if (operands[i].Kind is not (PdfContentOperandKind.Integer or PdfContentOperandKind.Real or PdfContentOperandKind.Name)
                || _content.Span[operands[i].End..(i + 1 < operands.Length ? operands[i + 1].Start : _reader.Position)].ContainsAnyExcept(WhiteSpace))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the lengths <paramref name="dashes"/> has, with nothing else it may hold.</summary>
    private readonly void WriteDashes(PdfArray dashes)
    {
        Span<byte> number = stackalloc byte[PdfReal.MaxFormattedLength];
        _segments.Write("["u8);

        foreach (var dash in dashes)
        {
            if (dash.AsNumber() is { } length)
            {
                _segments.Write(number[..(dash is PdfInteger ? ContentNumber.Format(length, number) : PdfReal.Format(length, number))]);
                _segments.Write(" "u8);
            }
        }

        _segments.Write("]"u8);
    }

    private void Drop() => _hasChanged = true;

    private void Paint(bool isDrawn)
    {
        if (isDrawn && _hidden == 0)
        {
            Stay();
            KeepRead();
        }
        else
        {
            _goes++;
            Drop();
        }
    }

    private void Stay()
    {
        _stays++;
        _isClipWidened |= _states.Current.LostClip;
    }

    private void EndPath(PdfContentOperatorKind kind)
    {
        if (_hidden == 0)
        {
            if (kind == PdfContentOperatorKind.PathPainting)
            {
                Stay();
            }

            KeepRead();
        }
        else
        {
            _goes += kind == PdfContentOperatorKind.PathPainting ? 1 : 0;

            if (!_isPathBegun || _isClip || _path < 0)
            {
                if (kind == PdfContentOperatorKind.PathEnd)
                {
                    KeepRead();
                }
                else
                {
                    Drop();
                    _segments.Write("n\n"u8);
                }
            }
            else
            {
                Drop();
                _segments.TakeBack(_path);
            }
        }

        (_isPathBegun, _isClip, _path) = (false, false, -1);
    }

    // The sections.

    /// <summary>Opens the section read, which has a property list.</summary>
    private void Open()
    {
        switch (_reader.Operands)
        {
            case [.., { Kind: PdfContentOperandKind.Name } tag, { Kind: PdfContentOperandKind.Name } list]:
                var properties = _reader.ToName(list);
                Open(_edit.SectionOf(_reader.ToName(tag), properties), _edit.MarkOf(properties));
                break;
            case [.., { Kind: PdfContentOperandKind.Dictionary } list]:
                Open(PdfContentSection.Kept, PdfContentMark.In(_content.Span[list.Start..list.End]));
                break;
            default:
                Open(PdfContentSection.Kept, mark: null);
                break;
        }
    }

    private void Open(PdfContentSection section, int? mark)
    {
        // A path is not to be taken back with an operator that came inside it, which no valid content has.
        _path = -1;
        var run = _segments.Part();
        var isWritten = false;
        var isRemoved = false;

        if (_hidden > 0)
        {
            Drop();
        }
        else
        {
            isWritten = section == PdfContentSection.Kept;
            isRemoved = section == PdfContentSection.Removed;

            if (isWritten)
            {
                KeepRead();
            }
            else
            {
                Drop();
            }

            _ = _segments.Part();
        }

        _hidden += _hidden > 0 || isRemoved ? 1 : 0;
        _sections.Push(new Section(isRemoved, isWritten, run, mark, _stays, _goes));
    }

    private void Close()
    {
        _path = -1;

        if (!_sections.TryPop(out var section))
        {
            // It answers none, and ends none.
            KeepRead();
            return;
        }

        if (Settle(section))
        {
            KeepRead();
        }
        else
        {
            Drop();
        }

        _hidden -= _hidden > 0 ? 1 : 0;

        if (_hidden == 0)
        {
            _saved.Clear();
        }
    }

    /// <summary>Says whether <paramref name="section"/>, which ends, is still one, and takes its first operator out where nothing it painted is left.</summary>
    private readonly bool Settle(Section section)
    {
        var isEmptied = _stays == section.Stayed && _goes > section.Went;

        if (section.Mark is { } mark)
        {
            _ = (section.IsWritten && !isEmptied ? _painted : _emptied).Add(mark);
        }

        if (section.IsWritten && isEmptied)
        {
            _segments.LeaveOut(section.Run);
        }

        return section.IsWritten && !isEmptied;
    }

    // Text and its state.

    private void SetState(PdfContentOperatorKind kind)
    {
        // What a graphics state sets inside a path is no part of it, and stays where it is.
        _path = -1;
        var after = _states.After(kind, _reader);

        if (_pending != 0 && after.IsVertical != _states.Current.IsVertical)
        {
            // A move across is not written once text runs down.
            Move();
            _isPendingGuessed |= _pending != 0;
            _pending = 0;
        }

        // What was measured and what makes up for it are then not under the same scaling.
        _isPendingGuessed |= _pending != 0 && after.IsScaleInherited != _states.Current.IsScaleInherited;

        if (kind is PdfContentOperatorKind.TextBegin or PdfContentOperatorKind.TextEnd || (kind == PdfContentOperatorKind.TextPosition && Places()))
        {
            (_pending, _isPendingGuessed) = (0, false);
        }

        _isInText = kind == PdfContentOperatorKind.TextBegin || (_isInText && kind != PdfContentOperatorKind.TextEnd);

        if (kind == PdfContentOperatorKind.TextEnd)
        {
            after = after with { LostClip = after.LostClip || _tookClip };
            _tookClip = false;
        }

        _states.Apply(kind, after);
        KeepRead();
    }

    /// <summary>Tells whether the operator read, which gives text a place, has the numbers it takes: a viewer passes over one that lacks some.</summary>
    private readonly bool Places()
    {
        var count = _reader.Operator[1] switch
        {
            (byte)'*' => 0,
            (byte)'m' => 6,
            _ => 2,
        };

        var operands = _reader.Operands;

        if (operands.Length < count)
        {
            return false;
        }

        foreach (var operand in operands[^count..])
        {
            if (operand.Kind is not (PdfContentOperandKind.Integer or PdfContentOperandKind.Real))
            {
                return false;
            }
        }

        return true;
    }

    private void Show(PdfContentOperatorKind kind)
    {
        _path = -1;
        var isNext = kind is PdfContentOperatorKind.TextNextLineShow or PdfContentOperatorKind.TextSpacedNextLineShow;
        _states.Apply(kind, _states.After(kind, _reader));

        if (isNext)
        {
            (_pending, _isPendingGuessed) = (0, false);
        }

        if (_hidden == 0)
        {
            Stay();
            Move();
            _isTextGuessed |= _isPendingGuessed;
            KeepRead();
            return;
        }

        _goes++;
        Drop();
        _tookClip |= _states.Current.Clips;

        if (kind == PdfContentOperatorKind.TextSpacedNextLineShow && _reader.Operands is [.., var word, var character, _] && PdfContentStates.IsNumber(word) && PdfContentStates.IsNumber(character))
        {
            var content = _content.Span;
            _segments.Write(content[word.Start..word.End]);
            _segments.Write(" Tw "u8);
            _segments.Write(content[character.Start..character.End]);
            _segments.Write(" Tc\n"u8);
        }

        if (isNext)
        {
            _segments.Write("T*\n"u8);
        }

        if (_reader.Operands is [.., var shown])
        {
            Measure(_reader.ToObject(shown));
        }
    }

    /// <summary>Adds how far <paramref name="shown"/>, a string or an array of them and of numbers, moves.</summary>
    private void Measure(PdfObject shown)
    {
        switch (shown)
        {
            case PdfString text:
                Measure(text);
                break;
            case PdfArray pieces:
                foreach (var piece in pieces)
                {
                    if (piece is PdfString text)
                    {
                        Measure(text);
                    }
                    else if (piece.AsNumber() is { } number)
                    {
                        _pending += number * _states.Current.Unit;
                    }
                }

                break;
            default:
                break;
        }
    }

    private void Measure(PdfString text)
    {
        if (_states.Current.Font is not { } font)
        {
            _isPendingGuessed |= text.Length > 0;
            return;
        }

        var advance = font.Measure(text.Bytes.Span);
        _isPendingGuessed |= !_states.Current.Knows(advance);
        _pending += _states.Current.Move(advance);
    }

    /// <summary>Writes how far the text taken out moved, before text that stays; not where the text state gives text no extent, and what comes next is not seen.</summary>
    private void Move()
    {
        if (_pending == 0 || _states.Current.Unit == 0)
        {
            return;
        }

        var thousandths = _pending / _states.Current.Unit;
        _pending = 0;

        if (!ContentNumber.IsWritable(thousandths))
        {
            _isPendingGuessed = true;
            return;
        }

        Span<byte> number = stackalloc byte[ContentNumber.MaxLength];
        var length = ContentNumber.Format(thousandths, number);

        if (number[..length].SequenceEqual("0"u8))
        {
            return;
        }

        // Viewers take a number that follows no text for a move across, even where text runs down.
        _segments.Write(_states.Current.IsVertical ? "[<>"u8 : "["u8);
        _segments.Write(number[..length]);
        _segments.Write("] TJ\n"u8);
    }
}
