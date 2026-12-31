using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Takes layers the document no longer lists out of what names them without waiting on them: the actions that show or hide layers (<c>SetOCGState</c>; ISO 32000-1, 12.6.4.12),
/// and what the library's marks say they brought.
/// </summary>
/// <remarks>
/// Actions are looked for where the document holds them: its catalog, its outline, its form, its pages and their annotations, and what follows each. An object is gone through once,
/// whatever number of others name it, and every walk is over a stack on the heap.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="layers">The layers.</param>
/// <param name="weigh">Weighs what was loaded again.</param>
internal sealed class LayerMentions(PdfDocument document, HashSet<PdfObjectId> layers, Action<long> weigh)
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AA = PdfName.Get("AA");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName First = PdfName.Get("First");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName NA = PdfName.Get("NA");
    private static readonly PdfName PA = PdfName.Get("PA");
    private static readonly PdfName PresSteps = PdfName.Get("PresSteps");
    private static readonly PdfName Prev = PdfName.Get("Prev");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName SetOCGState = PdfName.Get("SetOCGState");
    private static readonly PdfName State = PdfName.Get("State");

    /// <summary>The objects gone through, each as what it was held as.</summary>
    private readonly HashSet<(long Number, int Role)> _read = new(SeededComparer.Instance);
    private readonly Stack<(PdfObjectId Id, Role Role)> _named = new();
    private readonly Stack<(PdfObject Container, Role Role)> _pending = new();

    /// <summary>The containers met in the walk of one object: a caller may have one hold itself.</summary>
    private readonly HashSet<PdfObject> _reached = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether each action that is an object of its own did nothing but set the layers, by number, as it was before it was changed.</summary>
    private readonly Dictionary<int, bool> _useless = new(SeededComparer.Instance);

    /// <summary>What each list of states that is an object of its own keeps, by number, as it was before it was changed.</summary>
    private readonly Dictionary<int, States> _states = new(SeededComparer.Instance);

    /// <summary>What a list of states has of the layers.</summary>
    private enum States
    {
        /// <summary>None of them.</summary>
        Untouched,

        /// <summary>Some, and others.</summary>
        Fewer,

        /// <summary>Nothing else.</summary>
        Emptied,
    }

    /// <summary>What a container is where it is held.</summary>
    private enum Role
    {
        /// <summary>The catalog.</summary>
        Catalog,

        /// <summary>The outline, or an item of it.</summary>
        Outline,

        /// <summary>The form.</summary>
        Form,

        /// <summary>A page.</summary>
        Page,

        /// <summary>A step of the presentation of a page (ISO 32000-1, 12.4.4.2).</summary>
        Step,

        /// <summary>The content of a page: a stream, or an array of them.</summary>
        Contents,

        /// <summary>An annotation, a field of the form, or an array of them.</summary>
        Annotations,

        /// <summary>An <c>/AA</c>: an action for each event.</summary>
        Events,

        /// <summary>An action, or an array of actions.</summary>
        Actions,

        /// <summary>The list of states an action sets, an object of its own.</summary>
        States,

        /// <summary>What the library says of its marks (<see cref="PageMarks"/>), or an array of what it says of each.</summary>
        Marks,

        /// <summary>The list of the layers marks brought, an object of its own.</summary>
        Layers,
    }

    /// <summary>Takes them out.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What the document names again and again is more than may be read.</exception>
    public void Drop()
    {
        Enter(document.Trailer.GetRaw(PdfName.Root), Role.Catalog);
        Drain();
        var pages = document.Pages.Listed();

        // As they were listed: an edit has the page tree walked again for whoever asks for a page.
        for (var index = 0; index < pages.Count; index++)
        {
            Name(pages[index].Id, Role.Page);
            Drain();
        }
    }

    private void Drain()
    {
        while (_named.TryPop(out var named))
        {
            weigh(0);

            switch (document.GetObject(named.Id))
            {
                case PdfArray list when Walk(list, named.Role, drops: false):
                    _ = new ObjectPlace(named.Id, []).EditArray(document, kept => Walk(kept, named.Role, drops: true), keepsCopy: true);
                    break;
                case var held when ((held as PdfStream)?.Dictionary ?? held as PdfDictionary) is { } dictionary && Walk(dictionary, named.Role, drops: false):
                    new ObjectPlace(named.Id, []).Edit(document, kept => Walk(kept, named.Role, drops: true), keepsCopy: true);
                    break;
            }
        }
    }

    /// <summary>Goes through what <paramref name="root"/> holds, and tells whether it names the layers, or an action that is to go, which it drops where <paramref name="drops"/>.</summary>
    private bool Walk(PdfObject root, Role role, bool drops)
    {
        var names = false;
        Enter(root, role);

        while (_pending.TryPop(out var item))
        {
            names |= item.Container is PdfArray list ? InArray(list, item.Role, drops) : InDictionary((PdfDictionary)item.Container, item.Role, drops);
        }

        _reached.Clear();
        return names;
    }

    private bool InDictionary(PdfDictionary held, Role role, bool drops)
    {
        switch (role)
        {
            case Role.Catalog:
                Enter(held.GetRaw(PdfName.Outlines), Role.Outline);
                Enter(held.GetRaw(AcroForm), Role.Form);
                Enter(held.GetRaw(AA), Role.Events);

                // An array is a destination.
                return held.GetDictionary(OpenAction) is not null && Action(held, OpenAction, drops);
            case Role.Outline:
                Enter(held.GetRaw(First), Role.Outline);
                Enter(held.GetRaw(Next), Role.Outline);
                return Action(held, A, drops);
            case Role.Form:
                Enter(held.GetRaw(Fields), Role.Annotations);
                return false;
            case Role.Page:
                Enter(held.GetRaw(AA), Role.Events);
                Enter(held.GetRaw(PdfName.Annots), Role.Annotations);
                Enter(held.GetRaw(PdfName.Contents), Role.Contents);
                Enter(held.GetRaw(PresSteps), Role.Step);
                return false;
            case Role.Step:
                Enter(held.GetRaw(Next), Role.Step);
                Enter(held.GetRaw(Prev), Role.Step);
                return Action(held, NA, drops) | Action(held, PA, drops);
            case Role.Contents:
                Enter(held.GetRaw(PageMarks.Key), Role.Marks);
                return false;
            case Role.Annotations:
                Enter(held.GetRaw(AA), Role.Events);
                Enter(held.GetRaw(PdfName.Kids), Role.Annotations);
                Enter(held.GetRaw(PageMarks.Key), Role.Marks);
                return Action(held, A, drops);
            case Role.Events:
                var names = false;

                foreach (var name in held.Select(static entry => entry.Key).ToArray())
                {
                    names |= Action(held, name, drops);
                }

                return names;
            case Role.Actions:
                return (held.GetName(S) == SetOCGState && Shorten(held, State, Role.States, drops)) | Action(held, Next, drops);
            case Role.Marks:
                Enter(held.GetRaw(PageMarks.MarksKey), Role.Marks);
                return Shorten(held, PageMarks.LayersKey, Role.Layers, drops);
            default:
                return false;
        }
    }

    private bool InArray(PdfArray held, Role role, bool drops)
    {
        switch (role)
        {
            case Role.Contents:
                // The record is in the last.
                Enter(held.Count > 0 ? held[^1] : null, role);
                return false;
            case Role.Annotations or Role.Marks:
                foreach (var item in held)
                {
                    Enter(item, role);
                }

                return false;
            case Role.Actions:
                var kept = new PdfArray(held.Count);

                foreach (var action in held)
                {
                    if (!IsUseless(action))
                    {
                        kept.Add(action);
                        Enter(action, role);
                    }
                }

                return kept.Count < held.Count && (!drops || Replace(held, kept));
            case Role.States or Role.Layers:
                return Left(held, role) is { } left && (!drops || Replace(held, left));
            default:
                return false;
        }
    }

    /// <summary>Has the walk go through the action, or the actions, under <paramref name="key"/>, and tells whether it is one to drop.</summary>
    private bool Action(PdfDictionary held, PdfName key, bool drops)
    {
        if (!IsUseless(held.GetRaw(key)))
        {
            Enter(held.GetRaw(key), Role.Actions);
            return false;
        }

        if (drops)
        {
            _ = held.Remove(key);
        }

        return true;
    }

    /// <summary>Whether <paramref name="action"/> sets the layers, no other, and leads to no other action: one that does is kept, setting none.</summary>
    private bool IsUseless(PdfObject? action)
    {
        if (action is not PdfReference reference)
        {
            return Judge(action as PdfDictionary);
        }

        var id = reference.Target();

        if (!_useless.TryGetValue(id.Number, out var known))
        {
            _useless[id.Number] = known = Judge(document.GetObject(id) as PdfDictionary);
        }

        return known;

        bool Judge(PdfDictionary? held) =>
            held.GetName(S) == SetOCGState && held.GetRaw(Next) is null or PdfNull && StatesOf(held.GetRaw(State)) is States.Emptied;
    }

    private States StatesOf(PdfObject? list)
    {
        if (list is not PdfReference reference)
        {
            return Judge(list as PdfArray);
        }

        var id = reference.Target();

        if (!_states.TryGetValue(id.Number, out var known))
        {
            _states[id.Number] = known = Judge(document.GetObject(id) as PdfArray);
        }

        return known;

        States Judge(PdfArray? held) => held is null || Left(held, Role.States) is not { } left ? States.Untouched : left.Count == 0 ? States.Emptied : States.Fewer;
    }

    /// <summary>Takes the layers out of the list under <paramref name="key"/> where it is written there; one that is an object is changed there.</summary>
    private bool Shorten(PdfDictionary held, PdfName key, Role role, bool drops)
    {
        if (held.GetRaw(key) is not PdfArray list)
        {
            if (role is Role.States)
            {
                // What it keeps is known before it is changed.
                _ = StatesOf(held.GetRaw(key));
            }

            Enter(held.GetRaw(key), role);
            return false;
        }

        if (Left(list, role) is not { } left)
        {
            return false;
        }

        if (drops)
        {
            held.Set(key, left);
        }

        return true;
    }

    /// <summary>Gives <paramref name="list"/> without the layers, nor a state that is left with none to set; null where it names none of them.</summary>
    private PdfArray? Left(PdfArray list, Role role)
    {
        if (!list.Any(IsGone))
        {
            return null;
        }

        var left = new PdfArray(list.Count);

        foreach (var item in list)
        {
            if (IsGone(item))
            {
                continue;
            }

            if (role is Role.States && item is PdfName && left.Count > 0 && left[^1] is PdfName)
            {
                left.RemoveAt(left.Count - 1);
            }

            left.Add(item);
        }

        if (role is Role.States && left.Count > 0 && left[^1] is PdfName)
        {
            left.RemoveAt(left.Count - 1);
        }

        return left;
    }

    private static bool Replace(PdfArray held, PdfArray left)
    {
        while (held.Count > 0)
        {
            held.RemoveAt(held.Count - 1);
        }

        foreach (var item in left)
        {
            held.Add(item);
        }

        return true;
    }

    private bool IsGone(PdfObject item) => item is PdfReference reference && (layers.Contains(reference.Id) || layers.Contains(reference.Target()));

    /// <summary>Has the walk go through <paramref name="value"/> where it is written there, or notes the object it names.</summary>
    private void Enter(PdfObject? value, Role role)
    {
        if (value is PdfReference reference)
        {
            Name(reference.Target(), role);
        }
        else if (value is PdfDictionary or PdfArray && _reached.Add(value))
        {
            _pending.Push((value, role));
        }
    }

    private void Name(PdfObjectId id, Role role)
    {
        if (id.Number > 0 && _read.Add((id.Number, (int)role)))
        {
            _named.Push((id, role));
        }
    }
}
