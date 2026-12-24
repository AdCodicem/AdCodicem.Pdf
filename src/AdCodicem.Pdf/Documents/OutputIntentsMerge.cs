using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' output intents (<c>/OutputIntents</c>; M06, *Catalog structures*): one intent for each subtype,
/// deduplicated by decoded profile, a conflict reported.
/// </summary>
/// <remarks>
/// <para>
/// The base's intent for a subtype — <c>/GTS_PDFA1</c>, <c>/GTS_PDFX</c>, <c>/ISO_PDFE1</c> — is kept, and for a subtype the
/// base gives none of, the intent met first. Another part's intent of that subtype is left out: silently where its
/// destination profile is the kept one's
/// — compared on its decoded bytes alone, so one profile under two encodings, with or without a <c>/Range</c>, is one —, or
/// where neither names a profile and their condition identifiers are equal; as a conflict otherwise
/// (<see cref="PdfOperationCode.OutputIntentConflict"/>), which <see cref="Conflicted"/> tells the conformance claims. A part
/// before the base, where the options name a later one, has an intent of a subtype the base gives — its subtypes read as the
/// base is analyzed — held, as its profile's key and its condition identifier, until the base's is kept, and compared then:
/// each intent once however often the part's array names it, and two of a subtype at most, which tell a conflict as surely
/// as more would. A condition identifier longer than 128 characters is compared and quoted as its start, its length and its digest.
/// </para>
/// <para>
/// An intent kept is carried in the shared context, so that its profile is written once, with any page's color space that
/// names an equal one. An intent left out is never carried: its profile, which may weigh a megabyte, is not written.
/// </para>
/// <para>
/// PDF/A asks that the intents that name a profile all name one object (ISO 19005-1, 6.2.2; ISO 19005-2, 6.2.3):
/// <see cref="ProfilesDiffer"/> tells the conformance claims where intents of two parts, of different subtypes, name
/// two — a part's own intents that do so broke the rule before the merge.
/// </para>
/// </remarks>
internal sealed class OutputIntentsMerge : CatalogMerge
{
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName DestOutputProfile = PdfName.Get("DestOutputProfile");
    private static readonly PdfName OutputConditionIdentifier = PdfName.Get("OutputConditionIdentifier");

    /// <summary>The subtype an intent that names none is filed under: a name no intent can have, as names are not empty.</summary>
    private static readonly PdfName NoSubtype = PdfName.Get("#");

    /// <summary>The longest condition identifier compared and quoted as it is; a longer one stands as its start and digest.</summary>
    private const int MaxIdentifierLength = 128;

    /// <summary>
    /// The characters a longer identifier keeps of its start: with its length, three digits at least, and its digest, 64, its
    /// shortened form is longer than <see cref="MaxIdentifierLength"/>, by ten characters at least.
    /// </summary>
    private const int IdentifierStart = 48;

    private readonly PdfArray _kept = new();
    private readonly Dictionary<PdfName, (ObjectKey? Profile, bool HasProfile, string? Identifier)> _subtypes = [];

    /// <summary>The subtypes the base's intents give, read as it is analyzed; empty where the base gives none.</summary>
    private readonly HashSet<PdfName> _baseSubtypes = [];

    /// <summary>The intents of parts before the base whose subtype the base gives, held until the base's are kept.</summary>
    private readonly List<Held> _waiting = [];

    /// <summary>
    /// The intents of each subtype the part being collected holds, distinct: two tell a conflict with the base's one, since one
    /// of two different intents differs from it, so that a part's array is held as far as two of a subtype, whatever its length.
    /// </summary>
    private readonly Dictionary<PdfName, (Held First, Held? Second)> _heldOfPart = [];

    /// <summary>Whether the base's intents have been collected.</summary>
    private bool _baseCollected;

    /// <summary>The first profile a kept intent names, as the output numbers it, and the part it came from.</summary>
    private (PdfObject Profile, int Part)? _profile;

    /// <summary>Gets a value indicating whether two parts gave one subtype different intents.</summary>
    public bool Conflicted { get; private set; }

    /// <summary>Gets the first part whose intent conflicted with the one kept, as the report names it.</summary>
    public int? ConflictPart { get; private set; }

    /// <summary>Gets a value indicating whether intents kept from two parts name two profiles of the output.</summary>
    public bool ProfilesDiffer { get; private set; }

    /// <summary>Gets the first part whose kept intent names another profile than an earlier part's, as the report names it.</summary>
    public int? ProfilesPart { get; private set; }

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == PdfName.OutputIntents;

    /// <inheritdoc/>
    /// <remarks>The base's intents are the ones kept, whichever part gives its file first.</remarks>
    public override bool Repeats(in CatalogSource part) => !part.IsOrigin && !part.IsBase;

    /// <inheritdoc/>
    /// <remarks>Reads the subtypes of the base's intents, so that a part before it leaves those to the base's.</remarks>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (!part.IsBase || part.Catalog.GetArray(PdfName.OutputIntents) is not { } intents)
        {
            return;
        }

        for (var i = 0; i < intents.Count; i++)
        {
            if (intents.Resolved(i) is PdfDictionary intent)
            {
                _ = _baseSubtypes.Add(intent.GetName(S) ?? NoSubtype);
            }
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        CollectIntents(part, output);

        if (part.Source.IsBase)
        {
            _baseCollected = true;
            Settle(output);
        }
    }

    /// <summary>Keeps or leaves out each of a part's intents, as the class says.</summary>
    private void CollectIntents(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetArray(PdfName.OutputIntents) is not { } intents)
        {
            return;
        }

        _heldOfPart.Clear();

        for (var i = 0; i < intents.Count; i++)
        {
            if (intents.Resolved(i) is not PdfDictionary intent)
            {
                continue;
            }

            var subtype = intent.GetName(S) ?? NoSubtype;
            var profile = intent.GetRaw(DestOutputProfile);
            var key = profile is PdfReference reference ? part.Copier.ProfileKeyOf(reference) : null;
            var identifier = Identifier(intent.GetText(OutputConditionIdentifier));

            if (!part.Source.IsBase && !_baseCollected && _baseSubtypes.Contains(subtype))
            {
                Hold(new Held(subtype, key, profile is not null, identifier, part.Source.Reported));
                continue;
            }

            if (_subtypes.TryGetValue(subtype, out var kept))
            {
                Compare(kept, subtype, key, profile is not null, identifier, part.Source.Reported, output);
                continue;
            }

            _subtypes.Add(subtype, (key, profile is not null, identifier));
            _kept.Add(part.Copier.Carry(intents[i], part.Buffer, shared: true));

            // Carried with the intent already, a profile's reference maps to the object written for it; a direct value, which
            // no valid file writes, is one of its own.
            var written = profile is PdfReference named ? part.Copier.Carry(named, part.Buffer, shared: true) : profile;

            if (written is not null and not PdfNull)
            {
                Compare(written, part.Source);
            }
        }
    }

    /// <summary>
    /// Holds an intent of a part before the base until the base's are kept: once however often the part's array names it,
    /// and two of a subtype at most, a third telling no more than the two before it.
    /// </summary>
    /// <remarks>
    /// Two intents are told apart as the comparison with the base's tells them (<see cref="Held.Compared"/>): by their profile
    /// where they name one, by their condition identifier where they do not. Of two told apart so, one at least differs from
    /// any intent the base keeps.
    /// </remarks>
    private void Hold(Held intent)
    {
        if (!_heldOfPart.TryGetValue(intent.Subtype, out var held))
        {
            _heldOfPart.Add(intent.Subtype, (intent, null));
            _waiting.Add(intent);
        }
        else if (held.Second is null && held.First.Compared != intent.Compared)
        {
            _heldOfPart[intent.Subtype] = (held.First, intent);
            _waiting.Add(intent);
        }
    }

    /// <summary>Compares the intents of parts before the base, held, with the base's kept for their subtypes.</summary>
    private void Settle(CatalogOutput output)
    {
        foreach (var (subtype, key, hasProfile, identifier, part) in _waiting)
        {
            // The base keeps an intent for every subtype it gives: its intents were read as it was analyzed.
            if (_subtypes.TryGetValue(subtype, out var kept))
            {
                Compare(kept, subtype, key, hasProfile, identifier, part, output);
            }
        }

        _waiting.Clear();
        _heldOfPart.Clear();
    }

    /// <summary>
    /// The condition identifier as it is compared and quoted: as written up to <see cref="MaxIdentifierLength"/> characters,
    /// a longer one as its start, its length and the SHA-256 of its text, so that what is held of an intent weighs about as
    /// much at most. That form is always longer than <see cref="MaxIdentifierLength"/> characters, so that no identifier
    /// written as it is reads as another's shortened.
    /// </summary>
    private static string? Identifier(string? text)
    {
        if (text is not { Length: > MaxIdentifierLength })
        {
            return text;
        }

        // The start never ends between the two halves of a surrogate pair, which would quote half a character.
        var start = char.IsHighSurrogate(text[IdentifierStart - 1]) ? IdentifierStart - 1 : IdentifierStart;
        var digest = SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan()));
        return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, start)}… ({text.Length} characters, SHA-256 {Convert.ToHexStringLower(digest)})");
    }

    /// <summary>An intent of a part before the base, held as the values its comparison takes.</summary>
    private readonly record struct Held(PdfName Subtype, ObjectKey? Profile, bool HasProfile, string? Identifier, int? Part)
    {
        /// <summary>Gets what its comparison reads of it: its profile where it names one, its condition identifier otherwise.</summary>
        public (bool HasProfile, ObjectKey? Profile, string? Identifier) Compared => HasProfile ? (true, Profile, null) : (false, null, Identifier);
    }

    /// <summary>
    /// Compares an intent left out with the one kept for its subtype: the same where both name one decoded profile, or where
    /// neither names one and their condition identifiers are equal; a conflict, reported, otherwise.
    /// </summary>
    private void Compare(
        (ObjectKey? Profile, bool HasProfile, string? Identifier) kept, PdfName subtype, ObjectKey? key, bool hasProfile, string? identifier, int? part, CatalogOutput output)
    {
        var same = kept.HasProfile || hasProfile
            ? kept.Profile is { } a && key is { } b && a == b
            : string.Equals(kept.Identifier, identifier, StringComparison.Ordinal);

        if (same)
        {
            return;
        }

        // The first part in plan order, held parts being compared once the base, a later one, is kept.
        ConflictPart = !Conflicted || part < ConflictPart ? part : ConflictPart;
        Conflicted = true;
        output.Report(
            PdfOperationCode.OutputIntentConflict,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The output intent {subtype} ({identifier ?? "no condition identifier"}) differs from the one kept for that subtype: it was left out."),
            part);
    }

    /// <summary>Compares the profile a kept intent names, as the output holds it, with the first a part's intent named.</summary>
    private void Compare(PdfObject profile, in CatalogSource part)
    {
        if (_profile is not { } first)
        {
            _profile = (profile, part.Index);
            return;
        }

        if (first.Part != part.Index && !ProfilesDiffer && !(profile is PdfReference a && first.Profile is PdfReference b && a.Id == b.Id))
        {
            ProfilesDiffer = true;
            ProfilesPart = part.Reported;
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_kept.Count > 0)
        {
            output.Catalog.Set(PdfName.OutputIntents, _kept);
        }
    }
}
