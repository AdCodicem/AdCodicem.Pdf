using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The structures of one revision that may change after a signature, walked from its trailer: which reaches each object, and
/// what each field of the form is (M04 slice 7, <see cref="ChangeClassifier"/>).
/// </summary>
/// <remarks>
/// <para>
/// The walk follows only the structures a later revision may legitimately change — the catalog, the page tree and each page's
/// <c>/Annots</c>, the annotations' pop-ups and appearances, the form's field tree with its widgets, appearances, values and
/// locks, <c>/Perms</c>, the document security store, <c>/Info</c> and the metadata stream —, never a page's contents or
/// resources. Each object number is entered once, by the first structure that reaches it — an appearance, or a part of one,
/// that another field's appearance reaches too is walked again for that field, which it records (<see cref="SharersOf"/>);
/// the structures themselves are
/// walked before what their appearances, values and stores refer to at any depth, so that a resource no structure claims
/// first cannot claim a page or a field.
/// </para>
/// <para>
/// The walk is iterative, over two stacks, so that a field tree as deep as the file allows costs no recursion; each object
/// number is entered once, so that a cycle — a widget that is its own parent — is walked once, and the walk is bounded by the
/// revision's index. The token is checked once an object entered.
/// </para>
/// </remarks>
internal sealed class ChangeRoles
{
    private static readonly PdfName Pages = PdfName.Get("Pages");
    private static readonly PdfName Page = PdfName.Get("Page");
    private static readonly PdfName Kids = PdfName.Get("Kids");
    private static readonly PdfName Annots = PdfName.Get("Annots");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Appearances = PdfName.Get("AP");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName FieldsKey = PdfName.Get("Fields");
    private static readonly PdfName Resources = PdfName.Get("DR");
    private static readonly PdfName Xfa = PdfName.Get("XFA");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName DocMdp = PdfName.Get("DocMDP");
    private static readonly PdfName UsageRights = PdfName.Get("UR3");
    private static readonly PdfName LegacyUsageRights = PdfName.Get("UR");
    private static readonly PdfName Metadata = PdfName.Get("Metadata");
    private static readonly PdfName SecurityStore = PdfName.Get("DSS");
    private static readonly PdfName PartialName = PdfName.Get("T");
    private static readonly PdfName FieldType = PdfName.Get("FT");
    private static readonly PdfName SignatureType = PdfName.Get("Sig");
    private static readonly PdfName Value = PdfName.Get("V");
    private static readonly PdfName Lock = PdfName.Get("Lock");
    private static readonly PdfName SeedValue = PdfName.Get("SV");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName TimestampType = PdfName.Get("DocTimeStamp");
    private static readonly PdfName TimestampSubFilter = PdfName.Get("ETSI.RFC3161");
    private static readonly PdfName SubFilter = PdfName.Get("SubFilter");
    private static readonly PdfName ParentKey = PdfName.Get("Parent");
    private static readonly PdfName PageKey = PdfName.Get("P");
    private static readonly PdfName Contents = PdfName.Get("Contents");
    private static readonly PdfName PageResources = PdfName.Get("Resources");
    private static readonly PdfName ValidationIndex = PdfName.Get("VRI");

    private readonly Dictionary<int, ChangeRole> _roles = new(SeededComparer.Instance);
    private readonly Dictionary<int, int> _fieldsByNumber = new(SeededComparer.Instance);
    private readonly List<ChangeField> _fields = [];
    private readonly Dictionary<int, List<int>> _sharers = new(SeededComparer.Instance);
    private readonly HashSet<long> _shares = new(SeededComparer.Instance);
    private readonly Stack<Pending> _structures = new();
    private readonly Stack<Pending> _parts = new();
    private readonly List<PdfObject> _contentRoots = [];

    private ChangeRoles()
    {
    }

    /// <summary>Gets the catalog the walk started from; null where the trailer's <c>/Root</c> is not a dictionary.</summary>
    public PdfDictionary? Catalog { get; private set; }

    /// <summary>
    /// Gets the <c>/Contents</c> and <c>/Resources</c> of every page and node of the page tree the walk met, as written:
    /// where the pages' contents start, which the walk does not follow.
    /// </summary>
    public IReadOnlyList<PdfObject> ContentRoots => _contentRoots;

    /// <summary>Gets the fields of the form, in the order the walk met them.</summary>
    public IReadOnlyList<ChangeField> Fields => _fields;

    /// <summary>Walks the structures of <paramref name="view"/>, a revision's read-only view, under <paramref name="monitor"/>.</summary>
    public static ChangeRoles Walk(PdfDocument view, ref OperationMonitor monitor)
    {
        var roles = new ChangeRoles();
        var trailer = view.Trailer;
        roles.Catalog = trailer.GetDictionary(PdfName.Root);
        roles._parts.Push(new Pending(trailer.GetRaw(PdfName.Info), ChangeRoleKind.Info, -1, -1));
        roles._structures.Push(new Pending(trailer.GetRaw(PdfName.Root), ChangeRoleKind.Catalog, -1, -1));

        while (roles._structures.TryPop(out var item) || roles._parts.TryPop(out item))
        {
            roles.Enter(item, ref monitor);
        }

        return roles;
    }

    /// <summary>
    /// Gets the other fields whose appearance reaches the object <paramref name="number"/>, an appearance or a part of one the
    /// first field to reach it holds by its role: their indexes in <see cref="Fields"/>, none where no other field does.
    /// </summary>
    public IReadOnlyList<int> SharersOf(int number) => _sharers.TryGetValue(number, out var fields) ? fields : [];

    /// <summary>
    /// Gets a value indicating whether the fields sharing appearances outgrew what the walk records — as many as the objects
    /// and fields it entered —, past which every appearance and part of one counts as shared with any field.
    /// </summary>
    public bool SharesCut { get; private set; }

    /// <summary>Gets the role of the object <paramref name="number"/>, <see cref="ChangeRoleKind.None"/> where nothing reached it.</summary>
    public ChangeRole RoleOf(int number) =>
        _roles.TryGetValue(number, out var role) ? role : new ChangeRole(ChangeRoleKind.None, -1, -1);

    /// <summary>Gets the field whose dictionary is the object <paramref name="number"/>, or null.</summary>
    public ChangeField? FieldOf(int number) => _fieldsByNumber.TryGetValue(number, out var index) ? _fields[index] : null;

    /// <summary>Gets the index in <see cref="Fields"/> of the field whose dictionary is the object <paramref name="number"/>, or −1.</summary>
    public int IndexOf(int number) => _fieldsByNumber.TryGetValue(number, out var index) ? index : -1;

    /// <summary>Tells whether <paramref name="area"/>, a <c>/Rect</c>, encloses a surface: a widget a viewer shows.</summary>
    internal static bool Encloses(PdfObject? area)
    {
        if (area?.Resolve() is not PdfArray rectangle || rectangle.Count != 4)
        {
            return false;
        }

        var width = Math.Abs((rectangle[2].AsNumber() ?? 0) - (rectangle[0].AsNumber() ?? 0));
        var height = Math.Abs((rectangle[3].AsNumber() ?? 0) - (rectangle[1].AsNumber() ?? 0));
        return width * height > 0;
    }

    private void Enter(Pending item, ref OperationMonitor monitor)
    {
        var value = item.Value;
        var number = -1;

        if (value is PdfReference reference)
        {
            number = reference.Id.Number;

            if (number <= 0)
            {
                return;
            }

            if (_roles.TryGetValue(number, out var known))
            {
                ShareIfPart(known, number, reference, item, ref monitor);
                return;
            }

            monitor.Check();
            _roles.Add(number, new ChangeRole(item.Kind, item.Field, item.Owner));
            value = reference.Resolve();
        }

        switch (item.Kind)
        {
            case ChangeRoleKind.Catalog:
                EnterCatalog(value as PdfDictionary);
                break;
            case ChangeRoleKind.PageTree:
                EnterPageTree(value, number);
                break;
            case ChangeRoleKind.Annots:
                PushItems(value as PdfArray, _structures, ChangeRoleKind.Annotation, -1, item.Owner);
                break;
            case ChangeRoleKind.Annotation:
                EnterAnnotation(value as PdfDictionary, number, item.Owner);
                break;
            case ChangeRoleKind.AcroForm:
                EnterAcroForm(value as PdfDictionary);
                break;
            case ChangeRoleKind.FieldList:
                PushItems(value as PdfArray, _structures, ChangeRoleKind.Field, item.Field, item.Owner);
                break;
            case ChangeRoleKind.Field:
                EnterField(value as PdfDictionary, number, item);
                break;
            case ChangeRoleKind.Appearance:
                EnterAppearance(value, item);
                break;
            case ChangeRoleKind.Permissions:
                EnterPermissions(value as PdfDictionary);
                break;
            case ChangeRoleKind.SecurityStore:
                EnterSecurityStore(value as PdfDictionary);
                break;
            case ChangeRoleKind.SecurityStoreIndex:
                PushParts(value, item with { Kind = ChangeRoleKind.SecurityStorePart });
                break;
            case ChangeRoleKind.Info:
                PushParts(value, item with { Kind = ChangeRoleKind.InfoPart });
                break;
            case ChangeRoleKind.Metadata:
                PushParts(value, item with { Kind = ChangeRoleKind.MetadataPart });
                break;
            case ChangeRoleKind.FormResources:
                PushParts(value, item with { Kind = ChangeRoleKind.FieldPart });
                break;
            case ChangeRoleKind.SignatureValue:
            case ChangeRoleKind.UsageRights:
                // A signature dictionary's /Reference may name the catalog through /Data: nothing in it is walked.
                break;
            default:
                PushParts(value, item);
                break;
        }
    }

    private void EnterCatalog(PdfDictionary? catalog)
    {
        if (catalog is null)
        {
            return;
        }

        _structures.Push(new Pending(catalog.GetRaw(Pages), ChangeRoleKind.PageTree, -1, -1));
        _structures.Push(new Pending(catalog.GetRaw(Perms), ChangeRoleKind.Permissions, -1, -1));
        _structures.Push(new Pending(catalog.GetRaw(AcroForm), ChangeRoleKind.AcroForm, -1, -1));
        _parts.Push(new Pending(catalog.GetRaw(Metadata), ChangeRoleKind.Metadata, -1, -1));
        _parts.Push(new Pending(catalog.GetRaw(SecurityStore), ChangeRoleKind.SecurityStore, -1, -1));
    }

    private void EnterPageTree(PdfObject? value, int number)
    {
        if (value is PdfArray kids)
        {
            PushItems(kids, _structures, ChangeRoleKind.PageTree, -1, number);
            return;
        }

        if (value is not PdfDictionary node)
        {
            return;
        }

        AddContentRoot(node.GetRaw(PageResources));

        if (node.GetName(PdfName.Type) != Page && node.GetRaw(Kids) is { } children)
        {
            _structures.Push(new Pending(children, ChangeRoleKind.PageTree, -1, number));
            return;
        }

        if (number > 0)
        {
            _roles[number] = new ChangeRole(ChangeRoleKind.Page, -1, -1);
        }

        AddContentRoot(node.GetRaw(Contents));
        _structures.Push(new Pending(node.GetRaw(Annots), ChangeRoleKind.Annots, -1, number));
    }

    private void AddContentRoot(PdfObject? value)
    {
        if (value is not null)
        {
            _contentRoots.Add(value);
        }
    }

    private void EnterSecurityStore(PdfDictionary? store)
    {
        if (store is null)
        {
            return;
        }

        // What the store lists keeps its class when an update rewrites it, unless the signed revision's pages draw it too
        // (ChangeClassifier); its dictionary and its /VRI are told apart only for the reports.
        foreach (var (key, value) in store)
        {
            var kind = key == ValidationIndex ? ChangeRoleKind.SecurityStoreIndex : ChangeRoleKind.SecurityStorePart;

            if (value is PdfReference or PdfDictionary or PdfArray)
            {
                _parts.Push(new Pending(value, kind, -1, -1));
            }
        }
    }

    private void EnterAnnotation(PdfDictionary? annotation, int number, int page)
    {
        if (annotation is null)
        {
            return;
        }

        _structures.Push(new Pending(annotation.GetRaw(Popup), ChangeRoleKind.Annotation, -1, page));
        _structures.Push(new Pending(annotation.GetRaw(Appearances), ChangeRoleKind.Appearance, -1, number));
    }

    private void EnterAcroForm(PdfDictionary? form)
    {
        if (form is null)
        {
            return;
        }

        _structures.Push(new Pending(form.GetRaw(FieldsKey), ChangeRoleKind.FieldList, -1, -1));
        _parts.Push(new Pending(form.GetRaw(Resources), ChangeRoleKind.FormResources, -1, -1));

        if (form.GetRaw(Xfa) is not PdfArray packets)
        {
            _parts.Push(new Pending(form.GetRaw(Xfa), ChangeRoleKind.FieldPart, -1, -1));
            return;
        }

        // An XFA array alternates a packet's name and its stream (ISO 32000-2, 12.7.9): filling the form rewrites "datasets".
        for (var i = 0; i + 1 < packets.Count; i += 2)
        {
            var kind = packets[i].AsText() == "datasets" ? ChangeRoleKind.FormData : ChangeRoleKind.FieldPart;
            _parts.Push(new Pending(packets[i + 1], kind, -1, -1));
        }
    }

    private void EnterField(PdfDictionary? node, int number, Pending item)
    {
        if (node is null)
        {
            return;
        }

        var parent = item.Field >= 0 ? _fields[item.Field] : null;
        int index;

        if (node.GetRaw(PartialName) is null && parent is not null)
        {
            // A kid without /T is a widget of the field above it (ISO 32000-2, 12.7.4).
            index = item.Field;
        }
        else
        {
            index = _fields.Count;
            var type = node.GetName(FieldType);
            var field = new ChangeField(
                node.GetRaw(PartialName) is { } partial ? new FieldNameLink(partial.Resolve() as PdfString, parent?.Name) : parent?.Name,
                number,
                type is null ? parent?.IsSignature == true : type == SignatureType);
            _fields.Add(field);

            if (number > 0)
            {
                _fieldsByNumber.TryAdd(number, index);
            }

            if (field.IsSignature && node.GetRaw(Value) is { } value)
            {
                ReadSignatureValue(field, value);
            }
        }

        if (number > 0)
        {
            // Entered under its parent's index, the field is known by its own once read.
            _roles[number] = new ChangeRole(ChangeRoleKind.Field, index, item.Owner);
        }

        var facts = _fields[index];
        facts.IsVisible |= Encloses(node.GetRaw(Rect));
        _structures.Push(new Pending(node.GetRaw(Kids), ChangeRoleKind.FieldList, index, number));
        _structures.Push(new Pending(node.GetRaw(Appearances), ChangeRoleKind.Appearance, index, number));

        if (facts.IsSignature && index != item.Field)
        {
            _structures.Push(new Pending(node.GetRaw(Value), ChangeRoleKind.SignatureValue, index, number));
        }
        else
        {
            _parts.Push(new Pending(node.GetRaw(Value), ChangeRoleKind.FieldPart, index, number));
        }

        _parts.Push(new Pending(node.GetRaw(Lock), ChangeRoleKind.FieldPart, index, number));
        _parts.Push(new Pending(node.GetRaw(SeedValue), ChangeRoleKind.FieldPart, index, number));
    }

    private static void ReadSignatureValue(ChangeField field, PdfObject value)
    {
        if (value.Resolve() is not PdfDictionary signature)
        {
            return;
        }

        field.IsSigned = true;
        field.SignatureNumber = value is PdfReference reference ? reference.Id.Number : -1;
        field.IsTimestamp = signature.GetName(PdfName.Type) == TimestampType || signature.GetName(SubFilter) == TimestampSubFilter;
    }

    /// <summary>
    /// Records that the field of <paramref name="item"/> reaches, through its appearance, the object <paramref name="number"/>
    /// another field's appearance reached first, and walks its parts for that field too: a change to it changes both fields'
    /// appearances (#767). Each object is entered once a field, so that a cycle ends, and the pairs are bounded by the objects
    /// and fields the walk entered; past that bound, every appearance and part of one counts as shared (<see cref="SharesCut"/>).
    /// </summary>
    private void ShareIfPart(ChangeRole known, int number, PdfReference reference, Pending item, ref OperationMonitor monitor)
    {
        if (item.Field < 0 || known.Field < 0 || known.Field == item.Field
            || item.Kind is not (ChangeRoleKind.Appearance or ChangeRoleKind.FieldPart)
            || known.Kind is not (ChangeRoleKind.Appearance or ChangeRoleKind.FieldPart))
        {
            return;
        }

        if (_shares.Count >= _roles.Count + _fields.Count)
        {
            SharesCut = true;
            return;
        }

        if (!_shares.Add(((long)number << 32) | (uint)item.Field))
        {
            return;
        }

        monitor.Check();

        if (!_sharers.TryGetValue(number, out var fields))
        {
            fields = [];
            _sharers.Add(number, fields);
        }

        fields.Add(item.Field);
        var value = reference.Resolve();

        if (item.Kind == ChangeRoleKind.Appearance)
        {
            EnterAppearance(value, item);
        }
        else
        {
            PushParts(value, item);
        }
    }

    private void EnterAppearance(PdfObject? value, Pending item)
    {
        var parts = item.Field >= 0 ? ChangeRoleKind.FieldPart : ChangeRoleKind.AnnotationPart;

        if (value is PdfStream stream)
        {
            PushParts(stream.Dictionary, new Pending(null, parts, item.Field, item.Owner));
            return;
        }

        if (value is PdfDictionary states)
        {
            foreach (var (_, state) in states)
            {
                _structures.Push(new Pending(state, ChangeRoleKind.Appearance, item.Field, item.Owner));
            }
        }
    }

    private void EnterPermissions(PdfDictionary? permissions)
    {
        if (permissions is null)
        {
            return;
        }

        foreach (var (key, value) in permissions)
        {
            if (key == UsageRights || key == LegacyUsageRights)
            {
                _structures.Push(new Pending(value, ChangeRoleKind.UsageRights, -1, -1));
            }
            else if (key == DocMdp)
            {
                _structures.Push(new Pending(value, ChangeRoleKind.SignatureValue, -1, -1));
            }
        }
    }

    /// <summary>Pushes what <paramref name="value"/> refers to, at any depth, with <paramref name="item"/>'s role.</summary>
    private void PushParts(PdfObject? value, Pending item)
    {
        switch (value)
        {
            case PdfStream stream:
                PushParts(stream.Dictionary, item);
                break;
            case PdfDictionary dictionary:
                foreach (var (key, entry) in dictionary)
                {
                    // A widget's /P names its page and a node's /Parent the node above: neither is a part of what holds them.
                    if (key != PageKey && key != ParentKey && entry is PdfReference or PdfDictionary or PdfArray)
                    {
                        _parts.Push(item with { Value = entry });
                    }
                }

                break;
            case PdfArray array:
                PushItems(array, _parts, item.Kind, item.Field, item.Owner);
                break;
        }
    }

    private static void PushItems(PdfArray? items, Stack<Pending> stack, ChangeRoleKind kind, int field, int owner)
    {
        if (items is null)
        {
            return;
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (items[i] is PdfReference or PdfDictionary or PdfArray)
            {
                stack.Push(new Pending(items[i], kind, field, owner));
            }
        }
    }

    /// <summary>A value still to walk, with the role it gives the object it is or names.</summary>
    private readonly record struct Pending(PdfObject? Value, ChangeRoleKind Kind, int Field, int Owner);
}
