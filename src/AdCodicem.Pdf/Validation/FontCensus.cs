using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The fonts a <c>/Font</c> resource dictionary names anywhere the document draws: the pages and the nodes of the page tree,
/// the form XObjects and tiling patterns they use, Type 3 fonts' own resources, the appearance streams of the pages'
/// annotations, and the interactive form's default resources (<c>/AcroForm /DR</c>) — what the font rules judge.
/// </summary>
/// <remarks>
/// <para>
/// The census keeps object numbers, never values (#168, #309): of a font written as an object, its identifier; of a font
/// written in a resource dictionary, the object that holds the dictionary, how to find the dictionary from it, and its key, so
/// that a rule reads the font again through the document's cache. The objects whose resources it has still to read are kept as
/// numbers too, each read once as what it is named for, whatever names it — a set of numbers stops a form that draws itself, or
/// two that draw each other —, so that what it holds follows the objects the file indexes, which
/// <see cref="PdfReaderLimits.MaxIndexEntries"/> bounds, and not their content. A damaged file may name one object for two
/// things, its page's resources as a page too: it is read as each. A resource dictionary is read where it is written: the page
/// tree's nodes give what their pages inherit, and are read as pages are.
/// </para>
/// <para>
/// The fonts are given in the order of their numbers, then those written in a resource dictionary, by the number of the
/// object that holds it, where it holds it and their key, so that the rules report in one order whatever was read before
/// validating. A font's descendant, a Type 0 font's CIDFont, is judged with it and not listed apart.
/// </para>
/// </remarks>
internal sealed class FontCensus
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName DefaultResources = PdfName.Get("DR");
    private static readonly PdfName Appearance = PdfName.Get("AP");
    private static readonly PdfName Pattern = PdfName.Get("Pattern");
    private static readonly PdfName PatternType = PdfName.Get("PatternType");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Type3 = PdfName.Get("Type3");
    private static readonly PdfName[] AppearanceStates = [PdfName.Get("N"), PdfName.Get("R"), PdfName.Get("D")];

    private readonly PdfFileReader _reader;

    /// <summary>The objects read, by number and what each was read as (<see cref="First"/>).</summary>
    private readonly HashSet<long> _read = new(SeededComparer.Instance);

    /// <summary>The references asked for in a role, by number, role and generation (<see cref="Asked"/>).</summary>
    private readonly HashSet<(long, int)> _asked = new(SeededComparer.Instance);
    private readonly Stack<(int Number, FontHolder Kind)> _work = new();
    private readonly SortedDictionary<int, PdfObjectId> _fonts = [];
    private readonly List<FontEntry> _written = [];

    private FontCensus(PdfDocument document) => _reader = document.Reader;

    /// <summary>Gets the fonts found, in the order the remarks give.</summary>
    public IReadOnlyList<FontEntry> Fonts { get; private set; } = [];

    /// <summary>Counts the fonts of <paramref name="document"/>, whose page tree <paramref name="pages"/> walked.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">Its page tree, walked.</param>
    /// <param name="formResources">Whether to count the interactive form's default resources, which no page draws with as it stands.</param>
    public static FontCensus Run(PdfDocument document, PageTreeWalk pages, bool formResources = true)
    {
        var census = new FontCensus(document);
        census.Walk(document, pages, formResources);
        return census;
    }

    private void Walk(PdfDocument document, PageTreeWalk pages, bool formResources)
    {
        // The holders the page tree walk met, in the order of their numbers: its nodes, then its pages.
        var holders = new List<int>(pages.Nodes.Count + pages.PageIndexes.Count);
        holders.AddRange(pages.Nodes);
        holders.Sort();
        var pageNumbers = new List<int>(pages.PageIndexes.Keys);
        pageNumbers.Sort();

        foreach (var number in holders)
        {
            Claim(number, FontHolder.Resources);
        }

        foreach (var number in pageNumbers)
        {
            Claim(number, FontHolder.Page);
        }

        // The interactive form's default resources, written in the catalog's /AcroForm, which the catalog's number holds.
        if (formResources && document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            Claim(root.Id.Number, FontHolder.Catalog);
        }

        Drain();

        var fonts = new List<FontEntry>(_fonts.Count + _written.Count);

        foreach (var (_, id) in _fonts)
        {
            fonts.Add(new FontEntry(id, 0, FontHolder.None));
        }

        _written.Sort(static (left, right) => left.Holder != right.Holder ? left.Holder.CompareTo(right.Holder)
            : left.Kind != right.Kind ? left.Kind.CompareTo(right.Kind)
            : string.CompareOrdinal(left.Key!.Value, right.Key!.Value));
        fonts.AddRange(_written);
        Fonts = fonts;
    }

    /// <summary>Reads the resources of the objects claimed, and of those their resources lead to, each once.</summary>
    private void Drain()
    {
        while (_work.TryPop(out var item))
        {
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            _reader.Monitor.Check();
            var holder = _reader.GetIndexedObject(item.Number);
            var dictionary = (holder as PdfStream)?.Dictionary ?? holder as PdfDictionary;

            switch (item.Kind)
            {
                case FontHolder.ResourcesObject:
                    ReadResources(item.Number, item.Kind, holder.AsDictionary(), nested: false);
                    break;

                case FontHolder.FontDictionary:
                    ReadFonts(item.Number, item.Kind, holder.AsDictionary(), nested: false);
                    break;

                case FontHolder.Catalog:
                    ReadResources(item.Number, item.Kind, dictionary.GetRaw(AcroForm).AsDictionary().GetRaw(DefaultResources), nested: false);
                    break;

                case FontHolder.Page:
                    ReadResources(item.Number, FontHolder.Resources, dictionary.GetRaw(PdfName.Resources), nested: false);
                    ReadAnnotations(dictionary);
                    break;

                default:
                    ReadResources(item.Number, item.Kind, dictionary.GetRaw(PdfName.Resources), nested: false);
                    break;
            }
        }
    }

    /// <summary>
    /// Gives the resource dictionary object <paramref name="holder"/> holds as a holder of <paramref name="kind"/>: a page's,
    /// a node's, a form's, a pattern's or a Type 3 font's <c>/Resources</c>, or the catalog's <c>/AcroForm /DR</c>.
    /// </summary>
    internal static PdfDictionary? ResourcesOf(PdfObject holder, FontHolder kind)
    {
        var dictionary = holder switch
        {
            PdfStream stream => stream.Dictionary,
            PdfDictionary plain => plain,
            _ => null,
        };

        return kind == FontHolder.Catalog
            ? dictionary.GetDictionary(AcroForm).GetDictionary(DefaultResources)
            : dictionary.GetDictionary(PdfName.Resources);
    }

    /// <summary>
    /// Records the fonts a resource dictionary names, and claims the forms, patterns and Type 3 fonts that hold more: each
    /// dictionary written as an object read once, whatever names it — the <c>/Resources</c>, and its <c>/Font</c>,
    /// <c>/XObject</c> and <c>/Pattern</c> —, so that pages that share one cost it once.
    /// </summary>
    /// <param name="owner">The object that holds <paramref name="raw"/> as <paramref name="kind"/> says.</param>
    /// <param name="kind">Where <paramref name="owner"/> holds it.</param>
    /// <param name="raw">The resource dictionary as written: a reference, a dictionary, or anything else.</param>
    /// <param name="nested">
    /// Whether the dictionary is a Type 3 font's written inside another resource dictionary: the fonts written in it have no
    /// object to be found again from, and are not recorded; those it names as objects are.
    /// </param>
    /// <remarks>
    /// A dictionary written as an object is claimed, not read from here: the resources of a Type 3 font written in place may
    /// name those that hold another, and so on for as many objects as the file has, which would take as much of the stack.
    /// </remarks>
    private void ReadResources(int owner, FontHolder kind, PdfObject? raw, bool nested)
    {
        if (raw is PdfReference reference)
        {
            ClaimDictionary(reference, Reading.Resources, FontHolder.ResourcesObject);
        }
        else if (raw is PdfDictionary resources)
        {
            if (resources.GetRaw(PdfName.Font) is PdfReference fonts)
            {
                ClaimDictionary(fonts, Reading.Fonts, FontHolder.FontDictionary);
            }
            else
            {
                ReadFonts(owner, kind, resources.GetRaw(PdfName.Font) as PdfDictionary, nested);
            }

            ClaimStreams(resources.GetRaw(PdfName.XObject), Reading.XObjects, Role.XObject, IsForm);
            ClaimStreams(resources.GetRaw(Pattern), Reading.Patterns, Role.Pattern, IsTilingPattern);
        }
    }

    /// <summary>
    /// Records the fonts of a <c>/Font</c> dictionary, and claims what the Type 3 ones hold; the parameters are those of
    /// <see cref="ReadResources"/>.
    /// </summary>
    private void ReadFonts(int owner, FontHolder kind, PdfDictionary? fonts, bool nested)
    {
        if (fonts is null)
        {
            return;
        }

        foreach (var (key, value) in fonts)
        {
            if (value is PdfReference reference)
            {
                // A font that names no object the file holds, or one that is no dictionary, is the object rules' to judge.
                if (Asked(reference.Id, Role.Font) && _reader.GetObject(reference.Id) is PdfDictionary font)
                {
                    _fonts[reference.Id.Number] = reference.Id;

                    if (font.GetName(PdfName.Subtype) == Type3 && First(reference.Id.Number, Reading.Holder))
                    {
                        _work.Push((reference.Id.Number, FontHolder.Resources));
                    }
                }
            }
            else if (value is PdfDictionary written && !nested)
            {
                _written.Add(new FontEntry(default, owner, kind, key));

                // A Type 3 font written here holds resources of its own, read in place: what they name as objects.
                if (written.GetName(PdfName.Subtype) == Type3)
                {
                    ReadResources(owner, kind, written.GetRaw(PdfName.Resources), nested: true);
                }
            }
        }
    }

    /// <summary>
    /// Claims each stream a dictionary of named resources names that <paramref name="holds"/> says holds resources, the
    /// dictionary and each object it names read once.
    /// </summary>
    private void ClaimStreams(PdfObject? raw, Reading reading, Role role, Func<PdfStream, bool> holds)
    {
        if (raw is PdfReference reference && !FirstNamed(reference, reading, out _))
        {
            return;
        }

        if (raw.AsDictionary() is not { } entries)
        {
            return;
        }

        foreach (var (_, value) in entries)
        {
            // Asked once a role, and marked read only once it is known to hold resources: a stream or a font named in another
            // role is read in that role.
            if (value is PdfReference each && Asked(each.Id, role) && _reader.GetObject(each.Id) is PdfStream stream &&
                holds(stream) && First(each.Id.Number, Reading.Holder))
            {
                _work.Push((each.Id.Number, FontHolder.Resources));
            }
        }
    }

    /// <summary>Claims the appearance streams of each annotation <paramref name="page"/> lists, each object read once.</summary>
    private void ReadAnnotations(PdfDictionary? page)
    {
        var raw = page.GetRaw(PdfName.Annots);

        if ((raw is PdfReference annotsReference && !FirstNamed(annotsReference, Reading.Annotations, out _)) || raw.AsArray() is not { } annotations)
        {
            return;
        }

        for (var index = 0; index < annotations.Count; index++)
        {
            var element = annotations[index];

            if (element is PdfReference annotationReference && !FirstNamed(annotationReference, Reading.Annotation, out _))
            {
                continue;
            }

            var appearanceRaw = element.AsDictionary().GetRaw(Appearance);

            if ((appearanceRaw is PdfReference appearanceReference && !FirstNamed(appearanceReference, Reading.Appearance, out _)) ||
                appearanceRaw.AsDictionary() is not { } appearance)
            {
                continue;
            }

            foreach (var state in AppearanceStates)
            {
                switch (appearance.GetRaw(state))
                {
                    case PdfReference reference:
                        ClaimAppearance(reference);
                        break;

                    case PdfDictionary byState:
                        ClaimStates(byState);
                        break;
                }
            }
        }
    }

    /// <summary>Claims an appearance stream, or each stream a dictionary of appearance states written as an object names.</summary>
    private void ClaimAppearance(PdfReference reference)
    {
        if (!FirstNamed(reference, Reading.AppearanceEntry, out var entry))
        {
            return;
        }

        switch (_reader.GetObject(entry))
        {
            case PdfStream when First(entry.Number, Reading.Holder):
                _work.Push((entry.Number, FontHolder.Resources));
                break;

            case PdfDictionary states:
                ClaimStates(states);
                break;
        }
    }

    /// <summary>Claims each appearance stream a dictionary of appearance states names.</summary>
    private void ClaimStates(PdfDictionary states)
    {
        foreach (var (_, value) in states)
        {
            if (value is PdfReference each && Asked(each.Id, Role.Appearance) && _reader.GetObject(each.Id) is PdfStream && First(each.Id.Number, Reading.Holder))
            {
                _work.Push((each.Id.Number, FontHolder.Resources));
            }
        }
    }

    private void Claim(int number, FontHolder kind)
    {
        if (First(number, kind == FontHolder.Catalog ? Reading.Catalog : Reading.Holder))
        {
            _work.Push((number, kind));
        }
    }

    private void ClaimDictionary(PdfReference reference, Reading reading, FontHolder kind)
    {
        if (FirstNamed(reference, reading, out var dictionary))
        {
            _work.Push((dictionary.Number, kind));
        }
    }

    /// <summary>
    /// Says whether reference <paramref name="id"/> is asked for the first time in <paramref name="role"/>: each reference is
    /// read at most once a role, whatever names it — one under a generation its object does not carry, which reads as null,
    /// spending no other's turn, is not asked for again once that is known —, so that one of the wrong type named by many
    /// dictionaries costs one read.
    /// </summary>
    private bool Asked(PdfObjectId id, Role role) =>
        id.Number > 0 && !_reader.NamesAnotherGeneration(id) && _asked.Add((((long)id.Number << 2) | (long)role, id.Generation));

    /// <summary>
    /// Marks the object <paramref name="reference"/> leads to read as what <paramref name="reading"/> says, and says whether it
    /// was not yet: false for a reference that resolves to nothing — under a generation its object does not carry, or cut where
    /// its chain is longer than a resolution follows —, which leaves the object to the others.
    /// </summary>
    /// <param name="reference">The reference, as the file wrote it.</param>
    /// <param name="reading">What the object is read as.</param>
    /// <param name="target">
    /// The object that holds the value: the last of a chain of objects that hold references, which as many others may lead to
    /// as the file has. The one it starts from is marked too, so that its chain is followed once.
    /// </param>
    private bool FirstNamed(PdfReference reference, Reading reading, out PdfObjectId target)
    {
        target = default;

        if (_read.Contains(KeyOf(reference.Id.Number, reading)) || _reader.NamesAnotherGeneration(reference.Id))
        {
            return false;
        }

        // Which generation an object carries is known once it is read, as following the chain does.
        target = reference.Target();

        if (_reader.NamesAnotherGeneration(reference.Id))
        {
            return false;
        }

        var isFirst = First(reference.Id.Number, reading);

        if (target == reference.Id)
        {
            return isFirst;
        }

        // Where the chain is cut, its last object holds a reference still, which reading it would follow on from there.
        return reference.Resolve() is not PdfNull && First(target.Number, reading);
    }

    /// <summary>
    /// Marks object <paramref name="number"/> read as what <paramref name="reading"/> says, and says whether it was not yet.
    /// </summary>
    private bool First(int number, Reading reading) => number > 0 && _read.Add(KeyOf(number, reading));

    private static long KeyOf(int number, Reading reading) => ((long)number << 4) | (long)reading;

    private static bool IsForm(PdfStream stream) => stream.Dictionary.GetName(PdfName.Subtype) == Form;

    private static bool IsTilingPattern(PdfStream stream) => stream.Dictionary.GetInteger(PatternType) == 1;

    /// <summary>What an object is read as, each at most once: a file may name one for several, which a sound one does not.</summary>
    private enum Reading
    {
        /// <summary>What has <c>/Resources</c>: a node, a page, a form, a pattern, an appearance stream or a Type 3 font.</summary>
        Holder,

        /// <summary>The catalog, for its interactive form's default resources.</summary>
        Catalog,

        /// <summary>A resource dictionary.</summary>
        Resources,

        /// <summary>Its <c>/Font</c>.</summary>
        Fonts,

        /// <summary>Its <c>/XObject</c>.</summary>
        XObjects,

        /// <summary>Its <c>/Pattern</c>.</summary>
        Patterns,

        /// <summary>A page's <c>/Annots</c>.</summary>
        Annotations,

        /// <summary>An annotation.</summary>
        Annotation,

        /// <summary>An annotation's <c>/AP</c>.</summary>
        Appearance,

        /// <summary>An entry of it, an appearance stream or a dictionary of them by state.</summary>
        AppearanceEntry,
    }

    /// <summary>The roles an object named by a resource or an appearance dictionary is asked in.</summary>
    private enum Role
    {
        XObject,
        Pattern,
        Appearance,
        Font,
    }
}
