using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' output intents (<c>/OutputIntents</c>; M06, *Catalog structures*): one intent for each subtype,
/// deduplicated by decoded profile, a conflict reported.
/// </summary>
/// <remarks>
/// <para>
/// The intent met first for a subtype — <c>/GTS_PDFA1</c>, <c>/GTS_PDFX</c>, <c>/ISO_PDFE1</c> — is kept: the base's, which
/// comes first. A later part's intent of that subtype is left out: silently where its destination profile is the kept one's
/// — compared on its decoded bytes alone, so one profile under two encodings, with or without a <c>/Range</c>, is one —, or
/// where neither names a profile and their condition identifiers are equal; as a conflict otherwise
/// (<see cref="PdfOperationCode.OutputIntentConflict"/>), which <see cref="Conflicted"/> tells the conformance claims.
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

    private readonly PdfArray _kept = new();
    private readonly Dictionary<PdfName, (ObjectKey? Profile, bool HasProfile, string? Identifier)> _subtypes = [];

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
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetArray(PdfName.OutputIntents) is not { } intents)
        {
            return;
        }

        for (var i = 0; i < intents.Count; i++)
        {
            if (intents.Resolved(i) is not PdfDictionary intent)
            {
                continue;
            }

            var subtype = intent.GetName(S) ?? NoSubtype;
            var profile = intent.GetRaw(DestOutputProfile);
            var key = profile is PdfReference reference ? part.Copier.ProfileKeyOf(reference) : null;
            var identifier = intent.GetText(OutputConditionIdentifier);

            if (_subtypes.TryGetValue(subtype, out var kept))
            {
                var same = kept.HasProfile || profile is not null
                    ? kept.Profile is { } a && key is { } b && a == b
                    : string.Equals(kept.Identifier, identifier, StringComparison.Ordinal);

                if (!same)
                {
                    ConflictPart = Conflicted ? ConflictPart : part.Source.Reported;
                    Conflicted = true;
                    output.Report(
                        PdfOperationCode.OutputIntentConflict,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The output intent {subtype} ({identifier ?? "no condition identifier"}) differs from the one kept for that subtype: it was left out."),
                        part.Source.Reported);
                }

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
