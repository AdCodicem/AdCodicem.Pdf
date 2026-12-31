using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Classifies the changes the revisions after a signature made, and judges them against the permissions in force (M04
/// slice 7, <see cref="PdfDocument.ClassifyChanges"/>).
/// </summary>
/// <remarks>
/// <para>
/// The signed revision and the newest are opened as their views and compared as <see cref="RevisionComparer"/> compares
/// them, an object the signed revision does not define counted as added whatever bytes its entry points to. Each view's
/// structures are walked (<see cref="ChangeRoles"/>); each change takes the role the newest revision gives the object, and a
/// dictionary or an array that leads to the structures — the catalog, a page, the form, <c>/Perms</c>, a field, a list of
/// fields or of annotations — is compared with what it was, key by key or item by item, its changed keys deciding its class.
/// </para>
/// <para>
/// An object the signed revision defined keeps the class of a structure only where the signed revision held it in the same
/// structure, under the same holder: an object put to another use — a content stream turned into an annotation, a font a
/// page uses redefined through the appearance that also names it — is <see cref="PdfChangeClass.Other"/>. What a field's
/// appearance or value refers to below the structures themselves, redefined, is a fill only where the signed revision
/// reached it through fields alone, signature fields aside (#772); what the security store or anything else refers to keeps its class only when
/// added: one redefined is <see cref="PdfChangeClass.Other"/>, since the page contents the walk does not follow may use it.
/// </para>
/// <para>
/// Whether something refers to an object no structure reaches is asked of the objects the later revisions define, from the
/// newest trailer, then, only for what remains unreached, of the whole newest revision; whether an object of the signed
/// revision no structure reached was shown at all is asked of the whole signed revision, only when one such is put to a
/// structure's use. Both walks are bounded by the views' indexes, and the token is checked once an object.
/// </para>
/// </remarks>
internal sealed class ChangeClassifier
{
    private static readonly PdfName SecurityStore = PdfName.Get("DSS");
    private static readonly PdfName Extensions = PdfName.Get("Extensions");
    private static readonly PdfName Version = PdfName.Get("Version");
    private static readonly PdfName Metadata = PdfName.Get("Metadata");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName Kids = PdfName.Get("Kids");
    private static readonly PdfName Annots = PdfName.Get("Annots");
    private static readonly PdfName UsageRights = PdfName.Get("UR3");
    private static readonly PdfName LegacyUsageRights = PdfName.Get("UR");
    private static readonly PdfName SignatureFlags = PdfName.Get("SigFlags");
    private static readonly PdfName Widget = PdfName.Get("Widget");
    private static readonly PdfName Value = PdfName.Get("V");
    private static readonly PdfName AppearanceState = PdfName.Get("AS");
    private static readonly PdfName Appearances = PdfName.Get("AP");
    private static readonly PdfName Lock = PdfName.Get("Lock");
    private static readonly PdfName SeedValue = PdfName.Get("SV");

    /// <summary>The keys of the form dictionary whose change is a fill (ISO 32000-2, 12.7.3).</summary>
    private static readonly HashSet<PdfName> FormFillKeys =
        [PdfName.Get("DR"), PdfName.Get("DA"), PdfName.Get("Q"), PdfName.Get("NeedAppearances")];

    /// <summary>The keys of a field or a widget a fill rewrites beside its value and its appearance.</summary>
    private static readonly HashSet<PdfName> FieldFillKeys =
        [PdfName.Get("F"), PdfName.Get("DA"), PdfName.Get("Q"), PdfName.Get("MK"), PdfName.Get("Ff"), PdfName.Type];

    private readonly PdfDocument _older;
    private readonly PdfDocument _newer;
    private readonly ChangeRoles _olderRoles;
    private readonly ChangeRoles _newerRoles;
    private readonly HashSet<int> _defined;
    private readonly List<int> _redefined;
    private HashSet<int>? _referencedByLater;
    private HashSet<int>? _referencedFromStructures;
    private HashSet<int>? _reachableNow;
    private HashSet<int>? _reachableBefore;
    private HashSet<int>? _pageContentBefore;
    private HashSet<int>? _reachedOutsideTheStoreBefore;
    private HashSet<int>? _reachedOutsideTheFormBefore;

    private ChangeClassifier(PdfDocument older, PdfDocument newer, ChangeRoles olderRoles, ChangeRoles newerRoles, HashSet<int> defined, List<int> redefined)
    {
        _redefined = redefined;
        _older = older;
        _newer = newer;
        _olderRoles = olderRoles;
        _newerRoles = newerRoles;
        _defined = defined;
    }

    /// <summary>
    /// Tells whether classifying the changes after <paramref name="signature"/> compares two revisions: the document is not
    /// encrypted, its history is reliable, and the signature's coverage closes a revision before the newest. Any other
    /// classification is decided without opening a view.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="history">Its revision history.</param>
    /// <param name="signature">The signature whose later changes would be classified.</param>
    public static bool Compares(PdfDocument document, PdfRevisionHistory history, PdfSignatureInfo signature) =>
        !document.IsEncrypted && history.IsReliable && signature.Coverage != PdfSignatureCoverage.Undecidable &&
        signature.Revision is int closed && closed < history.Revisions.Count - 1;

    /// <summary>
    /// Classifies the changes after <paramref name="signature"/>, a signature of <paramref name="document"/>, whose history is
    /// <paramref name="history"/>, under <paramref name="monitor"/>.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="history">Its revision history.</param>
    /// <param name="signature">The signature whose later changes are classified.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    /// <param name="complete">Set to false where a guard cut a read of either view, the result then not to be kept.</param>
    /// <param name="budget">What a validation's content rules may still decode; null outside one.</param>
    public static PdfSignatureChanges Classify(
        PdfDocument document,
        PdfRevisionHistory history,
        PdfSignatureInfo signature,
        ref OperationMonitor monitor,
        out bool complete,
        ContentBudget? budget = null)
    {
        complete = true;

        if (document.IsEncrypted)
        {
            return NotAnalyzed(signature, PdfNotAnalyzedReason.Encrypted);
        }

        if (!history.IsReliable)
        {
            return NotAnalyzed(signature, PdfNotAnalyzedReason.UnreliableHistory);
        }

        if (signature.Coverage == PdfSignatureCoverage.Undecidable)
        {
            return NotAnalyzed(signature, PdfNotAnalyzedReason.UndecidableCoverage);
        }

        if (signature.Revision is not int closed || closed >= history.Revisions.Count)
        {
            return NotAnalyzed(signature, PdfNotAnalyzedReason.NoRevisionClosed);
        }

        if (closed == history.Revisions.Count - 1)
        {
            return new PdfSignatureChanges(signature, PdfChangeVerdict.Intact, []);
        }

        var signed = history.Revisions[closed];
        using var older = signed.OpenUnder(monitor);
        monitor.CountOn(older.Reader.LastOperationChecks);
        using var newer = history.Revisions[^1].OpenNewestUnder(monitor);
        monitor.CountOn(newer.Reader.LastOperationChecks);
        var diff = RevisionComparer.Compare(document, older, signed.End, newer, olderBytesAreOlder: false, ref monitor, budget);
        var origin = new MetadataOrigin(document, history, ofUpdate: false, budget);
        var changes = Classify(signature, older, newer, diff, ref monitor, origin);

        // The roles, the reach and the signed revision's signatures read the views after the comparison reported what its
        // guards cut: what theirs cut is reported too, before the views go.
        RevisionComparer.ReportLimits(older.Diagnostics, document);
        RevisionComparer.ReportLimits(newer.Diagnostics, document);
        complete = !HasLimit(older.Diagnostics) && !HasLimit(newer.Diagnostics) && !origin.WasCut;
        return changes;
    }

    /// <summary>
    /// Classifies <paramref name="diff"/>, what <paramref name="newer"/> changes in <paramref name="older"/>, the view of the
    /// revision <paramref name="signature"/> closes, and judges it against the permissions that view declares.
    /// </summary>
    /// <remarks>
    /// <paramref name="newer"/> is read through <see cref="PdfDocument.GetObject(int)"/>, its trailer and its catalog alone: a
    /// document with edits in its change set, set against its newest revision's view with a diff of those edits, is classified
    /// as if it were the next revision — the check a save makes before it writes (M04 slice 9). Without
    /// <paramref name="origin"/>, a metadata change is judged by what stands in <paramref name="newer"/> alone.
    /// </remarks>
    internal static PdfSignatureChanges Classify(
        PdfSignatureInfo signature, PdfDocument older, PdfDocument newer, PdfRevisionDiff diff, ref OperationMonitor monitor, MetadataOrigin? origin = null)
    {
        var defined = new HashSet<int>(SeededComparer.Instance);
        var redefined = new List<int>();

        foreach (var id in diff.Added)
        {
            defined.Add(id.Number);
        }

        foreach (var id in diff.Changed)
        {
            defined.Add(id.Number);
            redefined.Add(id.Number);
        }

        var classifier = new ChangeClassifier(
            older, newer, ChangeRoles.Walk(older, ref monitor), ChangeRoles.Walk(newer, ref monitor), defined, redefined);
        var restrictions = ChangeRestrictions.For(older.GetSignaturesUnder(monitor));
        var found = new List<(PdfObjectId Id, PdfObjectChangeKind Kind, Classified Class)>();
        var total = diff.Added.Count + diff.Changed.Count + diff.RewrittenUnchanged.Count + diff.Freed.Count;
        monitor.Start(PdfProgressStage.Comparing, total);

        foreach (var id in diff.Added)
        {
            monitor.Advance(found.Count);
            found.Add((id, PdfObjectChangeKind.Added, classifier.ClassOfAdded(id.Number, ref monitor)));
        }

        foreach (var id in diff.Changed)
        {
            monitor.Advance(found.Count);
            found.Add((id, PdfObjectChangeKind.Redefined, classifier.ClassOfRedefined(id.Number, ref monitor)));
        }

        foreach (var id in diff.RewrittenUnchanged)
        {
            monitor.Advance(found.Count);
            found.Add((id, PdfObjectChangeKind.Redefined, new Classified(PdfChangeClass.Unchanged, -1)));
        }

        foreach (var id in diff.Freed)
        {
            monitor.Advance(found.Count);
            found.Add((id, PdfObjectChangeKind.Freed, classifier.ClassOfFreed(id.Number, ref monitor)));
        }

        found.Sort(static (a, b) => a.Id.Number.CompareTo(b.Id.Number));
        var judged = classifier.Judge(signature, found, restrictions, origin, ref monitor);
        monitor.End(total);
        return judged;
    }

    private static PdfSignatureChanges NotAnalyzed(PdfSignatureInfo signature, PdfNotAnalyzedReason reason) =>
        new(signature, reason);

    /// <summary>Tells whether <paramref name="diagnostics"/> hold a guard's report.</summary>
    internal static bool HasLimit(PdfDiagnostics diagnostics)
    {
        foreach (var report in diagnostics)
        {
            if (report.Code.IsLimit)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives each change the permission it breaks: a metadata change is allowed under a certification only beside another
    /// change made after the signature, every revision after it judged together — Acrobat touches <c>/Info</c> and the XMP
    /// with every save —, and breaks DocMDP alone, unless it stood beside one when it was written (<see cref="MetadataOrigin"/>,
    /// #1488). Any change other than metadata accompanies it, a forbidden one included,
    /// which then breaks the permission in its stead; a catalog change of <c>/Version</c> or <c>/Extensions</c> alone, an
    /// object nothing refers to and an object written again unchanged do not (#758).
    /// </summary>
    private PdfSignatureChanges Judge(
        PdfSignatureInfo signature, List<(PdfObjectId Id, PdfObjectChangeKind Kind, Classified Class)> found, ChangeRestrictions restrictions,
        MetadataOrigin? origin, ref OperationMonitor monitor)
    {
        var accompanied = false;
        var changed = false;
        List<int>? metadata = null;

        foreach (var (id, _, classified) in found)
        {
            accompanied |= classified.AccompaniesMetadata;
            changed |= classified.Class != PdfChangeClass.Unchanged;

            if (classified.Class == PdfChangeClass.Metadata)
            {
                (metadata ??= []).Add(id.Number);
            }
        }

        if (!accompanied && metadata is not null && restrictions.DocMdp is not null && origin is not null)
        {
            accompanied = origin.WasAccompanied(signature, _older, _newer, metadata, ref monitor);
        }

        var changes = new PdfObjectChange[found.Count];
        var forbidden = false;
        var accompanies = false;
        var names = new Dictionary<int, (FieldNameLink? Name, bool Locked)>(SeededComparer.Instance);
        var olderNames = new Dictionary<int, (FieldNameLink? Name, bool Locked)>(SeededComparer.Instance);
        var bound = _newer.Reader.Guard.Bound(PdfLimit.Object);
        var check = new NameCheck(restrictions, bound, signature.Position);
        var removed = restrictions.HasLocks ? RemovedLocked(check, olderNames) : default;
        var olderParts = restrictions.HasLocks ? LockedParts(_olderRoles, found, olderNames, check, ref monitor) : null;
        var newerParts = restrictions.HasLocks ? LockedParts(_newerRoles, found, names, check, ref monitor) : null;

        for (var i = 0; i < changes.Length; i++)
        {
            var (id, kind, classified) = found[i];
            FieldNameLink? name = null;
            var locked = false;

            // A field object the classification gave no field — its role changed, it moved — is still that field in the newest
            // form, named and locked as it is named there (#777).
            var index = classified.Field >= 0 ? classified.Field
                : _newerRoles.RoleOf(id.Number) is { Kind: ChangeRoleKind.Field, Field: >= 0 } field ? field.Field : -1;

            if (index >= 0)
            {
                (name, locked) = NameOf(_newerRoles, index, names, check);
            }

            // A lock names fields as the signed revision named them: a field it held under a locked name — or a part the walk
            // gave it, its /Kids, its appearances — stays locked once a later revision renames it, moves it or frees it, and
            // the change that takes a locked field out of the form is the lock's (#759); so is a change to an appearance, or a
            // part of one, a locked field shares with another (#767).
            if (restrictions.HasLocks)
            {
                var role = _olderRoles.RoleOf(id.Number);

                if (role.Field >= 0 && NameOf(_olderRoles, role.Field, olderNames, check) is (var older, true))
                {
                    name = locked ? name : older;
                    locked = true;
                }

                locked |= removed.Holds(role, id.Number) || olderParts!.Contains(id.Number) || newerParts!.Contains(id.Number);
            }

            var broken = BrokenPermission(classified.Class, locked, restrictions, accompanied);
            forbidden |= broken is not null;
            accompanies |= broken is null && classified.AccompaniesMetadata;
            changes[i] = new PdfObjectChange(id, kind, classified.Class, broken, name);
        }

        var verdict = forbidden ? PdfChangeVerdict.ForbiddenChanges : changed ? PdfChangeVerdict.AllowedChanges : PdfChangeVerdict.Intact;
        return new PdfSignatureChanges(signature, verdict, changes.AsReadOnly()) { NameBoundReached = check.Reached, AccompaniesMetadata = accompanies };
    }

    /// <summary>
    /// The name of field <paramref name="index"/> of <paramref name="roles"/>, and whether a lock in force names it: matched
    /// once a field, in <paramref name="names"/>, by <paramref name="check"/>, within its budget (#768). The change keeps the
    /// field's link, which the fields of one tree share, never the name made (#757), and only within what one object may
    /// weigh: fields that share a long partial name could otherwise make names far longer than the file.
    /// </summary>
    private (FieldNameLink? Name, bool Locked) NameOf(
        ChangeRoles roles, int index, Dictionary<int, (FieldNameLink? Name, bool Locked)> names, NameCheck check)
    {
        if (!names.TryGetValue(index, out var known))
        {
            var link = roles.Fields[index].Name;
            var kept = link is not null && link.Weight <= check.Bound ? link : null;
            known = (kept, check.Locks(link, _newer.Reader.Guard));
            names.Add(index, known);
        }

        return known;
    }

    /// <summary>
    /// The objects among <paramref name="changed"/> that the appearance of a locked field of <paramref name="roles"/> reaches
    /// (#767): the fields whose appearances reach them are found from the changes up, through every container the walk kept
    /// (<see cref="ChangeRoles.ContainersOf"/>); their names are made, those a lock names kept; and what they reach is marked
    /// from them down, through the same containers. Each object is visited once up and once down, so that a part a thousand
    /// fields share costs its containers once.
    /// </summary>
    private HashSet<int> LockedParts(
        ChangeRoles roles, List<(PdfObjectId Id, PdfObjectChangeKind Kind, Classified Class)> changed,
        Dictionary<int, (FieldNameLink? Name, bool Locked)> names, NameCheck check, ref OperationMonitor monitor)
    {
        var visited = new HashSet<int>(SeededComparer.Instance);
        var below = new Dictionary<int, List<int>>(SeededComparer.Instance);
        var pending = new Stack<int>();
        var fields = new List<int>();

        foreach (var (id, _, _) in changed)
        {
            if (roles.ContainersOf(id.Number).Count > 0 && visited.Add(id.Number))
            {
                pending.Push(id.Number);
            }
        }

        while (pending.TryPop(out var number))
        {
            monitor.Check();

            if (roles.RoleOf(number) is { Kind: ChangeRoleKind.Field, Field: >= 0 })
            {
                fields.Add(number);
            }

            var containers = roles.ContainersOf(number);

            for (var i = 0; i < containers.Count; i++)
            {
                var container = containers[i];

                if (!below.TryGetValue(container, out var parts))
                {
                    parts = [];
                    below.Add(container, parts);
                }

                parts.Add(number);

                if (visited.Add(container))
                {
                    pending.Push(container);
                }
            }
        }

        var marked = new HashSet<int>(SeededComparer.Instance);

        foreach (var number in fields)
        {
            if (NameOf(roles, roles.RoleOf(number).Field, names, check).Locked && marked.Add(number))
            {
                pending.Push(number);
            }
        }

        while (pending.TryPop(out var number))
        {
            monitor.Check();

            if (!below.TryGetValue(number, out var parts))
            {
                continue;
            }

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];

                if (marked.Add(part))
                {
                    pending.Push(part);
                }
            }
        }

        return marked;
    }

    /// <summary>
    /// Where the fields the signed revision held under a locked name and the newest form no longer holds were listed: the
    /// fields above them, whose <c>/Kids</c> listed them, and the form's <c>/Fields</c> for those at its top. A field is an
    /// indirect object (ISO 32000-2, 12.7.4), known by its number in both forms.
    /// </summary>
    /// <remarks>
    /// A kid written direct, which the specification does not allow, is listed by no number: its holder is taken as the
    /// form's top, and a field above it written direct too is not reached.
    /// </remarks>
    private RemovedFields RemovedLocked(NameCheck check, Dictionary<int, (FieldNameLink? Name, bool Locked)> olderNames)
    {
        var owners = new HashSet<int>(SeededComparer.Instance);
        var ownerFields = new HashSet<int>(SeededComparer.Instance);
        var top = false;
        var fields = _olderRoles.Fields;

        for (var index = 0; index < fields.Count; index++)
        {
            var number = fields[index].Number;

            if (number <= 0 || _newerRoles.IndexOf(number) >= 0 || !NameOf(_olderRoles, index, olderNames, check).Locked)
            {
                continue;
            }

            var owner = _olderRoles.RoleOf(number).Owner;

            if (owner > 0)
            {
                owners.Add(owner);
                ownerFields.Add(_olderRoles.IndexOf(owner));
            }
            else
            {
                top = true;
            }
        }

        return new RemovedFields(owners, ownerFields, top);
    }

    private static PdfSignaturePermissionKind? BrokenPermission(PdfChangeClass changeClass, bool locked, ChangeRestrictions restrictions, bool accompanied)
    {
        var docMdp = restrictions.DocMdp;

        return changeClass switch
        {
            PdfChangeClass.Metadata when docMdp is not null && !accompanied => PdfSignaturePermissionKind.DocMdp,
            PdfChangeClass.FormFill when docMdp == 1 => PdfSignaturePermissionKind.DocMdp,
            PdfChangeClass.FormFill when locked => PdfSignaturePermissionKind.FieldLock,
            PdfChangeClass.NewSignature when docMdp == 1 => PdfSignaturePermissionKind.DocMdp,
            PdfChangeClass.Annotation when docMdp is 1 or 2 => PdfSignaturePermissionKind.DocMdp,
            PdfChangeClass.Other when docMdp is not null => PdfSignaturePermissionKind.DocMdp,
            PdfChangeClass.Other when locked => PdfSignaturePermissionKind.FieldLock,
            _ => null,
        };
    }

    private Classified ClassOfAdded(int number, ref OperationMonitor monitor)
    {
        var role = _newerRoles.RoleOf(number);

        return role.Kind switch
        {
            ChangeRoleKind.None => new Classified(IsReferencedNow(number, ref monitor) ? PdfChangeClass.Other : PdfChangeClass.Unreferenced, -1),
            ChangeRoleKind.SecurityStore or ChangeRoleKind.SecurityStoreIndex or ChangeRoleKind.SecurityStorePart => new Classified(PdfChangeClass.SecurityStore, -1),
            ChangeRoleKind.Info or ChangeRoleKind.InfoPart or ChangeRoleKind.Metadata or ChangeRoleKind.MetadataPart => new Classified(PdfChangeClass.Metadata, -1),
            ChangeRoleKind.Annotation or ChangeRoleKind.AnnotationPart => new Classified(PdfChangeClass.Annotation, -1),
            ChangeRoleKind.UsageRights => new Classified(PdfChangeClass.NewSignature, -1),
            ChangeRoleKind.FormData or ChangeRoleKind.FormResources => new Classified(PdfChangeClass.FormFill, -1),
            ChangeRoleKind.Catalog => CompareCatalog(_olderRoles.Catalog, _newer.GetObject(number)),
            ChangeRoleKind.AcroForm => CompareForm(_olderRoles.Catalog.Get(AcroForm), _newer.GetObject(number)),
            ChangeRoleKind.Permissions => ComparePermissions(_olderRoles.Catalog.Get(Perms), _newer.GetObject(number)),
            ChangeRoleKind.Annots => CompareAnnotations(OlderValue(role.Owner, Annots), _newer.GetObject(number)),
            ChangeRoleKind.FieldList => CompareFieldList(
                role.Owner > 0 ? OlderValue(role.Owner, Kids) : _olderRoles.Catalog.GetDictionary(AcroForm).Get(Fields), _newer.GetObject(number)),
            ChangeRoleKind.Appearance when role.Field < 0 => new Classified(PdfChangeClass.Annotation, -1),
            ChangeRoleKind.Field or ChangeRoleKind.Appearance or ChangeRoleKind.FieldPart or ChangeRoleKind.SignatureValue => ClassOfFieldObject(number, role),
            _ => new Classified(PdfChangeClass.Other, -1),
        };
    }

    /// <summary>
    /// Gives an object a field reaches, added after the signature, its class: a signature field's is a signature, an invisible
    /// time stamp's own field, widget and dictionary a time stamp; another field's is a fill when the field was there already,
    /// and a field added otherwise.
    /// </summary>
    private Classified ClassOfFieldObject(int number, ChangeRole role)
    {
        if (role.Field < 0)
        {
            // A part of the form's default resources or XFA added is filled, as long as the form that names it, compared, is a fill
            // too; one rewritten in place stays another change (ClassOfFieldPart). The signature /Perms /DocMDP names is not replaced.
            return new Classified(role.Kind == ChangeRoleKind.FieldPart ? PdfChangeClass.FormFill : PdfChangeClass.Other, -1);
        }

        var field = _newerRoles.Fields[role.Field];
        var before = field.Number > 0 ? _olderRoles.FieldOf(field.Number) : null;

        if (field.IsSignature)
        {
            if (before is { IsSigned: true })
            {
                return new Classified(PdfChangeClass.Other, role.Field);
            }

            var timestamp = field.IsTimestamp && !field.IsVisible && role.Kind is ChangeRoleKind.Field or ChangeRoleKind.SignatureValue;
            return new Classified(timestamp ? PdfChangeClass.DocumentTimestamp : PdfChangeClass.NewSignature, role.Field);
        }

        // A widget added to a field that was there, or a field added, is a field added: a fill writes no new widget.
        var addedWidget = role.Kind == ChangeRoleKind.Field && number != field.Number;
        return new Classified(before is not null && !addedWidget ? PdfChangeClass.FormFill : PdfChangeClass.Other, role.Field);
    }

    private Classified ClassOfRedefined(int number, ref OperationMonitor monitor)
    {
        var role = _newerRoles.RoleOf(number);

        if (role.Kind == ChangeRoleKind.None)
        {
            return new Classified(IsReferencedNow(number, ref monitor) ? PdfChangeClass.Other : PdfChangeClass.Unreferenced, -1);
        }

        var before = _olderRoles.RoleOf(number);

        if (before.Kind != role.Kind || before.Owner != role.Owner || !SameField(before, role))
        {
            // An object no structure of the signed revision reached, and nothing at all referred to, showed nothing: it is put
            // to its first use as an object added would be.
            return before.Kind == ChangeRoleKind.None && !IsReachableBefore(number, ref monitor)
                ? ClassOfAdded(number, ref monitor)
                : new Classified(PdfChangeClass.Other, -1);
        }

        // An object a structure holds that the signed revision's pages also draw — a content stream named as an appearance,
        // the store or the metadata — is page content redefined, whatever else names it.
        // What the store lists, rewritten, stays a store update only where nothing but the store reached it in the signed
        // revision: an object the catalog, /Info or the pages also reach, listed in the store too, was put there to be changed.
        if (role.Kind is ChangeRoleKind.SecurityStore or ChangeRoleKind.SecurityStoreIndex or ChangeRoleKind.SecurityStorePart &&
            IsReachedOutsideTheStoreBefore(number, ref monitor))
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        if (role.Kind is ChangeRoleKind.Info or ChangeRoleKind.Metadata or
                ChangeRoleKind.Annotation or ChangeRoleKind.Appearance or ChangeRoleKind.FormData or ChangeRoleKind.FormResources or
                ChangeRoleKind.FieldPart &&
            IsPageContentBefore(number, ref monitor))
        {
            return new Classified(PdfChangeClass.Other, role.Field);
        }

        var older = _older.GetObject(number);
        var newer = _newer.GetObject(number);

        return role.Kind switch
        {
            // A store's array or validation entry renewed in place is a store update (ISO 32000-2, 12.8.4.3); one the pages
            // draw was turned to Other above.
            ChangeRoleKind.SecurityStore or ChangeRoleKind.SecurityStoreIndex or ChangeRoleKind.SecurityStorePart => new Classified(PdfChangeClass.SecurityStore, -1),
            ChangeRoleKind.Info or ChangeRoleKind.Metadata => new Classified(PdfChangeClass.Metadata, -1),
            ChangeRoleKind.Annotation => new Classified(PdfChangeClass.Annotation, -1),
            ChangeRoleKind.Appearance when role.Field < 0 => new Classified(PdfChangeClass.Annotation, -1),
            ChangeRoleKind.FormData or ChangeRoleKind.FormResources => new Classified(PdfChangeClass.FormFill, role.Field),
            ChangeRoleKind.Catalog => CompareCatalog(older as PdfDictionary, newer),
            ChangeRoleKind.AcroForm => CompareForm(older, newer),
            ChangeRoleKind.Permissions => ComparePermissions(older, newer),
            ChangeRoleKind.Page => ComparePage(older, newer),
            ChangeRoleKind.Annots => CompareAnnotations(older, newer),
            ChangeRoleKind.FieldList => CompareFieldList(older, newer),
            ChangeRoleKind.Field => CompareField(older, newer, role.Field),
            ChangeRoleKind.Appearance => ClassOfAppearance(role.Field),
            ChangeRoleKind.FieldPart => ClassOfFieldPart(number, role.Field, ref monitor),
            _ => new Classified(PdfChangeClass.Other, role.Field),
        };
    }

    private bool SameField(ChangeRole before, ChangeRole now)
    {
        if (before.Field < 0 || now.Field < 0)
        {
            return before.Field == now.Field;
        }

        return _olderRoles.Fields[before.Field].Number == _newerRoles.Fields[now.Field].Number;
    }

    /// <summary>
    /// A part of a field rewritten in place — a font or a resource its appearance names, an indirect <c>/V</c> — that the
    /// signed revision reached through fields alone, signature fields aside: a fill (#772). A part anything else reached
    /// too — an action, a name tree, an outline, a page's resources, a signature field's appearance — stays another change,
    /// for rewriting it changes that too; so does a part of a
    /// signature field — its <c>/Lock</c>, its <c>/SV</c>, what its appearance names —, which no fill writes, and a part of
    /// no field, the form's <c>/DR</c> or an XFA packet, whose template is what a dynamic form shows.
    /// </summary>
    private Classified ClassOfFieldPart(int number, int index, ref OperationMonitor monitor) =>
        index >= 0 && !_newerRoles.Fields[index].IsSignature && !IsReachedOutsideTheFormBefore(number, ref monitor)
            ? new Classified(PdfChangeClass.FormFill, index)
            : new Classified(PdfChangeClass.Other, index);

    /// <summary>
    /// Tells whether the signed revision reaches <paramref name="number"/> otherwise than through its form: from its trailer,
    /// and from every entry of its catalog but <c>/AcroForm</c>, entering no field but a signature field — a widget a page
    /// lists is entered by the form's walk, not by the page's — walked once, when first asked.
    /// </summary>
    private bool IsReachedOutsideTheFormBefore(int number, ref OperationMonitor monitor)
    {
        if (_reachedOutsideTheFormBefore is null)
        {
            var roots = new List<PdfObject>();

            foreach (var (key, value) in _older.Trailer)
            {
                if (key != PdfName.Root)
                {
                    roots.Add(value);
                }
            }

            if (_olderRoles.Catalog is { } catalog)
            {
                foreach (var (key, value) in catalog)
                {
                    if (key != AcroForm)
                    {
                        roots.Add(value);
                    }
                }
            }

            var skipped = _older.Trailer.GetRaw(PdfName.Root) is PdfReference root ? root.Id.Number : -1;
            _reachedOutsideTheFormBefore = Reach(roots, ref monitor, skipped: skipped, fields: _olderRoles);
        }

        return _reachedOutsideTheFormBefore.Contains(number);
    }

    /// <summary>A field's appearance drawn again: a fill, or the appearance a signature field takes as it is signed.</summary>
    private Classified ClassOfAppearance(int index)
    {
        var field = _newerRoles.Fields[index];

        if (!field.IsSignature)
        {
            return new Classified(PdfChangeClass.FormFill, index);
        }

        return new Classified(WasSigned(field) ? PdfChangeClass.Other : PdfChangeClass.NewSignature, index);
    }

    /// <summary>
    /// Gives an object freed after the signature its class from the role the signed revision gave it: an annotation, its
    /// appearance, a fill's replaced appearance and the security store's contents may go; never what the signed revision's
    /// pages draw.
    /// </summary>
    private Classified ClassOfFreed(int number, ref OperationMonitor monitor)
    {
        var role = _olderRoles.RoleOf(number);

        if (role.Kind == ChangeRoleKind.None || IsPageContentBefore(number, ref monitor) ||
            (role.Kind is ChangeRoleKind.SecurityStore or ChangeRoleKind.SecurityStoreIndex or ChangeRoleKind.SecurityStorePart &&
             IsReachedOutsideTheStoreBefore(number, ref monitor)))
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        if (role.Kind == ChangeRoleKind.Appearance && role.Field >= 0)
        {
            var field = _olderRoles.Fields[role.Field];
            var index = field.Number > 0 ? _newerRoles.IndexOf(field.Number) : -1;

            if (index < 0 || field.IsSigned)
            {
                return new Classified(PdfChangeClass.Other, index);
            }

            return new Classified(field.IsSignature ? PdfChangeClass.NewSignature : PdfChangeClass.FormFill, index);
        }

        return role.Kind switch
        {
            ChangeRoleKind.Annotation or ChangeRoleKind.AnnotationPart or ChangeRoleKind.Appearance => new Classified(PdfChangeClass.Annotation, -1),
            ChangeRoleKind.SecurityStore or ChangeRoleKind.SecurityStoreIndex or ChangeRoleKind.SecurityStorePart => new Classified(PdfChangeClass.SecurityStore, -1),
            _ => new Classified(PdfChangeClass.Other, -1),
        };
    }

    private bool WasSigned(ChangeField field) => field.Number > 0 && _olderRoles.FieldOf(field.Number) is { IsSigned: true };

    /// <summary>The catalog compared key by key: the security store, the metadata, the form and <c>/Perms</c> may change.</summary>
    private Classified CompareCatalog(PdfDictionary? older, PdfObject? newer)
    {
        if (newer is not PdfDictionary catalog)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var result = new Classified(PdfChangeClass.Unchanged, -1);
        var versionOnly = true;

        foreach (var key in KeysOf(older, catalog))
        {
            if (Same(older.GetRaw(key), catalog.GetRaw(key)))
            {
                continue;
            }

            Classified change;
            versionOnly &= key == Extensions || key == Version;

            if (key == SecurityStore || key == Extensions || key == Version)
            {
                change = new Classified(PdfChangeClass.SecurityStore, -1);
            }
            else if (key == Metadata)
            {
                change = new Classified(PdfChangeClass.Metadata, -1);
            }
            else if (key == AcroForm)
            {
                change = CompareForm(older.Get(key), catalog.Get(key));
            }
            else
            {
                change = key == Perms ? ComparePermissions(older.Get(key), catalog.Get(key)) : new Classified(PdfChangeClass.Other, -1);
            }

            result = Classified.Max(result, change);
        }

        // A version raised, or the extensions a version names, changes what a reader expects of the file, not what it shows:
        // the class of a security store's update, which no save of a metadata change needs, so it does not accompany one (#758).
        return result.Class == PdfChangeClass.SecurityStore && versionOnly ? result with { VersionOnly = true } : result;
    }

    /// <summary>The form dictionary compared key by key: its fields, its fill keys and its signature flags may change.</summary>
    private Classified CompareForm(PdfObject? older, PdfObject? newer)
    {
        if (newer is not PdfDictionary form)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var before = older as PdfDictionary;
        var result = new Classified(PdfChangeClass.Unchanged, -1);

        foreach (var key in KeysOf(before, form))
        {
            if (Same(before.GetRaw(key), form.GetRaw(key)))
            {
                continue;
            }

            var change = key == Fields ? CompareFieldList(before.Get(key), form.Get(key))
                : FormFillKeys.Contains(key) ? new Classified(PdfChangeClass.FormFill, -1)
                : key == SignatureFlags ? new Classified(PdfChangeClass.NewSignature, -1)
                : new Classified(PdfChangeClass.Other, -1);
            result = Classified.Max(result, change);
        }

        return result;
    }

    /// <summary><c>/Perms</c> compared key by key: a usage-rights signature may be added; the certification never changes.</summary>
    private static Classified ComparePermissions(PdfObject? older, PdfObject? newer)
    {
        if (newer is not PdfDictionary permissions)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var before = older as PdfDictionary;
        var result = new Classified(PdfChangeClass.Unchanged, -1);

        foreach (var key in KeysOf(before, permissions))
        {
            if (!Same(before.GetRaw(key), permissions.GetRaw(key)))
            {
                var usageRights = key == UsageRights || key == LegacyUsageRights;
                result = Classified.Max(result, new Classified(usageRights ? PdfChangeClass.NewSignature : PdfChangeClass.Other, -1));
            }
        }

        return result;
    }

    /// <summary>A page compared key by key: only its <c>/Annots</c> may change.</summary>
    private Classified ComparePage(PdfObject? older, PdfObject? newer)
    {
        if (older is not PdfDictionary before || newer is not PdfDictionary page)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var result = new Classified(PdfChangeClass.Unchanged, -1);

        foreach (var key in KeysOf(before, page))
        {
            if (!Same(before.GetRaw(key), page.GetRaw(key)))
            {
                result = Classified.Max(result, key == Annots ? CompareAnnotations(before.Get(key), page.Get(key)) : new Classified(PdfChangeClass.Other, -1));
            }
        }

        return result;
    }

    /// <summary>
    /// A field or a widget compared key by key: a fill changes a field's value, its appearance and its look; a signature field
    /// unsigned in the signed revision may be signed, with its appearance and its lock; anything else is another change. An
    /// item of the form's <c>/Fields</c> that resolves to no dictionary — a reference under a generation its object does not
    /// carry reads as null — leaves the number it names a field's role with no field (<see cref="ChangeRoles"/>): that object
    /// rewritten is another change, as it is added (<see cref="ClassOfFieldObject"/>).
    /// </summary>
    private Classified CompareField(PdfObject? older, PdfObject? newer, int index)
    {
        if (index < 0 || older is not PdfDictionary before || newer is not PdfDictionary node)
        {
            return new Classified(PdfChangeClass.Other, index);
        }

        var field = _newerRoles.Fields[index];
        var signed = WasSigned(field);
        var result = new Classified(PdfChangeClass.Unchanged, index);

        foreach (var key in KeysOf(before, node))
        {
            if (Same(before.GetRaw(key), node.GetRaw(key)))
            {
                continue;
            }

            Classified change;

            if (key == Kids)
            {
                change = CompareFieldList(before.Get(key), node.Get(key));
            }
            else if (!field.IsSignature)
            {
                var filled = key == Value || key == AppearanceState || key == Appearances || FieldFillKeys.Contains(key);
                change = new Classified(filled ? PdfChangeClass.FormFill : PdfChangeClass.Other, index);
            }
            else
            {
                var signing = !signed && (key == Value || key == AppearanceState || key == Appearances || key == Lock || key == SeedValue ||
                    FieldFillKeys.Contains(key));
                var timestamp = key == Value && field.IsTimestamp && !field.IsVisible;
                change = new Classified(
                    !signing ? PdfChangeClass.Other : timestamp ? PdfChangeClass.DocumentTimestamp : PdfChangeClass.NewSignature, index);
            }

            result = Classified.Max(result, change);
        }

        return result;
    }

    /// <summary>
    /// The form's <c>/Fields</c>, or a field's <c>/Kids</c>, compared item by item: a signature field may be added; a field
    /// removed, or any other added, is another change.
    /// </summary>
    private Classified CompareFieldList(PdfObject? older, PdfObject? newer) =>
        CompareItems(older, newer, removed: _ => new Classified(PdfChangeClass.Other, -1), added: AddedField);

    private Classified AddedField(int number)
    {
        var role = _newerRoles.RoleOf(number);

        if (role.Kind != ChangeRoleKind.Field || role.Field < 0)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var field = _newerRoles.Fields[role.Field];

        if (!field.IsSignature || (field.Number > 0 && _olderRoles.FieldOf(field.Number) is not null))
        {
            return new Classified(PdfChangeClass.Other, role.Field);
        }

        return new Classified(field.IsTimestamp && !field.IsVisible ? PdfChangeClass.DocumentTimestamp : PdfChangeClass.NewSignature, role.Field);
    }

    /// <summary>
    /// A page's <c>/Annots</c> compared item by item: an annotation may be added or removed, and a new signature field's widget
    /// listed; a widget of another field added or removed is another change.
    /// </summary>
    private Classified CompareAnnotations(PdfObject? older, PdfObject? newer) =>
        CompareItems(older, newer, RemovedAnnotation, AddedAnnotation);

    private Classified RemovedAnnotation(int number) =>
        _olderRoles.RoleOf(number).Kind == ChangeRoleKind.Annotation && _older.GetObject(number) is PdfDictionary annotation &&
        annotation.GetName(PdfName.Subtype) != Widget
            ? new Classified(PdfChangeClass.Annotation, -1)
            : new Classified(PdfChangeClass.Other, -1);

    private Classified AddedAnnotation(int number)
    {
        var role = _newerRoles.RoleOf(number);

        if (role.Kind == ChangeRoleKind.Annotation)
        {
            return _newer.GetObject(number) is PdfDictionary annotation && annotation.GetName(PdfName.Subtype) != Widget
                ? new Classified(PdfChangeClass.Annotation, -1)
                : new Classified(PdfChangeClass.Other, -1);
        }

        if (role.Kind != ChangeRoleKind.Field || role.Field < 0)
        {
            return new Classified(PdfChangeClass.Other, -1);
        }

        var field = _newerRoles.Fields[role.Field];

        if (!field.IsSignature || WasSigned(field))
        {
            return new Classified(PdfChangeClass.Other, role.Field);
        }

        return new Classified(field.IsTimestamp && !field.IsVisible ? PdfChangeClass.DocumentTimestamp : PdfChangeClass.NewSignature, role.Field);
    }

    /// <summary>
    /// Compares two arrays of references by what they name, whatever their order: each number only one holds is removed or
    /// added; an item written direct that differs is another change.
    /// </summary>
    private static Classified CompareItems(PdfObject? older, PdfObject? newer, Func<int, Classified> removed, Func<int, Classified> added)
    {
        if (newer is not PdfArray items)
        {
            return new Classified(newer is null && older is null ? PdfChangeClass.Unchanged : PdfChangeClass.Other, -1);
        }

        var before = older as PdfArray ?? [];
        var olderNumbers = NumbersOf(before, out var olderDirect);
        var newerNumbers = NumbersOf(items, out var newerDirect);
        var result = new Classified(PdfChangeClass.Unchanged, -1);

        if (olderDirect.Count != newerDirect.Count)
        {
            result = new Classified(PdfChangeClass.Other, -1);
        }
        else
        {
            for (var i = 0; i < olderDirect.Count; i++)
            {
                if (!Same(olderDirect[i], newerDirect[i]))
                {
                    result = new Classified(PdfChangeClass.Other, -1);
                }
            }
        }

        foreach (var number in olderNumbers)
        {
            if (!newerNumbers.Contains(number))
            {
                result = Classified.Max(result, removed(number));
            }
        }

        foreach (var number in newerNumbers)
        {
            if (!olderNumbers.Contains(number))
            {
                result = Classified.Max(result, added(number));
            }
        }

        return result;
    }

    private static HashSet<int> NumbersOf(PdfArray items, out List<PdfObject> direct)
    {
        var numbers = new HashSet<int>(SeededComparer.Instance);
        direct = [];

        foreach (var item in items)
        {
            if (item is PdfReference reference)
            {
                numbers.Add(reference.Id.Number);
            }
            else
            {
                direct.Add(item);
            }
        }

        return numbers;
    }

    /// <summary>The value of <paramref name="key"/> in the signed revision's object <paramref name="owner"/>, resolved; null for none.</summary>
    private PdfObject? OlderValue(int owner, PdfName key) =>
        owner > 0 && _older.Reader.Index.TryGet(owner, out _) ? (_older.GetObject(owner) as PdfDictionary).Get(key) : null;

    private static IEnumerable<PdfName> KeysOf(PdfDictionary? older, PdfDictionary newer)
    {
        foreach (var (key, _) in newer)
        {
            yield return key;
        }

        if (older is null)
        {
            yield break;
        }

        foreach (var (key, _) in older)
        {
            if (!newer.ContainsKey(key))
            {
                yield return key;
            }
        }
    }

    private static bool Same(PdfObject? older, PdfObject? newer) =>
        older is null ? newer is null : newer is not null && PdfObjectComparer.Compare(older, newer) != PdfObjectComparison.Different;

    /// <summary>
    /// Tells whether something in the newest revision refers to <paramref name="number"/>: the newest trailer or an object of
    /// the signed revision a later one redefined, through objects the later revisions define, or else anything reached from
    /// the trailer.
    /// </summary>
    private bool IsReferencedNow(int number, ref OperationMonitor monitor)
    {
        if (_referencedByLater is null)
        {
            // From the trailer and from every object of the signed revision a later one redefined that a structure still
            // reaches, as pyHanko finds orphans: an untouched object of the signed revision refers to no number it did not
            // define, and a redefined one nothing reaches refers to nothing shown.
            var roots = new List<PdfObject> { _newer.Trailer };

            foreach (var redefined in _redefined)
            {
                if (_newerRoles.RoleOf(redefined).Kind != ChangeRoleKind.None)
                {
                    monitor.Check();
                    roots.Add(_newer.GetObject(redefined));
                }
            }

            _referencedByLater = Reach(roots, ref monitor, _defined);
        }

        if (_referencedByLater.Contains(number))
        {
            return true;
        }

        if (_referencedFromStructures is null)
        {
            // Then from what the structure walk reached without giving it a role — the newest catalog, each page's resources
            // and contents, read one level down where they are written apart —, so that a redefined font, form or resource
            // dictionary they name, or the catalog's /Names or /Outlines, is searched without walking the whole revision
            // (#734).
            // A dictionary many pages share is entered once: each number is resolved once, whatever names it.
            var roots = new List<PdfObject>();
            var resolved = new HashSet<int>(SeededComparer.Instance);

            if (_newerRoles.Catalog is { } catalog)
            {
                roots.Add(catalog);
            }

            foreach (var root in _newerRoles.ContentRoots)
            {
                // A root the later revisions define is reached through its reference, which marks its number; an untouched
                // one is read one level down, once.
                if (root is not PdfReference written || _defined.Contains(written.Id.Number))
                {
                    roots.Add(root);
                }
                else if (resolved.Add(written.Id.Number))
                {
                    monitor.Check();
                    roots.Add(written.Resolve());
                }
            }

            _referencedFromStructures = Reach(roots, ref monitor, _defined);
        }

        if (_referencedFromStructures.Contains(number))
        {
            return true;
        }

        _reachableNow ??= Reach([_newer.Trailer], ref monitor);
        return _reachableNow.Contains(number);
    }

    /// <summary>
    /// Tells whether the signed revision's pages draw <paramref name="number"/>: whether it is reached from a page's
    /// <c>/Contents</c> or from a page's or a node's <c>/Resources</c>, at any depth — walked once, when first asked.
    /// </summary>
    private bool IsPageContentBefore(int number, ref OperationMonitor monitor)
    {
        _pageContentBefore ??= Reach(_olderRoles.ContentRoots, ref monitor);
        return _pageContentBefore.Contains(number);
    }

    /// <summary>
    /// Tells whether the signed revision reaches <paramref name="number"/> otherwise than through its security store: from
    /// its trailer, and from every entry of its catalog but <c>/DSS</c> — walked once, when first asked.
    /// </summary>
    private bool IsReachedOutsideTheStoreBefore(int number, ref OperationMonitor monitor)
    {
        if (_reachedOutsideTheStoreBefore is null)
        {
            var roots = new List<PdfObject>();

            foreach (var (key, value) in _older.Trailer)
            {
                if (key != PdfName.Root)
                {
                    roots.Add(value);
                }
            }

            if (_olderRoles.Catalog is { } catalog)
            {
                foreach (var (key, value) in catalog)
                {
                    if (key != SecurityStore)
                    {
                        roots.Add(value);
                    }
                }
            }

            // The catalog is entered once, here, without its store: a signature's /Reference /Data that names it again, as
            // Acrobat writes, leads back to nothing but what its entries already reach.
            var skipped = _older.Trailer.GetRaw(PdfName.Root) is PdfReference root ? root.Id.Number : -1;
            _reachedOutsideTheStoreBefore = Reach(roots, ref monitor, skipped: skipped);
        }

        return _reachedOutsideTheStoreBefore.Contains(number);
    }

    private bool IsReachableBefore(int number, ref OperationMonitor monitor)
    {
        _reachableBefore ??= Reach([_older.Trailer], ref monitor);
        return _reachableBefore.Contains(number);
    }

    /// <summary>
    /// Gives the numbers referred to from <paramref name="roots"/>, at any depth, descending only into the objects
    /// <paramref name="through"/> holds, or into every object where it is null; each object read once, the token checked
    /// before each.
    /// </summary>
    /// <remarks>
    /// Where <paramref name="fields"/> is given, an object it holds as a field other than a signature field is reached but not
    /// entered: a signature field's appearance and lock are no form's to fill.
    /// </remarks>
    private static HashSet<int> Reach(
        IReadOnlyList<PdfObject> roots, ref OperationMonitor monitor, HashSet<int>? through = null, int skipped = -1, ChangeRoles? fields = null)
    {
        var reached = new HashSet<int>(SeededComparer.Instance);

        if (skipped > 0)
        {
            reached.Add(skipped);
        }

        var pending = new Stack<PdfObject>();

        foreach (var root in roots)
        {
            pending.Push(root);
        }

        while (pending.TryPop(out var value))
        {
            switch (value)
            {
                case PdfReference reference:
                    var number = reference.Id.Number;

                    if (reached.Add(number) && (through is null || through.Contains(number))
                        && (fields is null || !IsFormField(fields, number)))
                    {
                        monitor.Check();
                        pending.Push(reference.Resolve());
                    }

                    break;
                case PdfStream stream:
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        pending.Push(entry);
                    }

                    break;
                case PdfArray array:
                    foreach (var item in array)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }

        return reached;
    }

    /// <summary>Tells whether <paramref name="roles"/> holds the object <paramref name="number"/> as a field that is no signature field.</summary>
    private static bool IsFormField(ChangeRoles roles, int number) =>
        roles.RoleOf(number) is { Kind: ChangeRoleKind.Field, Field: >= 0 } role && !roles.Fields[role.Field].IsSignature;

    /// <summary>
    /// Where locked fields the newest form no longer holds were listed in the signed revision's: the numbers of the fields
    /// above them, those fields' indexes, and whether one was at the top of the form.
    /// </summary>
    private readonly record struct RemovedFields(HashSet<int>? Owners, HashSet<int>? OwnerFields, bool Top)
    {
        /// <summary>
        /// Tells whether object <paramref name="number"/>, whose role in the signed revision is <paramref name="role"/>, listed
        /// a locked field the newest form no longer holds: a field above it, that field's <c>/Kids</c>, or, for one at the top,
        /// the catalog, the form or its <c>/Fields</c>.
        /// </summary>
        public bool Holds(ChangeRole role, int number) =>
            Owners?.Contains(number) == true
            || (role.Kind == ChangeRoleKind.FieldList && (role.Field >= 0 ? OwnerFields!.Contains(role.Field) : Top))
            || (Top && role.Kind is ChangeRoleKind.Catalog or ChangeRoleKind.AcroForm);
    }

    /// <summary>
    /// The lock check of one classification: a field's name is made only where a lock in force names fields, and what the
    /// names it makes cost, in both revisions together, is no more than one object may weigh
    /// (<see cref="PdfReaderLimits.MaxObjectLength"/>) — many changed fields under one long partial name, or one long chain
    /// of fields, would otherwise make that name once each, a time no file bounds (#768). A name costs its bytes and its
    /// links, once for each lock it may be matched against, and the prefixes the locks look it up at (#776). Past the guard, it is reported once, and every field it would
    /// have named is taken as locked.
    /// </summary>
    private sealed class NameCheck(ChangeRestrictions restrictions, int bound, long position)
    {
        private long _budget = bound;

        /// <summary>Gets what one name may weigh, in bytes.</summary>
        public int Bound => bound;

        /// <summary>Gets a value indicating whether the guard was reached, every field from then on taken as locked.</summary>
        public bool Reached => _budget < 0;

        /// <summary>Tells whether a lock in force forbids changing the field named <paramref name="name"/>.</summary>
        /// <exception cref="Diagnostics.PdfLimitExceededException">The guard was reached and the document opened to throw on one.</exception>
        public bool Locks(FieldNameLink? name, PdfLimitGuard guard)
        {
            if (name is null || !restrictions.NamesFields)
            {
                return restrictions.LocksUnnamed();
            }

            // Each lock may read the name once, and making it walks its links: a lock many signatures declare apart, or a
            // chain of fields whose /T is no string, costs that much again. A name's weight counts a string as often as
            // fields share it, so that it may pass what the file holds: the cost is compared by division, never multiplied
            // first. Locks are counted whether or not they read the name, which reaches the guard sooner, never later.
            var unit = name.Weight + name.Links;

            if (unit > _budget / restrictions.LockCount)
            {
                return Reach(guard);
            }

            _budget -= unit * restrictions.LockCount;

            // The prefixes a lock looks up are hashed whole, each one, which a name of many periods under a lock of many
            // lengths could make far more than its length (#776): their lengths are charged before they are looked up.
            var made = name.ToQualifiedName();
            var lookups = made is null ? 0 : restrictions.LookupCost(made);

            if (lookups > _budget)
            {
                return Reach(guard);
            }

            _budget -= lookups;
            return made is null ? restrictions.LocksUnnamed() : restrictions.Locks(made);
        }

        /// <summary>Reports the guard the first time it is reached, and takes the field as locked.</summary>
        /// <exception cref="Diagnostics.PdfLimitExceededException">The document was opened to throw on a guard.</exception>
        private bool Reach(PdfLimitGuard guard)
        {
            if (_budget >= 0)
            {
                _budget = -1;
                guard.Reach(
                    PdfLimit.Object,
                    string.Create(CultureInfo.InvariantCulture, $"The names of the changed fields the field locks are matched against cost more in all, in bytes and links once for each lock and the prefixes the locks look up, than the {bound} bytes one object may take: every changed field from here on is taken as locked."),
                    position);
            }

            return true;
        }
    }

    /// <summary>
    /// A class, the index of the field it concerns in the newest revision's fields (−1 for none), and whether it is a catalog
    /// change of <c>/Version</c> or <c>/Extensions</c> alone: a security store's class, which accompanies no metadata change.
    /// </summary>
    private readonly record struct Classified(PdfChangeClass Class, int Field, bool VersionOnly = false)
    {
        /// <summary>Gets a value indicating whether a metadata change beside this one is no change of the metadata alone.</summary>
        public bool AccompaniesMetadata =>
            Class is not (PdfChangeClass.Metadata or PdfChangeClass.Unreferenced or PdfChangeClass.Unchanged) && !VersionOnly;

        /// <summary>
        /// Gives the one of two classes that asks the most of the permissions in force, the field of the first that does: a
        /// container that changed in several ways takes the class its most demanding change has.
        /// </summary>
        public static Classified Max(Classified a, Classified b) => Rank(b.Class) > Rank(a.Class) ? b : a;

        private static int Rank(PdfChangeClass changeClass) => changeClass switch
        {
            PdfChangeClass.Unchanged or PdfChangeClass.Unreferenced => 0,
            PdfChangeClass.SecurityStore or PdfChangeClass.DocumentTimestamp => 1,
            PdfChangeClass.Metadata => 2,
            PdfChangeClass.NewSignature => 3,
            PdfChangeClass.FormFill => 4,
            PdfChangeClass.Annotation => 5,
            _ => 6,
        };
    }
}
