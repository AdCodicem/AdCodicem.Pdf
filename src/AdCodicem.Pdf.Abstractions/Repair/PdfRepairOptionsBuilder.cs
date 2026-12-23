using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Builds a <see cref="PdfRepairOptions"/> a call at a time, from its defaults
/// (<see cref="PdfRepairOptions.CreateBuilder"/>) or from an instance (<see cref="PdfRepairOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfRepairOptionsBuilder
{
    private PdfRepairOptions _options;

    internal PdfRepairOptionsBuilder(PdfRepairOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfRepairOptions.Mode"/> to <see cref="PdfRepairMode.Conservative"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder RepairConservatively()
    {
        _options = _options with { Mode = PdfRepairMode.Conservative };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.Mode"/> to <see cref="PdfRepairMode.Rebuild"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder Rebuild()
    {
        _options = _options with { Mode = PdfRepairMode.Rebuild };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder AllowInvalidatingSignatures()
    {
        _options = _options with { AllowInvalidatingSignatures = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder ProtectSignatures()
    {
        _options = _options with { AllowInvalidatingSignatures = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.DocumentId"/>.</summary>
    /// <param name="documentId">The identifier to write.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="documentId"/> is null.</exception>
    public PdfRepairOptionsBuilder SetDocumentId(PdfDocumentId documentId)
    {
        ArgumentNullException.ThrowIfNull(documentId);
        _options = _options with { DocumentId = documentId };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.DocumentId"/> to null: the permanent identifier is kept, the changing one derived.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder KeepDocumentId()
    {
        _options = _options with { DocumentId = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.IncludeContentRules"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder CheckContent()
    {
        _options = _options with { IncludeContentRules = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfRepairOptions.IncludeContentRules"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfRepairOptionsBuilder SkipContent()
    {
        _options = _options with { IncludeContentRules = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfRepairOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfRepairOptions Apply(PdfRepairOptions options, Action<PdfRepairOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfRepairOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
