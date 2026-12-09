using System.Collections.ObjectModel;
using System.Globalization;
using AdCodicem.Pdf.Validation.Rules;

namespace AdCodicem.Pdf.Validation;

/// <summary>An ordered set of validation rules, with a name and a version.</summary>
/// <remarks>
/// The library provides the profiles; callers cannot yet assemble their own, nor write rules. The
/// <see cref="Structural"/> profile holds for any PDF, whatever it claims to conform to; the PDF/A and PDF/UA
/// profiles arrive with the <c>AdCodicem.Pdf.Conformance</c> package.
/// </remarks>
public sealed class ValidationProfile
{
    internal ValidationProfile(string name, int version, IReadOnlyList<IValidationRule> rules)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(rules);

        var ids = new string[rules.Count];
        var content = new List<string>();
        var distinct = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < rules.Count; index++)
        {
            ids[index] = rules[index].Id;

            if (!distinct.Add(ids[index]))
            {
                throw new ArgumentException($"The rule '{ids[index]}' appears twice in the profile '{name}'.", nameof(rules));
            }

            if (rules[index].ReadsContent)
            {
                content.Add(ids[index]);
            }
        }

        Name = name;
        Version = version;
        Rules = rules;
        RuleIds = new ReadOnlyCollection<string>(ids);
        ContentRuleIds = content.AsReadOnly();
    }

    /// <summary>
    /// Gets the structural profile: the rules that hold for any PDF, whatever it claims to conform to.
    /// </summary>
    public static ValidationProfile Structural { get; } = new(
        "structural",
        1,
        [
            new FileHeaderMissingRule(),
            new FileHeaderOffsetRule(),
            new FileHeaderVersionRule(),
            new EndOfFileMarkerRule(),
            new StartXRefMissingRule(),
            new StartXRefWrongRule(),
            new TrailerMissingRule(),
            new TrailerMalformedRule(),
            new RootInvalidRule(),
            new RootDirectRule(),
            new SizeWrongRule(),
            new TrailerValueWrongRule(),
            new SectionMalformedRule(),
            new ReservedTypeRule(),
            new SectionNotFoundRule(),
            new SectionShiftedRule(),
            new SectionUnconfirmedRule(),
            new SubsectionMissingRule(),
            new EntryWidthWrongRule(),
            new ChainLoopRule(),
            new ChainEmptyRule(),
            new HybridStreamWrongRule(),
            new HybridStreamStaleRule(),
            new EntryBrokenRule(),
            new EntryShiftedRule(),
            new EntryUnconfirmedRule(),
            new GenerationMismatchRule(),
            new ObjectStreamCircularRule(),
            new ObjectStreamBrokenRule(),
            new ObjectStreamValueWrongRule(),
            new OffsetImpreciseRule(),
            new ObjectPastSizeRule(),
            new CheckedInPartRule(),
            new ReferenceMissingRule(),
            new ReferenceChainUnresolvedRule(),
            new EndObjMissingRule(),
            new NameNullCharacterRule(),
            new ObjectKeyMissingRule(),
            new ObjectValueTypeWrongRule(),
            new ObjectTypeValueWrongRule(),
            new ObjectKeyDeprecatedRule(),
            new PageTreeCycleRule(),
            new PageTreeNodeRepeatedRule(),
            new PageTreeKidsMissingRule(),
            new PageTreeKidInvalidRule(),
            new PageTreeCountMismatchRule(),
            new PageTreeParentWrongRule(),
            new PageTreeMediaBoxInvalidRule(),
            new PageTreeResourcesMissingRule(),
            new PageTreePageOrphanedRule(),
            new StreamLengthWrongRule(),
            new StreamEndStreamMissingRule(),
            new StreamEndUnconfirmedRule(),
            new StreamKeywordEolWrongRule(),
            new StreamDecodeParmsMismatchRule(),
            new StreamImageEntryWrongRule(),
            new StreamDataLostRule(),
            new StreamDataMalformedRule(),
            new StreamCheckedInPartRule(),
            new WidgetFieldMissingRule(),
            new DestinationTargetInvalidRule(),
            new DestinationNameUnresolvedRule(),
            new IdMissingRule(),
            new IdInvalidRule(),
            new DateMalformedRule(),
            new EncryptionInvalidRule(),
            new EncryptionIncoherentRule(),
            new PermissionsInvalidRule(),
            new HandlerUnknownRule(),
            new FontSubtypeInvalidRule(),
            new FontMetricsMissingRule(),
            new FontWidthsMismatchRule(),
            new FontDescriptorMismatchRule(),
            new FontEncodingInvalidRule(),
            new FontNotEmbeddedRule(),
            new FontUnicodeUnmappedRule(),
            new SignatureByteRangeMalformedRule(),
            new SignatureGapNotContentsRule(),
            new SignatureRevisionPartiallyCoveredRule(),
            new SignatureDictionaryInObjectStreamRule(),
            new SignatureUnsignedPlaceholderRule(),
            new SignaturePermissionsMalformedRule(),
            new SignatureForbiddenChangeRule(),
            new SignatureUnexplainedChangeRule(),
            new SignatureCheckedInPartRule(),
        ]);

    /// <summary>Gets the profile's name, as reports carry it.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the profile's version. A stable release that changes what the profile reports increments it;
    /// previews do not.
    /// </summary>
    public int Version { get; }

    /// <summary>Gets the identifiers of the rules the profile runs, in the order it runs them.</summary>
    public IReadOnlyList<string> RuleIds { get; }

    /// <summary>
    /// Gets the identifiers of the profile's content rules, in the order it runs them: those that decode stream data, which
    /// <see cref="PdfValidatorOptions.IncludeContentRules"/> leaves out (ADR 57). The structural profile's are
    /// <c>stream.data-lost</c>, <c>stream.data-malformed</c> and <c>stream.checked-in-part</c>, which decode every reachable
    /// stream, and <c>signature.forbidden-change</c> and <c>signature.unexplained-change</c>, whose classification decodes a
    /// stream a later revision rewrites under the same filters, with <c>signature.checked-in-part</c>, which says what they
    /// left.
    /// </summary>
    public IReadOnlyList<string> ContentRuleIds { get; }

    /// <summary>Gets the rules, in the order they run.</summary>
    internal IReadOnlyList<IValidationRule> Rules { get; }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} {Version}");
}
