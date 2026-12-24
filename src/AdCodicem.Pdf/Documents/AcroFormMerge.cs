using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
/// piece (<see cref="NameSet"/>) under a rename, by the rule itself under a join or a refusal. Under
/// <see cref="PdfFieldCollisionPolicy.Rename"/>, the later part's colliding field takes the smallest suffix <c>_2</c>,
/// <c>_3</c>… that collides with no name of any part, the same for each field of that name in the part; under
/// <see cref="PdfFieldCollisionPolicy.Nest"/>, each part's fields go under a field of its own; under
/// <see cref="PdfFieldCollisionPolicy.Join"/>, equal names share the earlier part's field, a terminal field of another type or
/// a group against a field refused, and a kid put under an earlier part's field keeps what it inherited in its own part
/// where that field gives another; under <see cref="PdfFieldCollisionPolicy.Refuse"/>, a collision stops the write. Every
/// decision is made once every part is analyzed, before a page is copied: the numbers of what each part keeps are reserved
/// then, so that a widget's page and the form both name the field the output writes.
/// </para>
/// <para>
/// <b>The form.</b> <c>/DR</c> is unioned by its standard categories; any other entry is the first giving part's,
/// unreported where a later part has one too: no field names it — every form of the corpus writes <c>/Encoding</c>
/// there, which its fonts name for themselves. Each category, and each other entry that is a dictionary or an array, is
/// written as an object of its own, so that a resource nests no deeper than in its part. A resource of a later part under
/// a name that means another object in the output is renamed, and the <c>/DA</c> strings of that part's fields rewritten
/// (<see cref="DefaultAppearance"/>); the part's own <c>/DA</c> and <c>/Q</c>, where they differ from the output's, go
/// down onto its topmost fields that lack theirs. A <c>/T</c> renamed or a <c>/DA</c> rewritten that fields share is written once, as an object they all name,
/// and so is a part's <c>/DA</c> pushed down past <see cref="CopiedBytes"/>: what the merge writes follows the strings
/// the file writes, not the fields that name them.
/// <c>/NeedAppearances</c> is true where a part says so, reported where it changes how another part's fields look;
/// <c>/SigFlags</c> says only that signature fields exist, never that the document is to be updated incrementally — no
/// signature of a part survives into a document made of parts —; <c>/CO</c> is concatenated in plan order; <c>/XFA</c> is
/// removed and reported. The first part that gives a field gives the form's <c>/DA</c>, <c>/Q</c> and the keys the merge does not
/// know; another part's unknown keys are reported. Values are carried untouched, and no appearance is made.
/// </para>
/// <para>
/// <b>In place</b> (#1038). The document pages are inserted into is the first part, and gives the form where it has one,
/// fields or not: every field it holds stays, under its number and its name, and only one a join changes — kids put under
/// it, its widget parted from it, or a kid's — is written again, its <c>/Kids</c> as it holds them followed by what the
/// join gives, its <c>/Parent</c> as it holds it: nothing of its tree is repaired. A widget-field a join parts keeps its
/// number, the widget's, and the field is written apart. Its <c>/Fields</c> and <c>/CO</c> are kept as it holds them, a
/// field parted from its widget named by the field written, its <c>/SigFlags</c> kept with their own bits, its form written
/// again under its number where that is an object of its own and no stream, page, node of the page tree or catalog; under
/// <see cref="PdfFieldCollisionPolicy.Nest"/> only the pages inserted have their fields put under a group, named apart from
/// the document's fields. Where no field of the pages inserted is kept, the document's form stays as it is, whatever it
/// is, and its field tree is not read.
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
    private static readonly PdfName FT = PdfName.Get("FT");
    private static readonly PdfName Ff = PdfName.Get("Ff");
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName DV = PdfName.Get("DV");
    private static readonly PdfName MaxLen = PdfName.Get("MaxLen");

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

    /// <summary>
    /// What each document given as several parts holds that its parts share, by its first part: read at that part and kept
    /// until the last is analyzed (#976).
    /// </summary>
    private readonly Dictionary<int, Shared> _shared = new(SeededComparer.Instance);

    /// <summary>The fields and widgets some part of each document given as several parts keeps, by its first part.</summary>
    private readonly Dictionary<int, HashSet<PdfObjectId>> _keptByDocument = new(SeededComparer.Instance);

    /// <summary>The number of parts of each document still to analyze, by its first part; built at the first analysis.</summary>
    private Dictionary<int, int>? _left;

    /// <summary>The number of parts of each document, by its first part; built with <see cref="_left"/>.</summary>
    private Dictionary<int, int>? _counts;
    private readonly PdfDictionary _resources = new();
    private readonly PdfArray _fields = [];
    private readonly PdfArray _calculation = [];
    private readonly PdfDictionary _others = new();

    /// <summary>
    /// What each field a join puts the fields of a later part under resolves of the attributes they inherit, as the output
    /// holds them: recorded as its part is collected, which comes before the later parts'.
    /// </summary>
    private readonly Dictionary<FormField, Inherited> _adopters = [];
    private bool _resolved;
    private Part? _base;
    private int _signatureFlags;

    /// <summary>The <c>/SigFlags</c> of the form of the document pages are inserted into, kept with every bit it sets.</summary>
    private long _ownFlags;

    /// <summary>
    /// The number of the form of the document pages are inserted into, written again under it; default where it has none of
    /// its own, or where that number is a page, a node of the page tree, the catalog or a stream's, which the form must not
    /// replace.
    /// </summary>
    private PdfObjectId _ownForm;

    /// <summary>The document pages are inserted into, where it has a form: its field tree is read only once the pages inserted keep a field.</summary>
    private PdfDocument? _ownDocument;

    /// <summary>The catalog's <c>/AcroForm</c> of <see cref="_ownDocument"/>, as it writes it.</summary>
    private PdfObject? _ownRaw;

    /// <summary>The field each widget-field of the document pages are inserted into that a join parts is written as, by the widget; built once.</summary>
    private Dictionary<PdfObjectId, PdfObjectId>? _parted;

    /// <summary>Whether the document pages are inserted into keeps its form as it is: no field of the pages inserted is kept.</summary>
    private bool _keptAsIs;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == AcroForm;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        var document = part.Document;
        var analyzed = new Part(part.Index, part.Reported) { Origin = part.Origin, InPlace = part.InPlace, Inserted = _parts is [{ InPlace: true }, ..] };
        _parts.Add(analyzed);
        var several = Several(part, output, out var last);

        var raw = part.Catalog.GetRaw(AcroForm);

        if (raw.AsDictionary() is not { } form)
        {
            // The document pages are inserted into says so where its form is replaced (Collect).
            if (raw.Resolved() is not null and not PdfNull && (!several || part.IsOrigin) && !part.InPlace)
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

        if (part.InPlace)
        {
            // Its field tree is read once the pages inserted keep a field (Resolve): pages inserted with none leave it unread.
            _ownFlags = form.GetRaw(SigFlags).Resolved() is PdfInteger flags ? flags.Value : 0;
            _ownForm = raw is PdfReference reference ? reference.Id : default;
            (_ownDocument, _ownRaw) = (document, raw);
            return;
        }

        // The objects that are no field and where the annotations lie are the document's: read at its first part, shared.
        if (!_shared.TryGetValue(part.Origin, out var shared))
        {
            shared = settings.Reads?.Form ?? new Shared(document, raw!);

            if (settings.Reads is { } reads)
            {
                reads.Form = shared;
            }

            if (several)
            {
                _shared.Add(part.Origin, shared);
            }
        }

        FormFieldTree tree;

        if (settings.Reads is { } counting && shared.Tree is { } known)
        {
            tree = known;
            counting.CountNodes(tree.Nodes.Count);

            foreach (var node in tree.Nodes)
            {
                node.Forget();
            }
        }
        else
        {
            tree = FormFieldTree.Read(document, form, shared.Excluded, reader);
            shared.Tree = settings.Reads is null ? null : tree;
        }

        analyzed.Tree = tree;

        if (tree.Nodes.Count > 0)
        {
            shared.Placements ??= Placements.Of(document);
            Keep(tree, part.Pages, shared.Pages, shared.Placements);

            if (several)
            {
                if (!_keptByDocument.TryGetValue(part.Origin, out var kept))
                {
                    _keptByDocument.Add(part.Origin, kept = []);
                }

                foreach (var node in tree.Nodes)
                {
                    if (node.Kept)
                    {
                        _ = kept.Add(node.Id);
                    }
                }
            }
        }

        if (last)
        {
            _ = _shared.Remove(part.Origin);
        }

        DocumentRewriter.ThrowIfCut(reader, cuts);
    }

    /// <summary>
    /// Whether <paramref name="part"/>'s document is given as several parts, and whether this is the last of them analyzed;
    /// counted from the layout, which lists every part, with its first, before the first is analyzed.
    /// </summary>
    private bool Several(in CatalogSource part, CatalogOutput output, out bool last)
    {
        if (_left is null)
        {
            _left = new Dictionary<int, int>(SeededComparer.Instance);

            foreach (var placed in output.Layout)
            {
                _left[placed.Origin] = _left.GetValueOrDefault(placed.Origin) + 1;
            }

            _counts = new Dictionary<int, int>(_left, SeededComparer.Instance);
        }

        var left = _left[part.Origin];
        _left[part.Origin] = left - 1;
        last = left == 1;
        return _counts![part.Origin] > 1;
    }

    /// <inheritdoc/>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        if (!_resolved)
        {
            Resolve(output, ref part.Source.Document.Reader.Monitor);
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

            // In place, a field stays as the document holds it, unless a join changes it: a document whose form is kept as it
            // is has no tree read.
            if (analyzed.InPlace && !JoinChanges(tree, node))
            {
                continue;
            }

            copier.Reserve(node.Id, node.Target);

            // The tree's links are the output's: the parent the walk found, or the one the merge gives; the kids kept.
            var parent = Parent(tree, node);

            if (node.Role is FormFieldRole.Widget or FormFieldRole.Parted)
            {
                foreach (var key in FieldKeys)
                {
                    copier.LeaveOut(node.Id, key);
                }

                parent = node.Role == FormFieldRole.Parted ? node.Split : parent;
            }
            else if (analyzed.InPlace)
            {
                // Its /Kids as it holds them, then those a join gives it; its /Parent as it holds it: nothing repaired.
                // Read again, null where a guard cut the read: the assembly refuses the insertion for the cut once this returns.
                var held = part.Source.Document.GetObject(node.Id).AsDictionary();
                copier.Replace(node.Id, PdfName.Kids, HeldKids(tree, node, held, part));

                if (held?.GetRaw(PdfName.Parent) is { } own)
                {
                    copier.Replace(node.Id, PdfName.Parent, copier.Carry(own, part.Buffer));
                }
                else
                {
                    copier.LeaveOut(node.Id, PdfName.Parent);
                }

                continue;
            }
            else if (node.HasKids || node.Joined is not null)
            {
                copier.Replace(node.Id, PdfName.Kids, Kids(tree, node));
            }

            if (parent.Number > 0)
            {
                copier.Replace(node.Id, PdfName.Parent, PdfObjectCopier.Own(parent));
            }
            else
            {
                copier.LeaveOut(node.Id, PdfName.Parent);
            }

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

        if (analyzed.InPlace && _keptAsIs)
        {
            // No field of the pages inserted is kept: the document's form stays as it is, whatever it is.
            output.Keep(part.Source.Catalog, AcroForm);
            return;
        }

        if (!analyzed.HasForm)
        {
            if (analyzed.InPlace && part.Source.Catalog.GetRaw(AcroForm).Resolved() is not null and not PdfNull)
            {
                output.Report(
                    PdfOperationCode.CatalogEntryDropped,
                    "The catalog's /AcroForm is no dictionary: the form of the fields the pages inserted bring replaces it.",
                    part.Source.Reported);
            }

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

        // Analyze walked the tree of every form it kept, ReadOwn the document's in place, where nothing is left out or repaired.
        var tree = analyzed.Tree!;

        if (!analyzed.InPlace)
        {
            ReportChanges(analyzed, tree, output, _keptByDocument.GetValueOrDefault(analyzed.Origin));
        }

        if (!analyzed.Gives)
        {
            return;
        }

        _base ??= analyzed;
        var fonts = MergeResources(form, part);
        var defaults = Defaults(form, analyzed, fonts);
        var (appearance, alignment) = (defaults.Appearance, defaults.Alignment);
        var copier = part.Copier;
        var appearances = new Dictionary<PdfObjectId, PdfObject?>();
        var chain = new Chain(tree, copier, part.Buffer, fonts, new Inherited(Appearance: defaults.Own, Alignment: defaults.OwnAlignment?.Value ?? 0));
        var triggers = new Triggers();

        // The joined widgets whose field triggers were taken from them, by node.
        HashSet<int>? taken = null;

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (!node.Kept || node.Role == FormFieldRole.Dropped)
            {
                continue;
            }

            if (node.Type == Sig)
            {
                _signatureFlags |= SignaturesExist;
            }

            if (analyzed.InPlace && !JoinChanges(tree, node))
            {
                continue;
            }

            // A node a join put under a field of an earlier part keeps what it inherited in its own: each attribute it does
            // not hold, where the two differ, is set on it.
            var inherited = node.JoinedTo is { } adopter && _adopters.TryGetValue(adopter, out var given)
                ? Inherit(node, chain, given, field: adopter.Terminal == false, part, output)
                : default;
            var givenAppearance = inherited.Appearance;
            var givenAlignment = inherited.Alignment;
            var topmost = node.Parent < 0 && node.JoinedTo is null && analyzed.Group.Number == 0;

            if (node.Appearance is { } own && Rewritten(node, own, fonts, appearances, output) is { } rewritten)
            {
                givenAppearance = rewritten;
            }
            else if (topmost && node.Appearance is null && appearance is not null)
            {
                givenAppearance = chain.Pushed(appearance, output);
            }

            if (topmost && !node.HasAlignment && alignment is not null)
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

            // A field parted from its widget takes them where it is written apart.
            if (node.Role != FormFieldRole.Parted && inherited.Field is { } entries)
            {
                foreach (var (key, value) in entries)
                {
                    copier.Replace(node.Id, key, value);
                }
            }

            if (node.Joined is not null)
            {
                _adopters[node] = Adopted(chain.Of(i), chain);
            }

            PdfObject? fieldActions = null;

            if (node.Role == FormFieldRole.Parted)
            {
                _ = triggers.Part(node, part, output, keep: true, out fieldActions);
            }
            else if (node.Role == FormFieldRole.Widget && triggers.Part(node, part, output, keep: false, out _))
            {
                // A widget joined to an earlier part's field holds triggers of the field it was merged with, which that
                // field's own replace: they are lost with its value.
                (taken ??= new HashSet<int>(SeededComparer.Instance)).Add(i);
            }

            copier.WriteReserved(node.Id, part.Buffer);

            if (node.Role == FormFieldRole.Parted)
            {
                WriteParted(tree, node, part, output, givenAppearance, givenAlignment, fieldActions, inherited.Field);
            }
        }

        ReportJoins(analyzed, tree, taken, triggers, copier, output);

        if (analyzed.Group.Number > 0)
        {
            WriteGroup(tree, analyzed, appearance, alignment, output);
            _fields.Add(PdfObjectCopier.Own(analyzed.Group));
        }
        else if (analyzed.InPlace)
        {
            Kept(form.GetRaw(Fields).AsArray(), _fields, tree, part);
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

        if (analyzed.InPlace)
        {
            Kept(form.GetRaw(CO).AsArray(), _calculation, tree, part);
        }
        else
        {
            Calculation(form, tree);
        }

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

        // A part counts where it gives fields: the document pages are inserted into gives its form even with none.
        foreach (var part in _parts)
        {
            if (part.Gives && part.Tree is { Nodes.Count: > 0 })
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
                    if (part.Gives && part.NeedsAppearances && part.Tree is { Nodes.Count: > 0 })
                    {
                        output.Report(
                            PdfOperationCode.NeedAppearancesSet,
                            "The interactive form asks viewers to regenerate its fields' appearances (/NeedAppearances): set on the document written, it makes them regenerate those of every other part's fields too.",
                            part.Reported);
                    }
                }
            }
        }

        var flags = _ownFlags | (uint)_signatureFlags;

        if (flags != 0)
        {
            form.Set(SigFlags, PdfInteger.Create(flags));
        }

        if (_calculation.Count > 0)
        {
            form.Set(CO, _calculation);
        }

        if (_resources.Count > 0)
        {
            form.Set(DR, Resources(output));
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

        var id = _ownForm.Number > 0 ? _ownForm : output.Writer.Reserve();
        output.Writer.WriteObject(id, form, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        output.Catalog.Set(AcroForm, PdfObjectCopier.Own(id));
    }

    /// <summary>
    /// Appends to <paramref name="into"/> the entries of <paramref name="entries"/>, an array of the document pages are inserted
    /// into, as it holds them: a widget-field parted by a join named by the field written, a null left out.
    /// </summary>
    private void Kept(PdfArray? entries, PdfArray into, FormFieldTree tree, in CatalogPart part)
    {
        if (entries is null)
        {
            return;
        }

        if (_parted is null)
        {
            _parted = [];

            foreach (var node in tree.Nodes)
            {
                if (node.Role == FormFieldRole.Parted)
                {
                    _parted[node.Id] = node.Split;
                }
            }
        }

        foreach (var entry in entries)
        {
            if (entry is PdfReference reference && _parted.TryGetValue(reference.Id, out var field))
            {
                into.Add(PdfObjectCopier.Own(field));
            }
            else if (part.Copier.Carry(entry, part.Buffer) is not PdfNull and var carried)
            {
                into.Add(carried);
            }
        }
    }

    /// <summary>
    /// The kids the output writes under <paramref name="node"/>, a field of the document pages are inserted into that a join
    /// changes: its <c>/Kids</c> as it holds them (<see cref="Kept"/>), then those the join gives it. An entry the walk did not
    /// enter under it — a direct value, a kid another field lists first — stays where the document has it.
    /// </summary>
    private PdfArray HeldKids(FormFieldTree tree, FormField node, PdfDictionary? field, in CatalogPart part)
    {
        var held = field?.GetRaw(PdfName.Kids).AsArray();
        var kids = new PdfArray((held?.Count ?? 0) + (node.Joined?.Count ?? 0));
        Kept(held, kids, tree, part);

        if (node.Joined is not null)
        {
            foreach (var joined in node.Joined)
            {
                kids.Add(PdfObjectCopier.Own(joined.FieldTarget));
            }
        }

        return kids;
    }

    /// <summary>
    /// Whether a join changes <paramref name="node"/>, of the document pages are inserted into: kids put under it, its widget
    /// parted from it, or one of its kids'. No other field of that document is written again.
    /// </summary>
    private static bool JoinChanges(FormFieldTree tree, FormField node)
    {
        if (node.Joined is not null || node.Role == FormFieldRole.Parted)
        {
            return true;
        }

        if (node.Kids is { } kids)
        {
            foreach (var kid in kids)
            {
                if (tree.Nodes[kid].Role == FormFieldRole.Parted)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Gives the output's default resources, each category and each other entry that is a dictionary or an array written as
    /// an object of its own: a resource then nests no deeper than in its part, where it lies inside a category inside
    /// <c>/DR</c> — two containers at least, as the category's object holds it —, so that what a part nests to the reader's
    /// depth is written all the same (#930).
    /// </summary>
    private PdfDictionary Resources(CatalogOutput output)
    {
        var resources = new PdfDictionary(_resources.Count);

        foreach (var (key, value) in _resources)
        {
            if (value is PdfDictionary or PdfArray)
            {
                var id = output.Writer.Reserve();
                output.Writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
                resources.Set(key, PdfObjectCopier.Own(id));
            }
            else
            {
                resources.Set(key, value);
            }
        }

        return resources;
    }

    /// <summary>
    /// Marks what the part keeps of its tree: a widget on a page copied, a field one of whose kids is kept or that has none.
    /// What the document's pages hold is read once (<see cref="Placements"/>): the part looks at its own pages.
    /// </summary>
    private static void Keep(FormFieldTree tree, int[] copiedPages, Dictionary<PdfObjectId, int> pages, Placements placements)
    {
        var copied = new HashSet<int>(copiedPages.Length, SeededComparer.Instance);

        foreach (var page in copiedPages)
        {
            _ = copied.Add(page);
        }

        // Where each node lies: 0 on no page, 1 only on pages left out, 2 on a page copied.
        var placed = new byte[tree.Nodes.Count];

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            placed[i] = placements.OnAPage.Contains(tree.Nodes[i].Id) ? (byte)1 : (byte)0;
        }

        // An /Annots array is read once whatever number of the part's pages lead to it.
        var seen = new HashSet<int>(SeededComparer.Instance);

        foreach (var page in copiedPages)
        {
            if (placements.At(page) is not { } at || !seen.Add(at))
            {
                continue;
            }

            foreach (var annotation in placements.Annotations[at])
            {
                if (tree.Places.TryGetValue(annotation, out var node))
                {
                    placed[node] = 2;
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
                    _ => node.Page is not { } on || !pages.TryGetValue(on, out var at) || copied.Contains(at),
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

    /// <summary>Gives every kept node its number, and every part's names, once every part is analyzed.</summary>
    /// <param name="output">The output.</param>
    /// <param name="monitor">The operation's monitor, which a join checks for each pair of fields and each kid it moves.</param>
    private void Resolve(CatalogOutput output, ref OperationMonitor monitor)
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

        // The document pages are inserted into gives its form whatever it holds; kept as it is where nothing else gives one.
        var inPlace = false;
        var others = false;

        foreach (var part in _parts)
        {
            inPlace |= part.InPlace;
            others |= part.Gives && !part.InPlace;
            part.Gives |= part.InPlace && part.HasForm;
        }

        _keptAsIs = inPlace && !others;

        if (inPlace && others && _ownDocument is not null)
        {
            ReadOwn(_parts[0], everything, added);
        }

        if (policy == PdfFieldCollisionPolicy.Nest)
        {
            Group(output, everything);
        }
        else
        {
            Collide(policy, everything, ref monitor);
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
                    // In place, a field keeps its number: the pages and the fields that name it still do.
                    node.Target = part.InPlace ? node.Id : output.Writer.Reserve();
                    node.Split = node.Role == FormFieldRole.Parted ? output.Writer.Reserve() : default;
                }
            }
        }
    }

    /// <summary>
    /// Reads the field tree of the document pages are inserted into, <paramref name="part"/>, once the pages inserted keep a
    /// field: every field it holds is kept, none lying on a page left out, and its topmost names join
    /// <paramref name="everything"/>.
    /// </summary>
    private void ReadOwn(Part part, NameSet everything, HashSet<string> added)
    {
        var document = _ownDocument!;
        var reader = document.Reader;
        var cuts = reader.WalkCuts;

        // What is no field, the form apart: a form whose number is one of them, or a stream's, is written under a number of its own.
        var excluded = FormFieldTree.Excluded(document, PdfNull.Instance);

        if (_ownRaw is PdfReference reference)
        {
            if (!excluded.Add(reference.Target()) || reference.Resolve() is PdfStream)
            {
                _ownForm = default;
            }
        }

        var tree = FormFieldTree.Read(document, part.Form!, excluded, reader);
        part.Tree = tree;

        foreach (var node in tree.Nodes)
        {
            node.Kept = true;
        }

        foreach (var root in Roots(tree))
        {
            if (added.Add(tree.Nodes[root].Name!))
            {
                everything.Add(tree.Nodes[root].Name!);
            }
        }

        DocumentRewriter.ThrowIfCut(reader, cuts);
    }

    /// <summary>Applies a policy other than nesting to the topmost named fields of every part that collide with an earlier part's.</summary>
    /// <remarks>
    /// Fields that share one indirect <c>/T</c> share one text, which is tested, renamed and added once: the work follows the
    /// strings the file writes, not the fields that name them. A rename tests a name by its first piece (<see cref="NameSet"/>),
    /// which renames more where a name holds a period; a refusal and a join act only on names the milestone's rule says
    /// collide.
    /// </remarks>
    private void Collide(PdfFieldCollisionPolicy policy, NameSet everything, ref OperationMonitor monitor)
    {
        var rename = policy == PdfFieldCollisionPolicy.Rename;
        var written = new NameSet(exact: !rename);
        var owners = new Dictionary<string, (Part Part, int Node)>(StringComparer.Ordinal);

        // The kids of each group a join met, by name: its own, then those joins put under it.
        var kids = new Dictionary<FormField, KidTable>();
        var decided = new Dictionary<string, (bool Collides, string? Free, (Part Part, int Node)? Owner)>(ReferenceEqualityComparer.Instance);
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
                monitor.Check();
                var node = tree.Nodes[root];
                var name = node.Name!;

                if (!decided.TryGetValue(name, out var decision))
                {
                    decision = (rename ? written.Collides(name) : written.CollidesExactly(name), null, null);

                    if (decision.Collides && rename)
                    {
                        decision.Free = Free(name, renamed, everything);
                        everything.Add(decision.Free);
                    }
                    else if (decision.Collides && policy == PdfFieldCollisionPolicy.Join && owners.TryGetValue(name, out var owner))
                    {
                        decision.Owner = owner;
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
                            $"The field {Quote(name)} {part.Named} collides with {part.Earlier} field, and the fields' collision policy is to refuse."));
                    case PdfFieldCollisionPolicy.Join:
                        Join(part, root, decision.Owner, kids, ref monitor);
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

        // In place, the document's fields stay where they are, beside the groups: a group is named apart from them.
        foreach (var part in _parts)
        {
            if (part.InPlace && part.Tree is { } own)
            {
                foreach (var root in Roots(own))
                {
                    groups.Add(own.Nodes[root].Name!);
                }
            }
        }

        foreach (var part in _parts)
        {
            if (!part.Gives || part.InPlace)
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
    /// <remarks>
    /// A kid of a later group is matched by name against the earlier group's kids — its own, and those earlier joins put under
    /// it, so that a third part's joins what a second part's gave —, through a table built once for each group
    /// (<see cref="KidTable"/>); each field is tested once for being terminal. The work follows the kids joined, and the
    /// operation's token is checked for each pair of fields and each kid.
    /// </remarks>
    /// <param name="part">The later part.</param>
    /// <param name="root">Its topmost named field that collides.</param>
    /// <param name="owner">The earlier part's topmost field of that name, and that part; null for none.</param>
    /// <param name="kids">The table of each group a join met.</param>
    /// <param name="monitor">The operation's monitor.</param>
    /// <exception cref="InvalidOperationException">
    /// The names collide without being equal; a field is not one <c>/Fields</c> names; a group meets a terminal field; two
    /// terminal fields differ in type.
    /// </exception>
    private static void Join(
        Part part,
        int root,
        (Part Part, int Node)? owner,
        Dictionary<FormField, KidTable> kids,
        ref OperationMonitor monitor)
    {
        var tree = part.Tree!;
        var name = tree.Nodes[root].Name!;

        if (owner is not { } first || tree.Nodes[root].Parent >= 0 || first.Part.Tree!.Nodes[first.Node].Parent >= 0)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The field {Quote(name)} {part.Named} collides with {part.Earlier} field that it cannot join: only fields of equal names that the forms' /Fields both name join."));
        }

        var pending = new Stack<(FormFieldTree Earlier, FormField Kept, int Later)>();
        pending.Push((first.Part.Tree!, first.Part.Tree!.Nodes[first.Node], root));

        while (pending.TryPop(out var pair))
        {
            monitor.Check();
            var (earlier, kept, later) = pair;
            var joined = tree.Nodes[later];
            var terminal = Terminal(earlier, kept);

            if (terminal != Terminal(tree, joined))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The field {Quote(tree.FullName(later))} {part.Named} is a group of fields where {part.Earlier} of that name is a field, or the reverse: the two cannot share one value."));
            }

            if (!terminal)
            {
                joined.Role = FormFieldRole.Dropped;
                var named = Named(earlier, kept, kids);

                foreach (var kid in joined.Kids!)
                {
                    monitor.Check();
                    var node = tree.Nodes[kid];

                    if (!node.Kept)
                    {
                        continue;
                    }

                    // A kid of this part's own of that name stays beside it: a join shares names across parts alone.
                    if (node.Name is { } kidName && named.Find(kidName) is { } match && match.Tree != tree)
                    {
                        pending.Push((match.Tree, match.Node, kid));
                    }
                    else
                    {
                        Adopt(kept, node);

                        if (node.Name is { } adopted)
                        {
                            named.Add(adopted, tree, node);
                        }
                    }
                }

                continue;
            }

            if (kept.Type != joined.Type || (kept.Type == Btn && (kept.Flags & ButtonKind) != (joined.Flags & ButtonKind)))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The field {Quote(tree.FullName(later))} {part.Named} is of another type than {part.Earlier} of that name: the two cannot share one value."));
            }

            // A field merged with its widget is parted from it: the field takes the other part's widgets beside its own.
            if (kept.Kids is null && (kept.IsWidget || kept.IsAnnotation) && kept.Role == FormFieldRole.Carried)
            {
                kept.Role = FormFieldRole.Parted;
            }

            if (joined.Kids is null && (joined.IsWidget || joined.IsAnnotation))
            {
                joined.Role = FormFieldRole.Widget;
                Adopt(kept, joined);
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
                    monitor.Check();
                    var node = tree.Nodes[kid];

                    if (node.Kept)
                    {
                        Adopt(kept, node);
                    }
                }
            }

            part.Joins.Add(later);
        }
    }

    /// <summary>Puts <paramref name="node"/>, of a later part, under <paramref name="kept"/>, of an earlier one.</summary>
    private static void Adopt(FormField kept, FormField node)
    {
        node.JoinedTo = kept;
        (kept.Joined ??= []).Add(node);
    }

    /// <summary>
    /// Gives the kept kids of the group <paramref name="node"/> of <paramref name="tree"/> by partial name, the first of each
    /// name: built at the group's first join, which comes before any kid is put under it.
    /// </summary>
    private static KidTable Named(FormFieldTree tree, FormField node, Dictionary<FormField, KidTable> kids)
    {
        if (kids.TryGetValue(node, out var named))
        {
            return named;
        }

        named = new KidTable();

        // A group has kids: one of them kept has a partial name.
        foreach (var kid in node.Kids!)
        {
            if (tree.Nodes[kid] is { Kept: true, Name: { } name } kept)
            {
                named.Add(name, tree, kept);
            }
        }

        kids.Add(node, named);
        return named;
    }

    /// <summary>Gives the number of the field <paramref name="node"/> goes under in the output: the one a join or a group gives, or its own parent's; default for none.</summary>
    private static PdfObjectId Parent(FormFieldTree tree, FormField node) =>
        node.JoinedTo is { } adopter ? adopter.FieldTarget
        : node.NewParent.Number > 0 ? node.NewParent
        : node.Parent >= 0 ? tree.Nodes[node.Parent].FieldTarget
        : default;

    /// <summary>Whether <paramref name="node"/> is a terminal field: none of its kids kept has a partial name. Tested once.</summary>
    private static bool Terminal(FormFieldTree tree, FormField node)
    {
        if (node.Terminal is { } known)
        {
            return known;
        }

        var terminal = true;

        if (node.Kids is { } kids)
        {
            foreach (var kid in kids)
            {
                if (tree.Nodes[kid].Kept && tree.Nodes[kid].Partial is not null)
                {
                    terminal = false;
                    break;
                }
            }
        }

        node.Terminal = terminal;
        return terminal;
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

    /// <summary>
    /// Reports the topmost fields and widgets of the part left out, and its fields renamed. A document given as several parts
    /// (<paramref name="keptByDocument"/>, what any of them keeps) has a field or widget left out reported once, at its first
    /// part, and only where no part of it keeps it (#976). A part of a split reports the first fields left out, and counts the
    /// others.
    /// </summary>
    private static void ReportChanges(Part part, FormFieldTree tree, CatalogOutput output, HashSet<PdfObjectId>? keptByDocument)
    {
        var first = keptByDocument is null || part.Origin == part.Index;
        var reads = output.Settings.Reads;
        var (listed, unlisted) = (0, 0);

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (node.Kept || (node.Parent >= 0 && !tree.Nodes[node.Parent].Kept))
            {
                continue;
            }

            if (keptByDocument is not null && (!first || keptByDocument.Contains(node.Id)))
            {
                continue;
            }

            var isWidget = node.IsWidget && node.Partial is null && node.Parent >= 0;

            if (reads is not null && !isWidget && listed++ >= DocumentReads.MaxListed)
            {
                unlisted++;
                continue;
            }

            var name = Quote(tree.FullName(i));

            if (isWidget)
            {
                output.Report(PdfOperationCode.WidgetRemoved, $"A widget of the field {name} lay on a page not copied: it was left out.", part.Reported, id: node.Id);
            }
            else
            {
                output.Report(PdfOperationCode.FieldRemoved, $"The field {name} had no widget on a page copied: it was left out, with its value.", part.Reported, id: node.Id);
            }
        }

        reads?.CountUnlisted(PdfOperationCode.FieldRemoved, unlisted);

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
                    ? part.Inserted
                        ? $"The name {Quote(old)} of the group of the fields of the pages inserted is a field's of the document: the group was named {Quote(name)}."
                        : $"The name {Quote(old)} asked for the group of the part's fields is another part's: the group was named {Quote(name)}."
                    : $"The field {Quote(old)} collides with {part.Earlier} field: it was renamed {Quote(name)}.",
                part.Reported,
                id: node < 0 ? null : tree.Nodes[node].Id);
        }
    }

    /// <summary>
    /// Reports the part's fields joined to an earlier part's, and whether the field triggers of their additional actions
    /// (<c>/K</c>, <c>/F</c>, <c>/V</c>, <c>/C</c>) were lost with their value: those of a widget joined, which
    /// <paramref name="taken"/> holds, and those of a field the output does not write.
    /// </summary>
    private static void ReportJoins(Part part, FormFieldTree tree, HashSet<int>? taken, Triggers triggers, PdfObjectCopier copier, CatalogOutput output)
    {
        foreach (var index in part.Joins)
        {
            var node = tree.Nodes[index];
            var lost = node.Role == FormFieldRole.Widget
                ? taken?.Contains(index) == true
                : triggers.Holds(NodeOf(copier, node).GetRaw(AA));
            output.Report(
                PdfOperationCode.FieldJoined,
                lost
                    ? $"The field {Quote(tree.FullName(index))} was joined to {part.Earlier} field of that name: its widgets share that field's value and field actions, its own value and its field actions (/K, /F, /V, /C) lost."
                    : $"The field {Quote(tree.FullName(index))} was joined to {part.Earlier} field of that name: its widgets share that field's value, its own value lost.",
                part.Reported,
                id: node.Id);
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
    /// differ from the output's —, and its own, its <c>/DA</c> rewritten for the fonts renamed; records the first part's as
    /// the output's.
    /// </summary>
    private FormDefaults Defaults(PdfDictionary form, Part part, Dictionary<PdfName, PdfName> fonts)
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
            return new FormDefaults(Own: appearance, OwnAlignment: alignment);
        }

        var down = appearance is not null && (_base!.Appearance is not { } written || !appearance.Bytes.Span.SequenceEqual(written.Bytes.Span))
            ? appearance
            : null;
        // No /Q is 0 (ISO 32000-2, 12.7.4.3): a part that writes none where the first writes another gives its 0.
        var aligned = (alignment?.Value ?? 0) != (_base!.Alignment?.Value ?? 0) ? alignment ?? PdfInteger.Create(0) : null;
        return new FormDefaults(down, aligned, appearance, alignment);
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

    /// <summary>
    /// Gives what <paramref name="node"/>, which a join put under a field of an earlier part, must hold to resolve as it did
    /// in its own part: each attribute it inherited there that it does not hold, where what it inherits now differs.
    /// </summary>
    /// <remarks>
    /// A widget joined to a terminal field takes its default appearance and alignment alone: the field's type, flags and
    /// values are the field's it now belongs to. A field put under a group takes its type, flags, value, default value and
    /// maximum length too (ISO 32000-2, 12.7.4.1, 12.7.5.3). No entry can say that an attribute is absent: a value, a
    /// default value or a maximum length the earlier field gives where the node's own part gave none stays inherited; absent
    /// flags and alignment are written 0.
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="chain">What the nodes of its part inherit.</param>
    /// <param name="given">What the field it was put under resolves, as the output holds it.</param>
    /// <param name="field">Whether it was put under a group, rather than a terminal field.</param>
    /// <param name="part">Its part.</param>
    /// <param name="output">The output.</param>
    private static Inheritance Inherit(FormField node, Chain chain, Inherited given, bool field, in CatalogPart part, CatalogOutput output)
    {
        var above = node.Parent >= 0 ? chain.Of(node.Parent) : chain.Top;
        PdfObject? appearance = null;
        PdfObject? alignment = null;
        List<(PdfName Key, PdfObject Value)>? entries = null;

        if (node.Appearance is null && above.Appearance is { } inherited && (given.Appearance is not { } other || !Chain.Alike(inherited, other)))
        {
            appearance = chain.Pushed(inherited, output);
        }

        if (!node.HasAlignment && above.Alignment != given.Alignment)
        {
            alignment = PdfInteger.Create(above.Alignment);
        }

        if (!field)
        {
            return new Inheritance(appearance, alignment);
        }

        var own = NodeOf(part.Copier, node);

        if (!own.ContainsKey(FT) && above.Type is { } type && type != given.Type)
        {
            (entries ??= []).Add((FT, type));
        }

        if (!own.ContainsKey(Ff) && above.Flags != given.Flags)
        {
            (entries ??= []).Add((Ff, PdfInteger.Create(above.Flags)));
        }

        Value(V, above.Value, given.Value, own, chain, output, ref entries);
        Value(DV, above.Default, given.Default, own, chain, output, ref entries);

        if (!own.ContainsKey(MaxLen) && above.Length is { } length && length != given.Length)
        {
            (entries ??= []).Add((MaxLen, PdfInteger.Create(length)));
        }

        return new Inheritance(appearance, alignment, entries);

        // A value is carried to be compared: one the output holds already, the same object or a direct value written alike, is
        // carried again for nothing.
        static void Value(
            PdfName key, PdfObject? inherited, PdfObject? given, PdfDictionary own, Chain chain, CatalogOutput output, ref List<(PdfName Key, PdfObject Value)>? entries)
        {
            if (own.ContainsKey(key) || inherited is null)
            {
                return;
            }

            var carried = chain.Carried(inherited);

            if (carried is not PdfNull && (given is null || !Chain.Alike(carried, given)))
            {
                (entries ??= []).Add((key, chain.Pushed(carried, output)));
            }
        }
    }

    /// <summary>Gives what a field resolves, its values carried, as the output holds them: what a join compares to.</summary>
    private static Inherited Adopted(Inherited resolved, Chain chain) => resolved with
    {
        Value = resolved.Value is { } value ? chain.Carried(value) : null,
        Default = resolved.Default is { } defaultValue ? chain.Carried(defaultValue) : null,
    };

    /// <summary>
    /// Gives the dictionary of <paramref name="node"/> as its part's copier reads it: the analysis read one there, or the part
    /// changed since.
    /// </summary>
    private static PdfDictionary NodeOf(PdfObjectCopier copier, FormField node) =>
        copier.Read(node.Id).AsDictionary() ?? throw PageAssemblyWriter.Changed("a field or a widget is no longer a dictionary");

    /// <summary>Writes <paramref name="value"/> as an object of its own, and gives a reference to it.</summary>
    private static PdfReference Write(PdfObject value, CatalogOutput output)
    {
        var id = output.Writer.Reserve();
        output.Writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        return PdfObjectCopier.Own(id);
    }

    /// <summary>
    /// Writes the field a widget merged with it was parted from: its field keys, the default appearance and alignment the
    /// merge gave the widget where it gave them, the attributes a join had it keep, the field's triggers, its widget and the
    /// widgets joined.
    /// </summary>
    private static void WriteParted(
        FormFieldTree tree,
        FormField node,
        in CatalogPart part,
        CatalogOutput output,
        PdfObject? appearance,
        PdfObject? alignment,
        PdfObject? actions,
        List<(PdfName Key, PdfObject Value)>? inherited)
    {
        var source = NodeOf(part.Copier, node);
        var field = new PdfDictionary(FieldKeys.Length);

        foreach (var key in FieldKeys)
        {
            // A signature's value is left out where the widget is written, and reported as this field's.
            if (key != PdfName.Kids && source.GetRaw(key) is { } value && !(key == V && part.Copier.LeavesSignatureOut(source)))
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

        var written = (PdfDictionary)part.Copier.Carry(field, part.Buffer);

        if (actions is not null)
        {
            written.Set(AA, actions);
        }

        if (appearance is not null)
        {
            written.Set(DA, appearance);
        }

        if (alignment is not null)
        {
            written.Set(Q, alignment);
        }

        foreach (var (key, value) in inherited ?? [])
        {
            if (!source.ContainsKey(key))
            {
                written.Set(key, value);
            }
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

        foreach (var entry in order)
        {
            if (entry is PdfReference reference && tree.Places.TryGetValue(reference.Id, out var at) &&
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

    /// <summary>
    /// What the parts of one document share: what is no field, its pages' indexes and its annotations' places, and, in a split,
    /// its field tree.
    /// </summary>
    internal sealed class Shared
    {
        public Shared(PdfDocument document, PdfObject form) => Excluded = FormFieldTree.Excluded(document, form, Pages);

        /// <summary>Gets each page of the document, by its object, and its index.</summary>
        public Dictionary<PdfObjectId, int> Pages { get; } = [];

        /// <summary>Gets the objects that are no field (<see cref="FormFieldTree.Excluded"/>).</summary>
        public HashSet<PdfObjectId> Excluded { get; }

        /// <summary>Gets or sets where the document's annotations lie, read at the first part whose tree has a node.</summary>
        public Placements? Placements { get; set; }

        /// <summary>
        /// Gets or sets the field tree, for a split alone, which writes a part before it reads the next: each part lets go of
        /// what the one before decided of it (<see cref="FormField.Forget"/>). It holds as many nodes as the document has
        /// objects at most, whose number <see cref="PdfReaderLimits.MaxIndexEntries"/> bounds.
        /// </summary>
        public FormFieldTree? Tree { get; set; }
    }

    /// <summary>
    /// Where a document's annotations lie: for each page, the annotations its <c>/Annots</c> names, each array read once
    /// whatever number of pages lead to it — pages that share it, directly or through a chain of references, or one page
    /// the tree lists again —, by the object that holds it, the array's or the page's, or by the page's place among the pages
    /// the tree's nodes hold. Arrays and pages are kept apart: a page's <c>/Annots</c> that names another page holds no
    /// array, and leaves that page to be read. Numbers only, the same in every instance of the document.
    /// </summary>
    internal sealed class Placements
    {
        private readonly int[] _at;

        private Placements(int[] at, List<PdfObjectId[]> annotations, HashSet<PdfObjectId> onAPage)
        {
            _at = at;
            Annotations = annotations;
            OnAPage = onAPage;
        }

        /// <summary>Gets the annotations each array names, by its place.</summary>
        public List<PdfObjectId[]> Annotations { get; }

        /// <summary>Gets every annotation some page names.</summary>
        public HashSet<PdfObjectId> OnAPage { get; }

        /// <summary>Reads where <paramref name="document"/>'s annotations lie.</summary>
        public static Placements Of(PdfDocument document)
        {
            var list = document.Pages.Listed();
            var at = new int[list.Count];
            var annotations = new List<PdfObjectId[]>();
            var onAPage = new HashSet<PdfObjectId>();
            var ends = new ChainEnds();
            var arrays = new Dictionary<PdfObjectId, int>();
            var objects = new Dictionary<PdfObjectId, int>();
            var held = new Dictionary<int, int>(SeededComparer.Instance);
            ref var monitor = ref document.Reader.Monitor;

            for (var i = 0; i < list.Count; i++)
            {
                monitor.Check();
                at[i] = -1;
                var page = document.Pages[(PdfPageIndex)i];

                if (page.IsStandIn || page.Dictionary.GetRaw(PdfName.Annots) is not { } raw)
                {
                    continue;
                }

                var slot = list[i];
                var known = raw is PdfReference array ? Find(arrays, ends.Of(array), annotations.Count, out at[i])
                    : slot.Id.Number > 0 ? Find(objects, slot.Id, annotations.Count, out at[i])
                    : Find(held, slot.Held, annotations.Count, out at[i]);

                if (known)
                {
                    continue;
                }

                var named = new List<PdfObjectId>();

                if (raw.AsArray() is { } listed)
                {
                    foreach (var annotation in listed)
                    {
                        if (annotation is PdfReference reference)
                        {
                            named.Add(reference.Id);
                            _ = onAPage.Add(reference.Id);
                        }
                    }
                }

                annotations.Add([.. named]);
            }

            return new Placements(at, annotations, onAPage);
        }

        /// <summary>Gives the place of the annotations page <paramref name="page"/> names, or null where it names none.</summary>
        public int? At(int page) => _at[page] >= 0 ? _at[page] : null;

        /// <summary>Finds the place <paramref name="key"/>'s annotations were given, or gives it <paramref name="next"/>.</summary>
        private static bool Find<TKey>(Dictionary<TKey, int> places, TKey key, int next, out int place)
            where TKey : notnull
        {
            if (places.TryGetValue(key, out place))
            {
                return true;
            }

            places.Add(key, place = next);
            return false;
        }
    }

    /// <summary>What the merge knows of one part.</summary>
    private sealed class Part(int index, int? reported)
    {
        public int Index { get; } = index;

        /// <summary>Gets the first part of the part's document (<see cref="CatalogSource.Origin"/>).</summary>
        public int Origin { get; init; }

        public int? Reported { get; } = reported;

        /// <summary>Gets a value indicating whether the part is the document pages are inserted into, in place (#1038).</summary>
        public bool InPlace { get; init; }

        /// <summary>Gets a value indicating whether the part is the pages inserted into a document in place, as messages name it.</summary>
        public bool Inserted { get; init; }

        /// <summary>Gets how a message names the part.</summary>
        public string Named => Inserted ? "of the pages inserted" : string.Create(CultureInfo.InvariantCulture, $"of part {Index}");

        /// <summary>Gets how a message names an earlier part's field or group, the document's for the pages inserted.</summary>
        public string Earlier => Inserted ? "the document's" : "an earlier part's";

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
    /// The default appearance string and alignment a part's topmost fields take, where they differ from the output's — null
    /// otherwise —, and the part's own, its <c>/DA</c> rewritten for the fonts renamed.
    /// </summary>
    private readonly record struct FormDefaults(
        PdfString? Appearance = null, PdfObject? Alignment = null, PdfString? Own = null, PdfInteger? OwnAlignment = null);

    /// <summary>What a node resolves of the attributes a field inherits from those above it, the form's defaults last.</summary>
    /// <param name="Type">The field type, <c>/FT</c>; null for none.</param>
    /// <param name="Flags">The field flags, <c>/Ff</c>; 0 for none.</param>
    /// <param name="Value">The value, <c>/V</c>, as its part holds it, or as the output does where a join compares to it.</param>
    /// <param name="Default">The default value, <c>/DV</c>, held as <paramref name="Value"/> is.</param>
    /// <param name="Length">The maximum length of a text field, <c>/MaxLen</c>; null for none.</param>
    /// <param name="Appearance">The default appearance string, <c>/DA</c>, rewritten for the fonts renamed.</param>
    /// <param name="Alignment">The alignment, <c>/Q</c>; 0 for none.</param>
    private readonly record struct Inherited(
        PdfName? Type = null,
        long Flags = 0,
        PdfObject? Value = null,
        PdfObject? Default = null,
        long? Length = null,
        PdfString? Appearance = null,
        long Alignment = 0);

    /// <summary>What a node a join moved takes so that it resolves as in its own part: its <c>/DA</c>, its <c>/Q</c>, and its field's other attributes.</summary>
    private readonly record struct Inheritance(PdfObject? Appearance, PdfObject? Alignment, List<(PdfName Key, PdfObject Value)>? Field = null);

    /// <summary>
    /// The additional actions of a part's widgets merged with their fields, parted when the widget and the field are: the
    /// field's triggers (<c>/K</c>, <c>/F</c>, <c>/V</c>, <c>/C</c>, ISO 32000-2, table 199) apart from the annotation's.
    /// </summary>
    /// <remarks>
    /// Actions that hold no field trigger stay as the widget names them. Others are parted once for each object that holds
    /// them — the last of a chain of references (<see cref="ChainEnds"/>) —, each half written once as an object of its own,
    /// so that what is written follows the actions the file writes, not the widgets that name them.
    /// </remarks>
    private sealed class Triggers
    {
        private readonly ChainEnds _ends = new();
        private readonly Dictionary<PdfObjectId, Split?> _parted = [];
        private readonly Dictionary<PdfObjectId, bool> _held = [];

        /// <summary>
        /// Parts the additional actions of <paramref name="node"/>, a widget merged with its field, before it is written: the
        /// annotation's stay on the widget; the field's are given in <paramref name="field"/>, as an object of the output,
        /// where <paramref name="keep"/> asks — a widget joined to another part's field loses them —. Gives whether it held
        /// any.
        /// </summary>
        public bool Part(FormField node, in CatalogPart part, CatalogOutput output, bool keep, out PdfObject? field)
        {
            var raw = NodeOf(part.Copier, node).GetRaw(AA);
            Split? split;

            if (raw is not PdfReference reference)
            {
                split = Split.Of(raw.AsDictionary());
            }
            else
            {
                var end = _ends.Of(reference);

                if (!_parted.TryGetValue(end, out split))
                {
                    split = Split.Of(raw.AsDictionary());
                    _parted.Add(end, split);
                }
            }

            field = null;

            if (split is null)
            {
                return false;
            }

            if (split.Widget(part, output) is { } widget)
            {
                part.Copier.Replace(node.Id, AA, widget);
            }
            else
            {
                part.Copier.LeaveOut(node.Id, AA);
            }

            if (keep)
            {
                field = split.Field(part, output);
            }

            return true;
        }

        /// <summary>Whether the additional actions <paramref name="raw"/> hold a field trigger: tested once for each object.</summary>
        public bool Holds(PdfObject? raw)
        {
            if (raw is not PdfReference reference)
            {
                return Triggered(raw.AsDictionary());
            }

            var end = _ends.Of(reference);

            if (!_held.TryGetValue(end, out var held))
            {
                held = Triggered(raw.AsDictionary());
                _held.Add(end, held);
            }

            return held;
        }

        private static bool Triggered(PdfDictionary? actions)
        {
            foreach (var trigger in FieldTriggers)
            {
                if (actions?.ContainsKey(trigger) == true)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Actions that hold a field trigger, parted: each half written once, when it is first asked for.</summary>
        /// <param name="widget">The annotation's triggers.</param>
        /// <param name="field">The field's triggers.</param>
        private sealed class Split(PdfDictionary widget, PdfDictionary field)
        {
            private PdfObject? _widget;
            private PdfObject? _field;

            /// <summary>Gives <paramref name="actions"/> parted; null where they hold no field trigger.</summary>
            public static Split? Of(PdfDictionary? actions)
            {
                if (!Triggered(actions))
                {
                    return null;
                }

                var field = new PdfDictionary(FieldTriggers.Length);
                var widget = new PdfDictionary(actions!.Count);

                foreach (var (key, value) in actions)
                {
                    (Array.IndexOf(FieldTriggers, key) >= 0 ? field : widget).Set(key, value);
                }

                return new Split(widget, field);
            }

            /// <summary>Gives the annotation's triggers as an object of the output; null for none.</summary>
            public PdfObject? Widget(in CatalogPart part, CatalogOutput output) =>
                widget.Count == 0 ? null : _widget ??= Write(part.Copier.Carry(widget, part.Buffer), output);

            /// <summary>Gives the field's triggers as an object of the output.</summary>
            public PdfObject Field(in CatalogPart part, CatalogOutput output) =>
                _field ??= Write(part.Copier.Carry(field, part.Buffer), output);
        }
    }

    /// <summary>
    /// The kept kids of a group by partial name, the first of each name: its own, then those joins put under it.
    /// </summary>
    /// <remarks>
    /// A name is hashed once for each string that holds it — fields that share an indirect <c>/T</c> share one string
    /// (<see cref="FormFieldTree"/>) —, then found by that string: the work follows the strings the file writes, not the kids
    /// that name them. A name not found is added at once by the join that looked for it, so that what a string found stays
    /// what the table holds.
    /// </remarks>
    private sealed class KidTable
    {
        private readonly Dictionary<string, (FormFieldTree Tree, FormField Node)> _byName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (FormFieldTree Tree, FormField Node)?> _byString = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gives the kid named <paramref name="name"/>, and its tree; null for none.</summary>
        public (FormFieldTree Tree, FormField Node)? Find(string name)
        {
            if (!_byString.TryGetValue(name, out var found))
            {
                found = _byName.TryGetValue(name, out var kid) ? kid : null;
                _byString.Add(name, found);
            }

            return found;
        }

        /// <summary>Adds <paramref name="node"/>, of <paramref name="tree"/>, under <paramref name="name"/>, unless a kid has it.</summary>
        public void Add(string name, FormFieldTree tree, FormField node)
        {
            if (Find(name) is not null)
            {
                return;
            }

            ref var kid = ref CollectionsMarshal.GetValueRefOrAddDefault(_byName, name, out var exists);

            if (!exists)
            {
                kid = (tree, node);
            }

            _byString[name] = kid;
        }
    }

    /// <summary>
    /// What the nodes of one part's tree resolve of the attributes a field inherits, each node read once, whatever number of
    /// nodes below it are resolved; and what a join compares and pushes down of them, once for each object.
    /// </summary>
    /// <remarks>
    /// What the nodes below a field inherit of it is the same object for each: a <c>/DA</c> fields share is rewritten once,
    /// a value carried once, and an object pushed down onto fields written once — past <see cref="CopiedBytes"/> for a
    /// string, always for an array or a dictionary —, so that what a join writes follows the objects the files write, not
    /// the fields that inherit them. Two such objects are compared only as one: a comparison costs at most
    /// <see cref="CopiedBytes"/>.
    /// </remarks>
    /// <param name="tree">The part's field tree.</param>
    /// <param name="copier">The part's copier, which reads its nodes.</param>
    /// <param name="buffer">The part's copy buffer.</param>
    /// <param name="fonts">The fonts of the part renamed.</param>
    /// <param name="top">What the part's form gives a topmost field.</param>
    private sealed class Chain(FormFieldTree tree, PdfObjectCopier copier, byte[] buffer, Dictionary<PdfName, PdfName> fonts, Inherited top)
    {
        private readonly Dictionary<int, Inherited> _resolved = new(SeededComparer.Instance);
        private readonly Dictionary<PdfObjectId, PdfString> _appearances = [];
        private readonly Dictionary<PdfObject, PdfObject> _carried = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<PdfObject, PdfObject> _pushed = new(ReferenceEqualityComparer.Instance);

        /// <summary>Gets what the part's form gives a topmost field.</summary>
        public Inherited Top => top;

        /// <summary>Gives what node <paramref name="index"/> resolves.</summary>
        public Inherited Of(int index)
        {
            var path = new Stack<int>();
            var above = top;

            // A node's parent comes before it in the tree: the walk up ends.
            for (var at = index; at >= 0; at = tree.Nodes[at].Parent)
            {
                if (_resolved.TryGetValue(at, out var known))
                {
                    above = known;
                    break;
                }

                path.Push(at);
            }

            while (path.TryPop(out var at))
            {
                var node = tree.Nodes[at];
                var dictionary = NodeOf(copier, node);
                above = new Inherited(
                    node.Type,
                    node.Flags,
                    Entry(dictionary, V) ?? above.Value,
                    Entry(dictionary, DV) ?? above.Default,
                    dictionary.GetRaw(MaxLen).Resolved() is PdfInteger length ? length.Value : above.Length,
                    node.Appearance is { } own ? Appearance(node, own) : above.Appearance,
                    dictionary.GetRaw(Q).Resolved() is PdfInteger alignment ? alignment.Value : above.Alignment);
                _resolved.Add(at, above);
            }

            return above;
        }

        /// <summary>Gives what the output holds of <paramref name="value"/>, carried once.</summary>
        public PdfObject Carried(PdfObject value)
        {
            if (!_carried.TryGetValue(value, out var carried))
            {
                carried = copier.Carry(value, buffer);
                _carried.Add(value, carried);
            }

            return carried;
        }

        /// <summary>
        /// Whether <paramref name="first"/> and <paramref name="second"/>, as the output holds them, are known to be written
        /// alike: two values <see cref="Pushed"/> keeps as they are are compared; any other is alike only to itself, so that a
        /// comparison costs at most <see cref="CopiedBytes"/>, and a value pushed down where it is not known alike costs one
        /// reference to an object written once.
        /// </summary>
        public static bool Alike(PdfObject first, PdfObject second) =>
            ReferenceEquals(first, second) || (Kept(first) && Kept(second) && Same(first, second));

        /// <summary>
        /// Gives <paramref name="value"/>, as the output holds it, as the fields it is pushed down onto name it: itself, or an
        /// object of its own, written once — a string past <see cref="CopiedBytes"/>, an array, a dictionary.
        /// </summary>
        public PdfObject Pushed(PdfObject value, CatalogOutput output)
        {
            if (Kept(value))
            {
                return value;
            }

            if (!_pushed.TryGetValue(value, out var written))
            {
                written = Write(value, output);
                _pushed.Add(value, written);
            }

            return written;
        }

        /// <summary>Gives <paramref name="node"/>'s <c>/DA</c> rewritten for the fonts renamed: once for each object fields share.</summary>
        private PdfString Appearance(FormField node, PdfString own)
        {
            if (node.AppearanceId.Number == 0)
            {
                return DefaultAppearance.Rewrite(own, fonts) ?? own;
            }

            if (!_appearances.TryGetValue(node.AppearanceId, out var rewritten))
            {
                rewritten = DefaultAppearance.Rewrite(own, fonts) ?? own;
                _appearances.Add(node.AppearanceId, rewritten);
            }

            return rewritten;
        }

        /// <summary>Whether <paramref name="value"/> is pushed down as it is: neither an array, nor a dictionary, nor a string past <see cref="CopiedBytes"/>.</summary>
        private static bool Kept(PdfObject value) =>
            value is not (PdfArray or PdfDictionary) && (value is not PdfString text || text.Bytes.Length <= CopiedBytes);

        private static PdfObject? Entry(PdfDictionary dictionary, PdfName key) =>
            dictionary.GetRaw(key) is { } value and not PdfNull ? value : null;
    }

    /// <summary>
    /// The names the topmost named fields take, and the tests of a collision against them. Two names collide when they are
    /// equal or one is the other plus a <c>.</c> and a tail (M06, *Forms*); a partial name holds no period (ISO 32000-2,
    /// 12.7.4.2), so the name of a topmost named field is one piece, and the two names collide when they are equal.
    /// </summary>
    /// <remarks>
    /// <see cref="Collides"/> compares first pieces alone: a name that holds a period, which no valid file writes, collides
    /// there with every name of the same first piece — wherever the rule says they collide, and more —, a test costing that
    /// piece's length. <see cref="CollidesExactly"/>, where the set was built for it, applies the rule: a name of one piece,
    /// or of a first piece a name of one piece took, collides as before; any other is compared to the names added that hold
    /// a period, a test costing the name's length and one search of them in ordinal order.
    /// </remarks>
    /// <param name="exact">Whether <see cref="CollidesExactly"/> is asked of the set.</param>
    private sealed class NameSet(bool exact = false)
    {
        /// <summary>The prime the hashes of names are taken modulo, 2⁶¹ − 1.</summary>
        private const ulong Prime = (1UL << 61) - 1;

        /// <summary>
        /// The base of the hashes of names, drawn at random once a process, from 61 bits of the system's source: a file
        /// cannot choose names whose starts hash alike. <see cref="HashCode"/>'s seed, of 32 bits, would let a file aim
        /// names at each base it could take.
        /// </summary>
        private static readonly ulong Base = Drawn();

        /// <summary>Each first piece, and whether a name of that piece alone was added.</summary>
        private readonly Dictionary<string, bool> _heads = new(StringComparer.Ordinal);

        /// <summary>The names added that hold a period, in ordinal order, where the set is exact.</summary>
        private SortedSet<string>? _dotted;

        /// <summary>The names of <see cref="_dotted"/> by their hash, the first of each hash.</summary>
        private Dictionary<long, string>? _hashed;

        /// <summary>The names of <see cref="_dotted"/> whose hash an earlier name has.</summary>
        private HashSet<string>? _collided;

        public void Add(string name)
        {
            var period = name.IndexOf('.', StringComparison.Ordinal);

            if (period < 0)
            {
                CollectionsMarshal.GetValueRefOrAddDefault(_heads, name, out _) = true;
                return;
            }

            _ = _heads.GetAlternateLookup<ReadOnlySpan<char>>().TryAdd(name.AsSpan(0, period), false);

            if (exact && (_dotted ??= new SortedSet<string>(StringComparer.Ordinal)).Add(name))
            {
                var hash = 0UL;

                foreach (var character in name)
                {
                    hash = Mix(hash, character);
                }

                ref var first = ref CollectionsMarshal.GetValueRefOrAddDefault(_hashed ??= new Dictionary<long, string>(SeededComparer.Instance), (long)hash, out var taken);

                if (!taken)
                {
                    first = name;
                }
                else
                {
                    _ = (_collided ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
                }
            }
        }

        /// <summary>Whether a name added has the first piece of <paramref name="name"/>.</summary>
        public bool Collides(string name) => _heads.GetAlternateLookup<ReadOnlySpan<char>>().ContainsKey(Head(name));

        /// <summary>
        /// Whether a name added collides with <paramref name="name"/> under the milestone's rule: equal, or one the other plus
        /// a <c>.</c> and a tail.
        /// </summary>
        public bool CollidesExactly(string name)
        {
            if (!_heads.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(Head(name), out var alone))
            {
                return false;
            }

            // A name of one piece is that piece, which every name of it equals or starts, a period next; a name whose first
            // piece was added alone starts with it, a period next.
            if (alone || name.IndexOf('.', StringComparison.Ordinal) < 0)
            {
                return true;
            }

            // Only names holding a period took this first piece.
            return StartedBy(name) || Starts(_dotted!, name);
        }

        /// <summary>Whether a name of <paramref name="dotted"/> starts with <paramref name="name"/> and a period.</summary>
        /// <remarks>
        /// In ordinal order, every name from <paramref name="name"/> and a period up to <paramref name="name"/> and a
        /// <c>/</c>, the character after the period, starts with <paramref name="name"/> and a period, but that last one.
        /// </remarks>
        private static bool Starts(SortedSet<string> dotted, string name) =>
            dotted.GetViewBetween(string.Concat(name, "."), string.Concat(name, "/")).Min is { } first && first[name.Length] == '.';

        /// <summary>Whether a name added that holds a period is <paramref name="name"/>, or starts it with a period next.</summary>
        /// <remarks>
        /// Each start of <paramref name="name"/> that a period ends, and the name itself, is looked for by its hash, taken as
        /// the name is read: the test costs the name's length, whatever the names added. A hash found is the name's only
        /// where the text is: a start whose hash another name has costs its length once more, which no file can arrange.
        /// </remarks>
        private bool StartedBy(string name)
        {
            var hash = 0UL;

            for (var i = 0; i < name.Length; i++)
            {
                if (name[i] == '.' && Holds(name.AsSpan(0, i), hash))
                {
                    return true;
                }

                hash = Mix(hash, name[i]);
            }

            return Holds(name, hash);
        }

        /// <summary>Whether <paramref name="start"/>, of hash <paramref name="hash"/>, is a name added that holds a period.</summary>
        private bool Holds(ReadOnlySpan<char> start, ulong hash) =>
            _hashed!.TryGetValue((long)hash, out var first)
            && (start.SequenceEqual(first) || _collided is { } collided && collided.GetAlternateLookup<ReadOnlySpan<char>>().Contains(start));

        /// <summary>
        /// Gives the hash of a text of hash <paramref name="hash"/> and <paramref name="next"/> after it, modulo
        /// <see cref="Prime"/>: at most 2⁶¹, a remainder or the remainder plus the prime, which a hash may be, a text always
        /// giving the same. Each character counts one more than its code, so that no character, <c>\0</c> first, leaves a
        /// hash as it was: two texts hash alike only where the base is a root of their difference, which no file can choose.
        /// </summary>
        private static ulong Mix(ulong hash, char next)
        {
            var product = ((UInt128)hash * Base) + next + 1UL;
            var folded = ((ulong)product & Prime) + (ulong)(product >> 61);
            return (folded & Prime) + (folded >> 61);
        }

        /// <summary>Draws <see cref="Base"/>: at least 256, less than <see cref="Prime"/>.</summary>
        private static ulong Drawn()
        {
            Span<byte> drawn = stackalloc byte[sizeof(ulong)];
            RandomNumberGenerator.Fill(drawn);
            return 256 + (BinaryPrimitives.ReadUInt64LittleEndian(drawn) % (Prime - 256));
        }

        private static ReadOnlySpan<char> Head(string name)
        {
            var period = name.IndexOf('.', StringComparison.Ordinal);
            return period < 0 ? name : name.AsSpan(0, period);
        }
    }
}
