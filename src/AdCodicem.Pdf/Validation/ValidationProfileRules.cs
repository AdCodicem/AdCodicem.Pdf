using AdCodicem.Pdf.Validation.Rules;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The rules of the library's profiles, which a <see cref="ValidationProfile"/> names by their identifiers (ADR 64): the
/// profile is in <c>AdCodicem.Pdf.Abstractions</c>, its rules are the validator's.
/// </summary>
internal static class ValidationProfileRules
{
    /// <summary>The rules of <see cref="ValidationProfile.Structural"/>, in the order its identifiers name them.</summary>
    private static readonly IValidationRule[] Structural =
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
        new LayerGroupUndeclaredRule(),
        new LayerConfigurationUnknownGroupRule(),
        new LayerGroupUnusedRule(),
        new AnnotationReplyCycleRule(),
        new AnnotationPopupParentMismatchRule(),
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
    ];

    /// <summary>
    /// Makes a profile of <paramref name="rules"/>, which a test assembles: the library's own are the descriptor's static
    /// members.
    /// </summary>
    /// <param name="name">The profile's name.</param>
    /// <param name="version">The profile's version, one or more.</param>
    /// <param name="rules">The rules, in the order they run.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentException">A rule appears twice.</exception>
    public static ValidationProfile Create(string name, int version, IReadOnlyList<IValidationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var ids = new PdfValidationRuleId[rules.Count];
        var content = new List<PdfValidationRuleId>();
        for (var index = 0; index < rules.Count; index++)
        {
            ids[index] = rules[index].Id;
            if (rules[index].ReadsContent)
            {
                content.Add(ids[index]);
            }
        }

        return new ValidationProfile(name, version, ids, content, rules);
    }

    extension(ValidationProfile profile)
    {
        /// <summary>Gets the rules the profile names, in the order they run.</summary>
        /// <exception cref="InvalidOperationException">The profile is none the library made.</exception>
        internal IReadOnlyList<IValidationRule> Rules => profile.RuleSet switch
        {
            IReadOnlyList<IValidationRule> rules => rules,
            null when ReferenceEquals(profile, ValidationProfile.Structural) => Structural,
            _ => throw new InvalidOperationException($"The profile '{profile.Name}' has no rules the validator knows."),
        };
    }
}
