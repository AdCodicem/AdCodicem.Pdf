using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The merge of the parts' interactive forms (<c>/AcroForm</c>) into one (M06, *Forms*): every field a page copied holds a
/// widget of, under a name that collides with no other part's, its values untouched.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a part gives.</b> Its field tree (<see cref="FormFieldTree"/>), pruned: a widget is kept when a page copied lists it
/// in its <c>/Annots</c> — or, listed by none, when its <c>/P</c> names no page left out —, a field when one of its kids is, or
/// when it has none. A field or widget left out is reported (<see cref="PdfOperationCode.FieldRemoved"/>,
/// <see cref="PdfOperationCode.WidgetRemoved"/>), the topmost of what goes, and every reference to it is written as nothing. A
/// part none of whose fields is kept gives nothing but the report of its XFA form: its default resources serve no field.
/// </para>
/// <para>
/// <b>Names.</b> Two names collide when they are equal or one is the other plus a <c>.</c> and a tail; since every name of a
/// field starts with its topmost named field's, two parts collide where the names of those collide, compared by their first
/// piece (<see cref="NameSet"/>). Under
/// <see cref="PdfFieldCollisionPolicy.Rename"/>, the later part's colliding field takes the smallest suffix <c>_2</c>,
/// <c>_3</c>… that collides with no name of any part, the same for each field of that name in the part; under
/// <see cref="PdfFieldCollisionPolicy.Nest"/>, each part's fields go under a field of its own; under
/// <see cref="PdfFieldCollisionPolicy.Join"/>, equal names share the earlier part's field, a terminal field of another type or
/// a group against a field refused; under <see cref="PdfFieldCollisionPolicy.Refuse"/>, a collision stops the write. Every
/// decision is made once every part is analyzed, before a page is copied: the numbers of what each part keeps are reserved
/// then, so that a widget's page and the form both name the field the output writes.
/// </para>
/// <para>
/// <b>The form.</b> <c>/DR</c> is unioned by its standard categories; any other entry is the first giving part's,
/// unreported where a later part has one too: no field names it — every form of the corpus writes <c>/Encoding</c>
/// there, which its fonts name for themselves. A resource of a later part under a name that means another object in the
/// output is renamed, and the <c>/DA</c> strings of that part's fields rewritten (<see cref="DefaultAppearance"/>); the
/// part's own <c>/DA</c> and <c>/Q</c>, where they differ from the output's, go down onto its topmost fields that lack
/// theirs. A <c>/T</c> renamed or a <c>/DA</c> rewritten that fields share is written once, as an object they all name,
/// and so is a part's <c>/DA</c> pushed down past <see cref="CopiedBytes"/>: what the merge writes follows the strings
/// the file writes, not the fields that name them.
/// <c>/NeedAppearances</c> is true where a part says so, reported where it changes how another part's fields look;
/// <c>/SigFlags</c> says only that signature fields exist, never that the document is to be updated incrementally — no
/// signature of a part survives into a document made of parts —; <c>/CO</c> is concatenated in plan order; <c>/XFA</c> is
/// removed and reported. The first part that gives a field gives the form's <c>/DA</c>, <c>/Q</c> and the keys the merge does not
/// know; another part's unknown keys are reported. Values are carried untouched, and no appearance is made.
/// </para>
/// </remarks>
/// <param name="settings">The policies the document is written under.</param>
internal sealed class AcroFormMerge(AssemblySettings settings) : CatalogMerge
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName NeedAppearances = PdfName.Get("NeedAppearances");
    private static readonly PdfName SigFlags = PdfName.Get("SigFlags");
    private static readonly PdfName CO = PdfName.Get("CO");
    private static readonly PdfName DR = PdfName.Get("DR");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName Q = PdfName.Get("Q");
    private static readonly PdfName Xfa = PdfName.Get("XFA");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName Sig = PdfName.Get("Sig");
    private static readonly PdfName Btn = PdfName.Get("Btn");
    private static readonly PdfName NeedsRendering = PdfName.Get("NeedsRendering");
    private static readonly PdfName AA = PdfName.Get("AA");

    /// <summary>
    /// The resource categories <c>/DR</c> is unioned by (ISO 32000-2, table 34), each a dictionary of named resources; any
    /// other entry is the first giving part's.
    /// </summary>
    private static readonly PdfName[] Categories =
        [PdfName.Font, PdfName.XObject, .. "ColorSpace Pattern Shading ExtGState Properties".Split(' ').Select(PdfName.Get)];

    /// <summary>The keys of a field's dictionary that a widget alone does not carry, which a widget parted from its field loses.</summary>
    private static readonly PdfName[] FieldKeys =
        [.. "FT T TU TM Ff V DV Opt TI I MaxLen Lock SV RV DS Kids".Split(' ').Select(PdfName.Get)];

    /// <summary>The triggers of a field's additional actions (ISO 32000-2, table 199), which a widget parted from it gives the field.</summary>
    private static readonly PdfName[] FieldTriggers = [PdfName.Get("K"), PdfName.Get("F"), PdfName.Get("V"), PdfName.Get("C")];

    /// <summary>The flags that tell a radio button and a push button from a check box (ISO 32000-1, table 226).</summary>
    private const long ButtonKind = (1L << 15) | (1L << 16);

    /// <summary>The <c>/SigFlags</c> bit saying that the document holds signature fields.</summary>
    private const int SignaturesExist = 1;

    /// <summary>
    /// The bytes past which a part's <c>/DA</c>, pushed down onto its topmost fields, is written once as an object of its own
    /// that each names: shorter, a copy in each field costs about what a reference and the object would.
    /// </summary>
    private const int CopiedBytes = 64;

    private readonly List<Part> _parts = [];
    private readonly PdfDictionary _resources = new();
    private readonly PdfArray _fields = [];
    private readonly PdfArray _calculation = [];
    private readonly PdfDictionary _others = new();
    private bool _resolved;
    private Part? _base;
    private int _signatureFlags;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == AcroForm;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        var document = part.Document;
        var analyzed = new Part(part.Index, part.Reported);
        _parts.Add(analyzed);

        var raw = part.Catalog.GetRaw(AcroForm);

        if (raw.AsDictionary() is not { } form)
        {
            if (raw.Resolved() is not null and not PdfNull)
            {
                output.Report(PdfOperationCode.CatalogEntryDropped, "The catalog's /AcroForm is no dictionary: it was left out.", part.Reported);
            }

            return;
        }

        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        // A part opened again for its copy reads its form again then: this one leads into a document closed.
        analyzed.Form = part.Reopened ? null : form;
        analyzed.HasForm = true;
        analyzed.NeedsAppearances = form.GetRaw(NeedAppearances).AsBoolean() == true;
        analyzed.Dynamic = part.Catalog.GetRaw(NeedsRendering).AsBoolean() == true;
        var pages = new Dictionary<PdfObjectId, int>();
        var tree = FormFieldTree.Of(document, pages)!;
        analyzed.Tree = tree;

        if (tree.Nodes.Count > 0)
        {
            Keep(document, tree, part.Pages, pages);
        }

        DocumentRewriter.ThrowIfCut(reader, cuts);
    }

    /// <inheritdoc/>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        if (!_resolved)
        {
            Resolve(output);
            _resolved = true;
        }

        var analyzed = _parts[part.Source.Index];

        if (analyzed.Tree is not { } tree)
        {
            return;
        }

        var copier = part.Copier;
        Dictionary<PdfObjectId, PdfObject>? names = null;

        foreach (var node in tree.Nodes)
        {
            if (!node.Kept || node.Role == FormFieldRole.Dropped)
            {
                copier.Omit(node.Id);
                continue;
            }

            copier.Reserve(node.Id, node.Target);

            // The tree's links are the output's: the parent the walk found, or the one the merge gives; the kids kept.
            var parent = Parent(tree, node);

            if (node.Role is FormFieldRole.Widget or FormFieldRole.Parted)
            {
                foreach (var key in FieldKeys)
                {
                    copier.Replace(node.Id, key, null);
                }

                parent = node.Role == FormFieldRole.Parted ? node.Split : parent;
            }
            else if (node.HasKids || node.Joined is not null)
            {
                copier.Replace(node.Id, PdfName.Kids, Kids(tree, node));
            }

            copier.Replace(node.Id, PdfName.Parent, parent.Number > 0 ? PdfObjectCopier.Own(parent) : null);

            if (node.NewName is { } name)
            {
                copier.Replace(node.Id, T, Renamed(node, name, names ??= [], output));
            }
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        var analyzed = _parts[part.Source.Index];

        if (!analyzed.HasForm)
        {
            return;
        }

        var form = analyzed.Form
            ?? part.Source.Catalog.GetRaw(AcroForm).AsDictionary()
            ?? throw PageAssemblyWriter.Changed("its interactive form is gone");
        var reported = part.Source.Reported;

        if (form.ContainsKey(Xfa))
        {
            output.Report(
                PdfOperationCode.XfaRemoved,
                analyzed.Dynamic
                    ? "The interactive form's XFA form was removed. The form is dynamic: its pages are the placeholder the XFA form would have replaced, copied as they are."
                    : "The interactive form's XFA form was removed; its AcroForm fields are kept.",
                reported);
        }

        // Analyze walked the tree of every form it kept.
        var tree = analyzed.Tree!;
        ReportChanges(analyzed, tree, output);

        if (!analyzed.Gives)
        {
            return;
        }

        _base ??= analyzed;
        var fonts = MergeResources(form, part);
        var (appearance, alignment) = Defaults(form, analyzed, fonts);
        var copier = part.Copier;
        var appearances = new Dictionary<PdfObjectId, PdfObject?>();
        PdfObject? pushed = null;

        foreach (var node in tree.Nodes)
        {
            if (!node.Kept || node.Role == FormFieldRole.Dropped)
            {
                continue;
            }

            PdfObject? givenAppearance = null;
            PdfObject? givenAlignment = null;

            if (node.Appearance is { } own && Rewritten(node, own, fonts, appearances, output) is { } rewritten)
            {
                givenAppearance = rewritten;
            }
            else if (node.Parent < 0 && node.Appearance is null && appearance is not null && analyzed.Group.Number == 0)
            {
                givenAppearance = pushed ??= appearance.Bytes.Length > CopiedBytes ? Write(appearance, output) : appearance;
            }

            if (node.Parent < 0 && !node.HasAlignment && alignment is not null && analyzed.Group.Number == 0)
            {
                givenAlignment = alignment;
            }

            if (givenAppearance is not null)
            {
                copier.Replace(node.Id, DA, givenAppearance);
            }

            if (givenAlignment is not null)
            {
                copier.Replace(node.Id, Q, givenAlignment);
            }

            var fieldActions = node.Role == FormFieldRole.Parted ? PartActions(node, part, output) : null;
            copier.WriteReserved(node.Id, part.Buffer);

            if (node.Role == FormFieldRole.Parted)
            {
                WriteParted(tree, node, part, output, givenAppearance, givenAlignment, fieldActions);
            }

            if (node.Type == Sig)
            {
                _signatureFlags |= SignaturesExist;
            }
        }

        if (analyzed.Group.Number > 0)
        {
            WriteGroup(tree, analyzed, appearance, alignment, output);
            _fields.Add(PdfObjectCopier.Own(analyzed.Group));
        }
        else
        {
            foreach (var top in tree.Tops)
            {
                var node = tree.Nodes[top];

                if (node.Kept && node.Role is FormFieldRole.Carried or FormFieldRole.Parted)
                {
                    _fields.Add(PdfObjectCopier.Own(node.FieldTarget));
                }
            }
        }

        Calculation(form, tree);
        Others(form, part, analyzed, output);
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_base is null)
        {
            return;
        }

        var asked = 0;
        var given = 0;

        foreach (var part in _parts)
        {
            if (part.Gives)
            {
                given++;
                asked += part.NeedsAppearances ? 1 : 0;
            }
        }

        var form = new PdfDictionary(8 + _others.Count);
        form.Set(Fields, _fields);

        if (asked > 0)
        {
            form.Set(NeedAppearances, PdfBoolean.True);

            if (asked < given)
            {
                foreach (var part in _parts)
                {
                    if (part.Gives && part.NeedsAppearances)
                    {
                        output.Report(
                            PdfOperationCode.NeedAppearancesSet,
                            "The interactive form asks viewers to regenerate its fields' appearances (/NeedAppearances): set on the document written, it makes them regenerate those of every other part's fields too.",
                            part.Reported);
                    }
                }
            }
        }

        if (_signatureFlags != 0)
        {
            form.Set(SigFlags, PdfInteger.Create(_signatureFlags));
        }

        if (_calculation.Count > 0)
        {
            form.Set(CO, _calculation);
        }

        if (_resources.Count > 0)
        {
            form.Set(DR, _resources);
        }

        if (_base.Appearance is { } appearance)
        {
            form.Set(DA, appearance);
        }

        if (_base.Alignment is { } alignment)
        {
            form.Set(Q, alignment);
        }

        foreach (var (key, value) in _others)
        {
            form.Set(key, value);
        }

        var id = output.Writer.Reserve();
        output.Writer.WriteObject(id, form, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        output.Catalog.Set(AcroForm, PdfObjectCopier.Own(id));
    }

    /// <summary>
    /// Marks what the part keeps of its tree: a widget on a page copied, a field one of whose kids is kept or that has none.
    /// </summary>
    private static void Keep(PdfDocument document, FormFieldTree tree, int[] copiedPages, Dictionary<PdfObjectId, int> pages)
    {
        var list = document.Pages.Listed();
        var copied = new bool[list.Count];

        foreach (var page in copiedPages)
        {
            copied[page] = true;
        }

        // Where each node lies: 0 on no page, 1 only on pages left out, 2 on a page copied.
        var index = new Dictionary<PdfObjectId, int>(tree.Nodes.Count);

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            index[tree.Nodes[i].Id] = i;
        }

        var placed = new byte[tree.Nodes.Count];

        // An /Annots array is read once for each placement it gives, twice at most, whatever number of pages lead to it — pages
        // that share it, directly or through a chain of references, or one page the tree lists again —: by the object that
        // holds it, the array's or the page's, or by the page's place among the pages the tree's nodes hold. Arrays and pages
        // are kept apart: a page's /Annots that names another page holds no array, and leaves that page to be read.
        var ends = new ChainEnds();
        var arrays = new Dictionary<PdfObjectId, byte>();
        var objects = new Dictionary<PdfObjectId, byte>();
        var held = new Dictionary<int, byte>(SeededComparer.Instance);
        ref var monitor = ref document.Reader.Monitor;

        for (var i = 0; i < list.Count; i++)
        {
            monitor.Check();
            var page = document.Pages[(PdfPageIndex)i];

            if (page.IsStandIn || page.Dictionary.GetRaw(PdfName.Annots) is not { } raw)
            {
                continue;
            }

            var placement = copied[i] ? (byte)2 : (byte)1;
            var slot = list[i];
            var first = raw is PdfReference array ? Scan(arrays, ends.Of(array), placement)
                : slot.Id.Number > 0 ? Scan(objects, slot.Id, placement)
                : Scan(held, slot.Held, placement);

            if (!first || raw.AsArray() is not { } annotations)
            {
                continue;
            }

            foreach (var annotation in annotations)
            {
                if (annotation is PdfReference reference && index.TryGetValue(reference.Id, out var node))
                {
                    placed[node] = Math.Max(placed[node], placement);
                }
            }
        }

        // Backward, every node comes after the nodes below it.
        for (var i = tree.Nodes.Count - 1; i >= 0; i--)
        {
            var node = tree.Nodes[i];

            if ((node.IsWidget || node.IsAnnotation) && node.Kids is null)
            {
                node.Kept = placed[i] switch
                {
                    2 => true,
                    1 => false,
                    _ => node.Page is not { } on || !pages.TryGetValue(on, out var at) || copied[at],
                };
            }
            else
            {
                // A field whose /Kids names kids the walk entered under another, or none at all, has none of its own: left out,
                // unless it is a widget on a page copied itself.
                node.Kept = node.KeepsKid || (node.Kids is null && !node.HasKids) || placed[i] == 2;
            }

            if (node.Kept && node.Parent >= 0)
            {
                tree.Nodes[node.Parent].KeepsKid = true;
            }
        }
    }

    /// <summary>
    /// Records that the annotations <paramref name="key"/> holds are read for <paramref name="placement"/>; false where they
    /// were read for it or a higher one already.
    /// </summary>
    private static bool Scan(Dictionary<PdfObjectId, byte> scanned, PdfObjectId key, byte placement)
    {
        if (scanned.TryGetValue(key, out var given) && given >= placement)
        {
            return false;
        }

        scanned[key] = placement;
        return true;
    }

    /// <inheritdoc cref="Scan(Dictionary{PdfObjectId, byte}, PdfObjectId, byte)"/>
    private static bool Scan(Dictionary<int, byte> scanned, int key, byte placement)
    {
        if (scanned.TryGetValue(key, out var given) && given >= placement)
        {
            return false;
        }

        scanned[key] = placement;
        return true;
    }

    /// <summary>Gives every kept node its number, and every part's names, once every part is analyzed.</summary>
    private void Resolve(CatalogOutput output)
    {
        var policy = settings.FieldCollision;
        var everything = new NameSet();

        // Fields that share one indirect /T share one text: each is read once, whatever number of fields name it.
        var added = new HashSet<string>(ReferenceEqualityComparer.Instance);

        foreach (var part in _parts)
        {
            if (part.Tree is not { } tree)
            {
                continue;
            }

            foreach (var root in Roots(tree))
            {
                if (added.Add(tree.Nodes[root].Name!))
                {
                    everything.Add(tree.Nodes[root].Name!);
                }
            }

            foreach (var node in tree.Nodes)
            {
                if (node.Kept)
                {
                    part.Gives = true;
                }
            }
        }

        if (policy == PdfFieldCollisionPolicy.Nest)
        {
            Group(output, everything);
        }
        else
        {
            Collide(policy, everything);
        }

        // Numbered once the policy is applied: a join drops nodes, which the output must not hold a number for.
        foreach (var part in _parts)
        {
            if (part.Tree is not { } tree)
            {
                continue;
            }

            foreach (var node in tree.Nodes)
            {
                if (node.Kept && node.Role != FormFieldRole.Dropped)
                {
                    node.Target = output.Writer.Reserve();
                    node.Split = node.Role == FormFieldRole.Parted ? output.Writer.Reserve() : default;
                }
            }
        }
    }

    /// <summary>Applies a policy other than nesting to the topmost named fields of every part that collide with an earlier part's.</summary>
    /// <remarks>
    /// Fields that share one indirect <c>/T</c> share one text, which is tested, renamed and added once: the work follows the
    /// strings the file writes, not the fields that name them.
    /// </remarks>
    private void Collide(PdfFieldCollisionPolicy policy, NameSet everything)
    {
        var written = new NameSet();
        var owners = new Dictionary<string, (Part Part, int Node)>(StringComparer.Ordinal);
        var decided = new Dictionary<string, (bool Collides, string? Free)>(ReferenceEqualityComparer.Instance);
        var added = new HashSet<string>(ReferenceEqualityComparer.Instance);

        foreach (var part in _parts)
        {
            if (part.Tree is not { } tree || !part.Gives)
            {
                continue;
            }

            // A name's first piece and the one it takes: each field of that name in the part takes the same.
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
            var roots = Roots(tree);
            decided.Clear();
            added.Clear();

            foreach (var root in roots)
            {
                var node = tree.Nodes[root];
                var name = node.Name!;

                if (!decided.TryGetValue(name, out var decision))
                {
                    decision = (written.Collides(name), null);

                    if (decision.Collides && policy == PdfFieldCollisionPolicy.Rename)
                    {
                        decision.Free = Free(name, renamed, everything);
                        everything.Add(decision.Free);
                    }

                    decided.Add(name, decision);
                }

                if (!decision.Collides)
                {
                    continue;
                }

                switch (policy)
                {
                    case PdfFieldCollisionPolicy.Refuse:
                        throw new InvalidOperationException(string.Create(
                            CultureInfo.InvariantCulture,
                            $"The field {Quote(name)} of part {part.Index} collides with a field of an earlier part, and the fields' collision policy is to refuse."));
                    case PdfFieldCollisionPolicy.Join:
                        Join(part, root, owners);
                        break;
                    default:
                        node.NewName = decision.Free;
                        part.Renamed.Add((root, name, decision.Free!));
                        break;
                }
            }

            foreach (var root in roots)
            {
                var node = tree.Nodes[root];
                var name = node.NewName ?? node.Name!;

                if (added.Add(name))
                {
                    written.Add(name);

                    if (policy == PdfFieldCollisionPolicy.Join)
                    {
                        _ = owners.TryAdd(name, (part, root));
                    }
                }
            }
        }
    }

    /// <summary>Puts each part's fields under a field of its own, named as the settings say, two equal names told apart.</summary>
    private void Group(CatalogOutput output, NameSet everything)
    {
        var groups = new NameSet();

        foreach (var part in _parts)
        {
            if (!part.Gives)
            {
                continue;
            }

            var asked = settings.FieldGroupNames is { } names && part.Index < names.Count && names[part.Index] is { Length: > 0 } given
                ? given
                : string.Create(CultureInfo.InvariantCulture, $"part-{part.Index + 1}");
            var name = asked;

            if (groups.Collides(asked))
            {
                name = Free(asked, [], groups);
                part.Renamed.Add((-1, asked, name));
            }

            groups.Add(name);
            everything.Add(name);
            part.GroupName = name;
            part.Group = output.Writer.Reserve();

            foreach (var top in part.Tree!.Tops)
            {
                part.Tree.Nodes[top].NewParent = part.Group;
            }
        }
    }

    /// <summary>
    /// Joins the field <paramref name="root"/> of <paramref name="part"/> to the field of an earlier part of the same name: the
    /// kids of a group to the group's, a terminal field's widgets to the terminal field's.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The names collide without being equal; a field is not one <c>/Fields</c> names; a group meets a terminal field; two
    /// terminal fields differ in type.
    /// </exception>
    private static void Join(Part part, int root, Dictionary<string, (Part Part, int Node)> owners)
    {
        var tree = part.Tree!;
        var name = tree.Nodes[root].Name!;

        if (!owners.TryGetValue(name, out var owner) || tree.Nodes[root].Parent >= 0 || owner.Part.Tree!.Nodes[owner.Node].Parent >= 0)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The field {Quote(name)} of part {part.Index} collides with a field of an earlier part that it cannot join: only fields of equal names that the forms' /Fields both name join."));
        }

        var pending = new Stack<(int Earlier, int Later)>();
        pending.Push((owner.Node, root));
        var earlier = owner.Part.Tree!;

        while (pending.TryPop(out var pair))
        {
            var kept = earlier.Nodes[pair.Earlier];
            var joined = tree.Nodes[pair.Later];
            var terminal = IsTerminal(earlier, kept);

            if (terminal != IsTerminal(tree, joined))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The field {Quote(tree.FullName(pair.Later))} of part {part.Index} is a group of fields where an earlier part's of that name is a field, or the reverse: the two cannot share one value."));
            }

            if (!terminal)
            {
                joined.Role = FormFieldRole.Dropped;

                foreach (var kid in joined.Kids!)
                {
                    var node = tree.Nodes[kid];

                    if (!node.Kept)
                    {
                        continue;
                    }

                    if (node.Name is { } kidName && Match(earlier, kept, kidName) is >= 0 and var match)
                    {
                        pending.Push((match, kid));
                    }
                    else
                    {
                        node.JoinedTo = kept;
                        (kept.Joined ??= []).Add(node);
                    }
                }

                continue;
            }

            if (kept.Type != joined.Type || (kept.Type == Btn && (kept.Flags & ButtonKind) != (joined.Flags & ButtonKind)))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The field {Quote(tree.FullName(pair.Later))} of part {part.Index} is of another type than an earlier part's of that name: the two cannot share one value."));
            }

            // A field merged with its widget is parted from it: the field takes the other part's widgets beside its own.
            if (kept.Kids is null && (kept.IsWidget || kept.IsAnnotation) && kept.Role == FormFieldRole.Carried)
            {
                kept.Role = FormFieldRole.Parted;
            }

            if (joined.Kids is null && (joined.IsWidget || joined.IsAnnotation))
            {
                joined.Role = FormFieldRole.Widget;
                joined.JoinedTo = kept;
                (kept.Joined ??= []).Add(joined);
            }
            else if (joined.Kids is null)
            {
                // A field with no widget gives the earlier field nothing but its value, which the join loses.
                joined.Role = FormFieldRole.Dropped;
            }
            else
            {
                joined.Role = FormFieldRole.Dropped;

                foreach (var kid in joined.Kids)
                {
                    var node = tree.Nodes[kid];

                    if (node.Kept)
                    {
                        node.JoinedTo = kept;
                        (kept.Joined ??= []).Add(node);
                    }
                }
            }

            part.Joins.Add(pair.Later);
        }
    }

    /// <summary>Gives the number of the field <paramref name="node"/> goes under in the output: the one a join or a group gives, or its own parent's; default for none.</summary>
    private static PdfObjectId Parent(FormFieldTree tree, FormField node) =>
        node.JoinedTo is { } adopter ? adopter.FieldTarget
        : node.NewParent.Number > 0 ? node.NewParent
        : node.Parent >= 0 ? tree.Nodes[node.Parent].FieldTarget
        : default;

    /// <summary>Gives the kept kid of <paramref name="node"/> named <paramref name="name"/>, by index; -1 where none is.</summary>
    private static int Match(FormFieldTree tree, FormField node, string name)
    {
        if (node.Kids is { } kids)
        {
            foreach (var kid in kids)
            {
                if (tree.Nodes[kid].Kept && string.Equals(tree.Nodes[kid].Name, name, StringComparison.Ordinal))
                {
                    return kid;
                }
            }
        }

        return -1;
    }

    /// <summary>Whether <paramref name="node"/> is a terminal field: none of its kids kept has a partial name.</summary>
    private static bool IsTerminal(FormFieldTree tree, FormField node)
    {
        if (node.Kids is { } kids)
        {
            foreach (var kid in kids)
            {
                if (tree.Nodes[kid].Kept && tree.Nodes[kid].Partial is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gives the topmost kept nodes that have a partial name, in the order the walk met them: the names that collide.</summary>
    private static List<int> Roots(FormFieldTree tree)
    {
        var roots = new List<int>();

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (node.Kept && node.Partial is not null && (node.Parent < 0 || !tree.Nodes[node.Parent].Named))
            {
                roots.Add(i);
            }
        }

        return roots;
    }

    /// <summary>
    /// Gives <paramref name="name"/> with the smallest suffix <c>_2</c>, <c>_3</c>… on its first piece that makes it collide
    /// with nothing in <paramref name="taken"/>; a first piece <paramref name="renamed"/> already gives a suffix keeps it.
    /// </summary>
    /// <remarks>
    /// The loop ends: a name taken refuses a candidate only through its first piece, which is the candidate's whole first
    /// piece, so each name taken refuses one suffix at most.
    /// </remarks>
    private static string Free(string name, Dictionary<string, string> renamed, NameSet taken)
    {
        var period = name.IndexOf('.', StringComparison.Ordinal);
        var head = period < 0 ? name : name[..period];

        if (!renamed.TryGetValue(head, out var free))
        {
            for (var suffix = 2; ; suffix++)
            {
                free = string.Create(CultureInfo.InvariantCulture, $"{head}_{suffix}");

                if (!taken.Collides(free))
                {
                    break;
                }
            }

            renamed.Add(head, free);
        }

        return period < 0 ? free : string.Concat(free, name.AsSpan(period));
    }

    /// <summary>The kids the output writes under <paramref name="node"/>: its own kept, then those a join gives it.</summary>
    private static PdfArray Kids(FormFieldTree tree, FormField node)
    {
        var kids = new PdfArray((node.Kids?.Count ?? 0) + (node.Joined?.Count ?? 0));

        if (node.Kids is not null)
        {
            foreach (var kid in node.Kids)
            {
                var written = tree.Nodes[kid];

                if (written.Kept && written.Role != FormFieldRole.Dropped)
                {
                    kids.Add(PdfObjectCopier.Own(written.FieldTarget));
                }
            }
        }

        if (node.Joined is not null)
        {
            foreach (var joined in node.Joined)
            {
                kids.Add(PdfObjectCopier.Own(joined.FieldTarget));
            }
        }

        return kids;
    }

    /// <summary>Reports the topmost fields and widgets of the part left out, and its fields renamed and joined.</summary>
    private static void ReportChanges(Part part, FormFieldTree tree, CatalogOutput output)
    {
        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (node.Kept || (node.Parent >= 0 && !tree.Nodes[node.Parent].Kept))
            {
                continue;
            }

            var name = Quote(tree.FullName(i));

            if (node.IsWidget && node.Partial is null && node.Parent >= 0)
            {
                output.Report(PdfOperationCode.WidgetRemoved, $"A widget of the field {name} lay on a page not copied: it was left out.", part.Reported, id: node.Id);
            }
            else
            {
                output.Report(PdfOperationCode.FieldRemoved, $"The field {name} had no widget on a page copied: it was left out, with its value.", part.Reported, id: node.Id);
            }
        }

        if (tree.Repaired > 0)
        {
            output.Report(
                PdfOperationCode.FieldTreeRepaired,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The form's field tree was repaired: {tree.Repaired} {(tree.Repaired == 1 ? "link of it names" : "links of it name")} a field met already, or a parent other than the field that lists it. Each field is written once, under the field that lists it first."),
                part.Reported);
        }

        if (tree.DirectEntries > 0)
        {
            output.Report(
                PdfOperationCode.FieldRemoved,
                string.Create(CultureInfo.InvariantCulture, $"{tree.DirectEntries} {(tree.DirectEntries == 1 ? "entry" : "entries")} of the form's field tree {(tree.DirectEntries == 1 ? "is a direct value" : "are direct values")}, which no field can be: left out."),
                part.Reported);
        }

        foreach (var (node, old, name) in part.Renamed)
        {
            output.Report(
                PdfOperationCode.FieldRenamed,
                node < 0
                    ? $"The name {Quote(old)} asked for the group of the part's fields is another part's: the group was named {Quote(name)}."
                    : $"The field {Quote(old)} collides with a field of an earlier part: it was renamed {Quote(name)}.",
                part.Reported,
                id: node < 0 ? null : tree.Nodes[node].Id);
        }

        foreach (var node in part.Joins)
        {
            output.Report(
                PdfOperationCode.FieldJoined,
                $"The field {Quote(tree.FullName(node))} was joined to an earlier part's field of that name: its widgets share that field's value, its own value lost.",
                part.Reported,
                id: tree.Nodes[node].Id);
        }
    }

    /// <summary>
    /// Unions the part's default resources into the output's: a resource under a name that means another object there is
    /// renamed. Gives the fonts renamed.
    /// </summary>
    private Dictionary<PdfName, PdfName> MergeResources(PdfDictionary form, in CatalogPart part)
    {
        var fonts = new Dictionary<PdfName, PdfName>();

        if (form.GetRaw(DR).AsDictionary() is not { } resources)
        {
            return fonts;
        }

        foreach (var (category, raw) in resources)
        {
            if (Array.IndexOf(Categories, category) < 0 || raw.AsDictionary() is not { } entries)
            {
                // Another entry — /ProcSet, a category of no standard — is the first part's that has one, carried as it is.
                if (!_resources.ContainsKey(category) && part.Copier.Carry(raw, part.Buffer, shared: true) is { } carried and not PdfNull)
                {
                    _resources.Set(category, carried);
                }

                continue;
            }

            if (_resources.GetRaw(category) is not PdfDictionary into)
            {
                into = new PdfDictionary(entries.Count);
                _resources.Set(category, into);
            }

            foreach (var (name, value) in entries)
            {
                var carried = part.Copier.Carry(value, part.Buffer, shared: true);

                if (carried is PdfNull)
                {
                    continue;
                }

                if (into.GetRaw(name) is not { } existing)
                {
                    into.Set(name, carried);
                }
                else if (!Same(existing, carried))
                {
                    var free = FreeResource(name, into, entries);
                    into.Set(free, carried);

                    if (category == PdfName.Font)
                    {
                        fonts.Add(name, free);
                    }
                }
            }
        }

        return fonts;
    }

    /// <summary>Gives the smallest suffix <c>_2</c>, <c>_3</c>… that makes <paramref name="name"/> a key neither dictionary has.</summary>
    private static PdfName FreeResource(PdfName name, PdfDictionary output, PdfDictionary part)
    {
        for (var suffix = 2; ; suffix++)
        {
            var candidate = PdfName.Get(string.Create(CultureInfo.InvariantCulture, $"{name.Value}_{suffix}"));

            if (!output.ContainsKey(candidate) && !part.ContainsKey(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Gives the part's default appearance string and alignment where its fields must carry them down — a later part's that
    /// differ from the output's —, its <c>/DA</c> rewritten for the fonts renamed; records the first part's as the output's.
    /// </summary>
    private (PdfString? Appearance, PdfObject? Alignment) Defaults(PdfDictionary form, Part part, Dictionary<PdfName, PdfName> fonts)
    {
        var appearance = form.GetRaw(DA).AsString();

        if (appearance is not null && DefaultAppearance.Rewrite(appearance, fonts) is { } rewritten)
        {
            appearance = rewritten;
        }

        var alignment = form.GetRaw(Q).Resolved() is PdfInteger integer ? integer : null;

        if (ReferenceEquals(part, _base))
        {
            part.Appearance = appearance;
            part.Alignment = alignment;
            return (null, null);
        }

        var down = appearance is not null && (_base!.Appearance is not { } written || !appearance.Bytes.Span.SequenceEqual(written.Bytes.Span))
            ? appearance
            : null;
        // No /Q is 0 (ISO 32000-2, 12.7.4.3): a part that writes none where the first writes another gives its 0.
        var aligned = (alignment?.Value ?? 0) != (_base!.Alignment?.Value ?? 0) ? alignment ?? PdfInteger.Create(0) : null;
        return (down, aligned);
    }

    /// <summary>
    /// Gives <paramref name="node"/>'s <c>/DA</c> rewritten for the fonts renamed, null where it names none of them: a
    /// <c>/DA</c> fields share is rewritten once and written once, as an object of its own that each names.
    /// </summary>
    private static PdfObject? Rewritten(
        FormField node, PdfString own, Dictionary<PdfName, PdfName> fonts, Dictionary<PdfObjectId, PdfObject?> shared, CatalogOutput output)
    {
        if (node.AppearanceId.Number == 0)
        {
            return DefaultAppearance.Rewrite(own, fonts);
        }

        if (!shared.TryGetValue(node.AppearanceId, out var value))
        {
            value = DefaultAppearance.Rewrite(own, fonts) is { } rewritten ? Write(rewritten, output) : null;
            shared.Add(node.AppearanceId, value);
        }

        return value;
    }

    /// <summary>
    /// Gives the <c>/T</c> of <paramref name="node"/>, renamed <paramref name="name"/>: a <c>/T</c> fields share is written
    /// once, as an object of its own that each names; one the field holds, in the field.
    /// </summary>
    private static PdfObject Renamed(FormField node, string name, Dictionary<PdfObjectId, PdfObject> written, CatalogOutput output)
    {
        if (node.NameId.Number == 0)
        {
            return PdfString.FromText(name);
        }

        if (!written.TryGetValue(node.NameId, out var shared))
        {
            shared = Write(PdfString.FromText(name), output);
            written.Add(node.NameId, shared);
        }

        return shared;
    }

    /// <summary>Writes <paramref name="value"/> as an object of its own, and gives a reference to it.</summary>
    private static PdfReference Write(PdfObject value, CatalogOutput output)
    {
        var id = output.Writer.Reserve();
        output.Writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        return PdfObjectCopier.Own(id);
    }

    /// <summary>
    /// Parts the additional actions of a widget merged with its field, before the widget is written: the field's triggers
    /// (<c>/K</c>, <c>/F</c>, <c>/V</c>, <c>/C</c>, ISO 32000-2, table 199) go to the field and are given back, the
    /// annotation's stay on the widget, written as an object of their own.
    /// </summary>
    private static PdfDictionary? PartActions(FormField node, in CatalogPart part, CatalogOutput output)
    {
        if (((PdfDictionary)part.Copier.Read(node.Id)).GetRaw(AA).AsDictionary() is not { } actions)
        {
            return null;
        }

        var field = new PdfDictionary(FieldTriggers.Length);
        var widget = new PdfDictionary(actions.Count);

        foreach (var (key, value) in actions)
        {
            (Array.IndexOf(FieldTriggers, key) >= 0 ? field : widget).Set(key, value);
        }

        PdfObject? kept = null;

        if (widget.Count > 0)
        {
            kept = Write(part.Copier.Carry(widget, part.Buffer), output);
        }

        part.Copier.Replace(node.Id, AA, kept);
        return field.Count > 0 ? field : null;
    }

    /// <summary>
    /// Writes the field a widget merged with it was parted from: its field keys, the default appearance and alignment the
    /// merge gave the widget where it gave them, the field's triggers, its widget and the widgets joined.
    /// </summary>
    private static void WriteParted(
        FormFieldTree tree, FormField node, in CatalogPart part, CatalogOutput output, PdfObject? appearance, PdfObject? alignment, PdfDictionary? actions)
    {
        var source = (PdfDictionary)part.Copier.Read(node.Id);
        var field = new PdfDictionary(FieldKeys.Length);

        foreach (var key in FieldKeys)
        {
            if (key != PdfName.Kids && source.GetRaw(key) is { } value)
            {
                field.Set(key, value);
            }
        }

        foreach (var key in (ReadOnlySpan<PdfName>)[DA, Q])
        {
            if (source.GetRaw(key) is { } value)
            {
                field.Set(key, value);
            }
        }

        if (actions is not null)
        {
            field.Set(AA, actions);
        }

        var written = (PdfDictionary)part.Copier.Carry(field, part.Buffer);

        if (appearance is not null)
        {
            written.Set(DA, appearance);
        }

        if (alignment is not null)
        {
            written.Set(Q, alignment);
        }

        // No name is given: a field is parted only by a join, which renames none.
        var kids = new PdfArray(1 + (node.Joined?.Count ?? 0)) { PdfObjectCopier.Own(node.Target) };

        foreach (var joined in node.Joined ?? [])
        {
            kids.Add(PdfObjectCopier.Own(joined.FieldTarget));
        }

        written.Set(PdfName.Kids, kids);
        var parent = Parent(tree, node);

        if (parent.Number > 0)
        {
            written.Set(PdfName.Parent, PdfObjectCopier.Own(parent));
        }

        output.Writer.WriteObject(node.Split, written, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
    }

    /// <summary>Writes the field a part's fields go under: its name, its kept topmost fields, and its defaults where they differ.</summary>
    private static void WriteGroup(FormFieldTree tree, Part part, PdfString? appearance, PdfObject? alignment, CatalogOutput output)
    {
        var kids = new PdfArray(tree.Tops.Count);

        foreach (var top in tree.Tops)
        {
            if (tree.Nodes[top].Kept)
            {
                kids.Add(PdfObjectCopier.Own(tree.Nodes[top].Target));
            }
        }

        var group = new PdfDictionary(4);
        group.Set(T, PdfString.FromText(part.GroupName!));
        group.Set(PdfName.Kids, kids);

        if (appearance is not null)
        {
            group.Set(DA, appearance);
        }

        if (alignment is not null)
        {
            group.Set(Q, alignment);
        }

        output.Writer.WriteObject(part.Group, group, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
    }

    /// <summary>Appends the part's calculation order, each field kept as the output writes it.</summary>
    private void Calculation(PdfDictionary form, FormFieldTree tree)
    {
        if (form.GetRaw(CO).AsArray() is not { } order)
        {
            return;
        }

        var index = new Dictionary<PdfObjectId, int>(tree.Nodes.Count);

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            index[tree.Nodes[i].Id] = i;
        }

        foreach (var entry in order)
        {
            if (entry is PdfReference reference && index.TryGetValue(reference.Id, out var at) &&
                tree.Nodes[at] is { Kept: true, Role: FormFieldRole.Carried or FormFieldRole.Parted } node)
            {
                _calculation.Add(PdfObjectCopier.Own(node.FieldTarget));
            }
        }
    }

    /// <summary>Carries the first giving part's keys the merge does not know; reports another part's.</summary>
    private void Others(PdfDictionary form, in CatalogPart part, Part analyzed, CatalogOutput output)
    {
        foreach (var (key, value) in form)
        {
            if (key == Fields || key == NeedAppearances || key == SigFlags || key == CO || key == DR || key == DA || key == Q || key == Xfa)
            {
                continue;
            }

            if (ReferenceEquals(analyzed, _base))
            {
                if (part.Copier.Carry(value, part.Buffer) is { } carried and not PdfNull)
                {
                    _others.Set(key, carried);
                }
            }
            else
            {
                output.Report(
                    PdfOperationCode.CatalogEntryDropped,
                    $"The catalog's /AcroForm {key} is carried from the first part that gives fields alone: this part's was left out.",
                    analyzed.Reported);
            }
        }
    }

    /// <summary>Whether two values the output holds are the same: the same object, or direct values written alike.</summary>
    private static bool Same(PdfObject first, PdfObject second)
    {
        var pending = new Stack<(PdfObject, PdfObject)>();
        pending.Push((first, second));

        while (pending.TryPop(out var pair))
        {
            switch (pair)
            {
                case (PdfReference a, PdfReference b) when a.Id == b.Id:
                case (PdfNull, PdfNull):
                    break;
                case (PdfName a, PdfName b) when a == b:
                    break;
                case (PdfInteger a, PdfInteger b) when a.Value == b.Value:
                    break;
                case (PdfReal a, PdfReal b) when a.Value.Equals(b.Value):
                    break;
                case (PdfBoolean a, PdfBoolean b) when a.Value == b.Value:
                    break;
                case (PdfString a, PdfString b) when a.Bytes.Span.SequenceEqual(b.Bytes.Span):
                    break;
                case (PdfArray a, PdfArray b) when a.Count == b.Count:
                    for (var i = 0; i < a.Count; i++)
                    {
                        pending.Push((a[i], b[i]));
                    }

                    break;
                case (PdfDictionary a, PdfDictionary b) when a.Count == b.Count:
                    foreach (var (key, value) in a)
                    {
                        if (b.GetRaw(key) is not { } other)
                        {
                            return false;
                        }

                        pending.Push((value, other));
                    }

                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Quotes <paramref name="name"/> for a message, its end alone past <see cref="FormFieldTree.QuotedCharacters"/>: the end
    /// tells two fields apart.
    /// </summary>
    private static string Quote(string name) =>
        name.Length <= FormFieldTree.QuotedCharacters ? $"“{name}”" : $"“…{name.AsSpan(name.Length - FormFieldTree.QuotedCharacters)}”";

    /// <summary>What the merge knows of one part.</summary>
    private sealed class Part(int index, int? reported)
    {
        public int Index { get; } = index;

        public int? Reported { get; } = reported;

        /// <summary>Gets or sets the part's form, as analyzed: null where the part has none, or is opened again for its copy.</summary>
        public PdfDictionary? Form { get; set; }

        /// <summary>Gets or sets a value indicating whether the part's catalog holds a form, a dictionary.</summary>
        public bool HasForm { get; set; }

        /// <summary>Gets or sets a value indicating whether the part's form asks viewers to regenerate its appearances.</summary>
        public bool NeedsAppearances { get; set; }

        public FormFieldTree? Tree { get; set; }

        public bool Dynamic { get; set; }

        /// <summary>Gets or sets a value indicating whether a field of the part is kept.</summary>
        public bool Gives { get; set; }

        /// <summary>Gets the fields renamed, by node — -1 for the group of the part's fields —, old name and new.</summary>
        public List<(int Node, string Old, string New)> Renamed { get; } = [];

        /// <summary>Gets the fields joined to an earlier part's, by node.</summary>
        public List<int> Joins { get; } = [];

        /// <summary>Gets or sets the number of the field the part's fields go under, default where they go under none.</summary>
        public PdfObjectId Group { get; set; }

        public string? GroupName { get; set; }

        /// <summary>Gets or sets the default appearance string the part gives the output, as the first that gives a field.</summary>
        public PdfString? Appearance { get; set; }

        /// <summary>Gets or sets the alignment the part gives the output, as the first that gives a field.</summary>
        public PdfInteger? Alignment { get; set; }
    }

    /// <summary>
    /// The names the topmost named fields take, and the test of a collision against them. Two names collide when they are equal
    /// or one is the other plus a <c>.</c> and a tail (M06, *Forms*); a partial name holds no period (ISO 32000-2, 12.7.4.2),
    /// so the name of a topmost named field is one piece, and the two names collide when they are equal. A name that holds a
    /// period, which no valid file writes, collides here with every name of the same first piece — wherever the rule says
    /// they collide, and more —, so that a test costs that piece's length, never the name's.
    /// </summary>
    private sealed class NameSet
    {
        private readonly HashSet<string> _heads = new(StringComparer.Ordinal);

        public void Add(string name) => _ = _heads.GetAlternateLookup<ReadOnlySpan<char>>().Add(Head(name));

        public bool Collides(string name) => _heads.GetAlternateLookup<ReadOnlySpan<char>>().Contains(Head(name));

        private static ReadOnlySpan<char> Head(string name)
        {
            var period = name.IndexOf('.', StringComparison.Ordinal);
            return period < 0 ? name : name.AsSpan(0, period);
        }
    }
}
