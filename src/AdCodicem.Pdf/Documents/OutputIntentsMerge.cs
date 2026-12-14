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

    /// <summary>Gets a value indicating whether two parts gave one subtype different intents.</summary>
    public bool Conflicted { get; private set; }

    /// <summary>Gets the first part whose intent conflicted with the one kept, as the report names it.</summary>
    public int? ConflictPart { get; private set; }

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
