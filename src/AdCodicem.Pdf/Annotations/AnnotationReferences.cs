using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Takes out of the annotations that stay on a page, and of the page's own actions, what names one taken out of it: the popup that shows them, what they answer, and the
/// annotation an action of theirs plays, hides or moves in.
/// </summary>
/// <remarks>
/// An action, a list of actions or of targets that is an object of its own is read once for the document, whatever the number of annotations and
/// actions that name it, through whatever chains, a chain that loops included. Every walk is over stacks on the heap.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="removed">The annotations taken out.</param>
internal sealed class AnnotationReferences(PdfDocument document, HashSet<PdfObjectId> removed)
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AA = PdfName.Get("AA");
    private static readonly PdfName AN = PdfName.Get("AN");
    private static readonly PdfName Annotation = PdfName.Get("Annotation");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName TA = PdfName.Get("TA");

    /// <summary>What names an annotation in an action: <c>/AN</c> plays in one, <c>/TA</c> moves in one, <c>/Annotation</c> plays one, <c>/T</c> hides one.</summary>
    private static readonly PdfName[] s_targets = [AN, TA, Annotation, AnnotationKeys.T];

    private readonly HashSet<PdfObjectId> _read = [];
    private readonly Stack<(PdfObjectId Id, Role Role)> _named = new();
    private readonly Stack<(PdfObject Container, Role Role)> _pending = new();
    private readonly HashSet<PdfObject> _reached = new(ReferenceEqualityComparer.Instance);

    /// <summary>What a container is where it is held.</summary>
    private enum Role
    {
        /// <summary>An annotation.</summary>
        Annotation,

        /// <summary>A page, whose <c>/AA</c> alone is gone through.</summary>
        Page,

        /// <summary>An <c>/AA</c>: an action for each event.</summary>
        Events,

        /// <summary>An action, or an array of actions.</summary>
        Action,

        /// <summary>An array of annotations an action hides.</summary>
        Targets,
    }

    /// <summary>Gives <paramref name="annotation"/> without what it names of those taken out; null where it names none.</summary>
    public PdfDictionary? Without(PdfDictionary annotation) => (PdfDictionary?)Dropped(annotation, Role.Annotation);

    /// <summary>Gives <paramref name="page"/> with actions of its own that name none of those taken out; null where they name none.</summary>
    public PdfDictionary? WithoutInPage(PdfDictionary page) => (PdfDictionary?)Dropped(page, Role.Page);

    /// <summary>
    /// Takes what names an annotation taken out from the actions of their own that the annotations given so far lead to, and gives how many named one.
    /// </summary>
    public int DropFromActions()
    {
        var count = 0;

        while (_named.TryPop(out var named))
        {
            if (document.GetObject(named.Id) is (PdfDictionary or PdfArray) and var held && Dropped(held, named.Role) is { } kept)
            {
                document.SetObject(named.Id, kept);
                count++;
            }
        }

        return count;
    }

    private PdfObject? Dropped(PdfObject held, Role role)
    {
        if (!Walk(held, role, drops: false))
        {
            return null;
        }

        // A copy holds copies of what is written in it, which are ours to change.
        PdfObject kept = held is PdfArray array ? array.Clone() : ((PdfDictionary)held).Clone();
        _ = Walk(kept, role, drops: true);
        return kept;
    }

    /// <summary>Goes through what <paramref name="root"/> holds, and tells whether it names an annotation taken out, which it drops where <paramref name="drops"/>.</summary>
    private bool Walk(PdfObject root, Role role, bool drops)
    {
        var names = false;
        Enter(root, role);

        while (_pending.TryPop(out var item))
        {
            switch (item)
            {
                case (PdfDictionary annotation, Role.Annotation):
                    names |= Drop(annotation, AnnotationKeys.Popup, drops) | Drop(annotation, AnnotationKeys.IRT, drops);
                    Enter(annotation.GetRaw(A), Role.Action);
                    Enter(annotation.GetRaw(AA), Role.Events);
                    break;
                case (PdfDictionary page, Role.Page):
                    Enter(page.GetRaw(AA), Role.Events);
                    break;
                case (PdfDictionary events, Role.Events):
                    foreach (var (_, action) in events)
                    {
                        Enter(action, Role.Action);
                    }

                    break;
                case (PdfDictionary action, Role.Action):
                    foreach (var key in s_targets)
                    {
                        names |= Drop(action, key, drops);
                    }

                    Enter(action.GetRaw(AnnotationKeys.T), Role.Targets);
                    Enter(action.GetRaw(Next), Role.Action);
                    break;
                case (PdfArray actions, Role.Action):
                    foreach (var action in actions)
                    {
                        Enter(action, Role.Action);
                    }

                    break;
                case (PdfArray targets, Role.Targets):
                    for (var i = targets.Count - 1; i >= 0; i--)
                    {
                        if (IsRemoved(targets[i]))
                        {
                            names = true;

                            if (drops)
                            {
                                targets.RemoveAt(i);
                            }
                        }
                    }

                    break;
            }
        }

        _reached.Clear();
        return names;
    }

    /// <summary>Has the walk go through <paramref name="value"/> where it is written there, or notes the object it names, for <see cref="DropFromActions"/>.</summary>
    private void Enter(PdfObject? value, Role role)
    {
        if (value is PdfReference reference)
        {
            if (_read.Add(reference.Target()))
            {
                _named.Push((reference.Target(), role));
            }
        }
        else if (value is PdfDictionary or PdfArray && _reached.Add(value))
        {
            _pending.Push((value, role));
        }
    }

    private bool Drop(PdfDictionary held, PdfName key, bool drops)
    {
        if (!IsRemoved(held.GetRaw(key)))
        {
            return false;
        }

        if (drops)
        {
            _ = held.Remove(key);
        }

        return true;
    }

    private bool IsRemoved(PdfObject? value) => value is PdfReference reference && removed.Contains(reference.Target());
}
