using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes one volume of a portfolio under the options it was built with (ADR 68): <see cref="Analyze"/> reads its members and
/// plans the volume; <see cref="Write"/> writes it and reports what became of each.
/// </summary>
/// <remarks>
/// <para>
/// An unpacker holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. A portfolio's document, and its plan, belong to one thread at a time.
/// </para>
/// <para>
/// A member stored uncompressed is read in place, in the portfolio's own file; a compressed one is decoded once to the scratch
/// storage (<see cref="PdfUnpackOptions.ScratchStorage"/>). Neither is held in memory whole, but for one behind another
/// filter than Flate, several filters or decoding parameters, which is decoded under the document's reader limits first. The volume is written by a
/// <see cref="PdfAssembler"/>, a member at a time.
/// </para>
/// </remarks>
public sealed class PdfUnpacker : IPdfUnpacker
{
    private readonly PdfAssembler _assembler;

    /// <summary>Initializes an unpacker.</summary>
    /// <param name="options">How to read a portfolio and write its volume; <see cref="PdfUnpackOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException">
    /// <see cref="PdfUnpackOptions.AssemblyOptions"/> give a <see cref="PdfAssemblyOptions.Metadata"/> the library cannot edit.
    /// </exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfUnpacker(PdfUnpackOptions? options = null)
    {
        Options = options ?? PdfUnpackOptions.Default;
        var assembly = Options.AssemblyOptions;
        var refuses = Options.SignedMembers == PdfSignedMemberPolicy.Refuse;

        // The members' policy stands in for the parts' two, and for the save's, which would let a certified part through, or refuse a signed one.
        _assembler = new PdfAssembler(assembly with
        {
            SignedParts = refuses ? PdfSignedPartPolicy.Refuse : PdfSignedPartPolicy.AttachOriginal,
            CertifiedParts = refuses ? PdfCertifiedPartPolicy.Refuse : PdfCertifiedPartPolicy.Insist,
            SaveOptions = assembly.SaveOptions with { Signatures = PdfSignaturePolicy.ProtectSignatures },
        });
    }

    /// <summary>Initializes an unpacker with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how to read a portfolio and write its volume, from <see cref="PdfUnpackOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="PdfUnpackOptions.AssemblyOptions"/> give a <see cref="PdfAssemblyOptions.Metadata"/> the library cannot edit.
    /// </exception>
    public PdfUnpacker(Action<PdfUnpackOptionsBuilder> configure)
        : this(PdfUnpackOptionsBuilder.Apply(PdfUnpackOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfUnpackOptions Options { get; }

    /// <inheritdoc/>
    public IPdfUnpackPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        UnpackAnalysis.Run(PdfDocument.Of(document), Options, _assembler, progress, cancellationToken);

    /// <inheritdoc/>
    public PdfOperationReport Write(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var own = Own(plan, output);
        return own.Report(own.Assembler.WriteUnder(own.Assembly, output, progress, cancellationToken, own.Settings));
    }

    /// <inheritdoc/>
    public ValueTask<PdfOperationReport> WriteAsync(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        var own = Own(plan, output);
        return Reported(own, own.Assembler.WriteUnderAsync(own.Assembly, output, progress, cancellationToken, own.Settings));
    }

    private static PdfUnpackPlan Own(IPdfUnpackPlan plan, Stream output)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);
        var own = plan as PdfUnpackPlan
            ?? throw new ArgumentException("The plan is not one a PdfUnpacker made: give the plan Analyze returned.", nameof(plan));
        own.ThrowIfStale(nameof(plan));
        return own;
    }

    private static async ValueTask<PdfOperationReport> Reported(PdfUnpackPlan plan, ValueTask<PdfOperationReport> writing) =>
        plan.Report(await writing.ConfigureAwait(false));
}
